using System;

namespace Kotd.Core
{
    /// <summary>Огород растёт: посадки поднимаются сами и под руками фермера, созревают и ждут сбора.</summary>
    public static class Garden
    {
        /// <summary>Сами грядки созревают за эту долю дня: построил утром — к вечеру есть что собрать.</summary>
        public const float DayShare = 0.8f;
        /// <summary>За столько ударов мотыгой урожай вырастает целиком: без воды и политый.</summary>
        public const int Dry = 160, Wet = 80;

        public static bool Is(Building b) => b != null && b.Def.Type == BuildingType.Farm;
        public static float Grown(Building b) => Num.Clamp01(b.WorkProgress);
        public static bool Ripe(Building b) => b.WorkProgress >= 1f;

        public static string State(Building b)
        {
            float g = Grown(b);
            return g >= 1f ? "урожай созрел" : g < 0.08f ? "только посажено" : g < 0.35f ? $"всходы, {(int)(g * 100f)}%" : $"растёт, {(int)(g * 100f)}%";
        }
    }

    public sealed partial class GameSession
    {
        void GardenTick(float dt)
        {
            float grow = dt * Climate.Growth / (Garden.DayShare * Config.DayLength);
            foreach (var b in Buildings)
            {
                if (!Garden.Is(b) || !b.IsAlive) continue;
                // Пока у грядок работает фермер, растит он: иначе вода и руки почти ничего не решали бы.
                if (b.Tended > 0f) b.Tended -= dt;
                else b.WorkProgress = MathF.Min(1f, b.WorkProgress + grow);
            }
        }

        /// <summary>Игрок собирает созревший урожай сам, не дожидаясь утра.</summary>
        public bool Reap(Building b)
        {
            if (!Garden.Is(b) || !b.IsAlive || !Garden.Ripe(b)) return false;
            if (Owner != null) { Owner.Reap(b); b.WorkProgress = 0f; return true; }
            b.WorkProgress = 0f;
            Gain(new ItemStack(ItemId.Food, (int)MathF.Round(Config.FarmFood * Levels.Crop(b.Level))));
            return true;
        }

        /// <summary>Утром урожай собирают сами: сколько успело вырасти, столько и еды.</summary>
        void HarvestFarms()
        {
            foreach (var b in Buildings)
            {
                if (!Garden.Is(b) || !b.IsAlive) continue;
                int food = (int)MathF.Round(Config.FarmFood * Levels.Crop(b.Level) * Garden.Grown(b));
                if (food <= 0) continue;
                b.WorkProgress = 0f;
                Gain(new ItemStack(ItemId.Food, food));
            }
        }
    }
}
