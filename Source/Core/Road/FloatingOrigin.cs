using System;

namespace Shashki.Core;

/// <summary>
/// Абсолютный пробег хранится в double, а физика и рендер живут в локальных координатах около нуля.
/// Сдвиг всегда кратен длине сегмента: прямая дорога совпадает сама с собой, и коллизия дороги остаётся на месте.
/// </summary>
public sealed class FloatingOrigin
{
    private readonly double _segment;
    private readonly double _threshold;

    public FloatingOrigin(double segmentLengthCm, double thresholdCm)
    {
        _segment = Check.Range(segmentLengthCm, 100, 1e6, "segmentLengthCm", "см");
        _threshold = Check.Range(thresholdCm, segmentLengthCm, 1e7, "thresholdCm", "см");
    }

    /// <summary>Сколько сегментов вычтено из абсолютной координаты.</summary>
    public long OriginSegments { get; private set; }
    public double OriginS => OriginSegments * _segment;

    public double ToLocal(double s) => s - OriginS;
    public double ToAbsolute(double localZ) => OriginS + localZ;

    public void Reset() => OriginSegments = 0;

    /// <summary>Возвращает сдвиг, который нужно прибавить к локальной координате Z всех объектов (отрицательный), или 0.</summary>
    public double Update(double localZ)
    {
        if (Math.Abs(localZ) < _threshold)
            return 0;
        long shift = (long)Math.Floor(localZ / _segment);
        if (shift == 0)
            return 0;
        OriginSegments += shift;
        return -shift * _segment;
    }
}
