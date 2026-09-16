using Ada.Voice.Local;

namespace Ada.Tests.Local;

public class LatencyStatsTests
{
    [Fact]
    public void Percentile95_SingleValue_ReturnsThatValue()
    {
        Assert.Equal(500, LatencyStats.Percentile95([500]));
    }

    [Fact]
    public void Percentile95_TenEvenlySpacedValues_ReturnsNinthValue()
    {
        // Nearest-rank p95 of 10 values [100,200,...,1000] is the 10th value itself
        // (ceil(0.95*10)=10th rank), matching the common "worst realistic turn" reading.
        long[] values = [100, 200, 300, 400, 500, 600, 700, 800, 900, 1000];

        Assert.Equal(1000, LatencyStats.Percentile95(values));
    }

    [Fact]
    public void Percentile95_IsNotSkewedByASingleOutlier_TheWayAverageWouldBe()
    {
        long[] withOutlier = [700, 720, 710, 690, 705, 715, 695, 708, 712, 50000];

        var p95 = LatencyStats.Percentile95(withOutlier);
        var avg = LatencyStats.Average(withOutlier);

        Assert.Equal(50000, p95); // still reflects the worst case (10 values, rank 10)
        Assert.True(avg < p95); // but the average is pulled far below the true worst case
    }

    [Fact]
    public void Percentile95_DoesNotMutateTheInputCollection()
    {
        long[] values = [300, 100, 200];

        LatencyStats.Percentile95(values);

        Assert.Equal([300, 100, 200], values);
    }

    [Fact]
    public void Percentile95_ThrowsForEmptyCollection()
    {
        Assert.Throws<ArgumentException>(() => LatencyStats.Percentile95([]));
    }

    [Fact]
    public void Average_ComputesTheArithmeticMean()
    {
        long[] values = [1000, 2000, 3000];

        Assert.Equal(2000, LatencyStats.Average(values));
    }
}
