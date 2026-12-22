using System;

namespace Kotd.Core
{
    /// <summary>Повёрнутый прямоугольник на плоскости карты: основа проверки пятна застройки.</summary>
    public readonly struct Obb
    {
        public readonly Vec2 Center;
        public readonly float HalfWidth, HalfDepth, Yaw;
        public readonly Vec2 Right, Forward;

        public Obb(Vec2 center, float width, float depth, float yaw)
        {
            Center = center; HalfWidth = width * 0.5f; HalfDepth = depth * 0.5f; Yaw = yaw;
            Forward = Vec2.FromYaw(yaw);
            Right = new Vec2(Forward.Z, -Forward.X);
        }

        public Obb Grow(float margin) => new Obb(Center, (HalfWidth + margin) * 2f, (HalfDepth + margin) * 2f, Yaw);
        public Vec2 Point(float u, float v) => Center + Right * (u * HalfWidth) + Forward * (v * HalfDepth);
        public Vec2 Corner(int i) => Point(i == 0 || i == 3 ? -1 : 1, i < 2 ? -1 : 1);
        public float Radius => MathF.Sqrt(HalfWidth * HalfWidth + HalfDepth * HalfDepth);

        public bool Contains(Vec2 p)
        {
            var d = p - Center;
            return MathF.Abs(Vec2.Dot(d, Right)) <= HalfWidth && MathF.Abs(Vec2.Dot(d, Forward)) <= HalfDepth;
        }

        /// <summary>Ближайшая к p точка прямоугольника (сама p, если она внутри).</summary>
        public Vec2 Closest(Vec2 p)
        {
            var d = p - Center;
            return Center + Right * Num.Clamp(Vec2.Dot(d, Right), -HalfWidth, HalfWidth)
                          + Forward * Num.Clamp(Vec2.Dot(d, Forward), -HalfDepth, HalfDepth);
        }

        public float Distance(Vec2 p) => Vec2.Distance(p, Closest(p));

        public bool Overlaps(in Obb o)
        {
            // Быстрый отсев по окружностям, затем разделяющие оси обоих прямоугольников.
            float r = Radius + o.Radius;
            if (Vec2.SqrDistance(Center, o.Center) > r * r) return false;
            return !Separated(this, o, Right) && !Separated(this, o, Forward) && !Separated(this, o, o.Right) && !Separated(this, o, o.Forward);
        }

        public bool ContainsFully(in Obb inner)
        {
            for (int i = 0; i < 4; i++) if (!Contains(inner.Corner(i))) return false;
            return true;
        }

        static bool Separated(in Obb a, in Obb b, Vec2 axis)
        {
            float d = MathF.Abs(Vec2.Dot(b.Center - a.Center, axis));
            return d >= a.Extent(axis) + b.Extent(axis);
        }

        float Extent(Vec2 axis) => HalfWidth * MathF.Abs(Vec2.Dot(Right, axis)) + HalfDepth * MathF.Abs(Vec2.Dot(Forward, axis));

        /// <summary>Пересекает ли отрезок a→b прямоугольник. t — доля отрезка до точки входа.</summary>
        public bool Raycast(Vec2 a, Vec2 b, out float t)
        {
            t = 0f;
            var o = a - Center; var d = b - a;
            float tMin = 0f, tMax = 1f;
            if (!Slab(Vec2.Dot(o, Right), Vec2.Dot(d, Right), HalfWidth, ref tMin, ref tMax)) return false;
            if (!Slab(Vec2.Dot(o, Forward), Vec2.Dot(d, Forward), HalfDepth, ref tMin, ref tMax)) return false;
            t = tMin;
            return true;
        }

        static bool Slab(float o, float d, float half, ref float tMin, ref float tMax)
        {
            if (MathF.Abs(d) < 1e-6f) return MathF.Abs(o) <= half;
            float t1 = (-half - o) / d, t2 = (half - o) / d;
            if (t1 > t2) { float s = t1; t1 = t2; t2 = s; }
            if (t1 > tMin) tMin = t1;
            if (t2 < tMax) tMax = t2;
            return tMin <= tMax;
        }
    }
}
