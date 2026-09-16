using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Ada.Core.Abstractions;
using Ada.Core.Configuration;
using Ada.Core.Events;
using Ada.Core.Sales;
using Ada.Voice.Configuration;
using Ada.Voice.Protocol;
using Microsoft.Extensions.Logging;

namespace Ada.Voice;

/// <summary>
/// <see cref="IVoiceAgent"/> implementation backed by the OpenAI Realtime API, connected
/// directly over the documented GA WebSocket protocol (no SDK). This is the only class in Ada
/// that opens a socket to OpenAI; the rest of the application only sees
/// <see cref="Ada.Core.Events.VoiceSessionEvent"/>.
/// </summary>
public sealed class OpenAIRealtimeVoiceAgent : IVoiceAgent
{
    private readonly OpenAIRealtimeOptions _voiceOptions;
    private readonly AdaAgentOptions _agentOptions;
    private readonly ILogger<OpenAIRealtimeVoiceAgent> _logger;
    private readonly string _sessionId;
    private readonly RealtimeEventMapper _mapper;
    private readonly Channel<VoiceSessionEvent> _events;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly StringBuilder _assistantTranscriptBuffer = new();
    private readonly SalesConversationTracker _salesTracker = new();

    private static readonly JsonSerializerOptions SalesToolArgumentOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private ClientWebSocket? _socket;
    private Task? _receiveLoopTask;
    private int _stopped;

    public OpenAIRealtimeVoiceAgent(
        OpenAIRealtimeOptions voiceOptions,
        AdaAgentOptions agentOptions,
        ILogger<OpenAIRealtimeVoiceAgent> logger,
        string sessionId)
    {
        _voiceOptions = voiceOptions;
        _agentOptions = agentOptions;
        _logger = logger;
        _sessionId = sessionId;
        _mapper = new RealtimeEventMapper(logger);
        _events = Channel.CreateUnbounded<VoiceSessionEvent>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    }

    public IAsyncEnumerable<VoiceSessionEvent> Events => _events.Reader.ReadAllAsync();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _socket = new ClientWebSocket();
        _socket.Options.SetRequestHeader("Authorization", $"Bearer {_voiceOptions.ApiKey}");

        var uri = new Uri($"{_voiceOptions.BaseUrl}?model={Uri.EscapeDataString(_voiceOptions.RealtimeModel)}");

        try
        {
            await _socket.ConnectAsync(uri, cancellationToken).ConfigureAwait(false);
        }
        catch (WebSocketException ex)
        {
            var statusCode = (ex.InnerException as HttpRequestException)?.StatusCode;
            if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _logger.LogError(ex, "OpenAI Realtime authentication failed for session {SessionId}", _sessionId);
                throw new OpenAIAuthenticationException(
                    "OpenAI rejected the API key while opening the realtime session.", ex);
            }

