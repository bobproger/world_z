namespace Kotd.Core
{
    /// <summary>Награда за рекорд отбитых нападений: цвет знамён поселения в новых партиях. Силы в бою не даёт.</summary>
    public static class Honour
    {
        /// <summary>Половина пути и победа.</summary>
        public const int Blue = 6, Black = WaveTable.Goal;

        /// <summary>0 — красное знамя, 1 — синее, 2 — чёрное.</summary>
        public static int Rank(int best) => best >= Black ? 2 : best >= Blue ? 1 : 0;

        /// <summary>Что открыл новый рекорд. null — ничего нового.</summary>
        public static string Unlocked(int before, int now) =>
            Rank(now) <= Rank(before) ? null : Rank(now) == 2 ? "Открыто чёрное знамя: оно ждёт в новой игре" : "Открыто синее знамя: оно ждёт в новой игре";
    }
}
