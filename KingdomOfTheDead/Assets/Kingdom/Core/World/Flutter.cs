using System;

namespace Kotd.Core
{
    /// <summary>Кто сейчас летает вокруг: доли от полного числа. Чистое украшение, на правила не влияет.</summary>
    public static class Flutter
    {
        /// <summary>Бабочки: тёплый сухой день над лугом. Осенью редеют, зимой их нет.</summary>
        public static float Butterflies(in Climate air, float daylight)
            => Num.Clamp01((daylight - 0.45f) * 3f) * Num.Clamp01(1f - air.Rain * 4f) * Num.Clamp01(1f - air.Snow * 3f) * (1f - 0.8f * air.Autumn);

        /// <summary>Светлячки: тёплая сухая ночь.</summary>
        public static float Fireflies(in Climate air, float daylight)
            => Num.Clamp01((0.35f - daylight) * 4f) * Num.Clamp01(1f - air.Rain * 4f) * Num.Clamp01(1f - air.Snow * 3f) * Num.Clamp01(1f - air.Autumn * 1.4f);

        /// <summary>Стая в небе: днём и без ливня; зимой остаются вороны.</summary>
        public static float Birds(in Climate air, float daylight)
            => Num.Clamp01((daylight - 0.15f) * 4f) * Num.Clamp01(1.3f - air.Rain * 1.5f - air.Snowfall * 1.5f) * (1f - 0.5f * air.Snow);

        /// <summary>Мелкие птицы в траве взлетают, когда герой подошёл ближе этого. На коне и бегом — раньше.</summary>
        public static float Shy(float speed) => 5.5f + Math.Min(6f, Math.Max(0f, speed - 1.5f) * 0.9f);
    }
}
