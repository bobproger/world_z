using System;
using System.Collections.Generic;

namespace LastBase.World.Core
{
    /// <summary>Point on the ground plane, metres. +Z is north.</summary>
    public readonly struct V2
    {
        public readonly double X, Z;
        public V2(double x, double z) { X = x; Z = z; }
        public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Z + b.Z);
        public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Z - b.Z);
        public static V2 operator *(V2 a, double s) => new V2(a.X * s, a.Z * s);
        public double Length => Math.Sqrt(X * X + Z * Z);
        public static double Distance(V2 a, V2 b) => (a - b).Length;
    }

    public static class WorldMath
    {
        public static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;

        public static double Smooth(double from, double to, double v)
        {
            double t = Clamp01((v - from) / (to - from));
            return t * t * (3 - 2 * t);
        }

        /// <summary>Smooth minimum, blends two surfaces over a band of k metres.</summary>
        public static double SmoothMin(double a, double b, double k)
        {
            double h = Clamp01(0.5 + 0.5 * (b - a) / k);
            return Lerp(b, a, h) - k * h * (1 - h);
        }

        /// <summary>Distance to segment ab; t is the clamped position along it.</summary>
        public static double SegmentDistance(double px, double pz, V2 a, V2 b, out double t)
        {
            double dx = b.X - a.X, dz = b.Z - a.Z, len = dx * dx + dz * dz;
            t = len < 1e-9 ? 0 : Clamp01(((px - a.X) * dx + (pz - a.Z) * dz) / len);
            double ex = px - (a.X + dx * t), ez = pz - (a.Z + dz * t);
            return Math.Sqrt(ex * ex + ez * ez);
        }

        /// <summary>Centripetal-style Catmull-Rom through every control point, resampled at about step metres.</summary>
        public static List<V2> Spline(IReadOnlyList<V2> p, double step)
        {
            var result = new List<V2> { p[0] };
            for (int i = 0; i < p.Count - 1; i++)
            {
                V2 b = p[i], c = p[i + 1];
                V2 a = i > 0 ? p[i - 1] : b - (c - b);
                V2 d = i + 2 < p.Count ? p[i + 2] : c + (c - b);
                double len = V2.Distance(b, c);
                V2 m1 = (c - a) * (len / Math.Max(1, V2.Distance(a, b) + len));
                V2 m2 = (d - b) * (len / Math.Max(1, V2.Distance(c, d) + len));
                int n = Math.Max(1, (int)Math.Round(len / step));
                for (int k = 1; k <= n; k++)
                {
                    double t = (double)k / n, t2 = t * t, t3 = t2 * t;
                    result.Add(k == n ? c : b * (2 * t3 - 3 * t2 + 1) + m1 * (t3 - 2 * t2 + t) + c * (-2 * t3 + 3 * t2) + m2 * (t3 - t2));
                }
            }
            return result;
        }
    }

    /// <summary>Platform-independent seeded gradient noise, so one seed always gives one map.</summary>
    public sealed class Noise
    {
        private readonly uint _seed;
        public Noise(int seed) { _seed = unchecked((uint)seed * 2654435761u); }

        private double Grad(int x, int z, double dx, double dz)
        {
            unchecked
            {
                uint h = _seed ^ ((uint)x * 374761393u) ^ ((uint)z * 668265263u);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                double a = h * (Math.PI * 2 / 4294967296.0);
                return Math.Cos(a) * dx + Math.Sin(a) * dz;
            }
        }

        /// <summary>Roughly -1..1.</summary>
        public double Sample(double x, double z)
        {
            int ix = (int)Math.Floor(x), iz = (int)Math.Floor(z);
            double fx = x - ix, fz = z - iz;
            double u = fx * fx * fx * (fx * (fx * 6 - 15) + 10), v = fz * fz * fz * (fz * (fz * 6 - 15) + 10);
            double a = WorldMath.Lerp(Grad(ix, iz, fx, fz), Grad(ix + 1, iz, fx - 1, fz), u);
            double b = WorldMath.Lerp(Grad(ix, iz + 1, fx, fz - 1), Grad(ix + 1, iz + 1, fx - 1, fz - 1), u);
            return WorldMath.Lerp(a, b, v) * 1.5;
        }

        public double Fbm(double x, double z, double wavelength, int octaves)
        {
            double sum = 0, amp = 1, norm = 0, f = 1 / wavelength;
            for (int i = 0; i < octaves; i++)
            {
                sum += Sample(x * f + i * 37.7, z * f - i * 19.3) * amp;
                norm += amp; amp *= 0.5; f *= 2.03;
            }
            return sum / norm;
        }
    }
}
