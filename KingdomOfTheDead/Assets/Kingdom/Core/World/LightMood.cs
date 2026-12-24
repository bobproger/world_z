namespace Kotd.Core
{
    /// <summary>
    /// Художественные коэффициенты существующего света/небосвода.
    /// Чистые функции: не меняют климат, освещённость правил, длительность ночи или сохранение.
    /// </summary>
    public static class LightMood
    {
        /// <summary>
        /// Сохраняет исходную мягкость в сумерках и пасмурную погоду.
        /// В ясный день меньше прямого солнца проходит в уже отрисованные тени:
        /// окружающая подсветка, интенсивность солнца и shadow maps остаются прежними.
        /// grey = Clouds * Daylight, veil = max(Fog, .75 Snowfall, .45 Rain).
        /// </summary>
        public static float SunShadowStrength(float daylight, float grey, float veil, float snowCover)
        {
            float g = Num.Clamp01(grey), clear = 1f - g;
            float baseStrength = .72f * (1f - .55f * g);
            float boost = .12f * Num.SmoothStep(.40f, .85f, daylight)
                * clear * clear * (1f - Num.Clamp01(veil)) * (1f - .35f * Num.Clamp01(snowCover));
            return baseStrength + boost;
        }

        /// <summary>
        /// Только рисунок неба: плотные облака/дымка частично скрывают звёзды.
        /// Ясная ночь сохраняет исходную яркость. Свет луны на земле не меняется.
        /// </summary>
        public static float NightSkyTransmission(float clouds, float veil)
        {
            float cover = Num.SmoothStep(.30f, .90f, clouds);
            return Num.Clamp((1f - .70f * cover) * (1f - .30f * Num.Clamp01(veil)), .28f, 1f);
        }

        /// <summary>Луну приглушаем слабее звёзд: оставляем различимое направление даже в непогоду.</summary>
        public static float MoonTransmission(float skyTransmission) => .45f + .55f * Num.Clamp(skyTransmission, .28f, 1f);
    }
}
