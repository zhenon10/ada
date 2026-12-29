using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Ada.Core.Abstractions;
using Ada.Core.Events;

namespace Ada.Api.Telephony;

/// <summary>
/// Bridges a single Twilio Media Streams WebSocket (<c>&lt;Connect&gt;&lt;Stream&gt;</c>) to an
/// <see cref="IConversationSession"/>. This is the telephony counterpart of
/// <c>VoiceConnectionHandler</c> (the browser bridge): same session contract, different wire
/// format.
///
/// Twilio ↔ Ada differences this class absorbs, so nothing downstream changes:
/// <list type="bullet">
/// <item>Twilio frames are JSON text (events: connected/start/media/stop/mark), not raw binary.</item>
/// <item>Audio is base64 G.711 μ-law @ 8kHz, not PCM16 @ 24kHz (see <see cref="TelephonyAudio"/>).</item>
/// <item>Outbound audio must be tagged with the call's <c>streamSid</c>.</item>
/// <item>Barge-in: when the caller starts talking we send Twilio a <c>clear</c> to flush any
/// already-queued assistant audio, so the caller can interrupt naturally.</item>
/// </list>
/// Only the forward loop ever writes to the socket, so there is never a concurrent-send race.
/// </summary>
public sealed class TwilioMediaStreamHandler
{
    private const int MaxMessageBytes = 1 * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WebSocket _socket;
    private readonly IConversationSessionFactory _sessionFactory;
    private readonly ILogger _logger;

    private IConversationSession? _session;
    private Task? _forwardTask;
    private string? _streamSid;

