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

        /// <summary>Суставы настоящих моделей в стойке и на скаку: туша не остаётся стоять на голове и ложится на бок.</summary>
        [TestCase("deer_Deer_Idle0", 0.19f, 90f, 0f, "-0.072,0.9,-0.322 0.062,0.9,-0.322 -0.08,0.788,0.32 0.07,0.788,0.32 -0.005,0.877,0.334 -0.033,1.169,0.882 -0.092,0.609,-0.245 -0.096,0.372,-0.506 -0.097,-0.0,-0.327 0.082,0.614,-0.229 0.087,0.362,-0.475 0.088,-0.0,-0.277 -0.088,0.616,0.243 -0.096,0.31,0.193 -0.097,-0.0,0.258 0.078,0.614,0.248 0.087,0.306,0.213 0.088,0.0,0.298")]
        [TestCase("deer_Deer_Run0", 0.19f, 90f, 5.5f, "-0.067,0.833,-0.322 0.067,0.833,-0.322 -0.075,0.703,0.309 0.075,0.703,0.309 0.0,0.792,0.327 0.0,0.996,0.944 -0.087,0.654,-0.564 -0.092,0.538,-0.898 -0.092,0.137,-0.861 0.087,0.599,-0.512 0.092,0.73,-0.84 0.092,0.389,-0.745 -0.083,0.516,0.333 -0.092,0.352,0.595 -0.092,0.121,0.835 0.083,0.615,0.142 0.092,0.307,0.175 0.092,0.0,0.258")]
        [TestCase("deer_Deer_Run8", 0.19f, 90f, 5.5f, "-0.067,1.077,-0.327 0.067,1.077,-0.327 -0.075,0.889,0.29 0.075,0.889,0.29 0.0,0.975,0.317 0.0,1.21,0.903 -0.087,0.778,-0.293 -0.092,0.648,-0.621 -0.092,0.362,-0.418 0.087,0.861,-0.118 0.092,0.586,0.103 0.092,0.314,0.423 -0.083,0.768,0.146 -0.092,0.548,-0.073 -0.092,0.32,-0.315 0.083,0.822,0.114 0.092,0.544,0.25 0.092,0.46,-0.036")]
        [TestCase("deer_Boar_Idle0", 0.21f, 110f, 0f, "-0.098,0.604,-0.376 0.098,0.604,-0.376 -0.135,0.538,0.387 0.073,0.537,0.401 -0.029,0.584,0.369 -0.286,0.309,0.956 -0.095,0.469,-0.31 -0.126,0.253,-0.423 -0.126,-0.0,-0.363 0.095,0.459,-0.333 0.127,0.253,-0.463 0.127,-0.0,-0.403 -0.148,0.419,0.26 -0.151,0.289,0.21 -0.143,0.0,0.335 0.085,0.42,0.273 0.088,0.298,0.206 0.08,-0.0,0.305")]
        [TestCase("deer_Boar_Run0", 0.21f, 110f, 5.5f, "-0.098,0.57,-0.376 0.098,0.57,-0.376 -0.104,0.49,0.391 0.104,0.49,0.391 0.0,0.538,0.367 0.0,0.357,1.045 -0.095,0.433,-0.437 -0.127,0.305,-0.645 -0.126,0.071,-0.748 0.095,0.422,-0.353 0.127,0.401,-0.596 0.126,0.202,-0.682 -0.117,0.34,0.304 -0.12,0.254,0.413 -0.112,0.063,0.656 0.117,0.419,0.233 0.12,0.286,0.192 0.112,-0.0,0.325")]
        [TestCase("deer_Boar_Run8", 0.21f, 110f, 5.5f, "-0.098,0.705,-0.376 0.098,0.705,-0.376 -0.104,0.589,0.39 0.104,0.589,0.39 0.0,0.637,0.367 0.0,0.44,1.04 -0.095,0.617,-0.254 -0.127,0.418,-0.396 -0.126,0.171,-0.372 0.095,0.581,-0.291 0.127,0.367,-0.174 0.126,0.137,-0.037 -0.117,0.45,0.285 -0.12,0.313,0.309 -0.112,0.249,0.032 0.117,0.424,0.335 0.12,0.357,0.457 0.112,0.195,0.316")]
        public void Живой_зверь_ложится_на_бок(string name, float girth, float mass, float run, string joints)
        {
            var start = new List<Vector3>();
            foreach (string j in joints.Split(' ')) { var c = j.Split(','); start.Add(new Vector3(P(c[0]), P(c[1]), P(c[2]))); }
            float worst = 0f;
            for (int seed = 0; seed < 24; seed++)
            {
                var rng = Rng.For(seed, "fall", 0);
                float side = (seed & 1) == 0 ? 1f : -1f;
                var t = Tumble.Beast(start.ToArray(), -Vector3.UnitY, 3, Hind, Fore, girth, mass);
                t.Throw(new Vector3(0f, 0f, run));
                for (int i = 0; i < start.Count; i++) t.Throw(i, new Vector3(rng.Range(-0.25f, 0.25f), 0f, rng.Range(-0.25f, 0.25f)));
                t.Hit(new Vector3(0f, girth * 5f, 0f), new Vector3(side * 2f, 0f, 0f), girth * 3.5f);
                Drop(t, new Slope(0f), name + seed);
                var middle = (t[0] + t[1] + t[2] + t[3]) / 4f;
                string how = $"{name}, раз {seed}: туша на {middle.Y:0.00} м, наклон боков {Vector3.Normalize(t[1] - t[0]).Y:0.00}, хребет {Vector3.Normalize(t[2] + t[3] - t[0] - t[1]).Y:0.00}, за {t.Time:0.0} с, проехал {middle.Z:0.0} м";
                worst = MathF.Max(worst, t.Time);
                Assert.IsTrue(t.Rest, how);
                if (seed == 23) TestContext.WriteLine($"{name}: дольше всего {worst:0.0} с");
                Assert.That(middle.Y, Is.LessThan(girth * 1.9f), how);
                var keel = t[t.Count - 1] - (t[2] + t[3]) / 2f;
                var belly = Vector3.Normalize(Vector3.Cross(t[1] - t[0], t[2] + t[3] - t[0] - t[1]));
                if (Vector3.Dot(belly, keel) < 0f) belly = -belly;
                Assert.That(belly.Y, Is.LessThan(0.72f), "не брюхом кверху: " + how);
                Assert.That(MathF.Abs(Vector3.Normalize(t[2] + t[3] - t[0] - t[1]).Y), Is.LessThan(0.35f), how);
            }
        }
        static float P(string s) => float.Parse(s, CultureInfo.InvariantCulture);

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
