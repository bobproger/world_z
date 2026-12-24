using System;
using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class DifficultyProgressionTests
    {
        [Test]
        public void PreparationIsTwelveMinutesAndLegacyDayKeepsProgress()
        {
            var map = TestMap.Shared;
            var old = Game.New(17, new GameConfig { DayLength = 600f });
            old.Cycle.Restore(DayPhase.Day, 4, 300f);
            var restored = SaveCodec.Decode(SaveCodec.Encode(old), new GameConfig(), map.Grid);
            Assert.AreEqual(4, restored.Cycle.Day);
            Assert.That(restored.Cycle.PhaseTime, Is.EqualTo(360f).Within(0.01f));
            Assert.That(restored.Cycle.TimeToNight, Is.EqualTo(360f).Within(0.01f));
            Assert.That(restored.Cycle.SunProgress, Is.EqualTo(0.5f).Within(0.001f));
        }

        [Test]
        public void EarlyNightsKeepSpacingAndLaterGroupsHaveBreathingRoom()
        {
            for (int night = 1; night <= 2; night++)
                for (int i = 1; i < 40; i++)
                    Assert.AreEqual(WaveTable.SpawnInterval(night), WaveTable.PulseInterval(night, i));
            for (int night = 3; night <= 12; night++)
            {
                int size = WaveTable.PulseSize(night);
                Assert.That(size, Is.InRange(3, 6));
                Assert.That(WaveTable.PulseInterval(night, 1), Is.InRange(0.65f, 1.1f));
                Assert.That(WaveTable.PulseInterval(night, size), Is.GreaterThan(3.9f));
                Assert.That(WaveTable.PulseInterval(night, size + 1), Is.LessThan(1.1f));
            }
        }

        [Test]
        public void FrontsAlternateButWithinEachGroupRemainCoherent()
        {
            for (int n = 1; n <= 12; n++)
            {
                int size = WaveTable.PulseSize(n);
                int fronts = WaveTable.Fronts(n);
                Assert.That(fronts, Is.GreaterThanOrEqualTo(3));
                float a = WaveTable.FrontYaw(77, n, 1);
                for (int i = 1; i <= size; i++) Assert.AreEqual(a, WaveTable.FrontYaw(77, n, i));
                Assert.That(Math.Abs(Angles.Delta(a, WaveTable.FrontYaw(77, n, size + 1))), Is.EqualTo(360f / fronts).Within(0.01f));
                Assert.That(Math.Abs(Angles.Delta(a, WaveTable.FrontYaw(77, n, fronts * size + 1))), Is.LessThan(0.01f));
                Assert.That(Math.Abs(Angles.Delta(a, WaveTable.FrontYaw(78, n, 1))), Is.GreaterThan(0.01f));
            }
        }

        [Test]
        public void WaveCapHoldsAndReloadContinuesExactSequence()
        {
            const int seed = 107;
            var night = new Raid(24, RaidKind.Kings, 260f);
            var queue = WaveTable.Compose(night, seed);
            var w = new WaveDirector { MaxAlive = 100 }; // even an invalid larger setting must not stress Android
            w.Begin(night, seed);
            for (int i = 0; i < WaveDirector.ActiveLimit; i++)
            {
                Assert.IsTrue(w.TryNext(10f, out var type));
                Assert.AreEqual(queue[i], type);
            }
            Assert.IsFalse(w.TryNext(30f, out _));
            Assert.AreEqual(WaveDirector.ActiveLimit, w.Alive);
            int spawned = w.Spawned, killed = w.Killed;
            for (int i = 0; i < 6; i++) w.OnKilled();
            var resumed = new WaveDirector();
            resumed.Restore(night, seed, spawned, killed + 6);
            Assert.AreEqual(w.Spawned, resumed.Spawned);
            Assert.AreEqual(w.Killed, resumed.Killed);
            while (resumed.Spawned < resumed.Total)
            {
                int next = resumed.Spawned;
                if (queue[next] == ZombieType.King && resumed.Alive > 0)
                {
                    Assert.IsFalse(resumed.TryNext(10f, out _), "король ждёт конца предыдущей группы");
                    while (resumed.Alive > 0) resumed.OnKilled();
                    Assert.IsFalse(resumed.TryNext(1f, out _), "пауза перед боссом");
                }
                Assert.IsTrue(resumed.TryNext(10f, out var type));
                Assert.AreEqual(queue[next], type);
                Assert.That(resumed.Alive, Is.LessThanOrEqualTo(WaveDirector.ActiveLimit));
                resumed.OnKilled();
            }
            while (resumed.Alive > 0) resumed.OnKilled();
            Assert.IsTrue(resumed.Cleared);
        }

        [TestCase(ZombieType.Mutant)]
        [TestCase(ZombieType.King)]
        public void SiegeTypesAttackHeartRatherThanFollowDistantBait(ZombieType type)
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var heart = Game.Heart(s, map);
            Assert.NotNull(heart);
            var self = heart.Position + new Vec2(0, 10);
            var senses = new ZombieSenses
            {
                Self = self, Hero = self + new Vec2(7, 0), HeroAlive = true, Heart = heart,
                PathComplete = true, Yaw = 90f
            };
            var brain = new ZombieBrain(ZombieDef.Get(type), 2);
            brain.Tick(0.02f, senses);
            Assert.AreEqual(TargetKind.Heart, brain.Desired);
            senses.Hero = self + new Vec2(0.8f, 0);
            brain.Tick(0.02f, senses);
            Assert.AreEqual(TargetKind.Hero, brain.Desired);
            // Without a settlement, a siege type will still chase the only player.
            senses.Heart = null;
            senses.Hero = self + new Vec2(15f, 0);
            brain.Tick(0.02f, senses);
            Assert.AreEqual(TargetKind.Hero, brain.Desired);
            // Ranged distance is not a protection against normal and fast threats.
            senses.Heart = heart;
            senses.Hero = self + new Vec2(5f, 0);
            foreach (var t in new[] { ZombieType.Ordinary, ZombieType.Fast })
            {
                var chaser = new ZombieBrain(ZombieDef.Get(t), 3);
                chaser.Tick(0.02f, senses);
                Assert.AreEqual(TargetKind.Hero, chaser.Desired);
            }
        }

        [Test]
        public void AdvancedTowerRecognizesSiegeThreatAndFiresMoreOften()
        {
            float regular = WaveTable.TowerPriority(100f, ZombieType.Ordinary, 3);
            Assert.That(WaveTable.TowerPriority(225f, ZombieType.Mutant, 3), Is.LessThan(regular));
            Assert.That(WaveTable.TowerPriority(225f, ZombieType.Mutant, 1), Is.GreaterThan(WaveTable.TowerPriority(100f, ZombieType.Ordinary, 1)));
            Assert.AreEqual(2.4f, WaveTable.TowerInterval(2.4f, 1));
            Assert.That(WaveTable.TowerInterval(2.4f, 3), Is.LessThan(1.8f));
        }

        [Test]
        public void RecoveryRewardsRestAndConsumablesRatherThanRunning()
        {
            var hero = new HeroState();
            Assert.AreEqual(60f, hero.Hurt(60f));
            Assert.IsFalse(hero.CanRest);
            for (int i = 0; i < 50; i++) hero.Tick(0.1f);
            Assert.IsFalse(hero.CanRest);
            for (int i = 0; i < 20; i++) hero.Tick(0.1f);
            Assert.IsTrue(hero.CanRest);
            Assert.AreEqual(40f, hero.Health);
            for (int i = 0; i < 100; i++) hero.Tick(0.1f);
            Assert.AreEqual(40f, hero.Health);
            for (int i = 0; i < 100; i++) hero.Tick(0.1f);
            Assert.That(hero.Health, Is.InRange(44.5f, 45.8f));
            hero.Heal(22f);
            Assert.That(hero.Health, Is.GreaterThan(66f), "еда по-прежнему сразу помогает");
        }
    }
}
