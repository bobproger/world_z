using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Мертвецы новых мест: лежат, встают, держат место и уходят насовсем.</summary>
    public class LairTests
    {
        static HeadlessGame At(string id, out Lair lair, float away = 60f, int seed = 5)
        {
            var g = new HeadlessGame(TestMap.Fresh(), seed, new GameConfig { DayLength = 3000f }) { Bot = null };
            g.S.Folk.Enter(g.Map);
            lair = g.S.Lairs.Get(id);
            Stand(g, lair.Site.Position + Vec2.FromYaw(200f) * away);
            return g;
        }
        static void Stand(HeadlessGame g, Vec2 p) { g.S.Hero.Position = p; g.S.Hero.Elevation = g.Map.Elevation(p); }
        static void Run(HeadlessGame g, float seconds, bool safe = true) { for (float t = 0f; t < seconds; t += 1f / 30f) { g.Step(1f / 30f); if (safe && g.S.Hero.Alive) g.S.Hero.Heal(100f); } }

        [Test] public void EverySiteHasItsDeadLyingOnDryFreeGround()
        {
            foreach (var site in TestMap.Fresh().ExplorationSites)
            {
                var g = At(site.Id, out var lair);
                Run(g, 4f);
                Assert.AreEqual(2 + lair.Danger, g.S.Enemies.Count, site.Name);
                foreach (var e in g.S.Enemies)
                {
                    Assert.AreEqual(ZombieState.Asleep, e.Brain.State, site.Name);
                    Assert.AreSame(lair, e.Lair);
                    Assert.IsFalse(g.Map.IsWater(e.Position), site.Name);
                    Assert.Less(Vec2.Distance(e.Position, site.Position), 17f, site.Name);
                    foreach (var h in g.Map.Village) Assert.Greater(h.Footprint.Distance(e.Position), 0.5f, site.Name);
                    foreach (var o in g.S.Enemies) if (o != e) Assert.Greater(Vec2.Distance(o.Position, e.Position), 1.5f, site.Name);
                }
            }
        }

        [Test] public void TheyRiseOneAfterAnotherWhenTheHeroComesClose()
        {
            var g = At("KD-E-GR", out var lair);
            Run(g, 4f);
            Assert.IsNull(g.S.Lairs.Fight(g.S.Hero.Position, out _), "пока лежат, места как будто пусты");
            string said = ""; g.S.Message += m => said += m;
            int woken = 0; g.S.Lairs.Woken += (_, _) => woken++;
            var first = g.S.Enemies[0];
            Stand(g, first.Position + new Vec2(4f, 0f));
            Run(g, 0.4f);
            Assert.AreEqual(1, g.S.Enemies.Count(e => e.Brain.State == ZombieState.Rise), "сразу встаёт только тот, кто услышал");
            Assert.That(said, Does.Contain("встают")); Assert.AreEqual(1, woken);
            var at = first.Position;
            Run(g, first.Def.RiseLength * 0.7f);
            Assert.AreEqual(at, first.Position, "пока встаёт, с места не сходит");
            Run(g, 7f);
            Assert.IsTrue(g.S.Enemies.All(e => e.Brain.State != ZombieState.Asleep), "поднялись все");
            Assert.That(g.S.Objective, Does.Contain("Старый погост").And.Contain("Мертвецов: 5"));
            Assert.AreEqual(1, woken);
        }

        [Test] public void AnArrowKillsASleeperWithoutWakingTheOthers()
        {
            var g = At("KD-E-W", out var lair, 30f);
            Run(g, 4f);
            var e = g.S.Enemies[1];
            Assert.AreEqual(ZombieType.Ordinary, e.Def.Type);
            Assert.IsTrue(g.S.StrikeEnemy(e, 32f, g.S.Hero.Position, g.S.Hero).Killed, "по лежащему вдвое сильнее");
            Run(g, 2f);
            Assert.AreEqual(2, g.S.Enemies.Count); Assert.IsTrue(g.S.Enemies.All(x => x.Brain.State == ZombieState.Asleep));
            var hurt = g.S.Enemies[0];
            g.S.StrikeEnemy(hurt, 5f, g.S.Hero.Position, g.S.Hero);
            Assert.AreEqual(ZombieState.Rise, hurt.Brain.State, "раненый встаёт");
        }

        [Test] public void TheyDoNotChaseFarAndLieDownAgain()
        {
            var g = At("KD-E-SW", out var lair);
            Run(g, 4f);
            Stand(g, g.S.Enemies[0].Position + new Vec2(3f, 0f));
            Run(g, 6f);
            Stand(g, lair.Site.Position + Vec2.FromYaw(200f) * 55f);
            Run(g, 3f);
            Assert.IsTrue(g.S.Enemies.All(e => e.Brain.Target == TargetKind.None));
            Run(g, 70f);
            Assert.IsTrue(g.S.Enemies.All(e => e.Brain.State == ZombieState.Asleep), "вернулись и легли");
            Assert.IsTrue(g.S.Enemies.All(e => Vec2.Distance(e.Position, lair.Site.Position) < Lairs.Leash));
        }

        [Test] public void WhoIsLeftIsRememberedWhenTheHeroLeavesAndInTheSave()
        {
            var g = At("KD-E-AL", out var lair);
            Run(g, 4f);
            var dead = g.S.Enemies.Last();
            g.S.StrikeEnemy(dead, 999f, g.S.Hero.Position);
            var left = g.S.Enemies.Where(e => e.Alive).Select(e => e.Def.Type).ToList();
            Assert.AreEqual(4, left.Count);

            string body = SaveCodec.Encode(g.S);
            var again = SaveCodec.Decode(body, g.S.Config, g.Map.Grid);
            Assert.AreEqual(0, again.Enemies.Count, "лежащие в сохранение не идут, только их счёт");
            again.Folk.Enter(g.Map);
            again.Hero.Position = lair.Site.Position + new Vec2(30f, 0f);
            again.Tick(0.3f);
            CollectionAssert.AreEquivalent(left, again.Enemies.Select(e => e.Def.Type));

            int gone = 0, died = 0; g.S.EnemyGone += _ => gone++; g.S.EnemyDied += _ => died++;
            Stand(g, lair.Site.Position + Vec2.FromYaw(200f) * 120f);
            Run(g, 7f);
            Assert.AreEqual(0, g.S.Enemies.Count); Assert.AreEqual(4, gone); Assert.AreEqual(0, died); Assert.IsFalse(lair.Cleared);
            Stand(g, lair.Site.Position + Vec2.FromYaw(200f) * 60f);
            Run(g, 4f);
            CollectionAssert.AreEquivalent(left, g.S.Enemies.Select(e => e.Def.Type));
        }

        [Test] public void AClearedSiteGivesItsTroveOnceAndStaysCleared()
        {
            var g = At("KD-E-GR", out var lair);
            Run(g, 4f);
            Assert.AreEqual(0, g.S.Piles.Count);
            string said = ""; g.S.Message += m => said += m;
            int won = 0; g.S.Lairs.Won += (_, _) => won++;
            foreach (var e in g.S.Enemies.ToArray()) { g.S.StrikeEnemy(e, 999f, g.S.Hero.Position); }
            Assert.AreEqual(1, won); Assert.IsTrue(lair.Cleared); Assert.That(said, Does.Contain("место очищено"));
            Assert.AreEqual(1, g.S.Piles.Count);
            Assert.AreEqual(8, g.S.Piles[0].Items.First(i => i.Item == ItemId.Iron).Count); Assert.AreEqual(2, g.S.Piles[0].Items.First(i => i.Item == ItemId.Crystal).Count);
            Assert.AreEqual(5, g.S.Kills);
            Run(g, 5f);
            Assert.AreEqual(0, g.S.Enemies.Count); Assert.AreEqual(1, g.S.Piles.Count);
            var again = SaveCodec.Decode(SaveCodec.Encode(g.S), g.S.Config, g.Map.Grid);
            again.Folk.Enter(g.Map);
            Assert.IsTrue(again.Lairs.Get("KD-E-GR").Cleared);
            again.Hero.Position = lair.Site.Position; again.Tick(0.3f);
            Assert.AreEqual(0, again.Enemies.Count);
        }

        [Test] public void TheDeadReturnLaterButNotWhereTheSettlementStands()
        {
            var g = At("KD-E-E", out var lair);
            foreach (var l in g.S.Lairs.All) { l.ClearedOn = 1; l.Times = 1; }
            Stand(g, g.Map.VillageCenter);
            string said = ""; g.S.Message += m => said += m;
            for (int day = 1; day <= 1 + Lairs.Fallow - 1; day++) g.S.Lairs.Morning(day);
            Assert.IsTrue(g.S.Lairs.All.All(l => l.Cleared), "первые дни там пусто");
            for (int day = 4; day < 60; day++) g.S.Lairs.Morning(day);
            Assert.IsTrue(g.S.Lairs.All.All(l => !l.Cleared)); Assert.That(said, Does.Contain("снова заняли место"));
            Assert.Less(Lairs.Trove(lair).Sum(i => i.Count), Lairs.Trove(new Lair(lair.Site, 0, lair.Danger)).Sum(i => i.Count) + 1);

            g.S.RestoreBuilding(new Building(900, BuildingDef.Get(BuildingType.Heart), lair.Site.Position + new Vec2(40f, 0f), 30f, 0f));
            Stand(g, lair.Site.Position);
            Run(g, 2f);
            Assert.AreEqual(0, g.S.Enemies.Count, "у сердца никто не лежит");
        }

        [Test] public void GuardsDoNotCountInTheNightWave()
        {
            var g = At("KD-E-BU", out var lair);
            Run(g, 4f);
            int guards = g.S.Enemies.Count;
            g.S.Cycle.Restore(DayPhase.Night, 1, 0f);
            g.S.Wave.Begin(1, g.S.Seed);
            foreach (var e in g.S.Enemies.ToArray()) g.S.StrikeEnemy(e, 999f, g.S.Hero.Position);
            Assert.AreEqual(0, g.S.Wave.Killed); Assert.AreEqual(guards, g.S.Kills);
            var again = SaveCodec.Decode(SaveCodec.Encode(g.S), g.S.Config, g.Map.Grid);
            Assert.AreEqual(g.S.Wave.Total, again.Wave.Total); Assert.AreEqual(0, again.Wave.Killed);
        }

        [Test] public void HarderPlacesAndLaterDaysHaveStrongerBands()
        {
            var map = TestMap.Fresh(); var g = At("KD-E-GR", out var grave);
            var camp = g.S.Lairs.Get("KD-E-W");
            Assert.AreEqual(3, Lairs.Band(1, camp, 1).Count); Assert.IsTrue(Lairs.Band(1, camp, 1).All(k => k == ZombieType.Ordinary));
            Assert.AreEqual(5, Lairs.Band(1, grave, 1).Count); Assert.AreEqual(8, Lairs.Band(1, grave, 9).Count);
            Assert.AreEqual(ZombieType.Knight, Lairs.Band(1, grave, 5)[0]);
            CollectionAssert.AreEqual(Lairs.Band(7, grave, 5), Lairs.Band(7, grave, 5));
            foreach (var k in Lairs.Band(3, grave, 12)) Assert.LessOrEqual(ZombieDef.Get(k).Radius, 0.45f, "великаны на местах не живут");
        }
    }
}
