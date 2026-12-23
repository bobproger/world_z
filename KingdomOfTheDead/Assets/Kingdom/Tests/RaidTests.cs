using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Ночной набег: откуда идут мертвецы, кого выбирают и как люди на это отвечают.</summary>
    public class RaidTests
    {
        const float Dt = 0.1f;

        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        static HeadlessGame Yard(int seed = 5)
        {
            var g = new HeadlessGame(TestMap.Fresh(), seed) { Bot = null };
            g.S.Folk.Enter(g.Map);
            g.Heart(g.Map.Camps[0].Position);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(2.6f, 0f);
            return g;
        }

        static float Run(HeadlessGame g, float limit, Func<bool> done = null)
        {
            float t = 0f;
            for (; t < limit && (done == null || !done()); t += Dt) g.Step(Dt);
            return t;
        }

        static Enemy Raise(HeadlessGame g, Vec2 at, ZombieType type = ZombieType.Ordinary, float health = 0f)
        {
            var def = ZombieDef.Get(type);
            int id = 9000 + g.S.Enemies.Count;
            var e = new Enemy { Id = id, Def = def, Health = health > 0f ? health : def.Health, Position = at, Elevation = g.Map.Elevation(at), Brain = new ZombieBrain(def, (ulong)id) };
            g.S.Enemies.Add(e);
            return e;
        }

        /// <summary>Свободная точка на таком расстоянии от сердца.</summary>
        static Vec2 Away(HeadlessGame g, float far, float yaw)
        {
            for (int i = 0; i < 36; i++)
            {
                var p = g.S.Heart.Position + Vec2.FromYaw(yaw + (i % 2 == 0 ? 1 : -1) * i * 5f) * far;
                if (g.Map.Grid.IsRoute(p) && !g.Map.Grid.NearWater(p)) return p;
            }
            throw new Exception("нет места");
        }

        static Building Stand(HeadlessGame g, BuildingType type, Vec2 at, float yaw = 0f)
        {
            var b = new Building(5000 + g.S.Buildings.Count, BuildingDef.Get(type), at, g.Map.Elevation(at), yaw);
            g.S.Buildings.Add(b);
            return b;
        }

        static Villager Settle(HeadlessGame g, int id, Job job, Vec2 at)
        {
            var v = g.S.Folk.Admit(id);
            v.Stage = VillagerStage.Settled;
            v.Job = job;
            v.Position = at;
            v.Elevation = g.Map.Elevation(at);
            return v;
        }

        [Test]
        public void EveryNightComesFromSeveralSides()
        {
            var g = Yard();
            var center = g.S.Heart.Position;
            for (int night = 1; night <= 10; night++)
            {
                var sides = new List<float>();
                int count = Math.Min(12, WaveTable.Compose(night, g.S.Seed).Count);
                for (int i = 1; i <= count; i++)
                {
                    Vec2 p; int retry = 0;
                    while (!SpawnPlanner.TryPick(g.S.Seed, night, i, retry, center, center, g.Map.Grid, g.S.Buildings, out p)) Assert.That(++retry, Is.LessThan(12));
                    Assert.IsTrue(g.Map.Grid.IsRoute(p) && !g.Map.Grid.NearWater(p));
                    float yaw = (p - center).Yaw;
                    if (sides.All(s => MathF.Abs(Angles.Delta(s, yaw)) > 55f)) sides.Add(yaw);
                }
                Assert.That(sides.Count, Is.GreaterThanOrEqualTo(3), $"ночь {night}: сторон {sides.Count}");
            }
        }

        [Test]
        public void WoundedFromAfarHeGoesForTheShooterAndThenForgets()
        {
            var g = Yard();
            var e = Raise(g, Away(g, 24f, 40f), health: 5000f);
            g.S.Hero.Position = e.Position + (e.Position - g.S.Heart.Position).Normalized * 20f;
            Run(g, 1f);
            Assert.AreEqual(TargetKind.Heart, e.Brain.Desired, "героя за двадцать метров не замечает");
            g.S.HeroStrike(e, 5f, g.S.Hero.Position);
            Run(g, 3f);
            Assert.AreEqual(TargetKind.Hero, e.Brain.Desired, "ранили — идёт к обидчику");
            // Обидчик ушёл: память кончается, мертвец возвращается к сердцу.
            g.S.Hero.Position = e.Position + (e.Position - g.S.Heart.Position).Normalized * 40f;
            Run(g, Grudge.Memory + 3f);
            Assert.AreEqual(TargetKind.Heart, e.Brain.Desired);
        }

        [Test]
        public void ShotFromTowerSomeAttackTheTowerButNotAll()
        {
            var g = Yard();
            var at = Away(g, 13f, 90f);
            var tower = Stand(g, BuildingType.Tower, at);
            g.S.Hero.Position = g.S.Heart.Position - (at - g.S.Heart.Position).Normalized * 25f;
            var crowd = new List<Enemy>();
            for (int i = 0; i < 9; i++) crowd.Add(Raise(g, at + Vec2.FromYaw(90f + i * 12f) * 7f, health: 5000f));
            Run(g, 0.3f);
            foreach (var e in crowd) g.S.StrikeEnemy(e, 5f, tower.Position, tower);
            Run(g, 0.5f);
            int angry = crowd.Count(e => e.Brain.Nest == tower);
            Assert.That(angry, Is.InRange(1, Grudge.Crew));
            Assert.That(crowd.Count(e => e.Brain.Desired == TargetKind.Heart), Is.GreaterThanOrEqualTo(9 - Grudge.Crew));
            float whole = tower.Health;
            // Стрелы летят раз в пять секунд: чаще мертвец только вздрагивал бы.
            for (int k = 0; k < 5; k++) { Run(g, 5f); foreach (var e in crowd) if (e.Brain.Nest == tower) g.S.StrikeEnemy(e, 1f, tower.Position, tower); }
            Assert.That(tower.Health, Is.LessThan(whole), "дошли и бьют башню");
        }

        [Test]
        public void BetweenTwoPeopleHeDoesNotJitter()
        {
            var brain = new ZombieBrain(ZombieDef.Get(ZombieType.Ordinary), 3);
            var g = Yard();
            var v = Settle(g, 1, Job.None, g.S.Heart.Position + new Vec2(5f, 0f));
            int turns = 0;
            var was = TargetKind.None;
            for (int i = 0; i < 300; i++)
            {
                // Герой и житель поочерёдно оказываются чуть ближе.
                float swing = i % 6 < 3 ? 1f : -1f;
                v.Position = new Vec2(5f - swing, 0f);
                brain.Tick(Dt, new ZombieSenses { Self = default, Hero = new Vec2(-5f - swing, 0f), HeroAlive = true, Heart = g.S.Heart, Prey = v, PathComplete = true });
                if (brain.Desired != was) { turns++; was = brain.Desired; }
            }
            Assert.That(turns, Is.LessThanOrEqualTo(13), $"за 30 с сменил цель {turns} раз");
        }

        [Test]
        public void LongWayRoundIsWorseThanBreakingTheWallTogether()
        {
            var g = Yard();
            var heart = g.S.Heart.Position;
            var wall = Stand(g, BuildingType.Palisade, heart + new Vec2(0f, 8f));
            var lone = Raise(g, heart + new Vec2(0f, 10f));
            Assert.IsNull(WeakSpot.Shortcut(lone, heart, 14f, g.S, null), "обойти недалеко");
            Assert.IsNull(WeakSpot.Shortcut(lone, heart, 45f, g.S, null), "одному ломать дольше, чем обойти");
            for (int i = 0; i < 3; i++) Raise(g, heart + new Vec2(i - 1f, 11f));
            Assert.AreSame(wall, WeakSpot.Shortcut(lone, heart, 45f, g.S, null), "вместе быстрее проломить");
            Assert.AreSame(wall, WeakSpot.Shortcut(Raise(g, heart + new Vec2(0f, 9.5f), ZombieType.Mutant), heart, 45f, g.S, null));
        }

        [Test]
        public void LitCampfireSetsTheDeadOnFire()
        {
            foreach (bool lit in new[] { false, true })
            {
                var g = Yard();
                var fire = Stand(g, BuildingType.Campfire, Away(g, 12f, 0f));
                if (lit) fire.Burn = 60f;
                g.S.Hero.Position = g.S.Heart.Position - (fire.Position - g.S.Heart.Position);
                var e = Raise(g, fire.Position + new Vec2(fire.Footprint.HalfWidth + 0.4f, 0f), ZombieType.Fast);
                int flared = 0;
                g.S.Ignited += _ => flared++;
                Run(g, 0.2f);
                Assert.AreEqual(lit ? 1 : 0, flared);
                Run(g, 3f);
                if (lit) Assert.That(e.Health, Is.LessThan(e.Def.Health - 8f)); else Assert.AreEqual(e.Def.Health, e.Health);
                Assert.That(flared, Is.LessThanOrEqualTo(1), "горит, а не вспыхивает заново");
                Run(g, 8f, () => e.Burning <= 0f || !e.Alive);
                Assert.IsTrue(e.Burning <= 0f || !e.Alive, "потух, отойдя от костра");
            }
        }

        [Test]
        public void GuardDropsHisRoundAtOnce()
        {
            var g = Yard();
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(-30f, 0f);
            var guard = Settle(g, 1, Job.Guard, g.S.Heart.Position + new Vec2(4f, 0f));
            Run(g, 2f);
            Assert.IsInstanceOf<Stroll>(guard.Brain.Errand);
            var e = Raise(g, Away(g, 20f, 90f));
            float t = Run(g, 5f, () => guard.Brain.Errand is Fight);
            Assert.That(t, Is.LessThan(1.5f), "обход бросает сразу");
            Run(g, 60f, () => !e.Alive);
            Assert.IsFalse(e.Alive && e.Health >= e.Def.Health, "дошёл и бьётся");
        }

        [Test]
        public void CorneredVillagerHitsBackButOtherwiseRuns()
        {
            var g = Yard();
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(-40f, 0f);
            var v = Settle(g, 1, Job.Woodcutter, g.S.Heart.Position + new Vec2(9f, 0f));
            var one = Raise(g, v.Position + new Vec2(4f, 0f), health: 500f);
            Run(g, 0.6f);
            Assert.IsTrue(v.Brain.Errand is Flee || v.Brain.Errand is TakeShelter, v.Brain.Status);
            g.S.Enemies.Remove(one);
            Run(g, 8f);
            // Кольцо вокруг сердца и человека: бежать некуда.
            var around = new List<Enemy>();
            for (int i = 0; i < 16; i++) { around.Add(Raise(g, g.S.Heart.Position + Vec2.FromYaw(i * 22.5f) * 3.4f, health: 500f)); around.Add(Raise(g, g.S.Heart.Position + Vec2.FromYaw(i * 22.5f) * 8f, health: 500f)); }
            v.Position = around[1].Position + new Vec2(0.9f, 0f);
            Run(g, 0.3f);
            Assert.IsInstanceOf<Fight>(v.Brain.Errand, "загнали в угол — отбивается: " + v.Brain.Status);
            Run(g, 3f, () => around.Any(e => e.Health < 500f));
            Assert.IsTrue(around.Any(e => e.Health < 500f), v.Brain.Status);
        }
    }
}
