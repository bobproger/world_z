using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Враги поздних ночей: тролль, огр и драконы, которые не садятся.</summary>
    public class SkyTests
    {
        const float Dt = 0.05f;

        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        static HeadlessGame Yard(int seed = 5, int heart = 4)
        {
            var g = new HeadlessGame(TestMap.Fresh(), seed) { Bot = null };
            g.S.Folk.Enter(g.Map);
            g.Heart(g.Map.Camps[0].Position);
            g.S.Heart.SetLevel(heart, true);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(4f, 0f);
            g.S.Hero.Elevation = g.Map.Elevation(g.S.Hero.Position);
            return g;
        }

        /// <summary>Небо без мертвецов: ночь идёт, волна пуста.</summary>
        static void Night(HeadlessGame g, int night)
        {
            g.S.Cycle.Restore(DayPhase.Night, night, 0f);
            g.S.Wave.Restore(night, g.S.Seed, 1, 0);
            g.S.Sky.Begin(night);
        }

        static Enemy Raise(HeadlessGame g, Vec2 at, ZombieType type)
        {
            var def = ZombieDef.Get(type);
            var e = new Enemy { Id = 9000 + g.S.Enemies.Count, Def = def, Health = def.Health, Position = at, Elevation = g.Map.Elevation(at), Brain = new ZombieBrain(def, 3) };
            g.S.Enemies.Add(e);
            return e;
        }

        static float Fly(HeadlessGame g, float limit, Func<bool> done, Action every = null)
        {
            float t = 0f;
            for (; t < limit && !done(); t += Dt) { g.S.Sky.Tick(Dt); every?.Invoke(); }
            return t;
        }

        [Test]
        public void DragonsComeOneThreeFiveAndOnlyToAStrongHeart()
        {
            for (int night = 1; night < Skies.FromNight; night++) Assert.AreEqual(0, Skies.Count(night, 5), $"ночь {night}");
            Assert.AreEqual(1, Skies.Count(9, 3));
            Assert.AreEqual(2, Skies.Count(10, 3));
            Assert.AreEqual(3, Skies.Count(11, 5));
            Assert.AreEqual(5, Skies.Count(12, 5));
            Assert.AreEqual(5, Skies.Count(30, 5));
            for (int heart = 0; heart < Skies.HeartLevel; heart++) Assert.AreEqual(0, Skies.Count(12, heart), $"сердце {heart}");
        }

        [Test]
        public void DragonNeverTouchesTheGroundAndAttacksAgainAndAgain()
        {
            var g = Yard();
            Night(g, 11);
            float lowest = float.MaxValue, farthest = 0f, steepest = 0f;
            int swoops = 0, burns = 0;
            var last = new Dictionary<int, (Vec2 at, float yaw)>();
            g.S.Sky.Swooped += _ => swoops++;
            bool burning = false;
            // Герой неуязвим: здесь важно, как летают.
            Fly(g, 200f, () => false, () =>
            {
                g.S.Hero.Revive(100f);
                g.S.Heart.Health = g.S.Heart.MaxHealth;
                foreach (var d in g.S.Sky.Dragons)
                {
                    lowest = MathF.Min(lowest, d.Elevation - MathF.Max(0f, g.Map.Grid.Elevation(d.Position)));
                    if (last.TryGetValue(d.Id, out var was))
                    {
                        farthest = MathF.Max(farthest, Vec2.Distance(was.at, d.Position) / Dt);
                        steepest = MathF.Max(steepest, MathF.Abs(Angles.Delta(was.yaw, d.Yaw)) / Dt);
                    }
                    last[d.Id] = (d.Position, d.Yaw);
                }
                bool now = g.S.Sky.Dragons.Any(d => d.Burns);
                if (now && !burning) burns++;
                burning = now;
            });
            TestContext.WriteLine($"ниже всего {lowest:0.0} м, быстрее всего {farthest:0.0} м/с, поворот {steepest:0} °/с, заходов {swoops}, выдохов {burns}");
            Assert.That(g.S.Sky.Dragons.Count, Is.EqualTo(3));
            Assert.That(lowest, Is.GreaterThan(4.5f));
            Assert.That(farthest, Is.LessThan(14f));
            Assert.That(steepest, Is.LessThan(70f));
            Assert.That(burns, Is.InRange(6, 60));
        }

        [Test]
        public void FireBurnsInTheOpenButNotUnderARoof()
        {
            foreach (bool roof in new[] { false, true })
            {
                var g = Yard();
                var spot = g.S.Heart.Position + new Vec2(9f, 0f);
                g.S.Hero.Position = spot;
                if (roof) g.S.Buildings.Add(new Building(700, BuildingDef.Get(BuildingType.Hut), spot, g.Map.Elevation(spot), 0f));
                var d = Straight(g, spot);
                float before = g.S.Hero.Health;
                Fly(g, 14f, () => d.State == DragonState.Climb);
                float lost = before - g.S.Hero.Health;
                TestContext.WriteLine($"крыша {roof}: потерял {lost:0}");
                if (roof) Assert.AreEqual(0f, lost, 0.01f);
                else Assert.That(lost, Is.InRange(8f, 45f), "огонь ранит, но с одного захода не убивает");
            }
        }

        /// <summary>Дракон уже идёт прямо на эту точку.</summary>
        static Dragon Straight(HeadlessGame g, Vec2 mark, float from = 40f)
        {
            g.S.Cycle.Restore(DayPhase.Night, 9, 0f);
            g.S.Wave.Restore(9, g.S.Seed, 1, 0);
            var at = mark + new Vec2(from, 0f);
            g.S.Sky.Restore(50, at, g.Map.Elevation(mark) + 14f, (mark - at).Yaw, Dragon.MaxHealth);
            var d = g.S.Sky.Get(50);
            d.Mark = mark;
            d.Enter(DragonState.Dive);
            return d;
        }

        [Test]
        public void FireHurtsHousesPeopleAndTheDeadAlike()
        {
            var g = Yard();
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(-40f, 0f);
            var mark = g.S.Heart.Position + new Vec2(10f, 0f);
            var wall = new Building(701, BuildingDef.Get(BuildingType.Palisade), mark, g.Map.Elevation(mark), 0f);
            g.S.Buildings.Add(wall);
            var v = g.S.Folk.Admit(3);
            v.Stage = VillagerStage.Settled; v.Position = mark + new Vec2(1f, 0f);
            var e = Raise(g, mark + new Vec2(-1f, 0f), ZombieType.Ordinary);
            float wood = wall.Health, life = v.Health;
            var d = Straight(g, mark);
            Fly(g, 14f, () => d.State == DragonState.Climb);
            TestContext.WriteLine($"стена −{wood - wall.Health:0}, житель −{life - v.Health:0}, мертвец горит {e.Burning:0.0} с");
            Assert.That(wall.Health, Is.LessThan(wood));
            Assert.That(v.Health, Is.LessThan(life));
            Assert.That(e.Burning, Is.GreaterThan(0f));
        }

        [Test]
        public void ArrowsBringItDownAndItFalls()
        {
            var g = Yard();
            Night(g, 9);
            Fly(g, 90f, () => g.S.Sky.Dragons.Any(d => d.State == DragonState.Dive));
            var dragon = g.S.Sky.Dragons.Single();
            int hits = 0, crashed = 0, kills = g.S.Kills, piles = g.S.Piles.Count;
            g.S.Sky.Wounded += (_, r, _) => hits++;
            g.S.Sky.Crashed += _ => crashed++;
            g.S.ArmoryObstructed = (a, b, c, d) => false;
            g.S.Hero.Tool = ItemId.Bow;
            g.S.Bag.Add(ItemId.Bow, 1);
            float t = 0f, reload = 0f;
            int shots = 0;
            for (; t < 160f && crashed == 0; t += Dt)
            {
                g.S.Sky.Tick(Dt);
                g.S.Hero.Revive(100f);
                g.S.Heart.Health = g.S.Heart.MaxHealth;
                TickArrows(g.S, Dt);
                reload -= Dt;
                if (!dragon.Alive || reload > 0f) continue;
                var to = dragon.Position - g.S.Hero.Position;
                float pitch = MathF.Atan2(dragon.Elevation - g.S.Hero.Elevation - 1.2f, to.Length) * Angles.Rad2Deg;
                // Камера выше не поднимается.
                pitch = MathF.Min(pitch, 32f);
                if (!GameSession.AimsAt(g.S.Hero.Position, g.S.Hero.Elevation, to.Yaw, pitch, ArmoryRules.Range(ItemId.Bow), dragon)) continue;
                shots++;
                g.S.Loose(g.S.Hero.Position, g.S.Hero.Elevation + 1.2f, dragon, ArmoryRules.Damage(ItemId.Bow), g.S.Hero, ItemId.Bow);
                reload = 1.6f;
            }
            TestContext.WriteLine($"за {t:0} с: выстрелов {shots}, попаданий {hits}, упал {crashed}");
            Assert.AreEqual(1, crashed);
            Assert.That(hits, Is.GreaterThan(shots * 0.6f), "целиться должно быть можно");
            Assert.AreEqual(kills + 1, g.S.Kills);
            Assert.That(g.S.Piles.Count, Is.GreaterThan(piles));
            Assert.IsTrue(g.S.Sky.Quiet);
        }

        static void TickArrows(GameSession s, float dt) => typeof(GameSession).GetMethod("TickArmory", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(s, new object[] { dt });

        [Test]
        public void WithoutABowTheNightStillEnds()
        {
            var g = Yard();
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(-60f, 0f);
            Night(g, 11);
            g.S.Wave.OnKilled();
            while (!g.S.Wave.Cleared) { g.S.Wave.Restore(11, g.S.Seed, g.S.Wave.Total, g.S.Wave.Total); }
            float t = Fly(g, 400f, () => g.S.Sky.Quiet && g.S.Sky.Due == 0, () => g.S.Heart.Health = g.S.Heart.MaxHealth);
            TestContext.WriteLine($"улетели через {t:0} с");
            Assert.That(t, Is.LessThan(120f));
            Fly(g, 30f, () => g.S.Sky.Dragons.Count == 0);
            Assert.AreEqual(0, g.S.Sky.Dragons.Count);
        }

        [Test]
        public void BallistaShootsAtTheDragon()
        {
            var g = Yard();
            Night(g, 9);
            // Баллисты смотрят в четыре стороны: каждая бьёт только вперёд.
            for (int i = 0; i < 4; i++)
            {
                var at = g.S.Heart.Position + Vec2.FromYaw(i * 90f) * 7f;
                g.S.Buildings.Add(new Building(702 + i, BuildingDef.Get(BuildingType.Ballista), at, g.Map.Elevation(at), i * 90f + 180f));
            }
            int hits = 0;
            g.S.Sky.Wounded += (_, _, _) => hits++;
            for (float t = 0f; t < 150f && hits < 4; t += 0.1f) { g.Step(0.1f); g.S.Hero.Revive(100f); g.S.Heart.Health = g.S.Heart.MaxHealth; foreach (var b in g.S.Buildings) b.Health = b.MaxHealth; }
            Assert.That(hits, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void SaveKeepsTheSky()
        {
            var g = Yard();
            Night(g, 11);
            Fly(g, 60f, () => g.S.Sky.Dragons.Count == 2);
            var d = g.S.Sky.Dragons[0];
            d.Health = 200f;
            g.S.Wave.Restore(11, g.S.Seed, 0, 0);
            var copy = SaveCodec.Decode(SaveCodec.Encode(g.S), g.S.Config, g.Map.Grid);
            Assert.AreEqual(2, copy.Sky.Dragons.Count);
            Assert.AreEqual(g.S.Sky.Due, copy.Sky.Due);
            Assert.AreEqual(200f, copy.Sky.Get(d.Id).Health, 0.01f);
            Assert.That(Vec2.Distance(copy.Sky.Get(d.Id).Position, d.Position), Is.LessThan(0.01f));
        }

        // ---------------------------------------------------------------- великаны

        [Test]
        public void GiantsComeOnlyInTheLastNights()
        {
            for (int night = 1; night <= 7; night++)
                Assert.IsFalse(WaveTable.Compose(night, 4).Any(t => t == ZombieType.Troll || t == ZombieType.Ogre), $"ночь {night}");
            Assert.AreEqual(1, WaveTable.Compose(8, 4).Count(t => t == ZombieType.Troll));
            var last = WaveTable.Compose(WaveTable.Goal, 4);
            Assert.AreEqual(5, last.Count(t => t == ZombieType.Troll));
            Assert.AreEqual(4, last.Count(t => t == ZombieType.Ogre));
            Assert.AreEqual(ZombieType.King, last[last.Count - 1]);
            Assert.That(last.Count, Is.InRange(110, 135));
        }

        [Test]
        public void TrollMendsUnlessItBurns()
        {
            var g = Yard();
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(-60f, 0f);
            var troll = Raise(g, g.S.Heart.Position + new Vec2(40f, 0f), ZombieType.Troll);
            g.S.StrikeEnemy(troll, 200f, troll.Position + new Vec2(1f, 0f));
            float hurt = troll.Health;
            for (float t = 0f; t < 3f; t += 0.1f) g.S.Tick(0.1f);
            Assert.AreEqual(hurt, troll.Health, 0.01f, "сразу раны не затягиваются");
            for (float t = 0f; t < 6f; t += 0.1f) g.S.Tick(0.1f);
            Assert.That(troll.Health, Is.GreaterThan(hurt + 25f));
            float healed = troll.Health;
            g.S.Ignite(troll);
            for (float t = 0f; t < 3f; t += 0.1f) g.S.Tick(0.1f);
            Assert.That(troll.Health, Is.LessThan(healed), "огонь не даёт заживать");
        }

        [Test]
        public void OgreShakesEveryoneNearby()
        {
            var g = Yard();
            var ogre = Raise(g, g.S.Heart.Position + new Vec2(2.7f, 0f), ZombieType.Ogre);
            ogre.Yaw = (g.S.Heart.Position - ogre.Position).Yaw;
            var v = g.S.Folk.Admit(3);
            v.Stage = VillagerStage.Settled; v.Position = ogre.Position + new Vec2(-1.2f, 1.2f);
            g.S.Hero.Position = ogre.Position + new Vec2(-1.2f, -1.4f);
            float hero = g.S.Hero.Health, man = v.Health, heart = g.S.Heart.Health;
            int shaken = 0;
            g.S.Shaken += (_, _) => shaken++;
            var senses = new ZombieSenses { Self = ogre.Position, Yaw = ogre.Yaw, Heart = g.S.Heart, PathComplete = true };
            bool hit = false;
            for (float t = 0f; t < 4f && !hit; t += 0.05f)
                if (ogre.Brain.Tick(0.05f, senses).Contact) { g.S.ResolveEnemyContact(ogre); hit = true; }
            Assert.IsTrue(hit);
            Assert.That(g.S.Heart.Health, Is.LessThan(heart), "бил по сердцу");
            Assert.That(g.S.Hero.Health, Is.LessThan(hero));
            Assert.That(v.Health, Is.LessThan(man));
            Assert.AreEqual(1, shaken);
        }
    }
}
