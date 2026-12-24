using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Уровни построек. Сердце решает только одно: до какого уровня можно улучшать остальное, по три уровня за каждый свой.
    /// Ставить новое и звать людей оно не мешает. Первые уровни описаны у каждой постройки словами, дальше они идут по одному правилу.
    /// </summary>
    public static class Levels
    {
        public const int Max = 15, PerHeart = 3;
        /// <summary>До какого уровня сейчас можно улучшать. Без сердца улучшать нельзя.</summary>
        public static int Cap(Building heart) => heart == null || !heart.IsAlive ? 1 : Math.Min(Max, PerHeart * heart.Level);

        /// <summary>Прирост от уровня: первые три — целиком, дальше по четверти, иначе башня пятнадцатого уровня доставала бы через весь остров.</summary>
        public static float Rank(int level) => level <= 3 ? Math.Max(1, level) : 3f + (level - 3) * 0.25f;

        /// <summary>Сколько людей живёт в хижине: 3, 4, 5, а потом по одному за каждые два уровня до восьми.</summary>
        public static int Beds(int level) => Settlement.HutBeds + Math.Min(level - 1, 2) + Num.Clamp((level - 3) / 2, 0, 3);
        /// <summary>Во сколько раз больше урожай: до четвёртого уровня — во столько же, дальше прибавляется по трети.</summary>
        public static float Crop(int level) => level <= 4 ? level : 4f + (level - 4) / 3f;
        /// <summary>Насколько быстрее работают мастерские, рыбный двор и лагерь.</summary>
        public static float Pace(int level) => 1f + 0.12f * (level - 1);

        // ---------------------------------------------------------------- рудник

        /// <summary>За сколько секунд наполняется порция.</summary>
        public static float MineCycle(int level) => level <= 1 ? 85f : level == 2 ? 62f : MathF.Max(26f, 50f - 2f * (level - 3));
        public static int MineIron(int level) => level < 3 ? 1 : level < 8 ? 2 : level < 13 ? 3 : 4;
        public static int MineStone(int level) => level < 2 ? 1 : level < 6 ? 2 : level < 11 ? 3 : 4;
        public static int IronRoom(int level) => level <= 3 ? 12 << (level - 1) : 48 + 12 * (level - 3);
        public static int StoneRoom(int level) => level <= 3 ? 20 << (level - 1) : 80 + 20 * (level - 3);

        // ---------------------------------------------------------------- вид

        /// <summary>Сколько разных видов у постройки: уровни 1, 2, 3, потом один вид на каждые три уровня.</summary>
        public static int Look(int level) => level <= 3 ? Math.Max(1, level) : 3 + (level - 1) / 3;

        // ---------------------------------------------------------------- уровни без описания

        const float Stronger = 1.13f, Dearer = 1.13f;

        /// <summary>Какие постройки улучшаются до пятнадцатого уровня.</summary>
        static bool Grows(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Palisade: case BuildingType.StoneWall: case BuildingType.Gate: case BuildingType.Tower: case BuildingType.Hut:
                case BuildingType.Chest: case BuildingType.Storage: case BuildingType.Farm: case BuildingType.Mine: case BuildingType.Camp:
                case BuildingType.Ballista: case BuildingType.SignalPost: case BuildingType.LumberCamp: case BuildingType.HealingTent:
                case BuildingType.FishRack: case BuildingType.ForgeWorkshop: case BuildingType.Stable: case BuildingType.Market: case BuildingType.Treasury:
                    return true;
                default: return false;
            }
        }

        /// <summary>Дописывает недостающие уровни. Описанные словами не меняет: они есть в сохранениях.</summary>
        internal static void Extend(BuildingDef def)
        {
            if (!Grows(def.Type) || def.Upgrades.Length >= Max - 1) return;
            var tiers = new List<BuildingTier>(def.Upgrades);
            int known = tiers.Count;
            var last = known > 0 ? tiers[known - 1] : null;
            string name = last?.Name ?? def.Name;
            float health = last?.Health ?? def.MaxHealth;
            var cost = last?.Cost ?? def.Cost.Scaled(0.8f, true);
            int slots = last?.Slots ?? 0;
            for (int level = known + 2; level <= Max; level++)
            {
                int step = level - known - 1;
                float strong = MathF.Round(health * MathF.Pow(Stronger, step) / 10f) * 10f;
                int room = def.Type == BuildingType.Chest ? 30 + 2 * step : def.Type == BuildingType.Storage ? 100 + 8 * step : def.Type == BuildingType.Mine ? 8 + step : def.Type == BuildingType.Market ? 16 + 4 * step : def.Type == BuildingType.Treasury ? 5 + 3 * step : slots;
                tiers.Add(new BuildingTier(name, Gain(def, level, strong, room), strong, cost.Scaled(MathF.Pow(Dearer, step), true), room));
            }
            def.Upgrades = tiers.ToArray();
        }

        static string Gain(BuildingDef def, int level, float health, int slots)
        {
            string strong = $"прочность {health:0}";
            switch (def.Type)
            {
                case BuildingType.Tower: return "Стреляет дальше, чаще и сильнее, " + strong;
                case BuildingType.Ballista: return "Бьёт сильнее, " + strong;
                case BuildingType.Hut: return Beds(level) > Beds(level - 1) ? $"Мест: {Beds(level)}, " + strong : "Крепче: " + strong;
                case BuildingType.Chest: case BuildingType.Storage: return $"{slots} ячеек, " + strong;
                case BuildingType.Farm: return $"Урожай x{Crop(level):0.#}, " + strong;
                case BuildingType.Mine: return MineIron(level) > MineIron(level - 1) ? $"Железа за раз: {MineIron(level)}" : MineStone(level) > MineStone(level - 1) ? $"Камня за раз: {MineStone(level)}" : "Добыча быстрее, вагонетка больше";
                case BuildingType.Market: return $"{slots} ячеек, торговцы богаче, " + strong;
                case BuildingType.Treasury: return $"До {slots * 100} золота, " + strong;
                case BuildingType.Camp: return "Учатся быстрее, " + strong;
                case BuildingType.LumberCamp: return $"+{LumberBonus(level)} дерева за срубленное, " + strong;
                case BuildingType.HealingTent: case BuildingType.FishRack: case BuildingType.ForgeWorkshop: return "Работает быстрее, " + strong;
                case BuildingType.SignalPost: return "Башни рядом бьют дальше, " + strong;
                default: return "Крепче: " + strong;
            }
        }

        public static int LumberBonus(int level) => HarvestLedger.CampBonus + level - 1;
        public static float SignalReach(int level) => 3f + 0.25f * (level - 1);
    }
}
