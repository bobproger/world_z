using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Дворы у домов и мелочь вдоль улиц: плетни, грядки, поленницы, лавки, бочки, деревья. Раскладку считает ядро, поэтому у обоих
    /// игроков она одна и та же. Вещь, которая мешала бы пройти или задела соседа, просто не ставится.
    /// </summary>
    public static class TownYards
    {
        public const string Prefix = "Yard:";
        const string Bed = "KD_CL_ApothecaryBed", Cargo = "KD_CL_MarketCargo", Settle = "KD_CL_StreetSettle", Fence = "KD_CL_WattleBoundary", Barrow = "KD_CL_MarketHandbarrow",
            Tree = "Birch", Alder = "StreamAlder", Wood = "Firewood_01", Barrel = "Barrel_01", Crate = "Crate_01", Sacks = "Sacks_01", Trough = "Trough_01";

        readonly struct Item
        {
            public readonly string Model;
            /// <summary>Right — вправо, если смотреть на фасад, Out — от середины дома к улице.</summary>
            public readonly float Right, Out, Turn;
            public Item(string model, float right, float outward, float turn = 0f) { Model = model; Right = right; Out = outward; Turn = turn; }
        }

        // Дом 8×7 м: фасад на Out = 3.5, задняя стена на −3.5.
        static readonly Item[][] Yards =
        {
            // Огород за домом.
            new[]
            {
                new Item(Fence, -2.95f, -9.2f), new Item(Fence, 0f, -9.2f), new Item(Fence, 2.95f, -9.2f),
                new Item(Fence, -4.5f, -7.7f, 90f), new Item(Fence, 4.5f, -7.7f, 90f), new Item(Fence, 4.5f, -4.75f, 90f),
                new Item(Bed, -2.3f, -5.6f), new Item(Bed, -2.3f, -7.3f), new Item(Bed, 0.7f, -7.3f), new Item(Tree, 3.1f, -6.3f, 40f),
                new Item(Settle, -2.5f, 4.15f), new Item(Barrel, 3.4f, 4.1f), new Item(Wood, 5f, 0.6f, 90f),
                new Item(Fence, -3.4f, 6.6f), new Item(Fence, 3.4f, 6.6f)
            },
            // Рабочий двор.
            new[]
            {
                new Item(Fence, -5.9f, -5.6f, 90f), new Item(Fence, -5.9f, -2.7f, 90f), new Item(Fence, -4.4f, -7.2f), new Item(Fence, -1.45f, -7.2f),
                new Item(Wood, -3.6f, -4.5f), new Item(Wood, -1.6f, -4.5f), new Item(Barrow, 1.6f, -5.6f, 205f), new Item(Cargo, 4f, -4.9f, 20f), new Item(Trough, -4.9f, 1.2f, 90f),
                new Item(Crate, 5f, 1.8f, 12f), new Item(Barrel, 5f, 0.6f), new Item(Barrel, 5.1f, -0.4f, 70f), new Item(Settle, 2.6f, 4.15f), new Item(Alder, -8f, -7.5f, 120f),
                new Item(Bed, -2.7f, 4.9f)
            },
            // Палисадник.
            new[]
            {
                new Item(Bed, -2.7f, 4.7f), new Item(Bed, 2.7f, 4.7f), new Item(Fence, -2.95f, 6.1f), new Item(Fence, 2.95f, 6.1f), new Item(Fence, -4.45f, 4.7f, 90f), new Item(Fence, 4.45f, 4.7f, 90f),
                new Item(Sacks, 4.9f, 1.2f, 30f), new Item(Crate, 4.9f, -0.2f, 80f), new Item(Wood, -5f, -0.8f, 90f), new Item(Tree, -3.2f, -7.2f, 200f), new Item(Alder, 4.6f, -8.2f, 10f),
                new Item(Settle, 0f, -4.3f, 180f), new Item(Bed, 1.5f, -6.4f)
            }
        };

        /// <summary>Улицы: Right — вправо от входа в город, Out — вглубь от середины.</summary>
        static readonly Item[] Streets =
        {
            new Item(Cargo, -5.1f, -57f, 90f), new Item(Barrel, -5f, -55.4f), new Item(Sacks, 5.1f, -57f, 250f), new Item(Crate, 5.1f, -55.4f, 15f),
            new Item(Tree, -6.4f, -39f, 15f), new Item(Tree, 6.4f, -39f, 160f), new Item(Settle, -4.9f, -41.6f, 270f), new Item(Settle, 4.9f, -36.4f, 90f),
            new Item(Bed, -5.2f, -34.4f, 270f), new Item(Bed, 5.2f, -43f, 90f), new Item(Tree, -6.6f, -23.6f, 80f), new Item(Tree, 6.6f, -23.6f, 300f),
            new Item(Barrow, -5.2f, -27.6f, 190f), new Item(Cargo, 5.2f, -27.2f, 100f), new Item(Barrel, 5.2f, -25.6f), new Item(Trough, -5.2f, -20.4f, 270f),
            new Item(Bed, -5.4f, 10.6f, 270f), new Item(Bed, 5.4f, 10.6f, 90f), new Item(Bed, -5.4f, 13.3f, 270f), new Item(Bed, 5.4f, 13.3f, 90f),
            new Item(Tree, -9.5f, 13f, 60f), new Item(Tree, 9.5f, 13f, 250f), new Item(Settle, -8f, 9.6f, 200f), new Item(Settle, 8f, 9.6f, 160f),
            new Item(Alder, -20f, 33f, 60f), new Item(Alder, 20f, 33f, 190f), new Item(Tree, -17f, 45f, 5f), new Item(Tree, 17f, 45f, 100f), new Item(Alder, -28f, 14f, 33f), new Item(Alder, 29f, 16f, 141f),
            new Item(Tree, -45f, -26f, 20f), new Item(Tree, 45f, -26f, 77f), new Item(Alder, -24f, -48f, 11f), new Item(Alder, 24f, -48f, 99f)
        };

        static Obb[] Boxes(string model, Vec2 at, float yaw)
        {
            if (CityLivingLayout.IsPiece(model)) return CityLivingLayout.Boxes(model, at, yaw);
            float wide = model == Wood ? 1.6f : model == Trough ? 1.7f : model == Sacks ? 1.1f : model == Tree || model == Alder ? 0.5f : 0.75f;
            float deep = model == Wood ? 0.8f : model == Trough ? 0.8f : model == Sacks ? 1f : wide;
            return new[] { new Obb(at, wide, deep, yaw) };
        }

        public static string Name(TownPiece p) => p.Model.StartsWith(Prefix, StringComparison.Ordinal) ? p.Model.Substring(Prefix.Length) : null;
        public static bool IsTree(string name) => name == Tree || name == Alder;
        /// <summary>Лесное дерево во дворе вдвое ниже: в городе ему столько лет не дают.</summary>
        public static float Scale(string name) => name == Tree ? 0.52f : name == Alder ? 0.5f : 1f;
        public static float Height(string name) => IsTree(name) ? 4f : name == Fence ? 0.95f : name == Bed ? 0.8f : 1f;

        /// <summary>Ставит дворы после всего остального. Номер двора хранит ID: по нему вещи одного двора рисуются одной сеткой.</summary>
        public static void Append(Town t)
        {
            var taken = new List<Obb>();
            var houses = new List<TownPiece>();
            foreach (var p in t.Pieces)
            {
                if (p.Model.StartsWith(Prefix, StringComparison.Ordinal)) return;
                taken.AddRange(p.Solid);
                if (p.Model.StartsWith("House", StringComparison.Ordinal)) houses.Add(p);
            }
            // Подходы, которые должны остаться свободными: двери, переулки, прилавки, люди на постах, места у городских дел.
            var lanes = new List<(Vec2 A, Vec2 B, float Half)> { (t.Local(0f, -75f), t.Local(0f, 24f), 3.4f) };
            var clear = new List<(Vec2 At, float Radius)>();
            foreach (var man in t.People)
            {
                clear.Add((man.Post, 1.3f));
                if (man.Street == null) continue;
                for (int i = 1; i < man.Street.Count; i++) lanes.Add((man.Street[i - 1], man.Street[i], 1.9f));
            }
            foreach (var c in t.Counters) clear.Add((c, 2.2f));
            foreach (var spot in new CityLivingLayout(new[] { t }).Spots) clear.Add((spot.Approach, 1.1f));
            foreach (var h in houses)
            {
                var door = h.At + Vec2.FromYaw(h.Yaw) * 3.5f;
                float best = float.MaxValue; var to = door;
                foreach (var lane in lanes) { var q = Nearest(lane.A, lane.B, door); float d = Vec2.Distance(q, door); if (d < best) { best = d; to = q; } }
                lanes.Add((door, to, 0.9f));
            }
            bool Fits(string model, Obb[] boxes, Vec2 at)
            {
                if (Vec2.Distance(at, t.Center) > Town.Apothem - (IsTree(model) ? 7f : 4f)) return false;
                foreach (var b in boxes)
                {
                    var wide = b.Grow(0.12f);
                    foreach (var other in taken) if (Vec2.SqrDistance(other.Center, b.Center) < 400f && wide.Overlaps(other)) return false;
                    foreach (var c in clear) if (b.Distance(c.At) < c.Radius) return false;
                    foreach (var lane in lanes)
                    {
                        float along = Vec2.Distance(lane.A, lane.B);
                        for (float s = 0f; s <= along; s += 0.4f) if (b.Distance(lane.A + (lane.B - lane.A) * (s / MathF.Max(0.01f, along))) < lane.Half) return false;
                    }
                }
                // Крона не должна лезть в стену дома.
                if (IsTree(model)) foreach (var other in taken) if (MathF.Max(other.HalfWidth, other.HalfDepth) > 1.5f && other.Distance(at) < 1.6f) return false;
                return true;
            }
            void Put(string id, Item item, Vec2 origin, float yaw)
            {
                var at = origin + Vec2.FromYaw(yaw - 90f) * item.Right + Vec2.FromYaw(yaw) * item.Out;
                float turn = yaw + item.Turn;
                var boxes = Boxes(item.Model, at, turn);
                if (!Fits(item.Model, boxes, at)) return;
                // Соседние звенья плетня стыкуются, поэтому своё звено следующему не мешает.
                foreach (var b in boxes) taken.Add(item.Model == Fence ? new Obb(b.Center, b.HalfWidth * 2f - 0.3f, b.HalfDepth * 2f, b.Yaw) : b);
                t.Pieces.Add(new TownPiece(Prefix + item.Model, at, turn, boxes, id));
            }
            for (int i = 0; i < houses.Count; i++)
                foreach (var item in Yards[(i * 2 + (t.Key == "Gold" ? 1 : 0)) % Yards.Length]) Put("yard" + i, item, houses[i].At, houses[i].Yaw);
            // Улица одной сеткой слишком длинна: режем на куски, чтобы далёкие гасли.
            foreach (var item in Streets) Put("street" + (int)MathF.Floor((item.Out + 60f) / 22f) + (item.Right < 0f ? "L" : "R"), new Item(item.Model, item.Right, -item.Out, item.Turn), t.Center, t.GateYaw);
        }

        static Vec2 Nearest(Vec2 a, Vec2 b, Vec2 p)
        {
            var d = b - a;
            float l = d.SqrLength;
            return l < 0.0001f ? a : a + d * Num.Clamp01(Vec2.Dot(p - a, d) / l);
        }
    }
}
