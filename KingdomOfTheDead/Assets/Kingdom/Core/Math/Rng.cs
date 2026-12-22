namespace Kotd.Core
{
    /// <summary>Детерминированный генератор (SplitMix64). Одинаковый seed и ID дают одинаковый лут после любой загрузки.</summary>
    public struct Rng
    {
        ulong _state;
        public Rng(ulong seed) { _state = seed; }
        public static Rng For(int seed, string id, int salt = 0) => new Rng(Mix((ulong)(uint)seed * 0x9E3779B97F4A7C15UL ^ Hash(id) ^ ((ulong)(uint)salt << 32)));

        public ulong NextULong() { _state += 0x9E3779B97F4A7C15UL; return Mix(_state); }
        public float NextFloat() => (NextULong() >> 40) * (1f / (1 << 24));
        public float Range(float min, float max) => min + (max - min) * NextFloat();
        /// <summary>Целое от min до max включительно.</summary>
        public int RangeInclusive(int min, int max) => max <= min ? min : min + (int)(NextULong() % (ulong)(max - min + 1));
        public bool Chance(float p) => NextFloat() < p;

        static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>FNV-1a: не зависит от платформы, в отличие от string.GetHashCode.</summary>
        public static ulong Hash(string s)
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in s) { h ^= c; h *= 1099511628211UL; }
            return h;
        }
    }
}
