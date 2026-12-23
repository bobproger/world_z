using System;

namespace Kotd.Core
{
    /// <summary>Точка карты в метрах: X = восток, Z = север. Совпадает с мировыми X/Z в Unity.</summary>
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public readonly float X, Z;
        public Vec2(float x, float z) { X = x; Z = z; }

        public float SqrLength => X * X + Z * Z;
        public float Length => MathF.Sqrt(SqrLength);
        public Vec2 Normalized { get { float l = Length; return l < 1e-6f ? new Vec2(0, 0) : new Vec2(X / l, Z / l); } }

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Z + b.Z);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Z - b.Z);
        public static Vec2 operator *(Vec2 a, float k) => new Vec2(a.X * k, a.Z * k);
        public static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Z * b.Z;
        public static float Distance(Vec2 a, Vec2 b) => (a - b).Length;
        public static float SqrDistance(Vec2 a, Vec2 b) => (a - b).SqrLength;

        /// <summary>Тот же вектор, но не длиннее max.</summary>
        public static Vec2 ClampLength(Vec2 v, float max) { float l = v.Length; return l > max ? v * (max / l) : v; }

        /// <summary>Направление по углу Unity: 0° = +Z (север), 90° = +X (восток).</summary>
        public static Vec2 FromYaw(float degrees)
        {
            float r = degrees * Angles.Deg2Rad;
            return new Vec2(MathF.Sin(r), MathF.Cos(r));
        }

        public float Yaw => MathF.Atan2(X, Z) * Angles.Rad2Deg;
        public bool Equals(Vec2 o) => X == o.X && Z == o.Z;
        public override bool Equals(object obj) => obj is Vec2 v && Equals(v);
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Z.GetHashCode();
        public override string ToString() => $"({X:0.00}; {Z:0.00})";
    }

    public static class Angles
    {
        public const float Deg2Rad = MathF.PI / 180f, Rad2Deg = 180f / MathF.PI;

        /// <summary>Разница углов в диапазоне (-180; 180].</summary>
        public static float Delta(float from, float to)
        {
            float d = (to - from) % 360f;
            if (d <= -180f) d += 360f;
            if (d > 180f) d -= 360f;
            return d;
        }

        public static float MoveTowards(float from, float to, float maxStep)
        {
            float d = Delta(from, to);
            return MathF.Abs(d) <= maxStep ? to : from + MathF.Sign(d) * maxStep;
        }
    }

    public static class Num
    {
        public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
        public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
        public static float Clamp01(float v) => Clamp(v, 0f, 1f);
        public static float MoveTowards(float from, float to, float step) => from < to ? MathF.Min(to, from + step) : MathF.Max(to, from - step);
        public static float Repeat(float v, float length) { v %= length; return v < 0f ? v + length : v; }
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float SmoothStep(float a, float b, float x)
        {
            float t = Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
