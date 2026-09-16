namespace Ada.Voice.Local;

/// <summary>
/// Pure latency statistics helpers, extracted out of <see cref="LocalVoiceAgent"/> so the p95
/// calculation used in its [VOICE_SESSION] summary log can be unit tested directly.
/// </summary>
public static class LatencyStats
{
    /// <summary>
    /// Nearest-rank 95th percentile. Does not mutate <paramref name="values"/>.
    /// </summary>
    public static long Percentile95(IReadOnlyList<long> values)
    {
        if (values.Count == 0)
        {
            throw new ArgumentException("Cannot compute a percentile of an empty collection.", nameof(values));
        }

        var sorted = values.ToArray();
        Array.Sort(sorted);

        var index = Math.Min(sorted.Length - 1, (int)Math.Ceiling(0.95 * sorted.Length) - 1);
        return sorted[index];
    }

    public static double Average(IReadOnlyList<long> values)
    {
        if (values.Count == 0)
        {
            throw new ArgumentException("Cannot average an empty collection.", nameof(values));
        }

        return values.Average();
    }
}
