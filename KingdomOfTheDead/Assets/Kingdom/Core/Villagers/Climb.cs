using System;

namespace Kotd.Core
{
    /// <summary>
    /// Перелаз. Глухая стена держит мертвецов, но не своих: житель перелезает через частокол и перемахивает через ограду, а до ворот идёт,
    /// только если крюк короче Toll. Здесь дуга тела, позы — в клипах Climb и Vault (Tools/assets/build_villagers.py): пока ладони лежат на
    /// стене, ступни ниже её верха ровно на Hang, какой бы высоты она ни была.
    /// </summary>
    public readonly struct Climb
    {
        /// <summary>Во сколько лишних метров пути житель ценит одну стену.</summary>
        public const float Toll = 12f;
        public const float WallTime = 2.9f, FenceTime = 1.1f;
        /// <summary>Ниже этого перемахивает одним движением.</summary>
        const float Low = 1.3f;

        /// <summary>Невысокая ограда: клип Vault, а не Climb.</summary>
        public readonly bool Vault;
        public Climb(BuildingDef def) { Vault = def.Height < Low; }
        public float Length => Vault ? FenceTime : WallTime;

        public static bool Over(BuildingDef d) => d.IsWall && d.Type != BuildingType.Gate;
        public static bool Over(Building b) => Over(b.Def) && !(b.Def.Type == BuildingType.Palisade && b.Level >= 4);
        /// <summary>На таком расстоянии от середины стены он стоит перед ней и за ней, м.</summary>
        public static float Gap(BuildingDef d) => d.Depth * 0.5f + 0.42f;

        // Секунда; доля пути поперёк стены; насколько ступни ниже её верха, м. До Rise он на земле, после Drop падает.
        static readonly float[] WallAt = { 0f, 0.22f, 0.36f, 0.52f, 0.80f, 1.08f, 1.32f, 1.55f, 1.78f, 1.95f, 2.45f, WallTime };
        static readonly float[] WallAcross = { 0f, 0.02f, 0.07f, 0.13f, 0.16f, 0.19f, 0.32f, 0.50f, 0.66f, 0.77f, 1f, 1f };
        static readonly float[] WallHang = { 1.98f, 1.98f, 1.98f, 1.98f, 1.58f, 1.12f, 0.90f, 0.74f, 0.78f, 0.90f, 0.90f, 0.90f };
        static readonly float[] FenceAt = { 0f, 0.18f, 0.45f, 0.72f, FenceTime };
        static readonly float[] FenceAcross = { 0f, 0.10f, 0.50f, 0.93f, 1f };
        static readonly float[] FenceHang = { 0.53f, 0.53f, 0.53f, 0.53f, 0.53f };

        /// <summary>Где тело в секунду t. near и far — высота земли перед стеной и за ней, top — верх стены.</summary>
        public void At(float t, float near, float far, float top, out float across, out float height)
        {
            var at = Vault ? FenceAt : WallAt;
            across = Curve(at, Vault ? FenceAcross : WallAcross, t);
            float rise = Vault ? 0.18f : 0.30f, hold = Vault ? 0.45f : 0.52f, drop = Vault ? 0.45f : 1.95f, land = Vault ? 0.72f : 2.45f;
            float over = MathF.Max(MathF.Max(near, far), top - Curve(at, Vault ? FenceHang : WallHang, t));
            // Прыжок вверх замедляется, падение вниз ускоряется, как и положено телу с весом.
            float up = Num.Clamp01((t - rise) / (hold - rise)), down = Num.Clamp01((t - drop) / (land - drop));
            up = 1f - (1f - up) * (1f - up);
            down = Vault ? down * down : down * (0.25f + 0.75f * down);
            height = t < drop ? near + (over - near) * up : over + (far - over) * down;
        }

        /// <summary>Монотонная кубическая кривая через точки: между ними не проскакивает мимо.</summary>
        static float Curve(float[] at, float[] value, float t)
        {
            int last = at.Length - 1;
            if (t <= at[0]) return value[0];
            if (t >= at[last]) return value[last];
            int i = 0;
            while (at[i + 1] < t) i++;
            float Slope(int k) => (value[k + 1] - value[k]) / (at[k + 1] - at[k]);
            float Tangent(int k)
            {
                if (k == 0 || k == last) return 0f;
                float a = Slope(k - 1), b = Slope(k);
                return a * b <= 0f ? 0f : 2f * a * b / (a + b);
            }
            float h = at[i + 1] - at[i], x = (t - at[i]) / h, x2 = x * x, x3 = x2 * x;
            return value[i] * (2f * x3 - 3f * x2 + 1f) + h * Tangent(i) * (x3 - 2f * x2 + x) + value[i + 1] * (3f * x2 - 2f * x3) + h * Tangent(i + 1) * (x3 - x2);
        }
    }
}
