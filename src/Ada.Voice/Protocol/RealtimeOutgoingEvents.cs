using System.Text.Json;
using Ada.Core.Configuration;
using Ada.Voice.Configuration;

namespace Ada.Voice.Protocol;

/// <summary>
/// Builds outgoing OpenAI Realtime API client-event JSON payloads (GA WebSocket protocol,
/// https://developers.openai.com/api/docs/guides/realtime-websocket). All Realtime-specific
/// wire format detail is isolated to this class so it can be updated in one place if OpenAI
/// changes the protocol.
/// </summary>
internal static class RealtimeOutgoingEvents
{
    /// <summary>
    /// Name of the Realtime tool Ada calls to report newly learned sales information. Shared
    /// with <see cref="RealtimeEventMapper"/> equivalents in <c>OpenAIRealtimeVoiceAgent</c>,
    /// which deserializes the tool's arguments into <c>Ada.Core.Sales.SalesContextUpdate</c>.
    /// </summary>
    public const string UpdateSalesContextToolName = "update_sales_context";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string SessionUpdate(AdaAgentOptions agentOptions, OpenAIRealtimeOptions voiceOptions)
    {
        var payload = new
        {
            type = "session.update",
            session = new
            {
                type = "realtime",
                model = voiceOptions.RealtimeModel,
                output_modalities = new[] { "audio" },
                instructions = agentOptions.ComposeSystemPrompt(),
                audio = new
                {
                    input = new
                    {
                        format = new { type = "audio/pcm", rate = voiceOptions.SampleRateHz },
                        turn_detection = new { type = "semantic_vad" },
                        transcription = new { model = "whisper-1" },
                    },
                    output = new
                    {
                        format = new { type = "audio/pcm", rate = voiceOptions.SampleRateHz },
                        voice = voiceOptions.Voice,
                    },
                },
                tools = new[] { UpdateSalesContextTool() },
            },
        };

        return JsonSerializer.Serialize(payload, SerializerOptions);
    }

    public static string InputAudioAppend(ReadOnlyMemory<byte> pcm16Audio)
    {
        var payload = new
        {
            type = "input_audio_buffer.append",
            audio = Convert.ToBase64String(pcm16Audio.Span),
        };

        return JsonSerializer.Serialize(payload, SerializerOptions);
    }

    public static string ResponseCreate() => """{"type":"response.create"}""";

    /// <summary>
    /// Submits the result of a tool call back to OpenAI. Every function call must get a
    /// matching output or the conversation can stall waiting for one.
    /// </summary>
    public static string FunctionCallOutput(string callId, string outputJson)
    {
        var payload = new
        {
            type = "conversation.item.create",
            item = new
            {
                type = "function_call_output",
                call_id = callId,
                output = outputJson,
            },
        };

        return JsonSerializer.Serialize(payload, SerializerOptions);
    }

    /// <summary>
    /// The one tool Ada has in v0.2: a silent, structured way to report sales information she
    /// learns during the conversation. Every field is optional — the model includes only what
    /// it newly learned in a given call. Field names are snake_case to match the tool-call
    /// convention and are deserialized in OpenAIRealtimeVoiceAgent using the same casing.
    /// </summary>
    private static object UpdateSalesContextTool() => new
    {
        type = "function",
        name = UpdateSalesContextToolName,
        description =
            "Silently record newly learned structured information about the prospect and the " +
            "sales conversation. Call this between spoken turns whenever you learn something " +
            "new. Never mention this tool out loud. Only include fields you have real " +
            "information for from what the prospect actually said — omit anything you don't " +
            "know, and never invent a value.",
        parameters = new
        {
            type = "object",
            properties = new
            {
                permission_granted = new { type = "boolean", description = "The prospect agreed (true) or declined (false) to continue the conversation." },
                company_name = new { type = "string" },
                contact_name = new { type = "string" },
                contact_role = new { type = "string" },
                industry = new { type = "string" },
                decision_maker_status = new { type = "string", @enum = new[] { "yes", "no", "unknown" } },
                current_process = new { type = "string", description = "How they currently handle the relevant process." },
                current_tools = new { type = "string", description = "Tools they currently use for it, e.g. Excel, WhatsApp." },
                new_pain_point = new { type = "string", description = "A specific pain point the prospect just described, in their own terms." },
                pain_severity = new { type = "string", @enum = new[] { "none", "low", "medium", "high" } },
                urgency = new { type = "string", @enum = new[] { "none", "low", "medium", "high" } },
                solution_interest = new { type = "string", @enum = new[] { "none", "low", "medium", "high" } },
                budget_interest = new { type = "string", @enum = new[] { "none", "low", "medium", "high" }, description = "How much budget signal the prospect has given, not a specific amount." },
                new_objection = new { type = "string" },
                new_requested_information = new { type = "string", description = "Something specific the prospect asked to know about." },
                appointment_intent = new { type = "boolean", description = "The prospect agreed to a demo/meeting." },
                appointment_preference = new { type = "string", description = "A day/time the prospect mentioned preferring, if any. Never a confirmed booking." },
                do_not_call = new { type = "boolean", description = "The prospect explicitly asked not to be contacted again." },
                rejected = new { type = "boolean", description = "The prospect explicitly said they are not interested." },
                conversation_summary = new { type = "string", description = "A brief, up-to-date summary of the conversation so far." },
            },
        },
    };
}
