using System.Text.Json;
using Ada.Core.Events;
using Microsoft.Extensions.Logging;

namespace Ada.Voice.Protocol;

/// <summary>
/// Maps raw OpenAI Realtime API server events onto Ada's internal, provider-agnostic
/// <see cref="VoiceSessionEvent"/> model (see Ada.Core.Events). This is the only place in Ada
/// that needs to know OpenAI's realtime event names, so the voice provider can be replaced
/// later without touching the rest of the application.
/// </summary>
internal sealed class RealtimeEventMapper
{
    private readonly ILogger _logger;

    public RealtimeEventMapper(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Parses one raw text frame from the OpenAI Realtime WebSocket and returns the matching
    /// internal event, or null if the event does not map to anything the rest of Ada needs
    /// (e.g. rate_limits.updated) or could not be parsed.
    /// </summary>
    public VoiceSessionEvent? Map(string rawJson, string sessionId)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(rawJson);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Received malformed (non-JSON) event from OpenAI Realtime API");
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (!root.TryGetProperty("type", out var typeProperty))
            {
                _logger.LogWarning("Realtime event missing 'type' property: {Event}", Truncate(rawJson));
                return null;
            }

            var type = typeProperty.GetString();

            try
            {
                return type switch
                {
                    "input_audio_buffer.speech_started" =>
                        new UserSpeechStarted { SessionId = sessionId },

                    "input_audio_buffer.speech_stopped" =>
                        new UserSpeechEnded { SessionId = sessionId },

                    "conversation.item.input_audio_transcription.completed" =>
                        new UserTranscriptReceived
                        {
                            SessionId = sessionId,
                            Transcript = GetRequiredString(root, "transcript"),
                        },

                    "response.created" =>
                        new AssistantResponseStarted { SessionId = sessionId },

                    "response.output_audio.delta" =>
                        new AssistantAudioReceived
                        {
                            SessionId = sessionId,
                            AudioPcm16 = Convert.FromBase64String(GetRequiredString(root, "delta")),
                        },

                    "response.output_audio_transcript.delta" =>
                        new AssistantTranscriptDelta
                        {
                            SessionId = sessionId,
                            Delta = GetRequiredString(root, "delta"),
                        },

                    "response.done" =>
                        new AssistantResponseCompleted { SessionId = sessionId },

                    "error" =>
                        new VoiceErrorOccurred
                        {
                            SessionId = sessionId,
                            Message = GetErrorMessage(root),
                            IsFatal = false,
                        },

                    _ => null,
                };
            }
            catch (Exception ex) when (ex is KeyNotFoundException or FormatException)
            {
                _logger.LogWarning(
                    ex,
                    "Realtime event of type '{Type}' was missing an expected field or had an invalid format: {Event}",
                    type,
                    Truncate(rawJson));
                return null;
            }
        }
    }

    private static string GetRequiredString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var value) || value.GetString() is not { } str)
        {
            throw new KeyNotFoundException($"Expected string property '{propertyName}' was missing.");
        }

        return str;
    }

    private static string GetErrorMessage(JsonElement root)
    {
        if (root.TryGetProperty("error", out var error) &&
            error.TryGetProperty("message", out var message) &&
            message.GetString() is { } str)
        {
            return str;
        }

        return "OpenAI Realtime API reported an error with no message.";
    }

    private static string Truncate(string value) => value.Length <= 200 ? value : value[..200] + "…";
}
