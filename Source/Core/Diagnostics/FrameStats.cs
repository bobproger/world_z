using System;

namespace Shashki.Core;

/// <summary>Кольцевой буфер времени кадра: медиана, p95, p99 без выделения памяти при записи и расчёте.</summary>
public sealed class FrameStats
{
    private readonly float[] _ring;
    private readonly float[] _sorted;
    private int _next;

    public FrameStats(int capacity)
    {
        Check.Range(capacity, 16, 1 << 20, "FrameStats.capacity");
        _ring = new float[capacity];
        _sorted = new float[capacity];
    }

    public int Count { get; private set; }
    public long Total { get; private set; }
    public float MaxMs { get; private set; }

    public void Add(double ms)
    {
        if (!(ms >= 0) || double.IsInfinity(ms))
            return;
        _ring[_next] = (float)ms;
        _next = (_next + 1) % _ring.Length;
        if (Count < _ring.Length)
            Count++;
        Total++;
        if (ms > MaxMs)
            MaxMs = (float)ms;
    }

    public void Clear()
    {
        _next = 0;
        Count = 0;
        Total = 0;
        MaxMs = 0;
    }

    public FrameSummary Summarize()
    {
        if (Count == 0)
            return default;
        Array.Copy(_ring, _sorted, Count);
        Array.Sort(_sorted, 0, Count);
        double sum = 0;
        for (int i = 0; i < Count; i++)
            sum += _sorted[i];
        return new FrameSummary(Count, sum / Count, At(0.5), At(0.95), At(0.99), _sorted[Count - 1]);
    }

    /// <summary>Перцентиль методом ближайшего ранга.</summary>
    private double At(double p) => _sorted[Math.Clamp((int)Math.Ceiling(p * Count) - 1, 0, Count - 1)];
}

public readonly struct FrameSummary
{
    public readonly int Count;
    public readonly double Mean, Median, P95, P99, Max;
    public FrameSummary(int count, double mean, double median, double p95, double p99, double max)
    { Count = count; Mean = mean; Median = median; P95 = p95; P99 = p99; Max = max; }
    public override string ToString()
        => FormattableString.Invariant($"n={Count} mean={Mean:F2} median={Median:F2} p95={P95:F2} p99={P99:F2} max={Max:F2} ms");
}
