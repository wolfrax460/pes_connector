using System.Diagnostics;

namespace PesConnector.Session;

/// <summary>
/// Measures how regularly guest input frames arrive at the host. It records the interval between
/// accepted frames in a fixed ring, so memory stays bounded. These are arrival-interval figures
/// on the host. They are not input-to-display latency and must not be labelled as gameplay latency.
/// </summary>
public sealed class FrameTimingStats
{
    public const int Capacity = 512;

    private readonly double[] intervalsMs = new double[Capacity];
    private readonly Lock gate = new();
    private readonly Func<long> clock;
    private long lastTicks = -1;
    private int count;
    private int next;
    private long totalFrames;

    public FrameTimingStats() : this(Stopwatch.GetTimestamp)
    {
    }

    /// <summary>Test seam: supplies timestamps in <see cref="Stopwatch.Frequency"/> ticks.</summary>
    internal FrameTimingStats(Func<long> clock)
    {
        this.clock = clock;
    }

    /// <summary>Records one accepted frame at the current time.</summary>
    public void Record()
    {
        var now = clock();
        lock (gate)
        {
            totalFrames++;
            if (lastTicks >= 0)
            {
                var ms = (now - lastTicks) * 1000.0 / Stopwatch.Frequency;
                intervalsMs[next] = ms < 0 ? 0 : ms;
                next = (next + 1) % Capacity;
                if (count < Capacity) count++;
            }

            lastTicks = now;
        }
    }

    /// <summary>Forgets the last arrival so a new guest does not inherit a long gap.</summary>
    public void Reset()
    {
        lock (gate)
        {
            lastTicks = -1;
            count = 0;
            next = 0;
            totalFrames = 0;
        }
    }

    public FrameTimingSnapshot Snapshot()
    {
        double[] copy;
        long frames;
        lock (gate)
        {
            copy = new double[count];
            Array.Copy(intervalsMs, copy, count);
            frames = totalFrames;
        }

        if (copy.Length == 0) return new FrameTimingSnapshot(frames, 0, 0, 0, 0, 0);

        Array.Sort(copy);
        return new FrameTimingSnapshot(
            frames,
            copy.Length,
            Percentile(copy, 0.50),
            Percentile(copy, 0.95),
            copy[^1],
            copy.Sum() / copy.Length);
    }

    private static double Percentile(double[] sorted, double fraction)
    {
        // Nearest-rank on the sorted sample. Documented so results are reproducible.
        var rank = (int)Math.Ceiling(fraction * sorted.Length);
        return sorted[Math.Clamp(rank - 1, 0, sorted.Length - 1)];
    }
}

/// <param name="Frames">Frames recorded since the last reset.</param>
/// <param name="Samples">Intervals in the window (at most <see cref="FrameTimingStats.Capacity"/>).</param>
/// <param name="MedianMs">Median arrival interval in milliseconds.</param>
/// <param name="P95Ms">95th percentile arrival interval in milliseconds.</param>
/// <param name="MaxMs">Longest gap in the window.</param>
/// <param name="MeanMs">Mean arrival interval.</param>
public readonly record struct FrameTimingSnapshot(
    long Frames,
    int Samples,
    double MedianMs,
    double P95Ms,
    double MaxMs,
    double MeanMs)
{
    /// <summary>True when there are enough samples to report. Otherwise the UI must say "not measured".</summary>
    public bool IsMeasured => Samples >= 10;
}
