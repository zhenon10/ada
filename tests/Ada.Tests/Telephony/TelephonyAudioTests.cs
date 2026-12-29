using Ada.Api.Telephony;

namespace Ada.Tests.Telephony;

/// <summary>
/// Verifies the Twilio ↔ Ada audio bridge math. μ-law encode/decode and the 8kHz↔24kHz resample
/// are the single most error-prone part of telephony integration (a sign-bit or bias mistake
/// produces loud noise, not an exception), so they get the same unit-test treatment as the rest
/// of the pipeline.
///
/// The bridge's public surface is μ-law@8k → PCM16@24k (<see cref="TelephonyAudio.MuLawFrameToPcm24k"/>)
/// and back (<see cref="TelephonyAudio.Pcm24kToMuLaw"/>). These tests exercise a full Twilio-shaped
/// round trip: μ-law in → decode+upsample → downsample+encode → μ-law out.
/// </summary>
public class TelephonyAudioTests
{
    [Fact]
    public void RoundTrip_PreservesSignalShape_WithinCompandingError()
    {
        // A 300Hz sine at 8kHz is a representative voiced-speech fundamental. Encode it to μ-law
        // the way a phone network would deliver it to Twilio.
        var mulawIn = EncodePcm16ToMuLaw(GenerateSine8k(frequencyHz: 300, samples: 1600, amplitude: 12000));

        // Through the real bridge path and back.
        var pcm24k = TelephonyAudio.MuLawFrameToPcm24k(mulawIn);
        var mulawOut = TelephonyAudio.Pcm24kToMuLaw(pcm24k);

        var before = ToSamples(DecodeMuLaw(mulawIn));
        var after = ToSamples(DecodeMuLaw(mulawOut));

        Assert.Equal(before.Length, after.Length);

        // μ-law is lossy (8-bit companded) and we resample up then down, so require the output to
        // track the input strongly, not be bit-exact.
        var correlation = Correlation(before, after);
        Assert.True(correlation > 0.95, $"Expected decoded signal to track the original (corr>0.95), got {correlation:F3}");
    }

    [Fact]
    public void Silence_MapsToNearZeroPcm()
    {
        // Twilio sends 0xFF for digital silence in μ-law.
        var silence = new byte[160];
        Array.Fill(silence, (byte)0xFF);

        var samples = ToSamples(TelephonyAudio.MuLawFrameToPcm24k(silence));

        Assert.All(samples, s => Assert.True(Math.Abs(s) <= 8, $"Expected near-silence, got sample {s}"));
    }

    [Fact]
    public void MuLawFrameToPcm24k_UpsamplesByThree()
    {
        // 160 μ-law bytes = 160 samples @ 8kHz = 20ms → ~480 samples @ 24kHz = 960 bytes.
        var pcm24k = TelephonyAudio.MuLawFrameToPcm24k(new byte[160]);
        Assert.Equal(480, pcm24k.Length / 2);
    }

    [Fact]
    public void Pcm24kToMuLaw_DownsamplesByThree()
    {
        // 480 samples @ 24kHz (960 bytes) → 160 μ-law bytes @ 8kHz.
        var mulaw = TelephonyAudio.Pcm24kToMuLaw(new byte[480 * 2]);
        Assert.Equal(160, mulaw.Length);
    }

    // --- helpers ---------------------------------------------------------------------------

    private static byte[] GenerateSine8k(double frequencyHz, int samples, short amplitude)
    {
        var bytes = new byte[samples * 2];
        for (var i = 0; i < samples; i++)
        {
            var value = (short)(amplitude * Math.Sin(2 * Math.PI * frequencyHz * i / 8000.0));
            bytes[i * 2] = (byte)(value & 0xFF);
            bytes[i * 2 + 1] = (byte)((value >> 8) & 0xFF);
        }

        return bytes;
    }

    private const int Bias = 0x84;
    private const int Clip = 32635;

    private static byte[] EncodePcm16ToMuLaw(byte[] pcm16)
    {
        var sampleCount = pcm16.Length / 2;
        var mulaw = new byte[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            var sample = (short)(pcm16[i * 2] | (pcm16[i * 2 + 1] << 8));
            mulaw[i] = LinearToMuLaw(sample);
        }

        return mulaw;
    }

    private static byte[] DecodeMuLaw(byte[] mulaw)
    {
        var pcm = new byte[mulaw.Length * 2];
        for (var i = 0; i < mulaw.Length; i++)
        {
            var s = MuLawToLinear(mulaw[i]);
            pcm[i * 2] = (byte)(s & 0xFF);
            pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }

        return pcm;
    }

    private static byte LinearToMuLaw(short pcm)
    {
        var sign = (pcm >> 8) & 0x80;
        int sample = sign != 0 ? -pcm : pcm;
        if (sample > Clip) sample = Clip;
        sample += Bias;
        var exponent = 7;
        for (var mask = 0x4000; (sample & mask) == 0 && exponent > 0; exponent--, mask >>= 1) { }
        var mantissa = (sample >> (exponent + 3)) & 0x0F;
        return (byte)~(sign | (exponent << 4) | mantissa);
    }

    private static short MuLawToLinear(byte uVal)
    {
        uVal = (byte)~uVal;
        var t = ((uVal & 0x0F) << 3) + Bias;
        t <<= (uVal & 0x70) >> 4;
        return (short)((uVal & 0x80) != 0 ? Bias - t : t - Bias);
    }

    private static short[] ToSamples(byte[] pcm16)
    {
        var samples = new short[pcm16.Length / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(pcm16[i * 2] | (pcm16[i * 2 + 1] << 8));
        }

        return samples;
    }

    private static double Correlation(short[] a, short[] b)
    {
        var n = Math.Min(a.Length, b.Length);
        double meanA = 0, meanB = 0;
        for (var i = 0; i < n; i++) { meanA += a[i]; meanB += b[i]; }
        meanA /= n; meanB /= n;

        double cov = 0, varA = 0, varB = 0;
        for (var i = 0; i < n; i++)
        {
            var da = a[i] - meanA;
            var db = b[i] - meanB;
            cov += da * db;
            varA += da * da;
            varB += db * db;
        }

        return cov / (Math.Sqrt(varA * varB) + 1e-9);
    }
}
