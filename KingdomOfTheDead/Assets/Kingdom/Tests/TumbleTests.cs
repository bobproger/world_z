using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Падающее тело: кости не тянутся, колени не выворачиваются, на землю ложится туловище, а не поза.</summary>
    public class TumbleTests
    {
        sealed class Slope : Tumble.IGround
        {
            readonly float _k;
            public Slope(float k) { _k = k; }
            public void Floor(Vector3 at, out float height, out Vector3 normal) { height = at.X * _k; normal = Vector3.Normalize(new Vector3(-_k, 1f, 0f)); }
            public bool Wall(Vector3 from, Vector3 to, float radius, out Vector3 at, out Vector3 normal) { at = normal = default; return false; }
        }

        public static Vector3[] Standing() => new[]
        {
            new Vector3(-0.1f, 0.95f, 0f), new Vector3(0.1f, 0.95f, 0f), new Vector3(-0.19f, 1.42f, 0f), new Vector3(0.19f, 1.42f, 0f), new Vector3(0f, 1.5f, 0f), new Vector3(0f, 1.7f, 0.02f),
            new Vector3(-0.12f, 0.52f, 0.05f), new Vector3(-0.13f, 0.1f, 0f), new Vector3(0.12f, 0.52f, 0.02f), new Vector3(0.14f, 0.1f, -0.08f),
            new Vector3(-0.25f, 1.15f, -0.02f), new Vector3(-0.22f, 0.92f, 0.1f), new Vector3(0.25f, 1.15f, -0.02f), new Vector3(0.22f, 0.92f, 0.1f),
        };

        /// <summary>Олень метр в холке: по четыре точки на ногу.</summary>
        public static Vector3[] Deer()
        {
            var p = new List<Vector3> { new Vector3(-0.1f, 0.95f, -0.45f), new Vector3(0.1f, 0.95f, -0.45f), new Vector3(-0.1f, 0.92f, 0.4f), new Vector3(0.1f, 0.92f, 0.4f), new Vector3(0f, 1.05f, 0.52f), new Vector3(0f, 1.45f, 0.75f) };
            foreach (float x in new[] { -0.1f, 0.1f }) { p.Add(new Vector3(x, 0.66f, -0.36f)); p.Add(new Vector3(x, 0.42f, -0.55f)); p.Add(new Vector3(x, 0.03f, -0.48f)); }
            foreach (float x in new[] { -0.1f, 0.1f }) { p.Add(new Vector3(x, 0.66f, 0.34f)); p.Add(new Vector3(x, 0.38f, 0.42f)); p.Add(new Vector3(x, 0.03f, 0.4f)); }
            return p.ToArray();
        }
        public static readonly bool[] Hind = { false, true }, Fore = { true, false };

        static void Drop(Tumble t, Tumble.IGround ground, string name)
        {
            var text = new StringBuilder();
            for (int f = 0; f < 200 && !t.Rest; f++)
            {
                t.Tick(1f / 30f, ground);
                if (f % 3 == 0) { for (int i = 0; i < t.Count; i++) text.Append(t[i].X.ToString("0.000 ", CultureInfo.InvariantCulture)).Append(t[i].Y.ToString("0.000 ", CultureInfo.InvariantCulture)).Append(t[i].Z.ToString("0.000 ", CultureInfo.InvariantCulture)); text.Append('\n'); }
            }
            string dir = Environment.GetEnvironmentVariable("KOTD_TUMBLE");
            if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, name + ".txt"), text.ToString());
        }

        static void Sound(Tumble t, Vector3[] start, (int, int)[] bones, float slope)
        {
            Assert.IsTrue(t.Rest, "тело успокоилось");
            Assert.IsTrue(t.Landed);
            foreach (var (a, b) in bones)
            {
                float was = Vector3.Distance(start[a], start[b]), now = Vector3.Distance(t[a], t[b]);
                Assert.AreEqual(was, now, was * 0.07f + 0.012f, $"кость {a}-{b}");
            }
            for (int i = 0; i < t.Count; i++) Assert.That(t[i].Y, Is.GreaterThan(t[i].X * slope - 0.03f), "точка " + i + " под землёй");
        }

        static readonly (int, int)[] Man = { (0, 1), (2, 3), (4, 5), (0, 6), (6, 7), (1, 8), (8, 9), (2, 10), (10, 11), (3, 12), (12, 13) };

        [TestCase("back", 0f, -2.6f, 0f)]
        [TestCase("front", 0f, 2.6f, 0f)]
        [TestCase("side", 2.4f, 0f, 0f)]
        [TestCase("limp", 0f, 0.3f, 0f)]
        [TestCase("slope", 0f, -2f, 0.35f)]
        public void Человек_падает_и_ложится(string name, float x, float z, float slope)
        {
            var start = Standing();
            var t = Tumble.Human(start, Vector3.UnitZ);
            t.Hit(new Vector3(0f, 1.35f, 0f), new Vector3(x, 0.2f, z), 0.45f);
            Drop(t, new Slope(slope), name);
            Sound(t, start, Man, slope);
            var middle = (t[0] + t[1] + t[2] + t[3]) / 4f;
            Assert.That(middle.Y - middle.X * slope, Is.LessThan(0.38f), "туловище лежит");
            Assert.That(t[Tumble.Head].Y - t[Tumble.Head].X * slope, Is.LessThan(0.42f), "и голова тоже");
            if (z < -1f && slope == 0f) Assert.That(t[Tumble.Head].Z, Is.LessThan(-0.2f), "упал туда, куда толкнули");
            if (z > 1f) Assert.That(t[Tumble.Head].Z, Is.GreaterThan(0.2f));
            // Голень складывается назад, а не вперёд.
            var spine = Vector3.Normalize(t[2] + t[3] - t[0] - t[1]);
            var right = Vector3.Normalize(t[1] - t[0]);
            var front = Vector3.Cross(right, spine);
            for (int leg = 0; leg < 2; leg++)
            {
                var u = Vector3.Normalize(t[6 + leg * 2] - t[leg]);
                var fold = Vector3.Cross(right - u * Vector3.Dot(right, u), u);
                if (Vector3.Dot(fold, front) > 0f) fold = -fold;
                Assert.That(Vector3.Dot(t[7 + leg * 2] - t[6 + leg * 2], fold), Is.GreaterThan(-0.14f), "колено не выворачивается");
            }
        }

        [TestCase("deer_stand", 1.2f, 0f)]
        [TestCase("deer_run", 0.8f, 7f)]
        public void Зверь_валится_на_бок(string name, float push, float run)
        {
            var start = Deer();
            var t = Tumble.Beast(start, -Vector3.UnitY, 3, Hind, Fore, 0.17f, 90f);
            t.Throw(new Vector3(0f, 0f, run));
            t.Hit(new Vector3(0f, 0.95f, 0.2f), new Vector3(push, 0f, 0f), 0.7f);
            Drop(t, new Slope(0f), name);
            var bones = new List<(int, int)> { (0, 1), (2, 3), (0, 2), (1, 3), (4, 5) };
            for (int leg = 0; leg < 4; leg++) { bones.Add((leg, 6 + leg * 3)); bones.Add((6 + leg * 3, 7 + leg * 3)); bones.Add((7 + leg * 3, 8 + leg * 3)); }
            Sound(t, start, bones.ToArray(), 0f);
            var middle = (t[0] + t[1] + t[2] + t[3]) / 4f;
            Assert.That(middle.Y, Is.LessThan(0.36f), "туша лежит");
            Assert.That(MathF.Abs(Vector3.Normalize(t[1] - t[0]).Y), Is.GreaterThan(0.5f), "на боку, а не на животе");
            if (run > 1f) Assert.That(middle.Z, Is.GreaterThan(0.8f), "с разбега едет вперёд");
        }

        [Test]
        public void Толпа_не_грузит_телефон()
        {
            var ground = new Slope(0.1f);
            var many = new List<Tumble>();
            for (int i = 0; i < 40; i++) { var t = Tumble.Human(Standing(), Vector3.UnitZ); t.Hit(new Vector3(0f, 1.3f, 0f), new Vector3(0f, 0f, -2f), 0.5f); many.Add(t); }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int f = 0; f < 60; f++) foreach (var t in many) t.Tick(1f / 30f, ground);
            double ms = clock.Elapsed.TotalMilliseconds / 60.0 / 40.0;
            TestContext.WriteLine($"одно тело: {ms:0.000} мс за кадр");
            Assert.That(ms, Is.LessThan(0.5), "одно тело за кадр");
        }
    }
}
