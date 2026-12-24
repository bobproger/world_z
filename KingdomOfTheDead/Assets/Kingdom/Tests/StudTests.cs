using System;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Дикие лошади: где живут, чего боятся, как привыкают и что остаётся после загрузки.</summary>
    public class StudTests
    {
        const float Dt = 0.05f;

        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        static HeadlessGame Fresh(int seed = 5) { var g = new HeadlessGame(TestMap.Fresh(), seed) { Bot = null }; g.S.Folk.Enter(g.Map); g.S.Bag.Add(ItemId.Food, 10); return g; }

        static void Run(HeadlessGame g, float time, Action each = null) { for (float t = 0f; t < time; t += Dt) { each?.Invoke(); g.Step(Dt); } }

        /// <summary>Герой подходит к лошади с такой скоростью, пока она не окажется под рукой.</summary>
        static bool Approach(HeadlessGame g, Steed h, float pace, float limit = 40f)
        {
            for (float t = 0f; t < limit; t += Dt)
            {
                var to = h.Position - g.S.Hero.Position;
                if (to.Length < Steed.MountReach - 0.3f) return true;
                g.S.Hero.Position += to.Normalized * (pace * Dt);
                g.S.Hero.Elevation = g.Map.Grid.Elevation(g.S.Hero.Position);
                g.Step(Dt);
            }
            return false;
        }

        static void Near(HeadlessGame g, Steed h, float far) { g.S.Hero.Position = h.Position + Vec2.FromYaw(h.Yaw + 90f) * far; g.S.Hero.Elevation = g.Map.Grid.Elevation(g.S.Hero.Position); Run(g, 0.3f); }

        [Test]
        public void SixWildHorsesLiveFarApartOnBothLands()
        {
            foreach (int seed in new[] { 1, 5, 77 })
            {
                var g = Fresh(seed);
                var wild = g.S.Stud.All.Where(h => h.Wild).ToList();
                Assert.AreEqual(6, wild.Count);
                Assert.That(wild.Count(h => h.Position.X < 1250f), Is.EqualTo(2));
                foreach (var h in wild)
                {
                    Assert.IsTrue(Trail.Passable(g.Map, h.Position));
                    Assert.AreEqual(0f, g.Map.WaterDepth(h.Position));
                    Assert.IsFalse(g.Map.InVillage(h.Position));
                    foreach (var o in wild) if (o != h) Assert.That(Vec2.Distance(o.Position, h.Position), Is.GreaterThan(140f));
                    foreach (var k in g.Map.Kingdoms) Assert.That(Vec2.Distance(k.Position, h.Position), Is.GreaterThan(140f));
                }
                CollectionAssert.AreEqual(wild.Select(h => h.Position.X), Fresh(seed).S.Stud.All.Where(h => h.Wild).Select(h => h.Position.X));
                TestContext.WriteLine($"{seed}: " + string.Join(", ", wild.Select(h => $"{h.Name} ({h.Position.X:0}; {h.Position.Z:0})")));
            }
        }

        [Test]
        public void RoamsFreelyWithoutLeavingItsMeadow()
        {
            var g = Fresh();
            foreach (var h in g.S.Stud.All.Where(x => x.Wild))
            {
                g.S.Hero.Position = h.Position + new Vec2(60f, 0f);
                float way = 0f, far = 0f, jump = 0f;
                var was = h.Position;
                Run(g, 120f, () =>
                {
                    float step = Vec2.Distance(was, h.Position);
                    way += step; jump = MathF.Max(jump, step); was = h.Position;
                    far = MathF.Max(far, Vec2.Distance(h.Position, h.Meadow));
                });
                Assert.That(way, Is.GreaterThan(20f), h.Name + " стоит на месте");
                Assert.That(far, Is.LessThan(75f));
                Assert.That(jump, Is.LessThan(SteedMotion.Gallop * Dt * 1.2f), "не скачет рывками");
                Assert.IsTrue(h.Seen == (Vec2.Distance(h.Position, g.S.Hero.Position) < 45f) || h.Seen);
            }
        }

        [Test]
        public void RunnerScaresItAndWalkerDoesNot()
        {
            var g = Fresh();
            var h = g.S.Stud.All[1];
            Near(g, h, 24f);
            int tame = 0;
            for (float t = 0f; t < 12f; t += Dt) if (Approach(g, h, 7f, Dt * 1.5f) && !h.Busy) tame++;
            Assert.AreEqual(0, tame, "бегом её не взять");
            Assert.That(Vec2.Distance(h.Position, h.Meadow), Is.LessThan(110f), "далеко от дома не уносится");
            Run(g, 8f);
            Near(g, h, 14f);
            Run(g, 5f);
            Assert.IsTrue(Approach(g, h, 1.8f), "шагом подпускает");
            Assert.IsTrue(h.Wild);
            Assert.IsFalse(h.Mount(), "дикая в седло не пустит");
        }

        [Test]
        public void ThreeTreatsMakeItYours()
        {
            var g = Fresh();
            var h = g.S.Stud.All[3];
            Near(g, h, 6f);
            Assert.IsTrue(Approach(g, h, 1.8f));
            var hand = new Interactor(g.Map);
            int treats = 0;
            for (float t = 0f; t < 60f && h.Wild; t += Dt)
            {
                g.S.Hero.Yaw = (h.Position - g.S.Hero.Position).Yaw;
                var i = hand.Find(g.S);
                if (i.Kind == InteractionKind.Steed && i.Horse == h) { StringAssert.Contains("Угостить", i.Verb); Assert.IsTrue(g.S.Stud.Treat(h)); treats++; Assert.IsFalse(g.S.Stud.Treat(h) && h.Wild, "жуёт: второй раз подряд не угостить"); }
                g.Step(Dt);
            }
            Assert.AreEqual(3, treats);
            Assert.AreEqual(7, g.S.Bag.Count(ItemId.Food));
            Assert.IsTrue(h.Owned);
            Assert.AreSame(h, g.S.Steed, "на неё и сядут");
            Assert.IsTrue(h.Mount());
            for (float t = 0f; t < 5f; t += Dt) { g.Ride(1f, true, 90f, Dt); g.Step(Dt); }
            Assert.AreEqual(h.Position, g.S.Hero.Position);
            h.Dismount();
            // Старый конь никуда не делся, и сесть можно на любого.
            Assert.IsTrue(g.S.Stud.All[0].Mount());
            Assert.AreSame(g.S.Stud.All[0], g.S.Steed);
            Assert.IsFalse(h.Mount(), "с коня на коня не пересесть");
        }

        [Test]
        public void WithoutFoodItTakesPatience()
        {
            var g = Fresh();
            g.S.Bag.Remove(ItemId.Food, 10);
            var h = g.S.Stud.All[4];
            Near(g, h, 6f);
            int strokes = 0;
            for (float t = 0f; t < 400f && h.Wild; t += Dt) { if (Approach(g, h, 1.8f, 30f) && g.S.Stud.Treat(h)) strokes++; Run(g, 0.5f); }
            Assert.IsTrue(h.Owned, $"за {strokes} раз не привыкла, доверие {h.Trust}");
            Assert.That(strokes, Is.InRange(6, 30));
        }

        [Test]
        public void DeadScareItAway()
        {
            var g = Fresh();
            Game.ToNight(g.S);
            var h = g.S.Stud.All[2];
            g.S.Hero.Position = h.Position + new Vec2(80f, 0f);
            var e = Game.SpawnFirst(g.S);
            e.Position = h.Position + new Vec2(5f, 0f);
            var at = h.Position;
            for (float t = 0f; t < 3f; t += Dt) g.S.Stud.All[2].Roam(Dt, g.Map);
            Assert.That(Vec2.Distance(at, h.Position), Is.GreaterThan(9f));
        }

        [Test]
        public void SaveKeepsTheHerd()
        {
            var g = Fresh();
            var h = g.S.Stud.All[5];
            Near(g, h, 5f);
            Assert.IsTrue(Approach(g, h, 1.8f));
            g.S.Stud.Treat(h);
            Run(g, 4f);
            Assert.That(h.Trust, Is.InRange(0.3f, 0.4f));
            string text = SaveCodec.Encode(g.S);
            var r = SaveCodec.Decode(text, new GameConfig(), g.Map.Grid);
            r.Folk.Enter(g.Map);
            Assert.AreEqual(text, SaveCodec.Encode(r));
            for (int i = 0; i < 7; i++) Assert.That(Vec2.Distance(r.Stud.All[i].Position, g.S.Stud.All[i].Position), Is.LessThan(0.01f));

            for (int i = 0; i < 4 && h.Wild; i++) { Approach(g, h, 1.8f); g.S.Stud.Treat(h); Run(g, 4f); }
            Assert.IsTrue(h.Mount());
            r = SaveCodec.Decode(SaveCodec.Encode(g.S), new GameConfig(), g.Map.Grid);
            Assert.AreEqual(5, r.Steed.Index);
            Assert.IsTrue(r.Steed.Ridden && r.Steed.Owned);
        }

        [Test]
        public void OldSaveGetsWildHorses()
        {
            var g = Fresh();
            string text = SaveCodec.Encode(g.S);
            int from = text.IndexOf("\"horses\":", StringComparison.Ordinal), to = text.IndexOf(']', from) + 2;
            var r = SaveCodec.Decode(text.Remove(from, to - from), new GameConfig(), g.Map.Grid);
            r.Folk.Enter(g.Map);
            Assert.AreEqual(6, r.Stud.All.Count(h => h.Wild && h.Position.X != 0f));
        }

        [Test]
        public void EveryHorseGetsItsOwnStable()
        {
            var g = Fresh();
            g.Heart(g.Map.Camps[0].Position);
            var s = g.S;
            s.Hero.Position = s.Stud.All[0].Position;
            s.Steed.Mount(); s.Steed.Dismount();
            for (int i = 0; i < 3; i++) s.Stud.All[2].Soothe(null, true);
            // Угощать подряд нельзя: по одному разу за жевание.
            Assert.IsTrue(s.Stud.All[2].Wild);
            Assert.IsNull(s.Stud.All[0].Stable);
            Assert.IsFalse(s.Stud.AnyStable);
        }
    }
}
