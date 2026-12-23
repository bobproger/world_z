using System;
using System.Collections.Generic;

// Подмена движка для сухого прогона: ровно тот API, которым пользуется игра, с теми же правилами, что в Unity.
// Поведение взято из документации Unity; это не движок и не картинка игры.
namespace UnityEngine
{
    public struct Vector2 : IEquatable<Vector2>
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => default;
        public static Vector2 one => new Vector2(1f, 1f);
        public static Vector2 up => new Vector2(0f, 1f);
        public static Vector2 right => new Vector2(1f, 0f);
        public float sqrMagnitude => x * x + y * y;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector2 normalized { get { float m = magnitude; return m > 1e-5f ? this / m : zero; } }
        public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
        public static Vector2 ClampMagnitude(Vector2 v, float max) => v.sqrMagnitude > max * max ? v.normalized * max : v;
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) => a + (b - a) * Mathf.Clamp01(t);
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator -(Vector2 a) => new Vector2(-a.x, -a.y);
        public static Vector2 operator *(Vector2 a, float k) => new Vector2(a.x * k, a.y * k);
        public static Vector2 operator *(float k, Vector2 a) => a * k;
        public static Vector2 operator /(Vector2 a, float k) => new Vector2(a.x / k, a.y / k);
        public static bool operator ==(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < 9.99999944E-11f;
        public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);
        public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);
        public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0f);
        public bool Equals(Vector2 o) => x == o.x && y == o.y;
        public override bool Equals(object o) => o is Vector2 v && Equals(v);
        public override int GetHashCode() => HashCode.Combine(x, y);
        public override string ToString() => $"({x:0.00}, {y:0.00})";
    }

    public struct Vector2Int
    {
        public int x { get; set; }
        public int y { get; set; }
        public Vector2Int(int x, int y) { this.x = x; this.y = y; }
        public static bool operator ==(Vector2Int a, Vector2Int b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(Vector2Int a, Vector2Int b) => !(a == b);
        public override bool Equals(object o) => o is Vector2Int v && v == this;
        public override int GetHashCode() => HashCode.Combine(x, y);
    }

    public struct Vector3 : IEquatable<Vector3>
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) { this.x = x; this.y = y; z = 0f; }
        public static Vector3 zero => default;
        public static Vector3 one => new Vector3(1f, 1f, 1f);
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        public static Vector3 down => new Vector3(0f, -1f, 0f);
        public static Vector3 right => new Vector3(1f, 0f, 0f);
        public static Vector3 left => new Vector3(-1f, 0f, 0f);
        public static Vector3 forward => new Vector3(0f, 0f, 1f);
        public static Vector3 back => new Vector3(0f, 0f, -1f);
        public float this[int i] { get => i == 0 ? x : i == 1 ? y : z; set { if (i == 0) x = value; else if (i == 1) y = value; else z = value; } }
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized { get { float m = magnitude; return m > 1e-5f ? this / m : zero; } }
        public static float Angle(Vector3 a, Vector3 b) => System.MathF.Acos(Mathf.Clamp(Dot(a.normalized, b.normalized), -1f, 1f)) * Mathf.Rad2Deg;
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static Vector3 ProjectOnPlane(Vector3 v, Vector3 n) => n.sqrMagnitude < 1e-12f ? v : v - n * (Dot(v, n) / n.sqrMagnitude);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Mathf.Clamp01(t);
        public static Vector3 MoveTowards(Vector3 a, Vector3 b, float d) { var v = b - a; float m = v.magnitude; return m <= d || m < 1e-12f ? b : a + v / m * d; }
        public static Vector3 Max(Vector3 a, Vector3 b) => new Vector3(MathF.Max(a.x, b.x), MathF.Max(a.y, b.y), MathF.Max(a.z, b.z));
        public static Vector3 Min(Vector3 a, Vector3 b) => new Vector3(MathF.Min(a.x, b.x), MathF.Min(a.y, b.y), MathF.Min(a.z, b.z));
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float k) => new Vector3(a.x * k, a.y * k, a.z * k);
        public static Vector3 operator *(float k, Vector3 a) => a * k;
        public static Vector3 operator /(Vector3 a, float k) => new Vector3(a.x / k, a.y / k, a.z / k);
        public static bool operator ==(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 9.99999944E-11f;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        internal bool Finite => float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z);
        public bool Equals(Vector3 o) => x == o.x && y == o.y && z == o.z;
        public override bool Equals(object o) => o is Vector3 v && Equals(v);
        public override int GetHashCode() => HashCode.Combine(x, y, z);
        public override string ToString() => $"({x:0.00}, {y:0.00}, {z:0.00})";
    }

    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public float sqrMagnitude => x * x + y * y + z * z + w * w;
        public static implicit operator Vector3(Vector4 v) => new Vector3(v.x, v.y, v.z);
        public static implicit operator Vector4(Vector3 v) => new Vector4(v.x, v.y, v.z, 0f);
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);
        public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);
        public static Quaternion LookRotation(Vector3 forward, Vector3 up)
        {
            if (forward.sqrMagnitude < 1e-10f) { Debug.Log("Look rotation viewing vector is zero"); return identity; }
            Vector3 z = forward.normalized, x = Vector3.Cross(up, z);
            if (x.sqrMagnitude < 1e-8f) return FromToY(z);
            x = x.normalized;
            var y = Vector3.Cross(z, x);
            float t = x.x + y.y + z.z;
            if (t > 0f) { float s = MathF.Sqrt(t + 1f) * 2f; return new Quaternion((y.z - z.y) / s, (z.x - x.z) / s, (x.y - y.x) / s, s * 0.25f); }
            if (x.x > y.y && x.x > z.z) { float s = MathF.Sqrt(1f + x.x - y.y - z.z) * 2f; return new Quaternion(s * 0.25f, (y.x + x.y) / s, (z.x + x.z) / s, (y.z - z.y) / s); }
            if (y.y > z.z) { float s = MathF.Sqrt(1f + y.y - x.x - z.z) * 2f; return new Quaternion((y.x + x.y) / s, s * 0.25f, (z.y + y.z) / s, (z.x - x.z) / s); }
            { float s = MathF.Sqrt(1f + z.z - x.x - y.y) * 2f; return new Quaternion((z.x + x.z) / s, (z.y + y.z) / s, s * 0.25f, (x.y - y.x) / s); }
        }
        static Quaternion FromToY(Vector3 z) => AngleAxis(z.y > 0f ? -90f : 90f, Vector3.right);
        public static Quaternion AngleAxis(float degrees, Vector3 axis)
        {
            axis = axis.normalized;
            float h = degrees * Mathf.Deg2Rad * 0.5f, s = MathF.Sin(h);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, MathF.Cos(h));
        }
        /// <summary>Порядок Unity: сначала Z, потом X, потом Y.</summary>
        public static Quaternion Euler(float x, float y, float z) => AngleAxis(y, Vector3.up) * AngleAxis(x, Vector3.right) * AngleAxis(z, Vector3.forward);
        public static Quaternion Inverse(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t)
        {
            t = Mathf.Clamp01(t);
            float dot = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
            if (dot < 0f) { b = new Quaternion(-b.x, -b.y, -b.z, -b.w); dot = -dot; }
            float p = 1f - t, q = t;
            if (dot < 0.9995f) { float angle = MathF.Acos(dot), s = MathF.Sin(angle); p = MathF.Sin((1f - t) * angle) / s; q = MathF.Sin(t * angle) / s; }
            var r = new Quaternion(a.x * p + b.x * q, a.y * p + b.y * q, a.z * p + b.z * q, a.w * p + b.w * q);
            float m = MathF.Sqrt(r.x * r.x + r.y * r.y + r.z * r.z + r.w * r.w);
            return new Quaternion(r.x / m, r.y / m, r.z / m, r.w / m);
        }
        public static Quaternion operator *(Quaternion a, Quaternion b) => new Quaternion(
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y, a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
            a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x, a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            var u = new Vector3(q.x, q.y, q.z);
            var t = Vector3.Cross(u, v) * 2f;
            return v + t * q.w + Vector3.Cross(u, t);
        }
    }

    public struct Matrix4x4
    {
        public float m00, m10, m20, m30, m01, m11, m21, m31, m02, m12, m22, m32, m03, m13, m23, m33;
        public static Matrix4x4 identity => new Matrix4x4 { m00 = 1f, m11 = 1f, m22 = 1f, m33 = 1f };
        public static Matrix4x4 Translate(Vector3 v) { var m = identity; m.m03 = v.x; m.m13 = v.y; m.m23 = v.z; return m; }
        public static Matrix4x4 TRS(Vector3 t, Quaternion r, Vector3 s)
        {
            Vector3 a = r * Vector3.right * s.x, b = r * Vector3.up * s.y, c = r * Vector3.forward * s.z;
            return new Matrix4x4 { m00 = a.x, m10 = a.y, m20 = a.z, m01 = b.x, m11 = b.y, m21 = b.z, m02 = c.x, m12 = c.y, m22 = c.z, m03 = t.x, m13 = t.y, m23 = t.z, m33 = 1f };
        }
        public Vector4 GetColumn(int i) => i == 0 ? new Vector4(m00, m10, m20, m30) : i == 1 ? new Vector4(m01, m11, m21, m31) : i == 2 ? new Vector4(m02, m12, m22, m32) : new Vector4(m03, m13, m23, m33);
        public void SetColumn(int i, Vector4 v)
        {
            if (i == 0) { m00 = v.x; m10 = v.y; m20 = v.z; m30 = v.w; }
            else if (i == 1) { m01 = v.x; m11 = v.y; m21 = v.z; m31 = v.w; }
            else if (i == 2) { m02 = v.x; m12 = v.y; m22 = v.z; m32 = v.w; }
            else { m03 = v.x; m13 = v.y; m23 = v.z; m33 = v.w; }
        }
        public Vector3 MultiplyPoint3x4(Vector3 p) => new Vector3(m00 * p.x + m01 * p.y + m02 * p.z + m03, m10 * p.x + m11 * p.y + m12 * p.z + m13, m20 * p.x + m21 * p.y + m22 * p.z + m23);
        public Vector3 MultiplyVector(Vector3 p) => new Vector3(m00 * p.x + m01 * p.y + m02 * p.z, m10 * p.x + m11 * p.y + m12 * p.z, m20 * p.x + m21 * p.y + m22 * p.z);
        public static Matrix4x4 operator *(Matrix4x4 a, Matrix4x4 b)
        {
            var r = new Matrix4x4();
            for (int i = 0; i < 4; i++)
            {
                var c = b.GetColumn(i);
                r.SetColumn(i, new Vector4(a.m00 * c.x + a.m01 * c.y + a.m02 * c.z + a.m03 * c.w, a.m10 * c.x + a.m11 * c.y + a.m12 * c.z + a.m13 * c.w,
                    a.m20 * c.x + a.m21 * c.y + a.m22 * c.z + a.m23 * c.w, a.m30 * c.x + a.m31 * c.y + a.m32 * c.z + a.m33 * c.w));
            }
            return r;
        }
        public float determinant => m00 * (m11 * m22 - m12 * m21) - m01 * (m10 * m22 - m12 * m20) + m02 * (m10 * m21 - m11 * m20);
        /// <summary>Обратная для аффинной матрицы.</summary>
        public Matrix4x4 inverse
        {
            get
            {
                float d = determinant;
                if (MathF.Abs(d) < 1e-20f) return default;
                d = 1f / d;
                var r = new Matrix4x4
                {
                    m00 = (m11 * m22 - m12 * m21) * d, m01 = (m02 * m21 - m01 * m22) * d, m02 = (m01 * m12 - m02 * m11) * d,
                    m10 = (m12 * m20 - m10 * m22) * d, m11 = (m00 * m22 - m02 * m20) * d, m12 = (m02 * m10 - m00 * m12) * d,
                    m20 = (m10 * m21 - m11 * m20) * d, m21 = (m01 * m20 - m00 * m21) * d, m22 = (m00 * m11 - m01 * m10) * d, m33 = 1f
                };
                var t = r.MultiplyVector(new Vector3(m03, m13, m23));
                r.m03 = -t.x; r.m13 = -t.y; r.m23 = -t.z;
                return r;
            }
        }
        internal bool Finite => float.IsFinite(m00 + m01 + m02 + m03 + m10 + m11 + m12 + m13 + m20 + m21 + m22 + m23);
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public Color(float r, float g, float b) : this(r, g, b, 1f) { }
        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color clear => default;
        public static Color Lerp(Color a, Color b, float t) { t = Mathf.Clamp01(t); return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t); }
        public static Color operator *(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a * k);
        public static Color operator *(Color c, Color k) => new Color(c.r * k.r, c.g * k.g, c.b * k.b, c.a * k.a);
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
        static byte Byte(float v) => (byte)MathF.Round(Mathf.Clamp01(v) * 255f);
        public static implicit operator Color32(Color c) => new Color32(Byte(c.r), Byte(c.g), Byte(c.b), Byte(c.a));
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public float xMin => x;
        public float yMin => y;
        public float xMax => x + width;
        public float yMax => y + height;
        public Vector2 min => new Vector2(x, y);
        public Vector2 max => new Vector2(xMax, yMax);
        public Vector2 size => new Vector2(width, height);
        public Vector2 center => new Vector2(x + width * 0.5f, y + height * 0.5f);
        public bool Contains(Vector2 p) => p.x >= x && p.x < xMax && p.y >= y && p.y < yMax;
        public static bool operator ==(Rect a, Rect b) => a.x == b.x && a.y == b.y && a.width == b.width && a.height == b.height;
        public static bool operator !=(Rect a, Rect b) => !(a == b);
        public override bool Equals(object o) => o is Rect r && r == this;
        public override int GetHashCode() => HashCode.Combine(x, y, width, height);
    }

    public struct Bounds
    {
        public Vector3 center { get; set; }
        public Vector3 extents { get; set; }
        public Bounds(Vector3 center, Vector3 size) { this.center = center; extents = size * 0.5f; }
        public Vector3 size => extents * 2f;
        public Vector3 min => center - extents;
        public Vector3 max => center + extents;
        public void SetMinMax(Vector3 min, Vector3 max) { extents = (max - min) * 0.5f; center = min + extents; }
        public void Encapsulate(Vector3 p) => SetMinMax(Vector3.Min(min, p), Vector3.Max(max, p));
        public void Encapsulate(Bounds b) { Encapsulate(b.min); Encapsulate(b.max); }
        public bool Contains(Vector3 p) => MathF.Abs(p.x - center.x) <= extents.x && MathF.Abs(p.y - center.y) <= extents.y && MathF.Abs(p.z - center.z) <= extents.z;
        public bool Intersects(Bounds b) => MathF.Abs(center.x - b.center.x) <= extents.x + b.extents.x && MathF.Abs(center.y - b.center.y) <= extents.y + b.extents.y && MathF.Abs(center.z - b.center.z) <= extents.z + b.extents.z;
        public float SqrDistance(Vector3 p)
        {
            var d = Vector3.Max(Vector3.zero, Vector3.Max(min - p, p - max));
            return d.sqrMagnitude;
        }
    }

    public struct Plane
    {
        public Vector3 normal { get; set; }
        public float distance { get; set; }
        public Plane(Vector3 normal, Vector3 point) { this.normal = normal.normalized; distance = -Vector3.Dot(this.normal, point); }
        public float GetDistanceToPoint(Vector3 p) => Vector3.Dot(normal, p) + distance;
    }

    public struct Ray
    {
        public Vector3 origin { get; set; }
        public Vector3 direction { get; set; }
        public Ray(Vector3 origin, Vector3 direction) { this.origin = origin; this.direction = direction.normalized; }
    }

    public static class Mathf
    {
        public const float PI = MathF.PI, Deg2Rad = PI / 180f, Rad2Deg = 180f / PI, Epsilon = 1.401298E-45f, Infinity = float.PositiveInfinity;
        public static float Abs(float v) => MathF.Abs(v);
        public static int Abs(int v) => Math.Abs(v);
        public static bool Approximately(float a, float b) => MathF.Abs(b - a) < MathF.Max(1E-06f * MathF.Max(MathF.Abs(a), MathF.Abs(b)), 1.2e-38f * 8f);
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        public static int CeilToInt(float v) => (int)MathF.Ceiling(v);
        public static int FloorToInt(float v) => (int)MathF.Floor(v);
        public static int RoundToInt(float v) => (int)MathF.Round(v);
        public static float Round(float v) => MathF.Round(v);
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        public static float Cos(float v) => MathF.Cos(v);
        public static float Sin(float v) => MathF.Sin(v);
        public static float Tan(float v) => MathF.Tan(v);
        public static float Sqrt(float v) => MathF.Sqrt(v);
        public static float Exp(float v) => MathF.Exp(v);
        public static float Pow(float a, float b) => MathF.Pow(a, b);
        public static float Floor(float v) => MathF.Floor(v);
        public static float InverseLerp(float a, float b, float v) => a != b ? Clamp01((v - a) / (b - a)) : 0f;
        /// <summary>Как в Unity: у нуля знак положительный.</summary>
        public static float Sign(float v) => v >= 0f ? 1f : -1f;
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Max(float a, float b) => MathF.Max(a, b);
        public static int Min(int a, int b) => Math.Min(a, b);
        public static float Min(float a, float b) => MathF.Min(a, b);
        public static float MoveTowards(float a, float b, float d) => MathF.Abs(b - a) <= d ? b : a + MathF.Sign(b - a) * d;
        public static float Repeat(float t, float length) => Clamp(t - MathF.Floor(t / length) * length, 0f, length);
        public static float PingPong(float t, float length) { t = Repeat(t, length * 2f); return length - MathF.Abs(t - length); }
        public static float SmoothStep(float a, float b, float t) { t = Clamp01(t); t = -2f * t * t * t + 3f * t * t; return b * t + a * (1f - t); }
        public static float DeltaAngle(float a, float b) { float d = Repeat(b - a, 360f); return d > 180f ? d - 360f : d; }
        static float Cell(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ h >> 13) * 1274126177; return ((h ^ h >> 16) & 0xffff) / 65535f; } }
        public static float PerlinNoise(float x, float y)
        {
            int i = FloorToInt(x), j = FloorToInt(y);
            float u = SmoothStep(0f, 1f, x - i), v = SmoothStep(0f, 1f, y - j);
            return Lerp(Lerp(Cell(i, j), Cell(i + 1, j), u), Lerp(Cell(i, j + 1), Cell(i + 1, j + 1), u), v);
        }
    }

    public static class Random
    {
        static System.Random _random = new System.Random(1);
        public static void InitState(int seed) => _random = new System.Random(seed);
        public static float value => (float)_random.NextDouble();
        public static float Range(float a, float b) => a + (b - a) * value;
        public static int Range(int a, int b) => b > a ? _random.Next(a, b) : a;
        public static Vector3 insideUnitSphere { get { while (true) { var v = new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)); if (v.sqrMagnitude <= 1f) return v; } } }
    }

    public sealed class Gradient { }
    public struct Keyframe { public float time, value; public Keyframe(float t, float v) { time = t; value = v; } }
    public sealed class AnimationCurve
    {
        public AnimationCurve(params Keyframe[] keys) { }
        public static AnimationCurve Linear(float t0, float v0, float t1, float v1) => new AnimationCurve();
        public static AnimationCurve EaseInOut(float t0, float v0, float t1, float v1) => new AnimationCurve();
    }
}
