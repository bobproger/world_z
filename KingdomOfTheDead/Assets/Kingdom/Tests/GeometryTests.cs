using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class GeometryTests
    {
        [Test]
        public void YawFollowsUnityConvention()
        {
            Assert.That(Vec2.FromYaw(0).Z, Is.EqualTo(1).Within(1e-5), "0° — север");
            Assert.That(Vec2.FromYaw(90).X, Is.EqualTo(1).Within(1e-5), "90° — восток");
            Assert.That(new Vec2(-3, 0).Yaw, Is.EqualTo(-90).Within(1e-4));
            Assert.That(Angles.Delta(350, 10), Is.EqualTo(20).Within(1e-4));
            Assert.That(Angles.Delta(10, 350), Is.EqualTo(-20).Within(1e-4));
            Assert.That(Angles.Delta(0, 180), Is.EqualTo(180).Within(1e-4));
            Assert.That(Angles.Delta(-540, 0), Is.EqualTo(180).Within(1e-4));
        }

        [Test]
        public void RotatedFootprintsOverlapByShapeNotByBounds()
        {
            var a = new Obb(new Vec2(0, 0), 4, 1, 0);
            Assert.IsTrue(a.Overlaps(new Obb(new Vec2(2.4f, 0), 1, 1, 45)));
            Assert.IsFalse(a.Overlaps(new Obb(new Vec2(2.9f, 0), 1, 1, 45)));
            // Описанные окружности пересекаются, сами прямоугольники — нет.
            Assert.IsFalse(a.Overlaps(new Obb(new Vec2(0, 1.2f), 4, 1, 0)));
            Assert.IsTrue(new Obb(new Vec2(0, 0), 4, 4, 0).ContainsFully(new Obb(new Vec2(0.5f, 0.5f), 2, 2, 30)));
            Assert.IsFalse(new Obb(new Vec2(0, 0), 4, 4, 0).ContainsFully(new Obb(new Vec2(1.5f, 0), 2, 2, 0)));
        }

        [Test]
        public void WidthRunsAlongFacade()
        {
            // Фасад смотрит на восток: ширина тянется с севера на юг.
            var b = new Obb(new Vec2(0, 0), 6, 2, 90);
            Assert.IsTrue(b.Contains(new Vec2(0, 2.9f)));
            Assert.IsFalse(b.Contains(new Vec2(1.2f, 0)));
        }

        [Test]
        public void RayFindsNearestSide()
        {
            var wall = new Obb(new Vec2(0, 5), 3, 0.5f, 0);
            Assert.IsTrue(wall.Raycast(new Vec2(0, 0), new Vec2(0, 10), out float t));
            Assert.That(t * 10, Is.EqualTo(4.75f).Within(1e-3));
            Assert.IsFalse(wall.Raycast(new Vec2(3, 0), new Vec2(3, 10), out _));
            Assert.IsFalse(wall.Raycast(new Vec2(0, 0), new Vec2(0, 4), out _), "отрезок не дотягивается");
        }

        /// <summary>Куб из шести отдельных граней, как после развёртки: у каждой свои вершины.</summary>
        static void Cube(System.Collections.Generic.List<float> positions, System.Collections.Generic.List<int> triangles, float x, bool inverted, int faces = 6)
        {
            for (int f = 0; f < faces; f++)
            {
                int axis = f / 2, start = positions.Count / 3;
                float side = f % 2 * 2 - 1;
                for (int k = 0; k < 4; k++)
                {
                    float u = k == 1 || k == 2 ? 1 : -1, v = k >= 2 ? 1 : -1;
                    var c = new float[3];
                    c[axis] = side; c[(axis + 1) % 3] = u; c[(axis + 2) % 3] = v;
                    positions.Add(c[0] + x); positions.Add(c[1]); positions.Add(c[2]);
                }
                foreach (int i in side > 0 != inverted ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 }) triangles.Add(start + i);
            }
        }

        [Test]
        public void OnlyClosedInvertedPiecesAreTurned()
        {
            var p = new System.Collections.Generic.List<float>();
            var t = new System.Collections.Generic.List<int>();
            Cube(p, t, 0f, false);
            Cube(p, t, 10f, true);
            // Коробка без крышки: у неё нет внутренней стороны, такие листы не трогаем.
            Cube(p, t, 20f, true, 5);
            var turned = MeshIslands.Inverted(p.ToArray(), t.ToArray());
            Assert.AreEqual(12, turned.Count);
            foreach (int i in turned) Assert.That(i, Is.InRange(12, 23));
            foreach (int i in turned) (t[i * 3 + 1], t[i * 3 + 2]) = (t[i * 3 + 2], t[i * 3 + 1]);
            Assert.AreEqual(0, MeshIslands.Inverted(p.ToArray(), t.ToArray()).Count, "после разворота всё смотрит наружу");
        }

        [Test]
        public void RandomIsStableAcrossPlatforms()
        {
            // Эталон зафиксирован: смена алгоритма сдвинула бы лут и волны в чужих сохранениях.
            Assert.AreEqual(14695981039346656037UL, Rng.Hash(""));
            Assert.AreEqual(0xAF63DC4C8601EC8CUL, Rng.Hash("a"));
            var a = Rng.For(7, "VH-SP-0001"); var b = Rng.For(7, "VH-SP-0001"); var c = Rng.For(8, "VH-SP-0001");
            ulong x = a.NextULong();
            Assert.AreEqual(x, b.NextULong());
            Assert.AreNotEqual(x, c.NextULong());
            for (int i = 0; i < 1000; i++) { float f = a.NextFloat(); Assert.IsTrue(f >= 0 && f < 1); int n = a.RangeInclusive(2, 4); Assert.IsTrue(n >= 2 && n <= 4); }
        }
    }
}
