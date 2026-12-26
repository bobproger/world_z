using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Один ветер на всё: траву, кроны, стяги, дым, дождь и листья. Порывы идут по острову волнами;
    /// то же самое считает видеокарта (KotdGust в Season.hlsl), поэтому дым и флаг слушаются той же волны, что и трава.
    /// </summary>
    public static class Gale
    {
        static readonly int Gust = Shader.PropertyToID("_KotdGust");
        /// <summary>Вдоль чего бегут волны порывов. Само направление ветра понемногу гуляет вокруг этой оси.</summary>
        static readonly Vector2 Axis = new Vector2(0.8645f, 0.5026f);
        static Vector2 _run;

        /// <summary>Сила ветра, как в шейдере: 0,25 — штиль, 1,25 — буря.</summary>
        public static float Force { get; private set; } = 0.4f;
        public static Vector2 Heading { get; private set; } = Axis;

        public static void Tick(float dt, float time, in Climate air, int quality)
        {
            Force = 0.25f + air.Wind;
            // Ветер понемногу меняет сторону: на четверть прямого угла туда и обратно за несколько минут.
            float turn = (Mathf.PerlinNoise(time * 0.011f, 5.3f) - 0.5f) * 0.9f, c = Mathf.Cos(turn), s = Mathf.Sin(turn);
            Heading = new Vector2(Axis.x * c - Axis.y * s, Axis.x * s + Axis.y * c);
            _run += Axis * (dt * Mathf.Lerp(3.2f, 9.5f, air.Wind));
            Shader.SetGlobalVector(Gust, new Vector4(_run.x, _run.y, quality, Mathf.Clamp01(air.Rain)));
        }

        /// <summary>Порыв в этом месте, 0…1: та же формула, что KotdGust.</summary>
        public static float At(Vector3 p)
        {
            var q = new Vector2(p.x, p.z) - _run;
            float a = Vector2.Dot(q, Axis), b = Vector2.Dot(q, new Vector2(-Axis.y, Axis.x));
            return Mathf.Clamp01(0.46f + 0.34f * Mathf.Sin(a * 0.13f + 1.5f * Mathf.Sin(b * 0.071f + a * 0.017f)) + 0.2f * Mathf.Sin(a * 0.31f - b * 0.12f + 1.1f * Mathf.Sin(b * 0.19f)));
        }

        /// <summary>Скорость воздуха в этом месте, м/с в долях.</summary>
        public static Vector3 Push(Vector3 at)
        {
            float k = Force * (0.35f + 0.9f * At(at));
            return new Vector3(Heading.x * k, 0f, Heading.y * k);
        }
    }
}
