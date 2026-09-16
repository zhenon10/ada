using System.Diagnostics;
using System.Threading.Channels;
using Ada.Core.Abstractions;
using Ada.Core.Configuration;
using Ada.Core.Events;
using Ada.Core.Sales;
using Microsoft.Extensions.Logging;

namespace Ada.Voice.Local;

/// <summary>
/// <see cref="IVoiceAgent"/> implementation backed entirely by local models: Silero VAD
/// (in-process, ONNX Runtime) for turn detection, faster-whisper for STT and Piper for TTS (both
/// via the local-ai-service sidecar), and Ollama for the LLM. Produces the exact same
/// <see cref="VoiceSessionEvent"/> stream as <see cref="OpenAIRealtimeVoiceAgent"/>, so
/// Ada.Api and the browser client need no changes to support it.
///
/// Non-streaming by design (see ada3.md section 13): a full user utterance is captured by VAD,
/// transcribed, sent to the LLM, and spoken back — turn by turn, not token-by-token. The browser
/// audio contract is fixed at 24kHz (see wwwroot/app.js); this class resamples to/from the local
/// models' native rates (16kHz for VAD/STT, 22050Hz for the tr_TR-dfki-medium Piper voice).
/// </summary>
public sealed class LocalVoiceAgent : IVoiceAgent
{
    private const int BrowserSampleRateHz = 24000;
    private const int VadSampleRateHz = 16000;
    private const float SpeechProbabilityThreshold = 0.5f;
    private const int PlaybackChunkBytes = 4800; // ~100ms @ 24kHz mono PCM16, matching the OpenAI agent's chunking
    private const string KickoffPrompt = "(Konuşma yeni başladı. Şimdi karşılama ve izin isteme cümleni söyle.)";

    private static readonly string LocalOutputFormatInstructions =
        """
        Output format (technical requirement, does not change who you are or your goals above):
        Reply with ONLY a single JSON object, no markdown fences, no text outside the JSON:
        {
          "response": "<the Turkish sentence(s) you actually say out loud next>",
          "context_updates": {
            "permission_granted": null,
            "company_name": null,
            "contact_name": null,
            "contact_role": null,
            "industry": null,
            "decision_maker_status": null,
            "current_process": null,
            "current_tools": null,
            "pain_points": [],
            "pain_severity": null,
            "urgency": null,
            "solution_interest": null,
            "budget_interest": null,
            "objections": [],
            "requested_information": [],
            "appointment_intent": null,
            "appointment_preference": null,
            "do_not_call": null,
            "rejected": null,
            "conversation_summary": null
          }
        }
        Only include fields you actually learned just now from what the prospect said — leave
        everything else null/empty/[]. decision_maker_status is one of yes/no/unknown.
        pain_severity, urgency, solution_interest, budget_interest are one of none/low/medium/high.
        permission_granted, appointment_intent, do_not_call, and rejected are JSON booleans —
        true, false, or null. NEVER a string like "none" or "unknown" for these four fields;
        use null if you don't know yet. Never invent a value. The "response" field is the only
        thing the prospect ever hears — never mention this JSON format, the tool, or that you
        are recording information.

        The example phrases quoted earlier in your instructions (things like "Anladım, yani asıl
        problem..." or the opening script) are illustrations of tone and structure only — never
        copy one verbatim into "response". Always write your own fresh sentence reacting to what
        the prospect just actually said. Never include English scaffolding text, arrows, quotation
        marks around whole sentences, or phrases like "then" / "— understand the pain before
        pitching anything" in "response" — that text describes the technique to you, it is not
        something to say out loud.
        """;

    private readonly LocalAIOptions _localOptions;
    private readonly AdaAgentOptions _agentOptions;
    private readonly OllamaClient _ollama;
    private readonly LocalAiServiceClient _localAiClient;
    private readonly ILogger<LocalVoiceAgent> _logger;
    private readonly string _sessionId;
    private readonly SalesConversationTracker _salesTracker = new();
    private readonly Channel<VoiceSessionEvent> _events;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly SemaphoreSlim _turnLock = new(1, 1);
    private readonly List<(string Role, string Content)> _history = [];

