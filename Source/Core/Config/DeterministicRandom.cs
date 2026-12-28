namespace Shashki.Core;

/// <summary>
/// PCG32: одинаковая последовательность для одного seed на любой платформе (System.Random этого не гарантирует).
/// </summary>
public sealed class DeterministicRandom
{
    private ulong _state;
    private readonly ulong _inc;

    public DeterministicRandom(ulong seed, ulong stream = 54)
    {
        _inc = (stream << 1) | 1;
        _state = 0;
        NextUInt();
        _state += seed;
        NextUInt();
    }

    public uint NextUInt()
    {
        ulong old = _state;
        _state = unchecked(old * 6364136223846793005UL + _inc);
        uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
        int rot = (int)(old >> 59);
        return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
    }

    /// <summary>Равномерно в [0, 1).</summary>
    public double NextDouble() => NextUInt() * (1.0 / 4294967296.0);

    public double Range(double min, double max) => min + (max - min) * NextDouble();

    /// <summary>Целое в [0, count).</summary>
    public int Index(int count) => (int)(((ulong)NextUInt() * (ulong)count) >> 32);

    public bool Chance(double probability) => NextDouble() < probability;

    /// <summary>Индекс по весам. Веса неотрицательны, сумма больше нуля.</summary>
    public int Weighted(double[] weights)
    {
        double sum = 0;
        for (int i = 0; i < weights.Length; i++)
            sum += weights[i];
        if (!(sum > 0))
            throw new ConfigException("Сумма весов должна быть больше нуля.");
        double r = NextDouble() * sum;
        for (int i = 0; i < weights.Length; i++)
        {
            r -= weights[i];
            if (r < 0)
                return i;
        }
        return weights.Length - 1;
    }

    /// <summary>Хеш без состояния: выбор варианта по индексу сегмента не зависит от порядка запросов.</summary>
    public static uint Hash(ulong seed, long key)
    {
        ulong z = unchecked(seed + (ulong)key * 0x9E3779B97F4A7C15UL);
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        return (uint)((z ^ (z >> 31)) >> 16);
    }
}
