namespace Ada.Voice.Local;

/// <summary>
/// Configuration for the local (non-OpenAI) voice pipeline: local STT (faster-whisper), local
/// LLM (Ollama), local TTS (Piper), and local VAD (Silero), plus the small Python sidecar that
/// hosts STT/TTS (see local-ai-service/). Bound from the "Ada:LocalAI" configuration section.
/// </summary>
public sealed class LocalAIOptions
{
    public const string SectionName = "Ada:LocalAI";

    /// <summary>Master switch. When false, the local provider is never selected even if configured.</summary>
    public bool Enabled { get; set; }

    public string SttProvider { get; set; } = "FasterWhisper";

    /// <summary>
    /// Informational: which faster-whisper model the local-ai-service process was started with
    /// (set via its own environment variable — see README). Not sent per-request; loading a
    /// Whisper model is too expensive to do per call. Default is "base" — measured ~3x faster
    /// than "small" on this project's dev hardware with comparable Turkish accuracy (v0.2.2
    /// benchmark); "small" remains available for anyone who wants to trade latency for accuracy.
    /// </summary>
    public string SttModel { get; set; } = "base";

    /// <summary>Informational: ctranslate2 compute type the local-ai-service was started with (e.g. "int8").</summary>
    public string SttComputeType { get; set; } = "int8";

    /// <summary>Informational: Whisper beam search width the local-ai-service was started with. 1 = greedy (fastest).</summary>
    public int SttBeamSize { get; set; } = 1;

    /// <summary>Informational: whether the local-ai-service was started with its own VAD-based silence trimming.</summary>
    public bool SttVadFilter { get; set; }

    public string LlmProvider { get; set; } = "Ollama";

    public string LlmBaseUrl { get; set; } = "http://localhost:11434";

    public string LlmModel { get; set; } = "qwen3:8b";

    public string TtsProvider { get; set; } = "Piper";

    /// <summary>Informational: which Piper voice the local-ai-service process is configured with.</summary>
    public string TtsVoice { get; set; } = "tr_TR-dfki-medium";

    public string VadProvider { get; set; } = "Silero";

    /// <summary>Base URL of the local-ai-service Python sidecar hosting STT and TTS.</summary>
    public string LocalServiceBaseUrl { get; set; } = "http://localhost:8100";

    /// <summary>Path to the Silero VAD ONNX model file, run directly in-process via ONNX Runtime.</summary>
    public string VadModelPath { get; set; } = "";

    /// <summary>
    /// Silence duration, in milliseconds, after speech before the VAD considers an utterance
    /// finished and hands it to STT.
    /// </summary>
    public int VadSilenceDurationMs { get; set; } = 700;
}
