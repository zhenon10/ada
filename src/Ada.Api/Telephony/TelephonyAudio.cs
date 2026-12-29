namespace Ada.Api.Telephony;

/// <summary>
/// Audio format bridging between Twilio Media Streams and Ada's internal voice contract.
///
/// Twilio sends/receives 8kHz mono G.711 μ-law (PCMU), base64-encoded, in 20ms frames.
/// Ada's whole pipeline (see <c>VoiceConnectionHandler</c>, <c>IConversationSession</c>) speaks
/// raw PCM16 mono at 24kHz in both directions — exactly the browser contract. This class is the
/// only place that knows about μ-law or the 8kHz telephony rate; everything downstream is
/// unchanged, which is the whole point of the <c>IVoiceAgent</c> abstraction.
///
/// The resampler is deliberately the same naive linear-interpolation approach already used by
/// <c>Ada.Voice.Local.PcmResampler</c> — adequate for band-limited telephony speech, not
/// broadcast quality. Kept local to Ada.Api so the telephony transport needs no dependency on
/// Ada.Voice internals.
/// </summary>
internal static class TelephonyAudio
{
    public const int TelephonyRateHz = 8000;
    public const int AdaRateHz = 24000;

    /// <summary>Caller audio: base64 μ-law @ 8kHz → PCM16 bytes @ 24kHz for the voice agent.</summary>
    public static byte[] MuLawFrameToPcm24k(ReadOnlySpan<byte> mulaw)
    {
        var pcm8k = new byte[mulaw.Length * 2];
        for (var i = 0; i < mulaw.Length; i++)
        {
            var sample = MuLawToLinear(mulaw[i]);
            pcm8k[i * 2] = (byte)(sample & 0xFF);
            pcm8k[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
        }

        return Resample(pcm8k, TelephonyRateHz, AdaRateHz);
    }

    /// <summary>Assistant audio: PCM16 bytes @ 24kHz → μ-law bytes @ 8kHz for Twilio playback.</summary>
    public static byte[] Pcm24kToMuLaw(ReadOnlySpan<byte> pcm24k)
    {
        var pcm8k = Resample(pcm24k, AdaRateHz, TelephonyRateHz);
        var sampleCount = pcm8k.Length / 2;
        var mulaw = new byte[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            var sample = (short)(pcm8k[i * 2] | (pcm8k[i * 2 + 1] << 8));
            mulaw[i] = LinearToMuLaw(sample);
        }

        return mulaw;
    }

    // --- G.711 μ-law (ITU-T) ---------------------------------------------------------------

    private const int MuLawBias = 0x84;
    private const int MuLawClip = 32635;

    // exp_lut[i] = position of the highest set bit of i (0 and 1 both map to 0), matching the
    // classic Sun reference encoder's segment table. Built once rather than hand-written.
    private static readonly byte[] ExponentTable = BuildExponentTable();

    private static byte[] BuildExponentTable()
    {
        var table = new byte[256];
        for (var i = 0; i < 256; i++)
        {
            byte exponent = 0;
            var value = i >> 1;
            while (value != 0)
            {
                exponent++;
                value >>= 1;
            }

            table[i] = exponent;
        }

        return table;
    }

    private static short MuLawToLinear(byte uVal)
    {
        uVal = (byte)~uVal;
        var t = ((uVal & 0x0F) << 3) + MuLawBias;
        t <<= (uVal & 0x70) >> 4;
        return (short)((uVal & 0x80) != 0 ? MuLawBias - t : t - MuLawBias);
    }

    private static byte LinearToMuLaw(short pcm)
    {
        var sign = (pcm >> 8) & 0x80;
        int sample = sign != 0 ? -pcm : pcm;
        if (sample > MuLawClip)
        {
            sample = MuLawClip;
        }

        sample += MuLawBias;
        var exponent = ExponentTable[(sample >> 7) & 0xFF];
        var mantissa = (sample >> (exponent + 3)) & 0x0F;
        return (byte)~(sign | (exponent << 4) | mantissa);
    }

    // --- Linear-interpolation PCM16 mono resampler -----------------------------------------

    private static byte[] Resample(ReadOnlySpan<byte> pcm16Bytes, int fromRateHz, int toRateHz)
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
