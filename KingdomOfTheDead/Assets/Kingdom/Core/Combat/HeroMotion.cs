using System;

namespace Kotd.Core
{
    /// <summary>
    /// Движение героя. Скорости и длины циклов измерены по клипам в масштабе 1,8 м: шаг, бег и спринт смешиваются
    /// так, чтобы частота шагов всегда соответствовала пройденному пути и стопы не скользили.
    /// </summary>
    public static class HeroMotion
    {
        public const float Run = 4.6f, Sprint = 7.0f, Guard = 1.5f, Acceleration = 16f, Braking = 22f, TurnPerSecond = 640f;
        public const float Gravity = 9.81f;

        /// <summary>
        /// Прыжок высотой 0,8 м. В воздухе герой 0,72 с, поэтому в прыжке его тянет вниз чуть сильнее обычного:
        /// с земным притяжением такая высота выглядела бы полётом на Луне.
        /// </summary>
        public const float JumpAir = 0.72f, JumpGravity = 12.3f, JumpSpeed = JumpGravity * JumpAir * 0.5f;
        /// <summary>С этой скорости герой прыгает с разбега, толкаясь одной ногой, медленнее — с места, обеими.</summary>
        public const float LeapFrom = 2.4f;

        /// <summary>Клип прыжка: длина, отрыв, касание, с какого мига управление возвращается.</summary>
        public readonly struct JumpClip
        {
            public readonly float Length, Launch, Land, Free;
            public JumpClip(float length, float launch, float free) { Length = length; Launch = launch; Land = launch + JumpAir; Free = free; }
        }
        public static readonly JumpClip Hop = new JumpClip(1.45f, 0.20f, 1.08f), Leap = new JumpClip(1.15f, 0.10f, 0.96f);
        /// <summary>Фаза шага в конце прыжка с разбега: приземлился на одну ногу, другая уже вынесена вперёд, и бег идёт дальше без запинки.</summary>
        public const float LeapPhase = 0.88f;

        public readonly struct Cycle
        {
            /// <summary>Длина цикла, с; скорость без скольжения, м/с; момент выноса левой ноги, доля цикла.</summary>
            public readonly float Length, Speed, LeftFoot;
            public Cycle(float length, float speed, float leftFoot) { Length = length; Speed = speed; LeftFoot = leftFoot; }
            public float Stride => Length * Speed;
        }

        public static readonly Cycle Walk = new Cycle(1.300f, 0.951f, 0.97f), Jog = new Cycle(0.867f, 5.489f, 0.88f), Dash = new Cycle(0.633f, 8.163f, 0.84f);

        /// <summary>Веса покоя, шага, бега и спринта для скорости. cyclesPerSecond — общая для всех клипов частота цикла.</summary>
        public static void Blend(float speed, float[] weights, out float cyclesPerSecond)
        {
            Array.Clear(weights, 0, weights.Length);
            cyclesPerSecond = 0f;
            if (speed < 0.05f) { weights[0] = 1f; return; }
            float stride;
            if (speed <= Walk.Speed)
            {
                weights[1] = speed / Walk.Speed;
                weights[0] = 1f - weights[1];
                stride = Walk.Stride * weights[1];
            }
            else if (speed <= Jog.Speed)
            {
                weights[2] = (speed - Walk.Speed) / (Jog.Speed - Walk.Speed);
                weights[1] = 1f - weights[2];
                stride = Walk.Stride * weights[1] + Jog.Stride * weights[2];
            }
            else
            {
                weights[3] = Num.Clamp01((speed - Jog.Speed) / (Dash.Speed - Jog.Speed));
                weights[2] = 1f - weights[3];
                stride = Jog.Stride * weights[2] + Dash.Stride * weights[3];
            }
            cyclesPerSecond = speed / stride;
        }

        /// <summary>Скорость по отклонению джойстика: до половины — шаг, дальше — бег. Спринт включается отдельно.</summary>
        public static float SpeedFor(float tilt, bool sprint, bool guard)
        {
            if (tilt < 0.12f) return 0f;
            if (guard) return Guard;
            if (sprint) return Sprint;
            return tilt < 0.5f ? Num.Lerp(0.8f, 1.7f, tilt / 0.5f) : Num.Lerp(1.7f, Run, (tilt - 0.5f) / 0.42f);
        }
    }
}
