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
            g.S.Sky.Begin(night, night < 10 ? 1 : 3);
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
        public void DragonIsRareComesLaterAndRestsBetweenVisits()
        {
            for (int day = 1; day < Skies.FromDay; day++) Assert.AreEqual(0f, Skies.Chance(day, 0), $"день {day}");
            float before = 0f;
            for (int day = Skies.FromDay; day < 60; day++) { float now = Skies.Chance(day, 0); Assert.GreaterOrEqual(now, before); Assert.That(now, Is.InRange(0.01f, 0.34f)); before = now; }
            for (int rest = 0; rest < Skies.RestDays; rest++) Assert.AreEqual(0f, Skies.Chance(30 + rest, 30));
            // По ста зёрнам: первый прилёт не раньше срока и у большинства — за три недели, прилетает всегда один.
            var first = new List<int>(); int visits = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                var g = new HeadlessGame(TestMap.Fresh(), seed) { Bot = null };
                g.Heart(g.Map.Camps[0].Position);
                g.S.Sky.RestoreGreat(Skies.GreatDay, true, 1, false, 0); // древний прилетает по расписанию, он проверяется отдельно
                int when = 0;
                for (int day = 1; day <= 40; day++)
                {
                    g.S.Cycle.Restore(DayPhase.Night, day, 0f);
                    bool due = g.S.Sky.Tonight;
                    g.S.Sky.Begin(day);
                    Assert.AreEqual(due ? 1 : 0, g.S.Sky.Due);
                    if (!due) continue;
                    visits++;
                    if (when == 0) when = day;
                }
                if (when > 0) first.Add(when);
            }
            TestContext.WriteLine($"прилетал у {first.Count} из 100, первый раз в среднем на {first.Average():0.0} день, за 40 дней {visits / 100f:0.0} раза");
            Assert.GreaterOrEqual(first.Min(), Skies.FromDay);
            Assert.That(first.Count, Is.GreaterThan(90));
            Assert.That(visits / 100f, Is.InRange(3f, 7f));
        }

        [Test]
        public void FallenDragonLeavesItsHeartAndFiveThingsAreMadeOfIt()
        {
            var g = Yard();
            var made = new[] { ItemId.DragonPotion, ItemId.GuardElixir, ItemId.LifePotion, ItemId.FireSword, ItemId.DragonArmor };
            foreach (var item in made)
            {
                var r = Recipe.All.Single(x => x.Result.Item == item);
                Assert.AreEqual(1, r.Cost.Parts.Single(p => p.Item == ItemId.DragonHeart).Count, item + ": одно сердце");
                Assert.GreaterOrEqual(r.Cost.Parts.Length, 3, item + ": нужны и другие припасы");
            }
            Night(g, 11);
            Fly(g, 60f, () => g.S.Sky.Dragons.Any(d => d.Alive));
            var beast = g.S.Sky.Dragons[0];
            g.S.Sky.Strike(beast, 1e5f, g.S.Hero.Position);
            Fly(g, 40f, () => g.S.Piles.Any(p => p.Items.Any(i => i.Item == ItemId.DragonHeart)));
            Assert.AreEqual(1, g.S.Piles.Sum(p => p.Items.Where(i => i.Item == ItemId.DragonHeart).Sum(i => i.Count)));
        }

        [Test]
        public void DragonGearAndPotionsReallyWork()
        {
            var g = Yard();
            var s = g.S;
            float plain = s.Might, open = s.Ward;
            s.Bag.Add(ItemId.DragonPotion, 1); s.Bag.Add(ItemId.GuardElixir, 1); s.Bag.Add(ItemId.LifePotion, 1);
            Assert.IsTrue(s.Use(ItemId.DragonPotion, out string why), why);
            Assert.AreEqual(plain * 2.2f, s.Might, 0.01f);
            Assert.IsTrue(s.Use(ItemId.GuardElixir, out why), why);
            Assert.That(s.Ward, Is.GreaterThan(0.6f).And.GreaterThan(open));
            s.Hero.Hurt(70f); s.Hero.Stamina = 5f;
            Assert.IsTrue(s.Use(ItemId.LifePotion, out why), why);
            Assert.AreEqual(100f, s.Hero.Health, 0.01f); Assert.AreEqual(100f, s.Hero.Stamina, 0.01f);
            s.Hero.Hurt(30f);
            for (int i = 0; i < 40; i++) s.Hero.Tick(0.1f);
            Assert.That(s.Hero.Health, Is.InRange(80f, 84f), "и ещё минуту затягивает раны");
            for (int i = 0; i < 1300; i++) s.Hero.Tick(0.1f);
            Assert.AreEqual(plain, s.Might, 0.01f, "сила кончилась"); Assert.AreEqual(open, s.Ward, 0.01f);
            s.Bag.Add(ItemId.FireSword, 1); s.Bag.Add(ItemId.DragonArmor, 1);
            Assert.That(s.Might, Is.GreaterThan(2f)); Assert.AreEqual(0.5f, s.Ward, 0.01f); Assert.AreEqual(0.2f, Gear.Flame(s.Bag), 0.01f);
            var e = Raise(g, s.Hero.Position + new Vec2(1.2f, 0f), ZombieType.Armored);
            s.HeroStrike(e, 5f, s.Hero.Position);
            Assert.Greater(e.Burning, 0f, "огненный меч поджигает");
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
            int hits = 0, crashed = 0, raged = 0, kills = g.S.Kills, piles = g.S.Piles.Count;
            g.S.Sky.Wounded += (_, r, _) => hits++;
            g.S.Sky.Crashed += _ => crashed++;
            g.S.Sky.Enraged += _ => raged++;
            g.S.ArmoryObstructed = (a, b, c, d) => false;
            g.S.Hero.Tool = ItemId.Bow;
            g.S.Bag.Add(ItemId.Bow, 1);
            float t = 0f, reload = 0f;
            int shots = 0;
            for (; t < 330f && crashed == 0; t += Dt)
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
            Assert.AreEqual(1, raged, "раненный наполовину, звереет один раз");
            Assert.That(t, Is.GreaterThan(100f), "из одного лука его не сбить за минуту");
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
            Assert.That(t, Is.InRange(120f, 200f), "сам он улетает, но не сразу");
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
            for (int night = 1; night <= 6; night++)
                Assert.IsFalse(WaveTable.Compose(night, 4).Any(t => t == ZombieType.Troll || t == ZombieType.Ogre), $"ночь {night}");
            var last = WaveTable.Compose(new Raid(WaveTable.Goal, RaidKind.Kings, Raid.Usual(WaveTable.Goal).Strength * 1.5f), 4);
            Assert.That(last.Count(t => t == ZombieType.Troll), Is.InRange(1, 5));
            Assert.That(last.Count(t => t == ZombieType.Ogre), Is.InRange(1, 5));
            Assert.AreEqual(ZombieType.King, last[last.Count - 1]);
            Assert.That(last.Count, Is.InRange(12, 60));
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