    public TwilioMediaStreamHandler(
        WebSocket socket,
        IConversationSessionFactory sessionFactory,
        ILogger logger)
    {
        _socket = socket;
        _sessionFactory = sessionFactory;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken requestAborted)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);

        try
        {
            await foreach (var message in ReceiveTwilioMessagesAsync(lifetime.Token).ConfigureAwait(false))
            {
                using var doc = message;
                var root = doc.RootElement;
                var eventType = root.TryGetProperty("event", out var e) ? e.GetString() : null;

                switch (eventType)
                {
                    case "connected":
                        _logger.LogDebug("Twilio stream connected");
                        break;

                    case "start":
                        await HandleStartAsync(root, lifetime).ConfigureAwait(false);
                        break;

                    case "media":
                        await HandleMediaAsync(root, lifetime.Token).ConfigureAwait(false);
                        break;

                    case "stop":
                        _logger.LogInformation("Twilio stream stopped for streamSid {StreamSid}", _streamSid);
                        return;

                    // "mark" acks are ignored for now; useful later for precise playback tracking.
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when the call ends or the request is aborted.
        }
        catch (WebSocketException ex)
        {
            _logger.LogInformation(ex, "Twilio WebSocket dropped for streamSid {StreamSid}", _streamSid);
        }
        finally
        {
            await lifetime.CancelAsync().ConfigureAwait(false);

            if (_forwardTask is not null)
            {
                try { await _forwardTask.ConfigureAwait(false); } catch { /* already logged */ }
            }

            if (_session is not null)
            {
                await _session.EndAsync("twilio stream ended", CancellationToken.None).ConfigureAwait(false);
                await _session.DisposeAsync().ConfigureAwait(false);
            }

            if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "call ended", CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Non-fatal error closing Twilio socket for streamSid {StreamSid}", _streamSid);
                }
            }
        }
    }

    private async Task HandleStartAsync(JsonElement root, CancellationTokenSource lifetime)
    {
        _streamSid = root.TryGetProperty("streamSid", out var sid) ? sid.GetString() : null;
        var callSid = root.TryGetProperty("start", out var start) && start.TryGetProperty("callSid", out var cs)
            ? cs.GetString()
            : null;

        if (string.IsNullOrEmpty(_streamSid))
        {
            _logger.LogWarning("Twilio start event had no streamSid; aborting call bridge");
            await lifetime.CancelAsync().ConfigureAwait(false);
            return;
        }

        var sessionId = string.IsNullOrEmpty(callSid) ? Guid.NewGuid().ToString("N") : callSid;
        _session = _sessionFactory.Create(sessionId);

        _logger.LogInformation(
            "Twilio call bridged: streamSid {StreamSid}, callSid {CallSid}, session {SessionId}",
            _streamSid, callSid, sessionId);

        await _session.StartAsync(lifetime.Token).ConfigureAwait(false);
        _forwardTask = ForwardAssistantAudioAsync(_session, lifetime.Token);
    }

    private async Task HandleMediaAsync(JsonElement root, CancellationToken ct)
    {
        if (_session is null || !root.TryGetProperty("media", out var media))
        {
            return;
        }

        // In a bidirectional <Connect><Stream>, inbound media is the caller's audio.
        if (media.TryGetProperty("track", out var track) && track.GetString() == "outbound")
        {
            return;
        }

        if (!media.TryGetProperty("payload", out var payload) || payload.GetString() is not { } base64)
        {
            return;
        }

        var mulaw = Convert.FromBase64String(base64);
        var pcm24k = TelephonyAudio.MuLawFrameToPcm24k(mulaw);
        await _session.SendUserAudioAsync(pcm24k, ct).ConfigureAwait(false);
    }

    private async Task ForwardAssistantAudioAsync(IConversationSession session, CancellationToken ct)
    {
        try
        {
            await foreach (var evt in session.Events.WithCancellation(ct))
            {
                if (_socket.State != WebSocketState.Open)
                {
                    break;
                }

                switch (evt)
                {
                    case AssistantAudioReceived audio:
                        await SendMediaAsync(audio.AudioPcm16, ct).ConfigureAwait(false);
                        break;

                    case UserSpeechStarted:
                        // Barge-in: caller started talking, drop whatever we had queued for playback.
                        await SendClearAsync(ct).ConfigureAwait(false);
                        break;

                    case VoiceErrorOccurred { IsFatal: true } error:
                        _logger.LogWarning(
                            "Fatal voice error on streamSid {StreamSid}: {Message}", _streamSid, error.Message);
                        return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when the call ends.
        }
        catch (WebSocketException ex)
        {
            _logger.LogInformation(ex, "Failed to forward assistant audio to Twilio for streamSid {StreamSid}", _streamSid);
        }
    }

    private async Task SendMediaAsync(ReadOnlyMemory<byte> pcm24k, CancellationToken ct)
    {
        // μ-law conversion is synchronous and must happen before the first await (Span can't
        // cross an await boundary).
        var mulaw = TelephonyAudio.Pcm24kToMuLaw(pcm24k.Span);
        var payload = Convert.ToBase64String(mulaw);
        var json = JsonSerializer.Serialize(
            new { @event = "media", streamSid = _streamSid, media = new { payload } }, JsonOptions);
        await _socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct)
            .ConfigureAwait(false);
    }

    private async Task SendClearAsync(CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(new { @event = "clear", streamSid = _streamSid }, JsonOptions);
        await _socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct)
            .ConfigureAwait(false);
    }

    private async IAsyncEnumerable<JsonDocument> ReceiveTwilioMessagesAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var buffer = new byte[8192];

        while (!ct.IsCancellationRequested && _socket.State == WebSocketState.Open)
        {
            using var messageStream = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await _socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    yield break;
                }

                if (messageStream.Length + result.Count > MaxMessageBytes)
                {
                    _logger.LogWarning("Twilio sent an oversized message for streamSid {StreamSid}; closing", _streamSid);
                    yield break;
                }

                messageStream.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text || messageStream.Length == 0)
            {
                continue;
            }

            JsonDocument doc;
            try
            {
                messageStream.Position = 0;
                doc = JsonDocument.Parse(messageStream);
            }
            catch (JsonException ex)
            {
                _logger.LogDebug(ex, "Ignoring non-JSON Twilio frame for streamSid {StreamSid}", _streamSid);
                continue;
            }

            yield return doc;
        }
    }
}
