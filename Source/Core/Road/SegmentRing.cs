using System;

namespace Shashki.Core;

/// <summary>
/// Кольцевой пул сегментов вокруг игрока. Число объектов постоянно: уехавший назад сегмент становится передним.
/// </summary>
public sealed class SegmentRing
{
    private readonly double _segment;
    private readonly long[] _index;
    private readonly int _behind;

    public SegmentRing(double segmentLengthCm, int ahead, int behind)
    {
        _segment = Check.Range(segmentLengthCm, 100, 1e6, "segmentLengthCm", "см");
        Check.Range(ahead, 1, 64, "ahead");
        _behind = Check.Range(behind, 0, 16, "behind");
        _index = new long[ahead + behind + 1];
        Reset();
    }

    public int Count => _index.Length;
    public long IndexAt(int slot) => _index[slot];

    /// <summary>Слот и новый индекс сегмента, который нужно заполнить.</summary>
    public event Action<int, long> Placed;

    public void Reset() => Array.Fill(_index, long.MinValue);

    /// <summary>
    /// Обновляет кольцо. За вызов заполняется не больше maxPlacements сегментов: работа размазывается по кадрам.
    /// Возвращает число размещений.
    /// </summary>
    public int Update(double s, int maxPlacements = int.MaxValue)
    {
        long current = (long)Math.Floor(s / _segment);
        long first = current - _behind;
        int placed = 0;
        // Ближние сегменты важнее дальних
        for (int k = 0; k < _index.Length && placed < maxPlacements; k++)
        {
            long wanted = first + k;
            int slot = (int)(((wanted % _index.Length) + _index.Length) % _index.Length);
            if (_index[slot] == wanted)
                continue;
            _index[slot] = wanted;
            placed++;
            Placed?.Invoke(slot, wanted);
        }
        return placed;
    }

    /// <summary>Запас впереди, нужный при данной скорости и времени подготовки сегмента.</summary>
    public static int RequiredAhead(double viewDistanceCm, double maxSpeedCms, double prepareSeconds, double segmentLengthCm)
        => (int)Math.Ceiling((viewDistanceCm + maxSpeedCms * prepareSeconds) / segmentLengthCm);
}
