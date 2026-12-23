using System;
using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Рубка и камень: сколько ударов, сколько добычи, где встаёт герой и что остаётся от сетки.</summary>
    public class WorkTests
    {
        static int Hits(float radius, bool rock, ItemId tool, out int yield)
        {
            var ledger = new HarvestLedger();
            var id = new EntityId(rock ? EntityId.RockPrefix : EntityId.TreePrefix, 1);
            yield = 0;
            for (int n = 1; ; n++)
            {
                float damage = HarvestLedger.DamageTo(rock, tool);
                var r = rock ? ledger.HitRock(id, radius, damage) : ledger.HitTree(id, radius, damage);
                Assert.IsTrue(r.Hit);
                yield += r.Yield.Count;
                if (r.Finished) { Assert.AreEqual(0, r.HitsLeft); return n; }
                Assert.That(r.After, Is.GreaterThan(r.Before));
                Assert.That(r.HitsLeft, Is.GreaterThan(0));
            }
        }

        [Test]
        public void ThickTreesTakeLongerAndGiveMore()
        {
            // Тонкая ель, ольха, взрослая ель, дуб, старый дуб.
            float[] radius = { 0.19f, 0.25f, 0.33f, 0.47f, 0.66f, 0.80f };
            int before = 0, wood = 0;
            foreach (float r in radius)
            {
                int sword = Hits(r, false, ItemId.None, out int a), stone = Hits(r, false, ItemId.StoneAxe, out int b), iron = Hits(r, false, ItemId.Axe, out int c);
                TestContext.WriteLine($"ствол {r:0.00} м: меч {sword}, каменный топор {stone}, железный {iron} ударов; дров {a}");
                Assert.AreEqual(a, b); Assert.AreEqual(a, c, "добыча не зависит от инструмента");
                Assert.That(sword, Is.GreaterThanOrEqualTo(before));
                Assert.That(a, Is.GreaterThan(wood));
                Assert.That(stone, Is.LessThan(sword)); Assert.That(iron, Is.LessThanOrEqualTo(stone));
                before = sword; wood = a;
            }
            Assert.That(Hits(0.19f, false, ItemId.None, out _), Is.InRange(3, 4), "тонкое — с нескольких ударов");
            Assert.That(before, Is.InRange(10, 13), "толстое мечом — долго, но не вечность");
            // Толстое выгоднее и на удар.
            Hits(0.25f, false, ItemId.None, out int thin); Hits(0.8f, false, ItemId.None, out int thick);
            Assert.That(thick / (float)before, Is.GreaterThan(1.4f * thin / Hits(0.25f, false, ItemId.None, out _)));
        }

        [Test]
        public void EveryRockCanBeBrokenWithSwordButPickaxeIsFaster()
        {
            foreach (float r in new[] { 0.2f, 0.4f, 0.8f, 1.5f, 3f })
            {
                int sword = Hits(r, true, ItemId.None, out int a), stone = Hits(r, true, ItemId.StonePickaxe, out _), iron = Hits(r, true, ItemId.Pickaxe, out _);
                TestContext.WriteLine($"камень {r:0.0} м: меч {sword}, каменная кирка {stone}, железная {iron} ударов; камня {a}");
                Assert.That(stone, Is.LessThan(sword)); Assert.That(iron, Is.LessThanOrEqualTo(stone));
                Assert.That(a, Is.GreaterThanOrEqualTo(2));
            }
            Assert.That(Hits(0.8f, true, ItemId.None, out _), Is.LessThanOrEqualTo(7), "обычный камень мечом — меньше семи ударов");
        }

        [Test]
        public void EveryHitGivesSomethingFromThickTree()
        {
            var ledger = new HarvestLedger();
            var id = new EntityId(EntityId.TreePrefix, 5);
            int given = 0, dry = 0;
            HarvestResult r;
            do { r = ledger.HitTree(id, 0.66f, 10f); given += r.Yield.Count; if (r.Yield.Count == 0) dry++; } while (!r.Finished);
            Assert.AreEqual(HarvestLedger.TreeWood(0.66f), given);
            Assert.AreEqual(0, dry, "щепа летит с каждого удара");
            Assert.That(r.Yield.Count, Is.GreaterThan(given / 3), "но больше всего даёт упавший ствол");
        }

        [Test]
        public void SwitchingToolsNeverChangesTheTotal()
        {
            var ledger = new HarvestLedger();
            var id = new EntityId(EntityId.TreePrefix, 6);
            int given = 0, i = 0;
            HarvestResult r;
            do
            {
                r = ledger.HitTree(id, 0.5f, i++ % 2 == 0 ? 10f : 18f);
                given += r.Yield.Count;
                // Сохранение посреди рубки.
                var copy = new HarvestLedger();
                foreach (var (e, state, damage, age, yaw) in ledger.Entries()) copy.Restore(e, state, damage, age, yaw);
                ledger = copy;
            } while (!r.Finished);
            Assert.AreEqual(HarvestLedger.TreeWood(0.5f), given);
        }

        [Test]
        public void StumpsRotAwayAndFreeThePlace()
        {
            var map = TestMap.Fresh();
            var s = Game.New();
            map.Harvest = s.Harvest;
            var trees = new List<VhmpRecord>();
            map.Nearby(s.Hero.Position, 60, trees, null);
            var tree = trees[0];
            while (!s.HitTree(tree.Id, map.NameOf(tree), tree.Scale).Finished) { }
            Assert.AreEqual(HarvestState.Felled, s.Harvest.StateOf(tree.Id));
            var gone = new List<EntityId>();
            s.StumpGone += gone.Add;
            for (float t = 0; t < HarvestLedger.StumpLife * 0.6f; t += 0.5f) s.Tick(0.5f);
            Assert.AreEqual(0, gone.Count, "пень ещё стоит");
            // Возраст пня переживает сохранение.
            s = SaveCodec.Decode(SaveCodec.Encode(s), new GameConfig(), map.Grid);
            map.Harvest = s.Harvest;
            s.StumpGone += gone.Add;
            for (float t = 0; t < HarvestLedger.StumpLife * 0.45f; t += 0.5f) s.Tick(0.5f);
            Assert.AreEqual(1, gone.Count);
            Assert.AreEqual(tree.Id.Key, gone[0].Key);
            Assert.AreEqual(HarvestState.Removed, s.Harvest.StateOf(tree.Id));
            var list = new List<Obstacle>();
            map.Obstacles(tree.Position, 0.1f, list);
            foreach (var o in list) Assert.That(Vec2.Distance(o.Position, tree.Position), Is.GreaterThan(0.01f), "место пня свободно для стройки");
        }

        [Test]
        public void HeroStandsSoThatBladeStopsInTheNotch()
        {
            foreach (var stroke in WorkStroke.All)
                foreach (float side in new[] { 0.66f, 0.3f, 0f, -0.2f })
                    for (float a = 0; a < 360; a += 45)
                    {
                        var tree = new Vec2(10, 20);
                        var from = tree + Vec2.FromYaw(a) * 2.5f;
                        WorkStroke.Approach(from, tree, stroke.Forward, side, out var place, out float yaw);
                        // Лезвие на stroke.Forward впереди; цель — слева от него на side.
                        var blade = place + Vec2.FromYaw(yaw) * stroke.Forward;
                        var right = Vec2.FromYaw(yaw + 90f);
                        Assert.That(Vec2.Distance(blade, tree + right * side), Is.LessThan(0.01f));
                        Assert.That(Vec2.Dot((place - tree).Normalized, (from - tree).Normalized), Is.GreaterThan(0.999f), "подходит с той стороны, где стоял");
                        // Вторая и следующие зарубки приходят в то же место.
                        WorkStroke.Stance(tree, right, stroke.Forward, side, out var again, out float same);
                        Assert.That(Vec2.Distance(again, place), Is.LessThan(0.01f));
                        Assert.That(MathF.Abs(Angles.Delta(same, yaw)), Is.LessThan(0.1f));
                    }
        }

        [Test]
        public void LeanBringsTheBladeToTheCut()
        {
            foreach (var stroke in WorkStroke.All)
            {
                float still = stroke.Reach(stroke.Height, out float none);
                Assert.That(none, Is.EqualTo(0f).Within(0.01f));
                Assert.That(still, Is.EqualTo(stroke.Forward).Within(0.001f));
                foreach (float d in new[] { -0.15f, -0.08f, 0.08f, 0.15f })
                {
                    float forward = stroke.Reach(stroke.Height + d, out float lean);
                    Assert.That(MathF.Abs(lean), Is.LessThan(WorkStroke.MaxLean));
                    Assert.That(lean * d, Is.LessThan(0f), "к низкому резу наклоняется, к высокому распрямляется");
                    Assert.That(forward, Is.InRange(stroke.Forward - 0.12f, stroke.Forward + 0.12f));
                }
            }
            // Все высоты реза на острове — от 0,27 до 0,66 м — в пределах наклона.
            foreach (int i in new[] { 0, 1, 2, 3 })
                foreach (float h in new[] { 0.27f, 0.66f }) { WorkStroke.All[i].Reach(h, out float lean); Assert.That(MathF.Abs(lean), Is.LessThan(WorkStroke.MaxLean - 0.5f), WorkStroke.All[i].Clip + " " + h); }
        }

        // ---------------------------------------------------------------- сетка

        /// <summary>Ствол из двух замкнутых частей, как в комплекте: пень до высоты cut и верх над ним.</summary>
        static CutMesh Trunk(float radius, float cut, float height, int sides)
        {
            var m = new CutMesh();
            Prism(m, radius, 0f, cut, sides);
            Prism(m, radius, cut, height, sides);
            return m;
        }

        static void Prism(CutMesh m, float radius, float y0, float y1, int sides)
        {
            CutVertex V(float x, float y, float z, float nx, float ny, float nz) => new CutVertex { X = x, Y = y, Z = z, NX = nx, NY = ny, NZ = nz };
            void Tri(CutVertex a, CutVertex b, CutVertex c)
            {
                // Лицом наружу по часовой стрелке: векторное произведение смотрит по нормали.
                float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
                float dot = (uy * vz - uz * vy) * a.NX + (uz * vx - ux * vz) * a.NY + (ux * vy - uy * vx) * a.NZ;
                int s = m.Vertices.Count;
                m.Vertices.Add(a); m.Vertices.Add(dot > 0 ? b : c); m.Vertices.Add(dot > 0 ? c : b);
                m.Triangles.Add(s); m.Triangles.Add(s + 1); m.Triangles.Add(s + 2);
            }
            for (int i = 0; i < sides; i++)
            {
                float a = i * MathF.PI * 2 / sides, b = (i + 1) * MathF.PI * 2 / sides, h = (a + b) / 2;
                float ax = MathF.Cos(a) * radius, az = MathF.Sin(a) * radius, bx = MathF.Cos(b) * radius, bz = MathF.Sin(b) * radius, nx = MathF.Cos(h), nz = MathF.Sin(h);
                Tri(V(ax, y0, az, nx, 0, nz), V(bx, y0, bz, nx, 0, nz), V(bx, y1, bz, nx, 0, nz));
                Tri(V(ax, y0, az, nx, 0, nz), V(bx, y1, bz, nx, 0, nz), V(ax, y1, az, nx, 0, nz));
                Tri(V(0, y1, 0, 0, 1, 0), V(ax, y1, az, 0, 1, 0), V(bx, y1, bz, 0, 1, 0));
                Tri(V(0, y0, 0, 0, -1, 0), V(ax, y0, az, 0, -1, 0), V(bx, y0, bz, 0, -1, 0));
            }
        }

        [Test]
        public void NotchTakesAWedgeAndClosesTheCut()
        {
            const float r = 0.5f, cut = 0.5f, slope = 0.55f;
            var whole = Trunk(r, cut, 4f, 12);
            float full = MeshCut.Volume(whole), last = full;
            Assert.That(full, Is.EqualTo(MathF.PI * r * r * 4f).Within(0.18f));
            foreach (float yaw in new[] { 0f, 40f, 133f, 260f })
            {
                last = full;
                var dir = Vec2.FromYaw(yaw);
                foreach (float apex in new[] { 0.35f, 0.1f, -0.2f, -0.38f })
                {
                    var n = new WoodNotch { DirX = dir.X, DirZ = dir.Z, Apex = apex, Floor = cut, Slope = slope, Radius = r };
                    var m = new CutMesh();
                    MeshCut.Notch(whole, n, new CutPaint { U = 0.875f, V = 0.875f, Span = 0.1f }, m);
                    // Объём клина под наклонной гранью считается по сечению численно.
                    float wedge = 0f;
                    const float step = 0.01f;
                    for (float x = -r; x < r; x += step)
                        for (float z = -r; z < r; z += step)
                            if (Inside(x, z, r, 12)) wedge += MathF.Max(0f, slope * (x * dir.X + z * dir.Z - apex)) * step * step;
                    float v = MeshCut.Volume(m);
                    Assert.That(full - v, Is.EqualTo(wedge).Within(0.006f), $"угол {yaw}, дно {apex}");
                    Assert.That(v, Is.LessThan(last));
                    last = v;
                    // Внутри выбранного клина ничего не осталось.
                    foreach (var p in m.Vertices)
                    {
                        float under = cut + slope * (p.X * dir.X + p.Z * dir.Z - apex) - p.Y;
                        Assert.IsFalse(under > 0.01f && p.Y > cut + 0.01f, "вершина внутри зарубки");
                    }
                    Closed(m);
                }
            }
        }

        static bool Inside(float x, float z, float r, int sides)
        {
            for (int i = 0; i < sides; i++)
            {
                float h = (i + 0.5f) * MathF.PI * 2 / sides;
                if (x * MathF.Cos(h) + z * MathF.Sin(h) > r * MathF.Cos(MathF.PI / sides)) return false;
            }
            return true;
        }

        [Test]
        public void SecondNotchFromTheOtherSideWorksToo()
        {
            var whole = Trunk(0.4f, 0.45f, 3f, 10);
            CutMesh a = new CutMesh(), b = new CutMesh();
            var paint = new CutPaint { Span = 0.1f };
            MeshCut.Notch(whole, new WoodNotch { DirX = 1, Apex = 0.1f, Floor = 0.45f, Slope = 0.5f, Radius = 0.4f }, paint, a);
            MeshCut.Notch(a, new WoodNotch { DirX = -1, Apex = 0.05f, Floor = 0.45f, Slope = 0.5f, Radius = 0.4f }, paint, b);
            float first = MeshCut.Volume(whole) - MeshCut.Volume(a), second = MeshCut.Volume(a) - MeshCut.Volume(b);
            Assert.That(first, Is.GreaterThan(0.002f));
            Assert.That(second, Is.GreaterThan(first), "вторая глубже первой");
            Closed(b);
        }

        [Test]
        public void StumpNotchGetsItsOwnFloor()
        {
            var stump = new CutMesh();
            Prism(stump, 0.5f, 0f, 0.5f, 12);
            var m = new CutMesh();
            MeshCut.Notch(stump, new WoodNotch { DirX = 0, DirZ = 1, Apex = 0f, Floor = 0.2f, Slope = 0.6f, Radius = 0.5f, Open = true }, new CutPaint { Span = 0.1f }, m);
            Assert.That(MeshCut.Volume(m), Is.LessThan(MeshCut.Volume(stump) - 0.02f));
            Closed(m);
        }

        [Test]
        public void SlabsAddUpToTheRock()
        {
            var rock = new CutMesh();
            Prism(rock, 1f, 0f, 0.8f, 9);
            float full = MeshCut.Volume(rock);
            var rng = new Rng(5);
            float sum = 0f;
            for (int i = 0; i < 6; i++)
            {
                CutMesh front = new CutMesh(), back = new CutMesh();
                float x = rng.Range(-1f, 1f), y = rng.Range(0.1f, 0.8f), z = rng.Range(-1f, 1f), k = MathF.Sqrt(x * x + y * y + z * z);
                MeshCut.Extent(rock, x / k, y / k, z / k, out float min, out float max);
                MeshCut.Split(rock, new CutPlane(x, y, z, max - (max - min) * 0.2f), new CutPaint { Ore = 0.4f }, front, back);
                float a = MeshCut.Volume(front), b = MeshCut.Volume(back);
                Assert.That(a, Is.GreaterThan(0f)); Assert.That(b, Is.GreaterThan(0f));
                Assert.That(a + b, Is.EqualTo(MeshCut.Volume(rock)).Within(0.002f));
                Closed(front); Closed(back);
                sum += a;
                rock = back;
            }
            Assert.That(sum + MeshCut.Volume(rock), Is.EqualTo(full).Within(0.01f));
            // Луч сбоку находит поверхность того, что осталось, и её нормаль смотрит навстречу лучу.
            MeshCut.Extent(rock, 1, 0, 0, out _, out float right);
            float hit = MeshCut.Cast(rock, 5f, 0.05f, 0f, -1f, 0f, 0f, out var at);
            Assert.That(hit, Is.InRange(5f - right - 0.01f, 6f));
            Assert.That(at.NX, Is.GreaterThan(0f));
            Assert.That(at.X, Is.EqualTo(5f - hit).Within(1e-4f));
            // Центр тяжести лежит внутри остатка.
            var mid = MeshCut.Center(rock);
            foreach (var (x, y, z) in new[] { (1f, 0f, 0f), (0f, 1f, 0f), (0f, 0f, 1f) })
            {
                MeshCut.Extent(rock, x, y, z, out float min, out float max);
                Assert.That(mid.X * x + mid.Y * y + mid.Z * z, Is.InRange(min, max));
            }
        }

        [Test]
        public void EachBlowBreaksOffItsShareOfTheRock()
        {
            foreach (int hits in new[] { 3, 7, 14 })
            {
                var rng = new Rng((ulong)hits);
                CutMesh left = new CutMesh(), shard = new CutMesh(), rest = new CutMesh();
                Prism(left, 0.8f, -0.1f, 0.9f, 8);
                float full = MeshCut.Volume(left), target = full * Carving.Crumbs / hits, gone = 0f;
                for (int i = 0; i < hits - 1; i++)
                {
                    // Герой ходит вокруг камня и бьёт на высоте колена.
                    float a = i * 0.7f, dx = MathF.Cos(a), dz = MathF.Sin(a);
                    MeshCut.Extent(left, 0, 1, 0, out _, out float top);
                    Assert.IsTrue(Carving.Face(left, dx, dz, top * 0.6f, out var at), "удар попадает в камень");
                    Assert.IsTrue(Carving.Chip(left, at, dx * 0.87f, 0.5f, dz * 0.87f, target, ref rng, new CutPaint(), shard, rest));
                    float v = MeshCut.Volume(shard);
                    Assert.That(v, Is.InRange(target * 0.45f, target * 2.2f), $"удар {i + 1} из {hits}");
                    Closed(shard); Closed(rest);
                    gone += v;
                    (left, rest) = (rest, left);
                }
                Assert.That(gone, Is.InRange(full * 0.35f, full * 0.95f));
                Assert.That(MeshCut.Volume(left), Is.EqualTo(full - gone).Within(full * 0.02f));
            }
        }

        [Test]
        public void NotchReachesAlmostThroughWhenTreeFalls()
        {
            Assert.AreEqual(0.5f, Carving.Apex(0.5f, 0f));
            Assert.That(Carving.Apex(0.5f, 1f), Is.InRange(-0.45f, -0.3f));
            Assert.That(Carving.Apex(0.5f, 0.5f), Is.LessThan(0.1f));
            foreach (var stroke in WorkStroke.All)
            {
                Assert.AreEqual(0f, stroke.Miss(stroke.Height));
                stroke.Reach(stroke.Height - 1f, out float lean);
                Assert.AreEqual(WorkStroke.MaxLean, lean);
                Assert.That(stroke.Miss(stroke.Height - 1f), Is.GreaterThan(0.5f));
            }
        }

        /// <summary>Без дыр: сумма площадей граней, умноженных на нормаль, у замкнутой поверхности равна нулю.</summary>
        static void Closed(CutMesh m)
        {
            double x = 0, y = 0, z = 0;
            for (int t = 0; t < m.Triangles.Count; t += 3)
            {
                CutVertex a = m.Vertices[m.Triangles[t]], b = m.Vertices[m.Triangles[t + 1]], c = m.Vertices[m.Triangles[t + 2]];
                float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
                float cx = uy * vz - uz * vy, cy = uz * vx - ux * vz, cz = ux * vy - uy * vx;
                x += cx; y += cy; z += cz;
                Assert.That(cx * a.NX + cy * a.NY + cz * a.NZ, Is.GreaterThan(-1e-6f), "грань смотрит против своей нормали");
            }
            Assert.That(Math.Sqrt(x * x + y * y + z * z), Is.LessThan(0.004), "срез не закрыт");
        }
    }
}
