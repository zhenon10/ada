using Ada.Core.Events;
using Ada.Voice.Protocol;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ada.Tests.Protocol;

public class RealtimeEventMapperTests
{
    private readonly RealtimeEventMapper _mapper = new(NullLogger.Instance);
    private const string SessionId = "session-1";

    [Fact]
    public void Map_InputAudioBufferSpeechStarted_MapsToUserSpeechStarted()
    {
        var evt = _mapper.Map("""{"type":"input_audio_buffer.speech_started"}""", SessionId);

        var mapped = Assert.IsType<UserSpeechStarted>(evt);
        Assert.Equal(SessionId, mapped.SessionId);
    }

    [Fact]
    public void Map_InputAudioBufferSpeechStopped_MapsToUserSpeechEnded()
    {
        var evt = _mapper.Map("""{"type":"input_audio_buffer.speech_stopped"}""", SessionId);

        Assert.IsType<UserSpeechEnded>(evt);
    }

    [Fact]
    public void Map_InputAudioTranscriptionCompleted_MapsToUserTranscriptReceived_WithTranscript()
    {
        var evt = _mapper.Map(
            """{"type":"conversation.item.input_audio_transcription.completed","transcript":"Merhaba Ada."}""",
            SessionId);

        var mapped = Assert.IsType<UserTranscriptReceived>(evt);
        Assert.Equal("Merhaba Ada.", mapped.Transcript);
    }

    [Fact]
    public void Map_ResponseCreated_MapsToAssistantResponseStarted()
    {
        var evt = _mapper.Map("""{"type":"response.created"}""", SessionId);

        Assert.IsType<AssistantResponseStarted>(evt);
    }

    [Fact]
    public void Map_ResponseOutputAudioDelta_MapsToAssistantAudioReceived_WithDecodedBytes()
    {
        byte[] audioBytes = [1, 2, 3, 4, 5];
        var base64 = Convert.ToBase64String(audioBytes);

        var evt = _mapper.Map($$"""{"type":"response.output_audio.delta","delta":"{{base64}}"}""", SessionId);

        var mapped = Assert.IsType<AssistantAudioReceived>(evt);
        Assert.Equal(audioBytes, mapped.AudioPcm16.ToArray());
    }

    [Fact]
    public void Map_ResponseOutputAudioTranscriptDelta_MapsToAssistantTranscriptDelta()
    {
        var evt = _mapper.Map(
            """{"type":"response.output_audio_transcript.delta","delta":"Merhaba"}""",
            SessionId);

        var mapped = Assert.IsType<AssistantTranscriptDelta>(evt);
        Assert.Equal("Merhaba", mapped.Delta);
    }

    [Fact]
    public void Map_ResponseDone_MapsToAssistantResponseCompleted()
    {
        var evt = _mapper.Map("""{"type":"response.done"}""", SessionId);

        Assert.IsType<AssistantResponseCompleted>(evt);
    }

    [Fact]
    public void Map_Error_MapsToVoiceErrorOccurred_WithNestedErrorMessage()
    {
        var evt = _mapper.Map(
            """{"type":"error","error":{"type":"invalid_request_error","message":"Bad audio format."}}""",
            SessionId);

        var mapped = Assert.IsType<VoiceErrorOccurred>(evt);
        Assert.Equal("Bad audio format.", mapped.Message);
    }

    [Fact]
    public void Map_UnrecognizedEventType_ReturnsNullInsteadOfThrowing()
    {
        var evt = _mapper.Map("""{"type":"rate_limits.updated"}""", SessionId);

        Assert.Null(evt);
    }

    [Fact]
    public void Map_MalformedJson_ReturnsNullInsteadOfThrowing()
    {
        var evt = _mapper.Map("not json at all", SessionId);

        Assert.Null(evt);
    }

    [Fact]
    public void Map_EventMissingExpectedField_ReturnsNullInsteadOfThrowing()
    {
        var evt = _mapper.Map(
            """{"type":"conversation.item.input_audio_transcription.completed"}""",
            SessionId);

        Assert.Null(evt);
    }
}