            _logger.LogError(ex, "OpenAI Realtime connection failed for session {SessionId}", _sessionId);
            throw new OpenAIConnectionException(
                "Could not establish a WebSocket connection to the OpenAI Realtime API.", ex);
        }

        _logger.LogInformation("OpenAI Realtime connection established for session {SessionId}", _sessionId);

        await SendAsync(RealtimeOutgoingEvents.SessionUpdate(_agentOptions, _voiceOptions), cancellationToken)
            .ConfigureAwait(false);
        await SendAsync(RealtimeOutgoingEvents.ResponseCreate(), cancellationToken).ConfigureAwait(false);

        _events.Writer.TryWrite(new VoiceSessionStarted { SessionId = _sessionId });
        SalesEventLogger.Log(_logger, _sessionId, _salesTracker.ApplyIntroductionDelivered());

        _receiveLoopTask = Task.Run(() => ReceiveLoopAsync(_lifetimeCts.Token));
    }

    public async Task SendUserAudioAsync(ReadOnlyMemory<byte> pcm16Audio, CancellationToken cancellationToken)
    {
        if (_socket is not { State: WebSocketState.Open })
        {
            return;
        }

        await SendAsync(RealtimeOutgoingEvents.InputAudioAppend(pcm16Audio), cancellationToken).ConfigureAwait(false);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 1)
        {
            return;
        }

        // Cancelling here aborts the socket rather than performing a full close handshake.
        // A graceful CloseAsync would need to call ReceiveAsync itself, which would race with
        // the receive loop already reading from the same socket (only one outstanding
        // ReceiveAsync is allowed per ClientWebSocket). Aborting is simple, reliable, and good
        // enough for this development MVP.
        _lifetimeCts.Cancel();

        if (_receiveLoopTask is not null)
        {
            try
            {
                await _receiveLoopTask.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Receive loop ended with an exception while stopping session {SessionId}", _sessionId);
            }
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        try
        {
            var buffer = new byte[8192];
            while (_socket!.State == WebSocketState.Open)
            {
                using var messageStream = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await _socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        _logger.LogInformation(
                            "OpenAI Realtime API closed the connection for session {SessionId}: {Status} {Description}",
                            _sessionId, result.CloseStatus, result.CloseStatusDescription);
                        _events.Writer.TryWrite(new VoiceSessionEnded
                        {
                            SessionId = _sessionId,
                            Reason = "OpenAI Realtime API closed the connection",
                        });
                        return;
                    }

                    messageStream.Write(buffer, 0, result.Count);
                }
                while (!result.EndOfMessage);

                await ProcessRawEvent(Encoding.UTF8.GetString(messageStream.ToArray()), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            _events.Writer.TryWrite(new VoiceSessionEnded { SessionId = _sessionId, Reason = "stopped by application" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "OpenAI Realtime receive loop failed for session {SessionId}", _sessionId);
            _events.Writer.TryWrite(new VoiceErrorOccurred
            {
                SessionId = _sessionId,
                Message = "Lost connection to the OpenAI Realtime API.",
                IsFatal = true,
            });
            _events.Writer.TryWrite(new VoiceSessionEnded { SessionId = _sessionId, Reason = "connection error" });
        }
        finally
        {
            _events.Writer.TryComplete();
        }
    }

    private async Task ProcessRawEvent(string json, CancellationToken ct)
    {
        // The sales tool-call channel is handled separately from the generic voice event
        // mapper below: it is not part of Ada.Core's provider-agnostic VoiceSessionEvent model
        // (it never reaches the browser), and handling it requires sending a reply back to
        // OpenAI, which the mapper (a pure, synchronous parser) is not set up to do.
        if (TryGetRawEventType(json) == "response.function_call_arguments.done")
        {
            await HandleSalesToolCallAsync(json, ct).ConfigureAwait(false);
            return;
        }

        var mapped = _mapper.Map(json, _sessionId);
        switch (mapped)
        {
            case null:
                return;

            case AssistantTranscriptDelta delta:
                _assistantTranscriptBuffer.Append(delta.Delta);
                _events.Writer.TryWrite(mapped);
                break;

            case AssistantResponseCompleted completed:
                var transcript = _assistantTranscriptBuffer.ToString();
                _assistantTranscriptBuffer.Clear();
                _events.Writer.TryWrite(completed with { Transcript = transcript.Length > 0 ? transcript : null });
                break;

            default:
                _events.Writer.TryWrite(mapped);
                break;
        }
    }

    private static string? TryGetRawEventType(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Handles a completed call to the update_sales_context tool (see
    /// RealtimeOutgoingEvents.UpdateSalesContextToolName): applies whatever the model reported
    /// to the sales tracker, logs the resulting sales-domain events, and — since every function
    /// call must get a reply or the conversation can stall — submits an acknowledgement back to
    /// OpenAI and asks it to continue.
    /// </summary>
    private async Task HandleSalesToolCallAsync(string json, CancellationToken ct)
    {
        string? callId = null;
        try
        {
            using (var document = JsonDocument.Parse(json))
            {
                var root = document.RootElement;
                callId = root.TryGetProperty("call_id", out var callIdProperty) ? callIdProperty.GetString() : null;
                var argumentsJson = root.TryGetProperty("arguments", out var argumentsProperty)
                    ? argumentsProperty.GetString()
                    : null;

                if (callId is null)
                {
                    _logger.LogWarning(
                        "Sales tool call event was missing call_id for session {SessionId}: {Event}",
                        _sessionId, Truncate(json));
                    return;
                }

                if (!string.IsNullOrWhiteSpace(argumentsJson))
                {
                    SalesContextUpdate? update = null;
                    try
                    {
                        update = JsonSerializer.Deserialize<SalesContextUpdate>(argumentsJson, SalesToolArgumentOptions);
                    }
                    catch (JsonException ex)
                    {
                        _logger.LogWarning(
                            ex,
                            "Could not parse update_sales_context arguments for session {SessionId}: {Arguments}",
                            _sessionId, Truncate(argumentsJson));
                    }

                    if (update is not null)
                    {
                        SalesEventLogger.Log(_logger, _sessionId, _salesTracker.Apply(update));
                    }
                }
            }

            await SendAsync(RealtimeOutgoingEvents.FunctionCallOutput(callId, """{"status":"recorded"}"""), ct)
                .ConfigureAwait(false);
            await SendAsync(RealtimeOutgoingEvents.ResponseCreate(), ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to handle sales tool call for session {SessionId}", _sessionId);
            if (callId is not null)
            {
                try
                {
                    await SendAsync(RealtimeOutgoingEvents.FunctionCallOutput(callId, """{"status":"error"}"""), ct)
                        .ConfigureAwait(false);
                    await SendAsync(RealtimeOutgoingEvents.ResponseCreate(), ct).ConfigureAwait(false);
                }
                catch (Exception sendEx)
                {
                    _logger.LogDebug(sendEx, "Could not send sales tool call error output for session {SessionId}", _sessionId);
                }
            }
        }
    }

    private static string Truncate(string value) => value.Length <= 300 ? value : value[..300] + "…";

    private async Task SendAsync(string json, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _socket!.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        _socket?.Dispose();
        _lifetimeCts.Dispose();
        _sendLock.Dispose();
    }
}
