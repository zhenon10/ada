using System.Text.Json;

namespace Ada.Voice.Local;

/// <summary>
/// Parses the local LLM's raw text reply into the expected {"response": "...", "context_updates": {...}}
/// envelope. Local models are less reliable about following an exact output format than a
/// hosted API with real structured-output support, so this is defensive: it strips
/// Qwen3-style &lt;think&gt;...&lt;/think&gt; reasoning traces and markdown code fences before
/// attempting to parse, and simply fails (never throws) on anything it can't make sense of, so a
/// malformed reply degrades to "no context update" rather than crashing the conversation.
/// </summary>
internal static class LocalLlmResponseParser
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static bool TryParse(string rawText, out string responseText, out LocalLlmContextUpdate? update)
    {
        responseText = string.Empty;
        update = null;

        var jsonCandidate = ExtractJsonObject(rawText);
        if (jsonCandidate is null)
        {
            return false;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize<LocalLlmResponseEnvelope>(jsonCandidate, JsonOptions);
            if (envelope?.Response is { Length: > 0 } response)
            {
                responseText = response;
                update = envelope.ContextUpdates;
                return true;
            }
        }
        catch (JsonException)
        {
            // Fall through to the lenient path below — a local model getting one
            // context_updates field's type wrong (e.g. "none" instead of null for a boolean)
            // shouldn't cost the user their spoken reply.
        }

        return TryParseResponseFieldOnly(jsonCandidate, out responseText);
    }

    private static bool TryParseResponseFieldOnly(string jsonCandidate, out string responseText)
    {
        responseText = string.Empty;
        try
        {
            using var document = JsonDocument.Parse(jsonCandidate);
            if (document.RootElement.TryGetProperty("response", out var responseProperty) &&
                responseProperty.ValueKind == JsonValueKind.String &&
                responseProperty.GetString() is { Length: > 0 } text)
            {
                responseText = text;
                return true;
            }
        }
        catch (JsonException)
        {
            // Not recoverable — the caller falls back to speaking the raw text.
        }

        return false;
    }

    private static string? ExtractJsonObject(string rawText)
    {
        var text = StripThinkingBlocks(rawText).Trim();

        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            var afterFenceOpen = text.IndexOf('\n');
            if (afterFenceOpen >= 0)
            {
                text = text[(afterFenceOpen + 1)..];
            }

            var fenceClose = text.LastIndexOf("```", StringComparison.Ordinal);
            if (fenceClose >= 0)
            {
                text = text[..fenceClose];
            }

            text = text.Trim();
        }

        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : null;
    }

    private static string StripThinkingBlocks(string text)
    {
        const string openTag = "<think>";
        const string closeTag = "</think>";

        while (true)
        {
            var openIndex = text.IndexOf(openTag, StringComparison.OrdinalIgnoreCase);
            if (openIndex < 0)
            {
                return text;
            }

            var closeIndex = text.IndexOf(closeTag, openIndex, StringComparison.OrdinalIgnoreCase);
            if (closeIndex < 0)
            {
                return text[..openIndex];
            }

            text = text[..openIndex] + text[(closeIndex + closeTag.Length)..];
        }
    }
}
