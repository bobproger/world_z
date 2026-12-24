using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Где в поселении игрока трава вытоптана: дворы вокруг построек, полоса вдоль стен и тропинки, которыми ходят от двери к сердцу.
    /// Только вид: на ходьбу, стройку и партию не влияет.
    /// </summary>
    public sealed class Trodden
    {
        public readonly struct Way
        {
            public readonly Vec2 A, B;
            public Way(Vec2 a, Vec2 b) { A = a; B = b; }
        }

        /// <summary>Длиннее этого одинокую постройку тропой не связывают.</summary>
        public const float Reach = 34f;
        const float YardFade = 2.4f, WallFade = 1.5f, HeartFade = 3.4f, WayHalf = 0.45f, WayFade = 1.55f;

        public readonly List<Way> Ways = new List<Way>();
        /// <summary>Клетка в метр → насколько земля вытоптана, 0..1.</summary>
        public readonly Dictionary<(int X, int Z), float> Cells = new Dictionary<(int X, int Z), float>();

        /// <param name="rough">Неровность кромки от −1 до 1: по ней край двора не бывает прямым.</param>
        public static Trodden Of(IEnumerable<Building> buildings, Func<Vec2, float> rough = null)
        {
            var land = new Trodden();
            var homes = new List<Building>();
            Building heart = null;
            foreach (var b in buildings)
            {
                if (!b.IsAlive || b.Host != null || b.HouseId != null || b.Def.Furniture) continue;
                if (b.Def.Type == BuildingType.Heart) heart = b;
                else if (b.Def.Type == BuildingType.Gate || !b.Def.IsWall && b.Def.Type != BuildingType.FishTrap && b.Def.Type != BuildingType.Foundation) homes.Add(b);
                if (b.Def.Type == BuildingType.FishTrap) continue;
                bool wall = b.Def.IsWall;
                land.Yard(b.Footprint, wall ? 0.6f : 0.9f, b.Def.Type == BuildingType.Heart ? HeartFade : wall ? WallFade : YardFade, rough);
            }
            if (heart != null) land.Connect(heart, homes);
            foreach (var w in land.Ways) land.Tread(w, rough);
            return land;
        }

        public float At(Vec2 p) => Cells.TryGetValue(((int)MathF.Round(p.X), (int)MathF.Round(p.Z)), out float v) ? v : 0f;

        /// <summary>Каждая постройка протаптывает путь к ближайшей из уже связанных с сердцем: выходят развилки, а не звезда.</summary>
        void Connect(Building heart, List<Building> homes)
        {
            var knots = new List<Vec2> { heart.Position };
            var left = new List<(Building House, Vec2 Exit)>();
            foreach (var h in homes) left.Add((h, Exit(h, heart.Position)));
            while (left.Count > 0)
            {
                float best = float.MaxValue; int who = -1; var to = default(Vec2);
                for (int i = 0; i < left.Count; i++)
                    foreach (var k in knots)
                    {
                        // Чуть охотнее идут прямо к сердцу.
                        float d = Vec2.Distance(left[i].Exit, k) * (Vec2.SqrDistance(k, heart.Position) < 0.01f ? 0.8f : 1f);
                        if (d < best) { best = d; who = i; to = k; }
                    }
                if (best > Reach) return;
                var (house, exit) = left[who];
                left.RemoveAt(who); knots.Add(exit);
                Ways.Add(new Way(exit, to));
                if (house.Def.Type == BuildingType.Gate)
                {
                    // За воротами тропа продолжается наружу и теряется в траве.
                    var forward = house.Footprint.Forward;
                    float side = Vec2.Dot(exit - house.Position, forward) >= 0f ? -1f : 1f;
                    Ways.Add(new Way(exit, house.Position + forward * (side * 6.5f)));
                }
            }
        }

        static Vec2 Exit(Building b, Vec2 heart)
        {
            var f = b.Footprint;
            float side = b.Def.Type == BuildingType.Gate && Vec2.Dot(heart - b.Position, f.Forward) < 0f ? -1f : 1f;
            return b.Position + f.Forward * (side * (f.HalfDepth + 1f));
        }

        void Yard(Obb box, float worn, float fade, Func<Vec2, float> rough)
        {
            float r = box.Radius + fade + 1f;
            Around(box.Center - new Vec2(r, r), box.Center + new Vec2(r, r), rough, (at, n) => worn * (1f - Num.SmoothStep(0.35f, fade, box.Distance(at) + n * 0.6f)));
        }

        void Tread(Way w, Func<Vec2, float> rough)
        {
            float r = WayFade + 1f;
            var low = new Vec2(MathF.Min(w.A.X, w.B.X) - r, MathF.Min(w.A.Z, w.B.Z) - r);
            var high = new Vec2(MathF.Max(w.A.X, w.B.X) + r, MathF.Max(w.A.Z, w.B.Z) + r);
            Around(low, high, rough, (at, n) => 0.85f * (1f - Num.SmoothStep(WayHalf, WayFade, Vec2.Distance(Closest(w, at), at) + n * 0.45f)));
        }

        static Vec2 Closest(Way w, Vec2 p)
        {
            var d = w.B - w.A; float l = d.SqrLength;
            return l < 0.0001f ? w.A : w.A + d * Num.Clamp01(Vec2.Dot(p - w.A, d) / l);
        }

        void Around(Vec2 low, Vec2 high, Func<Vec2, float> rough, Func<Vec2, float, float> worn)
        {
            for (int z = (int)MathF.Floor(low.Z); z <= (int)MathF.Ceiling(high.Z); z++)
                for (int x = (int)MathF.Floor(low.X); x <= (int)MathF.Ceiling(high.X); x++)
                {
                    var at = new Vec2(x, z);
                    float v = worn(at, rough?.Invoke(at) ?? 0f);
                    if (v < 0.02f) continue;
                    if (!Cells.TryGetValue((x, z), out float was) || was < v) Cells[(x, z)] = v;
                }
        }
    }
}
