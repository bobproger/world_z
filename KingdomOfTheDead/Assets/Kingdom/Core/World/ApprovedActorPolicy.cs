using System;

namespace Kotd.Core
{
    /// <summary>Данные совместимости только для отдельно подключаемых высокодетальных моделей.</summary>
    public static class ApprovedActorPolicy
    {
        public const float Hysteresis = .8f;
        public static string[] RoyalSlots(string name, int lod)
        {
            bool gold = name.EndsWith("_Gold", StringComparison.Ordinal);
            string court = gold ? "Court_Gold_Outfit" : "Court_North_Outfit";
            bool groom = lod != 2 || name == "King_North" || name == "Queen_Gold";
            return groom ? new[] { court, name + "_SkinEyes", name + "_Groom" } : new[] { court, name + "_SkinEyes" };
        }

        /// <summary>Сопоставление по точному имени, не по порядку экспорта. Незнакомый/дублированный слот запрещён.</summary>
        public static int[] SlotMap(string[] names, string[] expected)
        {
            if (names == null || expected == null || names.Length != expected.Length) return null;
            var slots = new int[names.Length];
            var used = new bool[expected.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int at = Array.IndexOf(expected, names[i]);
                if (at < 0 || used[at]) return null;
                used[at] = true;
                slots[i] = at;
            }
            return slots;
        }

        public static int ChooseLod(float distance, int current, float near, float far)
        {
            // Быстрый перелёт камеры может сразу дать любой LOD; у границ небольшой запас.
            if (distance > far - (current == 2 ? Hysteresis : 0f)) return 2;
            if (distance > near - (current > 0 ? Hysteresis : 0f)) return 1;
            return 0;
        }

        public static string[] HorseSlots() => new[] { "KD_FieldHorse_Coat", "KD_FieldHorse_Groom" };
        public static int HorseLook(int coat) => Math.Max(0, Math.Min(4, coat - 1));
        public const float HorseOuterScale = .975f;
        public static bool HorsePath(string path) => path.StartsWith("Assets/Kingdom/Characters/Horse/Detail/", StringComparison.Ordinal);
        public static bool HorseGroom(string basename) => basename == "Horse_Mane" || basename == "Horse_Mane_Palomino";
        public static bool HorseData(string basename) => basename.EndsWith("_Roughness", StringComparison.Ordinal);
        public static bool RoyalPath(string path) => path.StartsWith("Assets/Kingdom/Characters/Royals/V4/", StringComparison.Ordinal);
        public static bool RoyalMetal(string basename) => basename.EndsWith("_MetalSmooth", StringComparison.Ordinal);
        public static bool RoyalGroom(string basename) => basename.EndsWith("_Groom", StringComparison.Ordinal);
    }
}
