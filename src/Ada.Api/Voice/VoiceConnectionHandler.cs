using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Ada.Core.Abstractions;
using Ada.Core.Events;
using Ada.Voice;

namespace Ada.Api.Voice;

/// <summary>
/// Relays a single browser WebSocket connection to a <see cref="IConversationSession"/>:
/// binary frames from the browser are treated as raw PCM16 microphone audio and forwarded to
/// the voice agent; internal events coming back are forwarded to the browser either as JSON
/// (text frames) or, for assistant audio, as raw binary frames.
/// </summary>
public sealed class VoiceConnectionHandler
{
    private const int MaxMessageBytes = 1 * 1024 * 1024; // 1 MB safety cap per WebSocket message

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WebSocket _socket;
    private readonly IConversationSession _session;
    private readonly ILogger _logger;

    public VoiceConnectionHandler(WebSocket socket, IConversationSession session, ILogger logger)
    {
        _socket = socket;
        _session = session;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken requestAborted)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);

        try
        {
            await _session.StartAsync(lifetime.Token).ConfigureAwait(false);
        }
        catch (OpenAIAuthenticationException ex)
        {
            _logger.LogError(ex, "Voice session {SessionId} rejected: OpenAI authentication failure", _session.SessionId);
            await SendErrorAndCloseAsync(
                "Sunucu tarafında bir kimlik doğrulama sorunu oluştu. Lütfen daha sonra tekrar deneyin.",
                WebSocketCloseStatus.InternalServerError, requestAborted).ConfigureAwait(false);
            return;
        }
        catch (OpenAIConnectionException ex)
        {
            _logger.LogError(ex, "Voice session {SessionId} rejected: could not reach OpenAI Realtime API", _session.SessionId);
            await SendErrorAndCloseAsync(
                "Ada şu anda konuşma servisine bağlanamıyor. Lütfen daha sonra tekrar deneyin.",
                WebSocketCloseStatus.InternalServerError, requestAborted).ConfigureAwait(false);
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Voice session {SessionId} failed to start", _session.SessionId);
            await SendErrorAndCloseAsync(
                "Ada başlatılırken beklenmeyen bir hata oluştu.",
                WebSocketCloseStatus.InternalServerError, requestAborted).ConfigureAwait(false);
            return;
        }

        var receiveTask = ReceiveFromBrowserAsync(lifetime.Token);
        var forwardTask = ForwardEventsToBrowserAsync(lifetime.Token);

        var firstCompleted = await Task.WhenAny(receiveTask, forwardTask).ConfigureAwait(false);

        if (firstCompleted == forwardTask && _socket.State == WebSocketState.Open)
        {
            // The session ended on the provider/server side while the browser is still
            // connected (and ReceiveFromBrowserAsync is still blocked in ReceiveAsync).
            // Proactively send a close frame so the browser gets a clean 1000 close instead
            // of the connection just dropping. CloseOutputAsync only sends — it does not call
            // ReceiveAsync itself, so it can't race with the receive loop's outstanding call
            // on the same socket. The browser's answering close frame is then picked up by
            // that same receive loop, which already treats an incoming Close message as a
            // normal end of the loop.
            try
            {
                await _socket
                    .CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "session ended", CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Non-fatal error sending close frame to browser for session {SessionId}", _session.SessionId);
            }

            await Task.WhenAny(receiveTask, Task.Delay(TimeSpan.FromSeconds(3))).ConfigureAwait(false);
        }

        await lifetime.CancelAsync().ConfigureAwait(false);

        await SafeAwaitAsync(receiveTask).ConfigureAwait(false);
        await SafeAwaitAsync(forwardTask).ConfigureAwait(false);

        await _session.EndAsync("browser disconnected", CancellationToken.None).ConfigureAwait(false);
        await _session.DisposeAsync().ConfigureAwait(false);

        if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            try
            {
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "session ended", CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Non-fatal error closing browser socket for session {SessionId}", _session.SessionId);
            }
        }
    }

    private async Task ReceiveFromBrowserAsync(CancellationToken ct)
    {
        var buffer = new byte[8192];

        try
        {
            while (!ct.IsCancellationRequested && _socket.State == WebSocketState.Open)
            {
                using var messageStream = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await _socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
                    _logger.LogDebug(
                        "ReceiveAsync frame for session {SessionId}: type={Type}, count={Count}, endOfMessage={EndOfMessage}",
                        _session.SessionId, result.MessageType, result.Count, result.EndOfMessage);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        _logger.LogInformation("Browser closed voice WebSocket for session {SessionId}", _session.SessionId);
                        return;
                    }

                    if (messageStream.Length + result.Count > MaxMessageBytes)
                    {
                        _logger.LogWarning(
                            "Browser sent an oversized WebSocket message for session {SessionId}; closing connection",
                            _session.SessionId);
                        return;
                    }

                    messageStream.Write(buffer, 0, result.Count);
                }
                while (!result.EndOfMessage);

                _logger.LogDebug(
                    "ReceiveFromBrowserAsync got a message for session {SessionId}: type={Type}, bytes={Bytes}",
                    _session.SessionId, result.MessageType, messageStream.Length);

                if (result.MessageType == WebSocketMessageType.Binary && messageStream.Length > 0)
                {
                    await _session.SendUserAudioAsync(messageStream.ToArray(), ct).ConfigureAwait(false);
                }
                // Text frames from the browser are not part of the v0.1 protocol and are ignored.
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when the session is ending.
        }
        catch (WebSocketException ex)
        {
            _logger.LogInformation(ex, "Browser WebSocket connection dropped for session {SessionId}", _session.SessionId);
        }
    }

    private async Task ForwardEventsToBrowserAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var evt in _session.Events.WithCancellation(ct))
            {
                if (_socket.State != WebSocketState.Open)
                {
                    break;
                }

                if (evt is AssistantAudioReceived audio)
                {
                    await _socket.SendAsync(audio.AudioPcm16, WebSocketMessageType.Binary, endOfMessage: true, ct)
                        .ConfigureAwait(false);
                    continue;
                }

                var json = JsonSerializer.Serialize(evt, typeof(VoiceSessionEvent), JsonOptions);
                var bytes = Encoding.UTF8.GetBytes(json);
                await _socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when the session is ending.
        }
        catch (WebSocketException ex)
        {
            _logger.LogInformation(ex, "Failed to forward voice event to browser for session {SessionId}", _session.SessionId);
        }
    }

    private async Task SendErrorAndCloseAsync(string message, WebSocketCloseStatus closeStatus, CancellationToken ct)
    {
        if (_socket.State != WebSocketState.Open)
        {
            return;
        }

        var errorEvent = new VoiceErrorOccurred { SessionId = _session.SessionId, Message = message, IsFatal = true };
        var json = JsonSerializer.Serialize<VoiceSessionEvent>(errorEvent, JsonOptions);

        try
        {
            await _socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct)
                .ConfigureAwait(false);
            await _socket.CloseAsync(closeStatus, "voice session failed to start", ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to send error frame to browser for session {SessionId}", _session.SessionId);
        }
    }

    private static async Task SafeAwaitAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch
        {
            // Already logged inside the task; nothing more to do here.
        }
    }
}
