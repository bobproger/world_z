using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class CombatTests
    {
        static List<(int window, float time)> Play(int attack, float dt)
        {
            var run = new HeroAttackRun();
            run.Start(attack);
            var hits = new List<(int, float)>();
            while (run.Active)
            {
                run.Tick(dt, out int w, out _);
                if (w >= 0) hits.Add((w, run.Time));
            }
            return hits;
        }

        [Test]
        public void DamageComesInContactPhaseAtAnyFrameRate()
        {
            for (int a = 0; a < HeroAttack.All.Length; a++)
                foreach (float dt in new[] { 1 / 120f, 1 / 60f, 1 / 30f, 1 / 15f, 0.2f })
                {
                    var hits = Play(a, dt);
                    var windows = HeroAttack.All[a].Windows;
                    Assert.AreEqual(windows.Length, hits.Count, $"удар {a + 1}, шаг {dt}");
                    for (int i = 0; i < hits.Count; i++)
                    {
                        Assert.AreEqual(i, hits[i].window);
                        Assert.That(hits[i].time, Is.GreaterThanOrEqualTo(windows[i].Start), "не раньше контакта");
                        Assert.That(hits[i].time, Is.LessThan(windows[i].End + dt), "не позже контакта больше чем на кадр");
                    }
                }
        }

        [Test]
        public void LungeRestoresTravelRemovedFromClip()
        {
            foreach (float dt in new[] { 1 / 60f, 0.1f })
            {
                var run = new HeroAttackRun(); run.Start(HeroAttack.LungeAttack);
                float sum = 0;
                while (run.Active) { run.Tick(dt, out _, out float step); Assert.That(step, Is.GreaterThanOrEqualTo(0)); sum += step; }
                Assert.That(sum, Is.EqualTo(0.57f).Within(1e-3));
            }
        }

        [Test]
        public void ComboUsesAllFourAttacks()
        {
            Assert.AreEqual(0, HeroAttack.Next(-1, false));
            Assert.AreEqual(1, HeroAttack.Next(0, false));
            Assert.AreEqual(2, HeroAttack.Next(1, false));
            Assert.AreEqual(0, HeroAttack.Next(2, false));
            Assert.AreEqual(3, HeroAttack.Next(0, true));
            var run = new HeroAttackRun(); run.Start(0);
            Assert.IsFalse(run.CanChain);
            run.Tick(0.3f, out _, out _); Assert.IsFalse(run.CanChain, "нельзя прервать удар до его завершения");
            run.Tick(0.3f, out _, out _); Assert.IsTrue(run.CanChain);
        }

        [Test]
        public void ShieldReactsToFourSides()
        {
            var hero = new Vec2(0, 0);
            Assert.AreEqual(ShieldSide.Front, Shield.SideOf(0, hero, new Vec2(0, 2)));
            Assert.AreEqual(ShieldSide.Right, Shield.SideOf(0, hero, new Vec2(2, 0)));
            Assert.AreEqual(ShieldSide.Left, Shield.SideOf(0, hero, new Vec2(-2, 0)));
            Assert.AreEqual(ShieldSide.Back, Shield.SideOf(0, hero, new Vec2(0, -2)));
            Assert.AreEqual(ShieldSide.Front, Shield.SideOf(-90, hero, new Vec2(-2, 0)), "стороны считаются от взгляда героя");
        }

        [Test]
        public void StrikeRespectsReachAndArc()
        {
            var h = new Vec2(0, 0);
            Assert.IsTrue(GameSession.CanStrike(h, 0, new Vec2(0, 1.6f), 0.34f, 1.32f));
            Assert.IsFalse(GameSession.CanStrike(h, 0, new Vec2(0, 1.8f), 0.34f, 1.32f));
            Assert.IsFalse(GameSession.CanStrike(h, 0, new Vec2(0, -1.2f), 0.34f, 1.32f), "за спиной");
            Assert.IsTrue(GameSession.CanStrike(h, 0, new Vec2(0.1f, -0.2f), 0.34f, 1.32f), "вплотную");
        }

        static GameSession Fight(out Enemy enemy, ZombieType type = ZombieType.Ordinary, float distance = 0.9f)
        {
            var s = Game.New();
            Game.ToNight(s);
            enemy = Game.SpawnFirst(s, type);
            enemy.Position = s.Hero.Position + new Vec2(0, distance);
            enemy.Yaw = 180;
            s.Hero.Yaw = 0;
            return s;
        }

        /// <summary>Мозг бьёт стоящего рядом героя; возвращает отчёт о первом контакте и его время.</summary>
        static HitReport FirstContact(GameSession s, Enemy e, out float startedAt, out float contactAt, float dt = 1 / 30f)
        {
            startedAt = contactAt = -1;
            for (float t = 0; t < 12; t += dt)
            {
                var intent = e.Brain.Tick(dt, new ZombieSenses { Self = e.Position, Hero = s.Hero.Position, Yaw = e.Yaw, HeroAlive = s.Hero.Alive, Heart = s.Heart, PathComplete = true });
                if (intent.AttackStarted >= 0) startedAt = t;
                if (intent.Contact) { contactAt = t; return s.ResolveEnemyContact(e); }
            }
            return default;
        }

        [Test]
        public void ZombieHurtsHeroOnlyAtContact()
        {
            var s = Fight(out var e);
            var hit = FirstContact(s, e, out float start, out float contact);
            Assert.IsTrue(hit.Landed);
            var attack = e.Def.Attacks[e.Brain.AttackIndex];
            Assert.That(contact - start, Is.EqualTo(attack.Contact).Within(0.05f));
            Assert.That(s.Hero.Health, Is.EqualTo(100 - attack.Damage).Within(0.01f));
        }

        [Test]
        public void SteppingAwayMakesTheBlowMiss()
        {
            var s = Fight(out var e);
            for (float t = 0; t < 12; t += 1 / 30f)
            {
                var intent = e.Brain.Tick(1 / 30f, new ZombieSenses { Self = e.Position, Hero = s.Hero.Position, Yaw = e.Yaw, HeroAlive = true, PathComplete = true });
                if (intent.AttackStarted >= 0) s.Hero.Position += new Vec2(0, -3);
                if (!intent.Contact) continue;
                Assert.IsFalse(s.ResolveEnemyContact(e).Landed);
                Assert.AreEqual(100f, s.Hero.Health);
                return;
            }
            Assert.Fail("удара не было");
        }

        [Test]
        public void ShieldStopsMostOfFrontalDamageButNotFromBehind()
        {
            var s = Fight(out var e);
            s.Hero.Blocking = true;
            var front = FirstContact(s, e, out _, out _);
            Assert.IsTrue(front.Blocked);
            Assert.AreEqual(ShieldSide.Front, front.Side);
            Assert.That(s.Hero.Health, Is.GreaterThan(98));
            Assert.That(s.Hero.Stamina, Is.LessThan(100));

            s = Fight(out e);
            s.Hero.Blocking = true; s.Hero.Yaw = 180;
            var back = FirstContact(s, e, out _, out _);
            Assert.IsFalse(back.Blocked);
            Assert.AreEqual(ShieldSide.Back, back.Side);
            Assert.That(s.Hero.Health, Is.LessThan(93));
        }

        [Test]
        public void DodgeIgnoresDamageWhileInvulnerable()
        {
            var s = Fight(out var e);
            for (float t = 0; t < 12; t += 1 / 30f)
                if (e.Brain.Tick(1 / 30f, new ZombieSenses { Self = e.Position, Hero = s.Hero.Position, Yaw = e.Yaw, HeroAlive = true, PathComplete = true }).Contact)
                {
                    s.Hero.InvulnerableTime = HeroState.DodgeInvulnerable;
                    Assert.IsFalse(s.ResolveEnemyContact(e).Landed);
                    Assert.AreEqual(100f, s.Hero.Health);
                    return;
                }
            Assert.Fail("удара не было");
        }

        [Test]
        public void ArmorWorksFromFrontOnly()
        {
            var s = Fight(out var e, ZombieType.Armored);
            float front = s.StrikeEnemy(e, 30, s.Hero.Position).Dealt;
            float back = s.StrikeEnemy(e, 30, e.Position + new Vec2(0, 1)).Dealt;
            Assert.That(front, Is.EqualTo(30 * 0.6f).Within(0.01f));
            Assert.That(back, Is.GreaterThan(front));
        }

        [Test]
        public void DeadZombieDoesNothing()
        {
            var s = Fight(out var e);
            Assert.IsTrue(s.StrikeEnemy(e, 1000, s.Hero.Position).Killed);
            Assert.AreEqual(ZombieState.Dead, e.Brain.State);
            for (int i = 0; i < 300; i++)
            {
                var intent = e.Brain.Tick(1 / 30f, new ZombieSenses { Self = e.Position, Hero = s.Hero.Position, Yaw = e.Yaw, HeroAlive = true, PathComplete = true });
                Assert.IsFalse(intent.Move || intent.Turn || intent.Contact || intent.AttackStarted >= 0);
            }
            Assert.IsFalse(s.ResolveEnemyContact(e).Landed);
            Assert.IsFalse(s.StrikeEnemy(e, 10, s.Hero.Position).Landed, "второй раз не умирает");
            Assert.AreEqual(1, s.Kills);
        }

        [Test]
        public void HitInterruptsOrdinaryButNotMutant()
        {
            var s = Fight(out var e);
            Assert.IsTrue(s.StrikeEnemy(e, 20, s.Hero.Position).Staggered);
            Assert.AreEqual(ZombieState.Hit, e.Brain.State);
            s = Fight(out var m, ZombieType.Mutant);
            Assert.IsFalse(s.StrikeEnemy(m, 20, s.Hero.Position).Staggered, "мутанта слабым ударом не сбить");
        }
    }
}
