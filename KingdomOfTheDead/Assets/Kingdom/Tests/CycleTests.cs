using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class CycleTests
    {
        [Test]
        public void DayLastsTwelveMinutesThenNightFalls()
        {
            var s = Game.New();
            float t = 0;
            while (s.Cycle.Phase == DayPhase.Day) { s.Tick(0.1f); t += 0.1f; }
            Assert.That(t, Is.EqualTo(GameConfig.DefaultDayLength).Within(1));
            Assert.AreEqual(DayPhase.Night, s.Cycle.Phase);
            Assert.AreEqual(5, s.Wave.Total, "первая ночь — пятеро");
        }

        [Test]
        public void NightLastsUntilTheLastZombieFalls()
        {
            var s = Game.New();
            Game.ToNight(s);
            var e = Game.SpawnFirst(s);
            Assert.AreEqual(ZombieType.Ordinary, e.Def.Type);
            for (int i = 0; i < 40000; i++) s.Tick(0.1f);
            Assert.AreEqual(DayPhase.Night, s.Cycle.Phase, "час прошёл, враг жив — рассвета нет");
            Assert.AreEqual(5, s.Enemies.Count);
            foreach (var each in s.Enemies.ToArray()) s.StrikeEnemy(each, 999, s.Hero.Position);
            float pause = 0;
            while (s.Cycle.Phase != DayPhase.Dawn) { s.Tick(0.05f); pause += 0.05f; }
            Assert.That(pause, Is.EqualTo(s.Config.AftermathLength).Within(0.3f), "короткая пауза");
            float before = s.Cycle.Daylight, dawn = 0;
            while (s.Cycle.Phase == DayPhase.Dawn)
            {
                s.Tick(0.05f); dawn += 0.05f;
                if (s.Cycle.Phase != DayPhase.Dawn) break;
                Assert.That(s.Cycle.Daylight - before, Is.InRange(-1e-6f, 0.01f), "рассвет плавный");
                before = s.Cycle.Daylight;
            }
            Assert.That(dawn, Is.EqualTo(s.Config.DawnLength).Within(0.3f));
            Assert.AreEqual(2, s.Cycle.Day);
            Assert.That(s.Cycle.Daylight, Is.EqualTo(1).Within(1e-3));
        }

        [Test]
        public void WavesGrowAndBringNewKinds()
        {
            int before = 0;
            var seen = new HashSet<ZombieType>();
            for (int night = 1; night <= WaveTable.Goal; night++)
            {
                var wave = WaveTable.Compose(night, 5);
                Assert.That(wave.Count, Is.GreaterThan(before), "ночь " + night);
                before = wave.Count;
                foreach (var z in wave) seen.Add(z);
                CollectionAssert.AreEqual(wave, WaveTable.Compose(night, 5), "состав повторяем");
            }
            Assert.AreEqual(6, seen.Count, "за десять ночей выходят все шесть видов");
            CollectionAssert.AreEqual(System.Linq.Enumerable.Repeat(ZombieType.Ordinary, 5), WaveTable.Compose(1, 99));
            var last = WaveTable.Compose(10, 5);
            Assert.AreEqual(ZombieType.King, last[last.Count - 1], "король выходит последним");
            Assert.That(WaveTable.Compose(12, 5).Count, Is.GreaterThan(last.Count), "после победы ночи продолжают расти");
        }

        [Test]
        public void SpawnsAreFarDryAndNeverStall()
        {
            var map = TestMap.Shared;
            foreach (var camp in map.Camps)
                for (int i = 0; i < 200; i++)
                {
                    Vec2 p = default; int retry = 0;
                    while (!SpawnPlanner.TryPick(3, 1 + i % 10, i, retry, camp.Position, camp.Position + new Vec2(6, 0), map.Grid, new Building[0], out p)) Assert.That(++retry, Is.LessThan(12), camp.Name);
                    Assert.IsFalse(map.Grid.IsWater(p));
                    Assert.That(Vec2.Distance(p, camp.Position), Is.InRange(27, 130));
                    Assert.That(Vec2.Distance(p, camp.Position + new Vec2(6, 0)), Is.GreaterThanOrEqualTo(SpawnPlanner.HeroClearance));
                }
        }

        [Test]
        public void HeartDestroyedMeansDefeat()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var heart = Game.Heart(s, map);
            SessionStatus? raised = null;
            s.StatusChanged += x => raised = x;
            s.DamageBuilding(heart, 999);
            Assert.AreEqual(SessionStatus.Playing, s.Status);
            s.DamageBuilding(heart, 999);
            Assert.AreEqual(SessionStatus.Defeat, s.Status);
            Assert.AreEqual(SessionStatus.Defeat, raised);
            Assert.IsNull(s.Heart);
            double t = s.PlayTime; s.Tick(1); Assert.AreEqual(t, s.PlayTime, "после поражения время стоит");
        }

        [Test]
        public void HeroReturnsToLivingHeartButDiesForGoodWithoutIt()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            Game.Heart(s, map);
            s.Hero.Health = 0; s.Hero.RespawnTimer = s.Config.RespawnDelay;
            for (int i = 0; i < 100 && !s.Hero.Alive; i++) s.Tick(0.1f);
            Assert.IsTrue(s.Hero.Alive);
            Assert.That(s.Hero.Health, Is.EqualTo(50).Within(1));
            Assert.That(Vec2.Distance(s.Hero.Position, s.Heart.Position), Is.LessThan(4));
            Assert.That(s.Heart.Footprint.Distance(s.Hero.Position), Is.GreaterThan(HeroState.Radius), "не внутри сердца");

            s = Game.New();
            s.Hero.Health = 0; s.Tick(0.1f);
            Assert.AreEqual(SessionStatus.Defeat, s.Status);
        }

        [Test]
        public void VictoryComesOnceAfterTenthNight()
        {
            var s = Game.New(3, new GameConfig { DayLength = 5, DuskWarning = 1, DawnLength = 1, AftermathLength = 1 });
            int victories = 0;
            s.StatusChanged += x => { if (x == SessionStatus.Victory) { victories++; Assert.AreEqual(10, s.Cycle.Day); } };
            for (int i = 0; i < 400000 && s.Cycle.Day < 12; i++)
            {
                s.Tick(0.05f);
                s.Hero.Health = 100;
                for (int k = s.Enemies.Count - 1; k >= 0; k--) { s.StrikeEnemy(s.Enemies[k], 9999, s.Hero.Position); s.Forget(s.Enemies[k]); }
                if (s.Status == SessionStatus.Victory) s.ContinueAfterVictory();
            }
            Assert.AreEqual(1, victories);
            Assert.AreEqual(12, s.Cycle.Day, "после победы игра продолжается");
        }

        [Test]
        public void TowerShootsRepairCostsAndDemolishRefunds()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var heart = Game.Heart(s, map);
            s.Bag.Add(ItemId.Wood, 40); s.Bag.Add(ItemId.Stone, 20); s.Bag.Add(ItemId.Iron, 5);
            Building tower = null;
            for (int a = 0; a < 360 && tower == null; a += 15) tower = s.Build(BuildingDef.Get(BuildingType.Tower), heart.Position + Vec2.FromYaw(a) * 5, a, map, out _);
            Assert.IsNotNull(tower);
            Game.ToNight(s);
            var e = Game.SpawnFirst(s);
            e.Position = tower.Position + new Vec2(0, 10);
            float hp = e.Health;
            int shots = 0; s.TowerShot += (b, z) => shots++;
            for (int i = 0; i < 100; i++) s.Tick(0.1f);
            Assert.That(shots, Is.InRange(3, 5));
            Assert.That(e.Health, Is.LessThan(hp));

            s.DamageBuilding(tower, 300);
            int wood = s.Bag.Count(ItemId.Wood);
            Assert.IsTrue(s.Repair(tower, out _));
            Assert.That(tower.Health, Is.EqualTo(150 + 112.5f).Within(0.1f));
            Assert.That(s.Bag.Count(ItemId.Wood), Is.LessThan(wood), "ремонт стоит ресурсов");
            wood = s.Bag.Count(ItemId.Wood);
            Assert.IsTrue(s.Demolish(tower, out _));
            Assert.That(s.Bag.Count(ItemId.Wood), Is.InRange(wood + 1, wood + 12));
            Assert.IsFalse(s.Demolish(heart, out _), "сердце снести нельзя");
        }

        [Test]
        public void OverflowGoesToGroundAndCanBePickedUp()
        {
            var s = Game.New();
            for (int i = 0; i < s.Bag.SlotCount; i++) s.Bag.Add(ItemId.Axe, 1);
            var id = new EntityId(EntityId.TreePrefix, 9);
            HarvestResult r;
            do r = s.HitTree(id, "StreamAlder", 1f); while (!r.Finished);
            Assert.AreEqual(1, s.Piles.Count);
            int wood = HarvestLedger.TreeWood(Species.Get("StreamAlder").Trunk);
            Assert.AreEqual(wood, s.Piles[0].Items[0].Count);
            Assert.IsFalse(s.PickUp(s.Piles[0]), "места нет — кучка остаётся");
            s.DropSlot(0);
            Assert.AreEqual(1, s.Piles.Count, "выброшенное легло в ту же кучку");
            Assert.IsTrue(s.PickUp(s.Piles[0]));
            Assert.AreEqual(wood + s.Bag.SlotCount, s.Bag.Count(ItemId.Wood) + s.Bag.Count(ItemId.Axe) + PileCount(s));
        }
        static int PileCount(GameSession s) { int n = 0; foreach (var p in s.Piles) foreach (var i in p.Items) n += i.Count; return n; }

        [Test]
        public void BrokenChestSpillsItsContent()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var heart = Game.Heart(s, map);
            foreach (var p in BuildingDef.Get(BuildingType.Chest).Cost.Parts) s.Bag.Add(p.Item, p.Count);
            Building chest = null;
            for (int a = 0; a < 360 && chest == null; a += 15) chest = s.Build(BuildingDef.Get(BuildingType.Chest), heart.Position + Vec2.FromYaw(a) * 3, a, map, out _);
            chest.Storage.Add(ItemId.Crystal, 3);
            Assert.IsFalse(s.Demolish(chest, out _), "полный сундук не сносится");
            s.DamageBuilding(chest, 999);
            Assert.AreEqual(3, PileCount(s));
        }
    }
}
