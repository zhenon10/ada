namespace Ada.Voice.Local;

/// <summary>
/// Simple linear-interpolation PCM16 mono resampler. Good enough for bridging the browser's
/// fixed 24kHz audio contract (see wwwroot/app.js) to whatever rate the local STT/VAD models
/// (16kHz) and the Piper voice (22050Hz for tr_TR-dfki-medium) actually need — not intended to
/// be broadcast-quality, just adequate for speech recognition and playback.
/// </summary>
internal static class PcmResampler
{
    public static byte[] Resample(ReadOnlySpan<byte> pcm16Bytes, int fromRateHz, int toRateHz)
    {
        if (fromRateHz == toRateHz || pcm16Bytes.Length < 2)
        {
            return pcm16Bytes.ToArray();
        }

        var sourceSampleCount = pcm16Bytes.Length / 2;
        var source = new short[sourceSampleCount];
        for (var i = 0; i < sourceSampleCount; i++)
        {
            source[i] = (short)(pcm16Bytes[i * 2] | (pcm16Bytes[i * 2 + 1] << 8));
        }

        var ratio = (double)toRateHz / fromRateHz;
        var destSampleCount = Math.Max(1, (int)(sourceSampleCount * ratio));
        var dest = new byte[destSampleCount * 2];

        for (var i = 0; i < destSampleCount; i++)
        {
            var sourcePosition = i / ratio;
            var index0 = (int)sourcePosition;
            var index1 = Math.Min(index0 + 1, sourceSampleCount - 1);
            var fraction = sourcePosition - index0;

            var sample0 = index0 < sourceSampleCount ? source[index0] : source[^1];
            var sample1 = source[index1];
            var interpolated = (short)(sample0 + (sample1 - sample0) * fraction);

            dest[i * 2] = (byte)(interpolated & 0xFF);
            dest[i * 2 + 1] = (byte)((interpolated >> 8) & 0xFF);
        }

        return dest;
    }
}
