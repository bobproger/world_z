using System;

namespace Shashki.Core;

/// <summary>Что стоит вдоль одного сегмента дороги.</summary>
public struct SegmentPlan
{
    public long Index;
    /// <summary>Квартал правой и левой стороны. На переходном сегменте стороны различаются.</summary>
    public int District;
    public int LeftDistrict;
    public int RightVariant;
    public int LeftVariant;
    public bool Transition;
    /// <summary>Вариант дорожных деталей: ремонтные заплаты, люки, остановка, знак.</summary>
    public int RoadDetail;
}

/// <summary>
/// Детерминированная раскладка кварталов: план сегмента зависит только от seed и индекса,
/// поэтому возврат к сегменту или другой порядок загрузки дают ту же улицу.
/// </summary>
public sealed class DistrictPlanner
{
    private readonly ulong _seed;
    private readonly int _districts;
    private readonly int _variants;
    private readonly int _details;
    private readonly int _blockLength;

    /// <param name="blockLength">Длина квартала в сегментах, последний сегмент переходный.</param>
    public DistrictPlanner(ulong seed, int districts, int variants, int details, int blockLength)
    {
        _seed = seed;
        _districts = Check.Range(districts, 1, 32, "districts");
        _variants = Check.Range(variants, 3, 64, "variants"); // с двумя вариантами повтор на стыке групп неизбежен
        _details = Check.Range(details, 3, 64, "details");
        _blockLength = Check.Range(blockLength, 3, 200, "blockLength");
    }

    public int DistrictOfBlock(long block)
    {
        // Соседние блоки всегда разные: сдвиг на 1..D-1 от базового порядка
        long m = ((block % _districts) + _districts) % _districts;
        uint flip = DeterministicRandom.Hash(_seed, 7771) % (uint)_districts;
        return (int)((m + flip) % _districts);
    }

    public SegmentPlan Plan(long index)
    {
        long block = FloorDiv(index, _blockLength);
        int inside = (int)(index - block * _blockLength);
        bool transition = inside == _blockLength - 1 && _districts > 1;
        int district = DistrictOfBlock(block);
        var plan = new SegmentPlan
        {
            Index = index,
            // На стыке правая сторона уже новая, левая ещё старая
            District = transition ? DistrictOfBlock(block + 1) : district,
            LeftDistrict = district,
            Transition = transition,
            RightVariant = Variant(index, 1, _variants),
            LeftVariant = Variant(index, 2, _variants),
            RoadDetail = Variant(index, 3, _details),
        };
        return plan;
    }

    /// <summary>Вариант без повторов у соседей: шаг между соседними индексами никогда не кратен числу вариантов.</summary>
    private int Variant(long index, int channel, int count)
    {
        // Сумма ненулевых шагов внутри группы из 16 сегментов плюс опорное значение группы
        const int group = 16;
        long g = FloorDiv(index, group);
        int inside = (int)(index - g * group);
        int value = Anchor(g, channel, count);
        for (int i = 1; i <= inside; i++)
            value = (value + 1 + (int)(DeterministicRandom.Hash(_seed + (ulong)channel * 977, g * group + i) % (uint)(count - 1))) % count;
        // Последний в группе не должен совпасть с опорным следующей группы
        if (inside == group - 1 && value == Anchor(g + 1, channel, count))
        {
            int previous = Previous(g, inside, channel, count);
            for (int k = 1; k < count; k++)
            {
                int candidate = (value + k) % count;
                if (candidate != previous && candidate != Anchor(g + 1, channel, count))
                    return candidate;
            }
        }
        return value;
    }

    private int Previous(long g, int inside, int channel, int count)
    {
        const int group = 16;
        int value = Anchor(g, channel, count);
        for (int i = 1; i < inside; i++)
            value = (value + 1 + (int)(DeterministicRandom.Hash(_seed + (ulong)channel * 977, g * group + i) % (uint)(count - 1))) % count;
        return value;
    }

    private int Anchor(long group, int channel, int count)
        => (int)(DeterministicRandom.Hash(_seed + (ulong)channel * 131, group * 16 + 5) % (uint)count);

    private static long FloorDiv(long a, long b)
    {
        long q = a / b;
        return a % b != 0 && (a < 0) != (b < 0) ? q - 1 : q;
    }
}
