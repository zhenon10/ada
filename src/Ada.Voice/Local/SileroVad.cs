using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Ada.Voice.Local;

/// <summary>
/// Streaming voice-activity detector backed by the Silero VAD ONNX model, run in-process via
/// ONNX Runtime (no Python round trip needed for this — it must run on every small audio chunk,
/// so keeping it in-process keeps latency low). One instance per voice session; not thread-safe,
/// matching the sequential way <see cref="LocalVoiceAgent"/> feeds it audio.
///
/// Model contract (verified against the downloaded silero_vad.onnx and cross-checked against the
/// reference silero-vad Python package's OnnxWrapper, not assumed):
///   inputs:  input [1, N] float32 samples in [-1, 1], state [2, 1, 128] float32, sr [] int64
///   outputs: output [1, 1] float32 speech probability, stateN [2, 1, 128] float32 (next state)
/// Only 8000 or 16000 Hz are supported by the model itself.
///
/// Critically, current Silero VAD ONNX builds expect each call's "input" to be prefixed with a
/// small rolling context window (the last <see cref="ContextSamples"/> samples of the *previous*
/// call) — feeding bare ChunkSamples-sized windows with no context (as the model's dynamic input
/// shape [None, None] silently allows) produces near-zero, meaningless probabilities for real
/// speech. This was discovered by cross-checking against silero_vad/utils_vad.py's OnnxWrapper.
/// </summary>
public sealed class SileroVad : IDisposable
{
    private const int SampleRateHz = 16000;
    private const int ContextSamples = 64; // Required rolling context window at 16kHz.
    public const int ChunkSamples = 512; // Silero's recommended new-samples window size at 16kHz.

    private readonly InferenceSession _session;
    private float[] _state = new float[2 * 1 * 128];
    private float[] _context = new float[ContextSamples];

    public SileroVad(string modelPath)
    {
        _session = new InferenceSession(modelPath);
    }

    /// <summary>
    /// Runs one 512-sample (32ms @ 16kHz) chunk through the model and returns the speech
    /// probability in [0, 1].
    /// </summary>
    public float Process(ReadOnlySpan<float> chunk)
    {
        if (chunk.Length != ChunkSamples)
        {
            throw new ArgumentException($"Silero VAD expects exactly {ChunkSamples} samples per call.", nameof(chunk));
        }

        var input = new float[ContextSamples + ChunkSamples];
        _context.CopyTo(input, 0);
        chunk.CopyTo(input.AsSpan(ContextSamples));

        var inputTensor = new DenseTensor<float>(input, [1, input.Length]);
        var stateTensor = new DenseTensor<float>(_state, [2, 1, 128]);
        var srTensor = new DenseTensor<long>(new long[] { SampleRateHz }, Array.Empty<int>());

        using var results = _session.Run(
        [
            NamedOnnxValue.CreateFromTensor("input", inputTensor),
            NamedOnnxValue.CreateFromTensor("state", stateTensor),
            NamedOnnxValue.CreateFromTensor("sr", srTensor),
        ]);

        var output = results.First(r => r.Name == "output").AsEnumerable<float>().First();
        _state = results.First(r => r.Name == "stateN").AsEnumerable<float>().ToArray();

        // Next call's context is this call's trailing ContextSamples (i.e. the tail of the
        // chunk we just processed), matching OnnxWrapper's `self._context = x[..., -context_size:]`.
        _context = input[^ContextSamples..];

        return output;
    }

    public void Reset()
    {
        _state = new float[2 * 1 * 128];
        _context = new float[ContextSamples];
    }

    public void Dispose() => _session.Dispose();
}