    private readonly List<byte> _pendingVadBuffer = [];
    private readonly List<byte> _utteranceBuffer = [];
    private bool _isSpeaking;
    private int _silenceRunMs;
    private float _diagnosticMaxProbability;
    private int _diagnosticChunkCount;
    private Stopwatch? _speechStopwatch;
    private SileroVad? _vad;
    private int _started;
    private int _stopped;
    private int _turnNumber;
    private readonly List<long> _turnTotalsMs = [];
    private readonly object _statsLock = new();

    public LocalVoiceAgent(
        LocalAIOptions localOptions,
        AdaAgentOptions agentOptions,
        OllamaClient ollama,
        LocalAiServiceClient localAiClient,
        ILogger<LocalVoiceAgent> logger,
        string sessionId)
    {
        _localOptions = localOptions;
        _agentOptions = agentOptions;
        _ollama = ollama;
        _localAiClient = localAiClient;
        _logger = logger;
        _sessionId = sessionId;
        _events = Channel.CreateUnbounded<VoiceSessionEvent>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    }

    public IAsyncEnumerable<VoiceSessionEvent> Events => _events.Reader.ReadAllAsync();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!await _ollama.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new LocalAiProviderException($"Ollama is not reachable at {_localOptions.LlmBaseUrl}.");
        }

        var localHealth = await _localAiClient.GetHealthAsync(cancellationToken).ConfigureAwait(false);
        if (!localHealth.ServiceReachable || !localHealth.SttOk || !localHealth.TtsOk)
        {
            throw new LocalAiProviderException(
                $"Local AI service is not fully healthy (reachable={localHealth.ServiceReachable}, " +
                $"stt={localHealth.SttOk}, tts={localHealth.TtsOk}, error={localHealth.Error ?? "none"}).");
        }

        try
        {
            _vad = new SileroVad(_localOptions.VadModelPath);
        }
        catch (Exception ex)
        {
            throw new LocalAiProviderException("Failed to load the local VAD model.", ex);
        }

        _started = 1;
        _logger.LogInformation(
            "Local voice pipeline ready for session {SessionId} (LLM={LlmModel} @ {LlmBaseUrl})",
            _sessionId, _localOptions.LlmModel, _localOptions.LlmBaseUrl);

        _events.Writer.TryWrite(new VoiceSessionStarted { SessionId = _sessionId });

        _ = Task.Run(() => ProcessTurnAsync(null, _lifetimeCts.Token), CancellationToken.None);
    }

    public Task SendUserAudioAsync(ReadOnlyMemory<byte> pcm16Audio, CancellationToken cancellationToken)
    {
        if (_started == 0 || _vad is null)
        {
            return Task.CompletedTask;
        }

        var resampled = PcmResampler.Resample(pcm16Audio.Span, BrowserSampleRateHz, VadSampleRateHz);
        _pendingVadBuffer.AddRange(resampled);

        const int chunkBytes = SileroVad.ChunkSamples * 2;
        while (_pendingVadBuffer.Count >= chunkBytes)
        {
            var chunk = _pendingVadBuffer.GetRange(0, chunkBytes);
            _pendingVadBuffer.RemoveRange(0, chunkBytes);
            ProcessVadChunk(chunk, cancellationToken);
        }

        return Task.CompletedTask;
    }

    private void ProcessVadChunk(List<byte> chunkBytes, CancellationToken cancellationToken)
    {
        var floatChunk = new float[SileroVad.ChunkSamples];
        for (var i = 0; i < SileroVad.ChunkSamples; i++)
        {
            var sample = (short)(chunkBytes[i * 2] | (chunkBytes[i * 2 + 1] << 8));
            floatChunk[i] = sample / 32768f;
        }

        float probability;
        try
        {
            probability = _vad!.Process(floatChunk);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Silero VAD inference failed for session {SessionId}; treating chunk as silence", _sessionId);
            probability = 0f;
        }

        const double chunkDurationMs = 1000.0 * SileroVad.ChunkSamples / VadSampleRateHz;

        _diagnosticMaxProbability = Math.Max(_diagnosticMaxProbability, probability);
        _diagnosticChunkCount++;
        if (_diagnosticChunkCount >= 30) // ~1s of audio at 32ms/chunk
        {
            _logger.LogDebug(
                "Local VAD: max speech probability over last {ChunkCount} chunks for session {SessionId} = {MaxProbability:F3}",
                _diagnosticChunkCount, _sessionId, _diagnosticMaxProbability);
            _diagnosticChunkCount = 0;
            _diagnosticMaxProbability = 0f;
        }

        if (probability >= SpeechProbabilityThreshold)
        {
            if (!_isSpeaking)
            {
                _isSpeaking = true;
                _utteranceBuffer.Clear();
                _speechStopwatch = Stopwatch.StartNew();
                _events.Writer.TryWrite(new UserSpeechStarted { SessionId = _sessionId });
                _logger.LogInformation("Local VAD: speech started for session {SessionId} (p={Probability:F2})", _sessionId, probability);
            }

            _silenceRunMs = 0;
            _utteranceBuffer.AddRange(chunkBytes);
        }
        else if (_isSpeaking)
        {
            _utteranceBuffer.AddRange(chunkBytes);
            _silenceRunMs += (int)chunkDurationMs;

            if (_silenceRunMs >= _localOptions.VadSilenceDurationMs)
            {
                _isSpeaking = false;
                _events.Writer.TryWrite(new UserSpeechEnded { SessionId = _sessionId });

                var utterance = _utteranceBuffer.ToArray();
                var speechDurationMs = _speechStopwatch?.ElapsedMilliseconds ?? 0;
                _speechStopwatch = null;
                _logger.LogInformation(
                    "Local VAD: speech ended for session {SessionId} (speech_to_end_ms={SpeechMs}, {Bytes} bytes of audio)",
                    _sessionId, speechDurationMs, utterance.Length);
                _utteranceBuffer.Clear();
                _ = Task.Run(() => ProcessTurnAsync(utterance, cancellationToken), CancellationToken.None);
            }
        }
        // else: silence before any speech was detected — nothing to do, chunk is discarded.
    }

    /// <param name="utterance16kOrNull">
    /// Raw PCM16 mono audio at 16kHz for one detected utterance, or null for the one-time
    /// session-opening turn (Ada greets before the prospect has said anything).
    /// </param>
    private async Task ProcessTurnAsync(byte[]? utterance16kOrNull, CancellationToken cancellationToken)
    {
        await _turnLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        long sttMs = 0, llmMs = 0, ttsMs = 0;
        try
        {
            if (utterance16kOrNull is { } utterance)
            {
                var sttStopwatch = Stopwatch.StartNew();
                var transcript = await _localAiClient.TranscribeAsync(utterance, cancellationToken).ConfigureAwait(false);
                sttMs = sttStopwatch.ElapsedMilliseconds;

                if (string.IsNullOrWhiteSpace(transcript))
                {
                    _logger.LogInformation("Local STT returned an empty transcript for session {SessionId} (STT={SttMs}ms); skipping turn", _sessionId, sttMs);
                    return;
                }

                _events.Writer.TryWrite(new UserTranscriptReceived { SessionId = _sessionId, Transcript = transcript });
                _history.Add(("user", transcript));
            }
            else
            {
                _history.Add(("user", KickoffPrompt));
            }

            var llmStopwatch = Stopwatch.StartNew();
            var rawReply = await _ollama.ChatAsync(_localOptions.LlmModel, BuildMessages(), cancellationToken).ConfigureAwait(false);
            llmMs = llmStopwatch.ElapsedMilliseconds;

            var replyText = rawReply.Trim();
            if (LocalLlmResponseParser.TryParse(rawReply, out var parsedReply, out var contextUpdate))
            {
                replyText = parsedReply;
                SalesEventLogger.Log(_logger, _sessionId, LocalLlmUpdateMapper.Apply(_salesTracker, contextUpdate));
            }
            else
            {
                _logger.LogWarning(
                    "Local LLM reply for session {SessionId} did not match the expected JSON envelope; speaking the raw text instead. Raw={Raw}",
                    _sessionId, Truncate(rawReply));
            }

            if (string.IsNullOrWhiteSpace(replyText))
            {
                return;
            }

            _history.Add(("assistant", replyText));
            _events.Writer.TryWrite(new AssistantResponseStarted { SessionId = _sessionId });

            var ttsStopwatch = Stopwatch.StartNew();
            var (audio, sourceRateHz) = await _localAiClient.SynthesizeAsync(replyText, cancellationToken).ConfigureAwait(false);
            ttsMs = ttsStopwatch.ElapsedMilliseconds;

            var resampledAudio = PcmResampler.Resample(audio, sourceRateHz, BrowserSampleRateHz);
            for (var offset = 0; offset < resampledAudio.Length; offset += PlaybackChunkBytes)
            {
                var length = Math.Min(PlaybackChunkBytes, resampledAudio.Length - offset);
                _events.Writer.TryWrite(new AssistantAudioReceived
                {
                    SessionId = _sessionId,
                    AudioPcm16 = resampledAudio.AsMemory(offset, length),
                });
            }

            _events.Writer.TryWrite(new AssistantResponseCompleted { SessionId = _sessionId, Transcript = replyText });

            var totalMs = sttMs + llmMs + ttsMs;
            var turnNumber = Interlocked.Increment(ref _turnNumber);
            lock (_statsLock)
            {
                _turnTotalsMs.Add(totalMs);
            }

            // Deliberately no conversation content (transcript/reply text) in this line — only
            // timing and the model name, per the no-unnecessary-content-logging requirement.
            _logger.LogInformation(
                "[VOICE_TURN]\nturn={Turn}\nstt_ms={SttMs}\nllm_ms={LlmMs}\ntts_ms={TtsMs}\ntotal_ms={TotalMs}\nmodel={Model}",
                turnNumber, sttMs, llmMs, ttsMs, totalMs, _localOptions.LlmModel);

            _events.Writer.TryWrite(new VoiceTurnLatencyReported
            {
                SessionId = _sessionId,
                TurnNumber = turnNumber,
                SttMs = sttMs,
                LlmMs = llmMs,
                TtsMs = ttsMs,
                TotalMs = totalMs,
            });
        }
        catch (OperationCanceledException)
        {
            // Expected when the session is ending mid-turn.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Local voice turn failed for session {SessionId}", _sessionId);
            _events.Writer.TryWrite(new VoiceErrorOccurred
            {
                SessionId = _sessionId,
                Message = "Yerel ses işleme sırasında bir hata oluştu.",
                IsFatal = false,
            });
        }
        finally
        {
            _turnLock.Release();
        }
    }

    private List<(string Role, string Content)> BuildMessages()
    {
        var systemPrompt = _agentOptions.ComposeSystemPrompt() + "\n\n" + LocalOutputFormatInstructions;
        var messages = new List<(string, string)> { ("system", systemPrompt) };
        messages.AddRange(_history);
        return messages;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 1)
        {
            return Task.CompletedTask;
        }

        _lifetimeCts.Cancel();
        LogSessionSummary();
        _events.Writer.TryWrite(new VoiceSessionEnded { SessionId = _sessionId, Reason = "stopped by application" });
        _events.Writer.TryComplete();
        return Task.CompletedTask;
    }

    private void LogSessionSummary()
    {
        long[] totals;
        lock (_statsLock)
        {
            if (_turnTotalsMs.Count == 0)
            {
                return;
            }

            totals = _turnTotalsMs.ToArray();
        }

        var avgMs = LatencyStats.Average(totals);
        var p95Ms = LatencyStats.Percentile95(totals);

        _logger.LogInformation(
            "[VOICE_SESSION]\nsession={SessionId}\nturns={Turns}\navg_total_ms={AvgMs:F0}\np95_total_ms={P95Ms}",
            _sessionId, totals.Length, avgMs, p95Ms);
    }

    private static string Truncate(string value) => value.Length <= 300 ? value : value[..300] + "…";

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        _vad?.Dispose();
        _lifetimeCts.Dispose();
        _turnLock.Dispose();
    }
}
