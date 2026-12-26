using System;
using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class CycleTests
    {
        [Test]
        public void NightCanBeCalledEarlyOnce()
        {
            var s = Game.New();
            Assert.IsFalse(s.CanCallNight, "без сердца звать некого");
            Game.Heart(s, TestMap.Shared);
            Assert.IsTrue(s.CallNight());
            Assert.AreEqual(GameSession.CallAhead, s.Cycle.TimeToNight, 0.5f);
            Assert.IsFalse(s.CallNight());
        }

        [Test]
        public void SidesOfNightMatchTheWave()
        {
            for (int night = 1; night <= WaveTable.Goal; night++)
                for (int i = 1; i <= WaveTable.Compose(night, 5).Count; i++)
                {
                    bool found = false;
                    for (int side = 0; side < WaveTable.Fronts(night); side++) found |= System.Math.Abs(Angles.Delta(WaveTable.SideYaw(5, night, side), WaveTable.FrontYaw(5, night, i))) < 0.1f;
                    Assert.IsTrue(found, $"ночь {night}, мертвец {i}");
                }
        }

        [Test]
        public void DayLastsTwelveMinutesThenNightFalls()
        {
            var s = Game.New();
            Game.Heart(s, TestMap.Shared);
            s.Raids.Summon(1);
            float t = 0;
            while (s.Cycle.Phase == DayPhase.Day) { s.Tick(0.1f); t += 0.1f; }
            Assert.That(t, Is.EqualTo(GameConfig.DefaultDayLength).Within(1));
            Assert.AreEqual(DayPhase.Night, s.Cycle.Phase);
            Assert.AreEqual((int)MathF.Round(WaveTable.First), s.Wave.Total, "первое нападение — одни обычные");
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
            Assert.AreEqual(s.Wave.Total, s.Enemies.Count);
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
            float before = 0f;
            var seen = new HashSet<ZombieType>();
            for (int level = 1; level <= WaveTable.Goal; level++)
            {
                var raid = level == WaveTable.Goal ? new Raid(level, RaidKind.Kings, Raid.Usual(level).Strength) : Raid.Usual(level);
                var wave = WaveTable.Compose(raid, 5);
                float force = 0f;
                foreach (var z in wave) { force += WaveTable.WorthOf(z); seen.Add(z); }
                Assert.That(force, Is.EqualTo(raid.Strength).Within(raid.Strength * 0.2f + 4f), "нападение " + level);
                Assert.That(force, Is.GreaterThan(before * 0.97f), "нападение " + level);
                before = force;
                CollectionAssert.AreEqual(wave, WaveTable.Compose(raid, 5), "состав повторяем");
            }
            Assert.AreEqual(ZombieDef.All.Length, seen.Count, "за двенадцать нападений выходят все виды");
            CollectionAssert.AreEqual(System.Linq.Enumerable.Repeat(ZombieType.Ordinary, (int)MathF.Round(WaveTable.First)), WaveTable.Compose(1, 99));
            var last = WaveTable.Compose(new Raid(WaveTable.Goal, RaidKind.Kings, Raid.Usual(WaveTable.Goal).Strength), 5);
            Assert.AreEqual(ZombieType.King, last[last.Count - 1], "король выходит последним");
            Assert.That(Raid.Usual(WaveTable.Goal + 2).Strength, Is.GreaterThan(Raid.Usual(WaveTable.Goal).Strength), "после победы нападения продолжают расти");
        }

        /// <summary>Двести партий: нападения не каждую ночь, но и не реже, чем обещано, и каждое следующее сильнее на 10–20 %.</summary>
        [Test]
        public void RaidsComeByChanceAndGrowByTenToTwentyPercent()
        {
            var gaps = new int[8]; var kinds = new int[7];
            int firstDays = 0, twoInRow = 0;
            for (int seed = 1; seed <= 200; seed++)
            {
                var s = Game.New(seed);
                if (seed % 2 == 0) { var h = Game.Heart(s, TestMap.Shared); h.SetLevel(5, true); }
                // Ночь древнего дракона мёртвые пропускают: здесь считаем одни нападения.
                s.Sky.RestoreGreat(Skies.GreatDay, true, 1, false, 0);
                Assert.That(s.Raids.NextDay, Is.InRange(2, 3), "первая ночь тихая");
                firstDays += s.Raids.NextDay;
                float plain = 0f; int plainLevel = 0, streak = 1;
                for (int i = 0; i < 24; i++)
                {
                    int day = s.Raids.NextDay;
                    s.Cycle.Restore(DayPhase.Aftermath, day, 0f);
                    Assert.IsTrue(s.Raids.Tonight);
                    var was = s.Raids.Next;
                    Assert.AreEqual(i + 1, was.Level);
                    kinds[(int)was.Kind]++;
                    if (was.Kind == RaidKind.Raid)
                    {
                        if (plainLevel > 0) Assert.That(MathF.Pow(was.Strength / plain, 1f / (was.Level - plainLevel)), Is.InRange(1.09f, 1.21f), $"зерно {seed}, нападение {i + 1}");
                        plain = was.Strength; plainLevel = was.Level;
                    }
                    if (i + 1 == WaveTable.Goal) Assert.AreEqual(RaidKind.Kings, was.Kind);
                    s.Raids.Repel();
                    int gap = s.Raids.NextDay - day;
                    gaps[gap]++;
                    streak = gap == 1 ? streak + 1 : 1;
                    if (streak == 2) twoInRow++;
                    Assert.LessOrEqual(streak, 2, "три ночи подряд не нападают");
                }
            }
            TestContext.WriteLine("промежутки, ночей: " + string.Join(" ", gaps) + "; виды: " + string.Join(" ", kinds));
            Assert.AreEqual(0, gaps[0]); Assert.AreEqual(0, gaps[7]);
            for (int g = 1; g <= 6; g++) Assert.Greater(gaps[g], 40, "бывает промежуток " + g);
            foreach (int k in kinds) Assert.Greater(k, 20);
            Assert.Greater(twoInRow, 100);
            Assert.That(firstDays / 200f, Is.InRange(2.3f, 2.7f));
        }

        [Test]
        public void CalmNightPassesByItselfAndIsNotARepelledRaid()
        {
            var s = Game.New();
            Game.Heart(s, TestMap.Shared);
            Assert.AreEqual(1, s.Cycle.Day); Assert.IsFalse(s.Raids.Tonight);
            s.Cycle.SkipTo(0.01f);
            int howls = 0; s.Howled += () => howls++;
            float night = 0f;
            for (int i = 0; i < 40000 && s.Cycle.Day == 1; i++) { s.Tick(0.05f); if (s.Cycle.Phase == DayPhase.Night) { night += 0.05f; Assert.AreEqual(0, s.Enemies.Count); } }
            Assert.AreEqual(2, s.Cycle.Day);
            Assert.That(night, Is.EqualTo(s.Config.CalmNight).Within(1f));
            Assert.AreEqual(0, s.Raids.Repelled); Assert.AreEqual(0, howls);
            var copy = SaveCodec.Decode(SaveCodec.Encode(s), new GameConfig(), s.Grid);
            Assert.AreEqual(s.Raids.NextDay, copy.Raids.NextDay); Assert.AreEqual(s.Raids.Next.Kind, copy.Raids.Next.Kind); Assert.AreEqual(s.Raids.Next.Strength, copy.Raids.Next.Strength);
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
        public void VictoryComesOnceAfterTheTwelfthRepelledRaid()
        {
            var s = Game.New(3, new GameConfig { DayLength = 5, DuskWarning = 1, DawnLength = 1, AftermathLength = 1 });
            var heart = Game.Heart(s, TestMap.Shared);
            int victories = 0;
            s.StatusChanged += x => { if (x == SessionStatus.Victory) { victories++; Assert.AreEqual(WaveTable.Goal, s.Raids.Repelled); } };
            for (int i = 0; i < 900000 && s.Raids.Repelled < WaveTable.Goal + 1; i++)
            {
                s.Tick(0.05f);
                s.Hero.Health = 100;
                heart.Health = heart.MaxHealth;
                foreach (var d in s.Sky.Dragons.ToArray()) s.Sky.Strike(d, 9999, s.Hero.Position);
                for (int k = s.Enemies.Count - 1; k >= 0; k--) { s.StrikeEnemy(s.Enemies[k], 9999, s.Hero.Position); s.Forget(s.Enemies[k]); }
                if (s.Status == SessionStatus.Victory) s.ContinueAfterVictory();
            }
            Assert.AreEqual(1, victories);
            Assert.AreEqual(WaveTable.Goal + 1, s.Raids.Repelled, "после победы игра продолжается");
            Assert.Greater(s.Cycle.Day, WaveTable.Goal + 1, "часть ночей была тихой");
        }

        [Test]
        public void EmptyTowerIsSilentRepairCostsAndDemolishRefunds()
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
            int shots = 0; s.ArmoryLaunched += _ => shots++;
            for (int i = 0; i < 300; i++) s.Tick(0.1f);
            Assert.AreEqual(0, shots, "без лучника башня не стреляет");
            Assert.AreEqual(hp, e.Health);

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
            s.DamageBuilding(chest, 999);
            Assert.AreEqual(3, PileCount(s));
        }

        static Building Put(GameSession s, BuildingType type, Vec2 around, float distance)
        {
            var def = BuildingDef.Get(type);
            foreach (var p in def.Cost.Parts) s.Bag.Add(p.Item, p.Count);
            for (int a = 0; a < 360; a += 15) { var b = s.Build(def, around + Vec2.FromYaw(a) * distance, a, TestMap.Shared, out _); if (b != null) return b; }
            Assert.Fail("Нет места: " + def.Name);
            return null;
        }

        [Test]
        public void DemolishedChestGivesItsContentBack()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var chest = Put(s, BuildingType.Chest, Game.Heart(s, map).Position, 4f);
            chest.Storage.Add(ItemId.Crystal, 3);
            int had = s.Bag.Count(ItemId.Crystal);
            Assert.IsTrue(s.Demolish(chest, out string problem), problem);
            Assert.AreEqual(had + 3, s.Bag.Count(ItemId.Crystal), "вещи из сундука возвращаются");
            Assert.IsFalse(s.Demolish(chest, out _), "второй раз не сносится");
        }

        [Test]
        public void BuildingMovesWithLevelHealthAndContent()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var heart = Game.Heart(s, map);
            var chest = Put(s, BuildingType.Chest, heart.Position, 4f);
            s.Hero.Position = heart.Position + new Vec2(0f, -3f);
            s.Bag.Add(ItemId.Wood, 40); s.Bag.Add(ItemId.Iron, 6);
            foreach (var p in heart.NextTier.Cost.Parts) s.Bag.Add(p.Item, p.Count);
            Assert.IsTrue(s.Upgrade(heart, out string problem), problem);
            Assert.IsTrue(s.Upgrade(chest, out problem), problem);
            chest.Storage.Add(ItemId.Crystal, 3);
            s.DamageBuilding(chest, 50f);
            float health = chest.Health;
            int wood = s.Bag.Count(ItemId.Wood), version = s.BuildingsVersion, told = 0;
            var was = chest.Position;
            s.BuildingMoved += (b, old) => { told++; Assert.That(Vec2.Distance(old.Center, was), Is.LessThan(0.001f)); };
            Assert.AreEqual(PlacementError.Building, s.CheckMove(chest, heart.Position, 0f, map).Error);
            Assert.IsTrue(s.CheckMove(chest, was + new Vec2(0.1f, 0f), chest.Yaw, map).Ok, "сама себе не мешает");
            Assert.IsFalse(s.CheckMove(heart, was, 0f, map).Ok, "сердце не переставляют");
            bool moved = false;
            for (int a = 0; a < 360 && !moved; a += 15) moved = s.Move(chest, heart.Position + Vec2.FromYaw(a) * 7f, 30f, map, out _);
            Assert.IsTrue(moved);
            Assert.AreEqual(1, told);
            Assert.That(s.BuildingsVersion, Is.GreaterThan(version), "дороги пересчитаются");
            Assert.That(Vec2.Distance(chest.Position, was), Is.GreaterThan(1f));
            Assert.AreEqual(2, chest.Level); Assert.AreEqual(health, chest.Health); Assert.AreEqual(3, chest.Storage.Count(ItemId.Crystal));
            Assert.AreEqual(wood, s.Bag.Count(ItemId.Wood), "переставить можно бесплатно");
            Game.ToNight(s);
            Assert.AreEqual(PlacementError.Locked, s.CheckMove(chest, was, 0f, map).Error, "ночью не переставляют");
        }

        [Test]
        public void SameWallsUpgradeTogetherFromADistance()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var heart = Game.Heart(s, map);
            var walls = new List<Building>();
            for (int i = 0; i < 3; i++) walls.Add(Put(s, BuildingType.Palisade, heart.Position, 6f + i * 1.5f));
            s.Hero.Position = heart.Position;
            foreach (var w in walls) Assert.That(w.Footprint.Distance(s.Hero.Position), Is.GreaterThan(3f), "стоят дальше прежних трёх метров");
            Assert.AreEqual(3, s.Twins(walls[0]).Count);
            s.Bag.Add(ItemId.Wood, 20 - s.Bag.Count(ItemId.Wood));
            Assert.AreEqual(2, s.UpgradeTwins(walls[0], out string problem), "хватило на две");
            Assert.IsNotNull(problem);
            Assert.AreEqual(2, walls[0].Level, "сначала та, на которую нажали");
            s.Hero.Position = heart.Position + new Vec2(60f, 0f);
            Assert.AreEqual("Подойди ближе", s.UpgradeProblem(walls[2], s.Hero.Position));
        }
    }
}
