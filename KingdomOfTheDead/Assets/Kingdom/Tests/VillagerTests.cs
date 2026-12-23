using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Жители: поиск, дорога домой, работы, ночь, еда, планы построек, сохранение.</summary>
    public class VillagerTests
    {
        const float Dt = 0.1f;

        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        /// <summary>Партия с сердцем у первого лагеря. Герой ни во что не вмешивается.</summary>
        static HeadlessGame Camp(int camp = 0, GameConfig config = null)
        {
            var g = new HeadlessGame(TestMap.Fresh(), 5, config);
            g.Bot = null;
            g.S.Folk.Enter(g.Map);
            g.Heart(g.Map.Camps[camp].Position);
            g.S.Hero.Position = g.Map.Camps[camp].Position + new Vec2(3f, 3f);
            return g;
        }

        /// <summary>Готовый житель у сердца, без дороги из деревни.</summary>
        static Villager Settle(HeadlessGame g, int id, Job job)
        {
            var v = g.S.Folk.Get(id);
            v.Stage = VillagerStage.Settled;
            v.Position = g.S.Heart.Position + Vec2.FromYaw(id * 60f) * 4f;
            g.S.Folk.Assign(v, job);
            return v;
        }

        static float Run(HeadlessGame g, float limit, Func<bool> done = null)
        {
            float t = 0f;
            for (; t < limit && (done == null || !done()); t += Dt) g.Step(Dt);
            return t;
        }

        static Building Put(HeadlessGame g, BuildingType type, Vec2 at, float yaw = 0f)
        {
            var def = BuildingDef.Get(type);
            foreach (var p in def.Cost.Parts) g.S.Bag.Add(p.Item, p.Count);
            for (int i = 0; i < 200; i++)
            {
                var b = g.S.Build(def, at + Vec2.FromYaw(i * 137.5f) * (i * 0.12f), yaw, g.Map, out _);
                if (b != null) return b;
            }
            throw new Exception(def.Name + ": места нет");
        }

        static int Stored(HeadlessGame g, ItemId item)
        {
            int n = g.S.Resources().Count(item);
            foreach (var p in g.S.Piles) foreach (var i in p.Items) if (i.Item == item) n += i.Count;
            return n;
        }

        [Test]
        public void EveryHiddenSurvivorHasRoomAndHouse()
        {
            var map = TestMap.Shared;
            Assert.AreEqual(VillagerDef.All.Length, Hideout.All.Length);
            Assert.AreEqual(VillagerDef.All.Length, VillagerDef.All.Select(v => v.Id).Distinct().Count());
            Assert.AreEqual(VillagerDef.All.Length, VillagerDef.All.Select(v => v.Name).Distinct().Count());
            foreach (var v in VillagerDef.All)
            {
                var h = Hideout.For(v.Id);
                var house = map.Village.Find(b => b.Id == v.House);
                Assert.IsNotNull(house, v.Name);
                Assert.IsTrue(house.Footprint.Contains(h.Position), v.Name + " стоит вне дома");
                Assert.IsFalse(house.Footprint.Contains(h.Path[h.Path.Length - 1]), v.Name + ": путь не выводит наружу");
                // Стену путь пересекает ровно у двери.
                for (int i = 1; i < h.Path.Length; i++)
                {
                    if (!house.Footprint.Contains(h.Path[i - 1]) || house.Footprint.Contains(h.Path[i])) continue;
                    house.Footprint.Raycast(h.Path[i], h.Path[i - 1], out float t);
                    Assert.That(Vec2.Distance(h.Path[i] + (h.Path[i - 1] - h.Path[i]) * t, house.Door), Is.LessThan(0.75f), v.Name + ": выходит сквозь стену");
                }
            }
        }

        [Test]
        public void SurvivorCrossesStreamAtFord()
        {
            // Ветровая терраса за ручьём: перейти можно только на мелководье, оно тянется от 10 до 46 м к северу.
            var g = Camp(1, new GameConfig { DayLength = 3000f });
            var v = g.S.Folk.Get(1);
            Assert.IsTrue(g.S.Folk.Call(v, out string problem), problem);
            bool ford = false;
            float time = Run(g, 600f, () => { ford |= g.Map.WaterDepth(v.Position) > 0.2f && v.Position.Z > 0f && v.Position.Z < 50f; return v.Settled; });
            Assert.IsTrue(v.Settled, $"не дошла за {time:0} с, стоит в {v.Position}: {v.Status}");
            Assert.IsTrue(ford, "ручей перешла не у брода");
            Assert.That(g.FolkDeepest, Is.LessThan(0.95f));
            Assert.That(g.FolkJump, Is.LessThan(0.02f), "без телепортов");
            Assert.That(time, Is.InRange(240f, 420f));
            TestContext.WriteLine($"{v.Name} дошла за {time:0} с, глубже всего {g.FolkDeepest:0.00} м");
        }

        [Test]
        public void EverySurvivorReachesEveryCamp([Values(0, 1, 2, 3, 4)] int camp)
        {
            var g = Camp(camp, new GameConfig { DayLength = 5000f });
            for (int i = 0; i < 4; i++) Put(g, BuildingType.Hut, g.S.Heart.Position + Vec2.FromYaw(i * 90f) * 16f);
            foreach (var v in g.S.Folk.People) Assert.IsTrue(g.S.Folk.Call(v, out string problem), problem);
            float time = Run(g, 1500f, () => g.S.Folk.People.All(v => v.Settled));
            foreach (var v in g.S.Folk.People) Assert.IsTrue(v.Settled, $"{v.Name} не дошёл за {time:0} с: {v.Position}, {v.Status}");
            Assert.That(g.FolkDeepest, Is.LessThan(0.95f));
            Assert.That(g.FolkJump, Is.LessThan(0.02f));
            TestContext.WriteLine($"{g.Map.Camps[camp].Name}: все дошли за {time:0} с");
        }

        [Test]
        public void CallNeedsHeartDaylightAndBeds()
        {
            var map = TestMap.Fresh();
            var s = GameSession.Begin(new GameConfig(), 3, map);
            Assert.IsFalse(s.Folk.Call(s.Folk.Get(1), out string problem));
            StringAssert.Contains("сердце", problem);
            var g = Camp();
            Assert.AreEqual(2, g.S.Folk.Beds);
            Assert.IsTrue(g.S.Folk.Call(g.S.Folk.Get(1), out _));
            Assert.IsFalse(g.S.Folk.Call(g.S.Folk.Get(1), out _), "дважды одного не зовут");
            Assert.IsTrue(g.S.Folk.Call(g.S.Folk.Get(2), out _));
            Assert.IsFalse(g.S.Folk.Call(g.S.Folk.Get(3), out problem));
            StringAssert.Contains("хижину", problem);
            Put(g, BuildingType.Hut, g.S.Heart.Position + new Vec2(12, 0));
            Assert.AreEqual(5, g.S.Folk.Beds);
            Game.ToNight(g.S);
            Assert.IsFalse(g.S.Folk.Call(g.S.Folk.Get(3), out problem));
            StringAssert.Contains("Ночью", problem);
        }

        [Test]
        public void WoodcutterFellsTreesAndFillsChest()
        {
            var g = Camp();
            var chest = Put(g, BuildingType.Chest, g.S.Heart.Position + new Vec2(4, 0));
            Settle(g, 9, Job.Woodcutter);
            int before = g.S.Harvest.ChangedCount;
            Run(g, 400f);
            Assert.That(g.S.Harvest.ChangedCount, Is.GreaterThan(before), "дерево не срублено");
            // Герой рубит впятеро быстрее: житель помогает, а не заменяет.
            Assert.That(chest.Storage.Count(ItemId.Wood), Is.InRange(24, 90));
            Assert.That(g.FolkJump, Is.LessThan(0.02f));
            TestContext.WriteLine($"За 400 с: деревьев {g.S.Harvest.ChangedCount}, в сундуке {chest.Storage.Count(ItemId.Wood)}");
        }

        [Test]
        public void WoodWaitsAtHeartWithoutChest()
        {
            var g = Camp();
            Settle(g, 9, Job.Woodcutter);
            Run(g, 300f);
            var pile = g.S.Piles.FirstOrDefault(p => Vec2.Distance(p.Position, g.S.Heart.Position) < 5f);
            Assert.IsNotNull(pile, "дрова не у сердца");
            Assert.That(pile.Items.Sum(i => i.Count), Is.GreaterThanOrEqualTo(Settlement.WoodLoad));
        }

        [Test]
        public void TwoWoodcuttersNeverShareTree()
        {
            var g = Camp();
            var a = Settle(g, 9, Job.Woodcutter); var b = Settle(g, 12, Job.Woodcutter);
            Run(g, 200f, () =>
            {
                if (a.Brain.Errand is ChopTree x && b.Brain.Errand is ChopTree y) Assert.AreNotEqual(x.Target, y.Target);
                return false;
            });
        }

        [Test]
        public void ClosedWallExplainsAndGateLetsThrough()
        {
            var g = Camp();
            g.Ring(g.S.Heart.Position, 9f, true);
            var gate = g.S.Buildings.Find(b => b.Def.Type == BuildingType.Gate);
            var v = Settle(g, 9, Job.Woodcutter);
            Run(g, 120f, () => g.S.Harvest.ChangedCount > 0);
            Assert.That(g.S.Harvest.ChangedCount, Is.GreaterThan(0), "закрытые ворота житель открывает сам: " + v.Status);
            Assert.IsFalse(gate.DoorOpen, "ворота для мертвецов остаются закрытыми");

            g = Camp();
            g.Ring(g.S.Heart.Position, 9f, false);
            v = Settle(g, 9, Job.Woodcutter);
            Run(g, 60f);
            Assert.AreEqual(0, g.S.Harvest.ChangedCount);
            StringAssert.Contains("ворота", v.Status);
        }

        [Test]
        public void BuilderRaisesPlansAndSpendsOnce()
        {
            var g = Camp();
            var hut = BuildingDef.Get(BuildingType.Hut);
            Assert.IsNull(g.S.Mark(hut, g.S.Heart.Position + new Vec2(12, 0), 0f, g.Map, out _), "без строителя планов нет");
            var v = Settle(g, 10, Job.Builder);
            var plan = g.S.Mark(hut, g.S.Heart.Position + new Vec2(12, 0), 0f, g.Map, out var result);
            Assert.IsNotNull(plan, result.Message);
            Assert.IsNull(g.S.Mark(hut, g.S.Heart.Position + new Vec2(12.5f, 0), 0f, g.Map, out result), "место уже занято планом");
            Assert.AreEqual(PlacementError.Building, result.Error);
            Run(g, 30f);
            Assert.IsFalse(plan.Paid);
            StringAssert.Contains("Не хватает", v.Status);
            foreach (var p in hut.Cost.Parts) g.S.Bag.Add(p.Item, p.Count + 1);
            float time = Run(g, 200f, () => g.S.Folk.Plans.Count == 0);
            Assert.IsNotNull(g.S.Buildings.Find(b => b.Def.Type == BuildingType.Hut));
            foreach (var p in hut.Cost.Parts) Assert.AreEqual(1, g.S.Bag.Count(p.Item), Items.Name(p.Item));
            Assert.That(time, Is.InRange(30f, 90f));
        }

        [Test]
        public void BuilderMendsAndRebuildsRuins()
        {
            var g = Camp();
            var wall = Put(g, BuildingType.Palisade, g.S.Heart.Position + new Vec2(0, 9));
            Settle(g, 10, Job.Builder);
            g.S.Bag.Add(ItemId.Wood, 40);
            g.S.DamageBuilding(wall, wall.Def.MaxHealth * 0.6f);
            Run(g, 60f, () => wall.Health >= wall.Def.MaxHealth);
            Assert.AreEqual(wall.Def.MaxHealth, wall.Health, 0.01f);
            g.S.DamageBuilding(wall, 1e6f);
            Assert.AreEqual(1, g.S.Folk.Plans.Count, "разрушенное намечается заново");
            Run(g, 60f, () => g.S.Folk.Plans.Count == 0);
            var again = g.S.Buildings.Find(b => b.Def.Type == BuildingType.Palisade);
            Assert.IsNotNull(again);
            Assert.That(Vec2.Distance(again.Position, wall.Position), Is.LessThan(0.01f));
        }

        [Test]
        public void CancelledPlanReturnsMaterials()
        {
            var g = Camp();
            Settle(g, 10, Job.Builder);
            var tower = BuildingDef.Get(BuildingType.Tower);
            foreach (var p in tower.Cost.Parts) g.S.Bag.Add(p.Item, p.Count);
            var plan = g.S.Mark(tower, g.S.Heart.Position + new Vec2(7, 0), 0f, g.Map, out var r);
            Assert.IsNotNull(plan, r.Message);
            Run(g, 60f, () => plan.Progress > 0.2f);
            Assert.IsTrue(plan.Paid);
            Assert.AreEqual(0, g.S.Bag.Count(ItemId.Wood));
            g.S.Cancel(plan);
            foreach (var p in tower.Cost.Parts) Assert.AreEqual(p.Count, g.S.Bag.Count(p.Item));
        }

        [Test]
        public void FarmerNeedsFarmAndWaterDoublesHarvest()
        {
            int Harvest(int water)
            {
                var g = Camp(0, new GameConfig { DayLength = 3000f });
                var v = Settle(g, 3, Job.Farmer);
                Run(g, 5f);
                StringAssert.Contains("ферма", v.Status);
                Put(g, BuildingType.Farm, g.S.Heart.Position + new Vec2(8, 0));
                var chest = Put(g, BuildingType.Chest, g.S.Heart.Position + new Vec2(4, 0));
                g.S.Bag.Restore(new List<ItemStack>());
                chest.Storage.Add(ItemId.Water, water);
                Run(g, 1000f);
                return Stored(g, ItemId.Food) + v.Carried.Count;
            }
            int dry = Harvest(0), wet = Harvest(30);
            TestContext.WriteLine($"За 1000 с: без воды {dry}, с водой {wet}");
            Assert.That(dry, Is.InRange(8, 12));
            Assert.That(wet, Is.InRange(dry * 2 - 3, dry * 2 + 2));
        }

        [Test]
        public void WaterCarrierWalksToRealStreamAndDistanceMatters()
        {
            int Water(int camp, out float far)
            {
                var g = Camp(camp, new GameConfig { DayLength = 3000f });
                Put(g, BuildingType.Chest, g.S.Heart.Position + new Vec2(4, 0));
                g.S.Bag.Restore(new List<ItemStack>());
                var v = Settle(g, 7, Job.WaterCarrier);
                float most = 0f;
                bool wet = false;
                Run(g, 1000f, () =>
                {
                    most = Math.Max(most, Vec2.Distance(v.Position, g.S.Heart.Position));
                    // Стоит на сухом берегу, вода не дальше вытянутой с ведром руки.
                    if (v.Brain.Errand is FetchWater f && v.Status == "Набирает воду") wet |= g.Map.WaterDepth(v.Position) < 0.1f && g.Map.WaterDepth(f.Face) > 0.05f && Vec2.Distance(v.Position, f.Face) < 2.1f;
                    return false;
                });
                far = most;
                Assert.IsTrue(wet, $"лагерь {camp}: воду набрал не у воды");
                Assert.That(g.FolkDeepest, Is.LessThan(0.95f));
                Assert.That(g.FolkJump, Is.LessThan(0.02f));
                return Stored(g, ItemId.Water);
            }
            int near = Water(0, out float a), distant = Water(4, out float b);
            TestContext.WriteLine($"За 1000 с: ручей в {a:0} м — {near} воды, в {b:0} м — {distant}");
            Assert.That(b, Is.GreaterThan(a));
            Assert.That(near, Is.GreaterThan(distant));
            Assert.That(distant, Is.GreaterThan(3));
        }

        /// <summary>Застигнутый сумерками на любом деле бросает его и к ночи уже в хижине.</summary>
        [TestCase(Job.Farmer), TestCase(Job.Woodcutter), TestCase(Job.Builder), TestCase(Job.WaterCarrier)]
        public void DuskInterruptsWork(Job job)
        {
            var g = Camp();
            var at = g.S.Heart.Position;
            Put(g, BuildingType.Hut, at + new Vec2(-9f, 6f), 180f);
            Put(g, BuildingType.Farm, at + new Vec2(9f, 6f));
            var v = Settle(g, 2, job);
            if (job == Job.Builder)
            {
                foreach (var p in BuildingDef.Get(BuildingType.Storage).Cost.Parts) g.S.Bag.Add(p.Item, p.Count);
                for (int i = 0; i < 40 && g.S.Folk.Plans.Count == 0; i++) g.S.Mark(BuildingDef.Get(BuildingType.Storage), at + Vec2.FromYaw(i * 30f) * (14f + i * 0.3f), 0f, g.Map, out _);
                Assert.AreEqual(1, g.S.Folk.Plans.Count);
            }
            Run(g, 60f, () => v.Brain.Errand != null && v.Status == v.Brain.Errand.Doing);
            // Сумерки наступают посреди работы, а не между делами.
            g.S.Cycle.SkipTo(job == Job.WaterCarrier ? 200f : Settlement.HideBefore + 4f);
            Run(g, 220f, () => g.S.Cycle.Phase != DayPhase.Day || g.S.Cycle.TimeToNight < 2f);
            Assert.IsNotNull(v.Inside, $"{Jobs.Name(job)}: {v.Status}, до сердца {Vec2.Distance(v.Position, at):0} м");
        }

        [Test]
        public void CiviliansHideAndGuardFights()
        {
            var g = Camp();
            var hut = Put(g, BuildingType.Hut, g.S.Heart.Position + new Vec2(10, 0));
            var cutter = Settle(g, 9, Job.Woodcutter);
            var guard = Settle(g, 4, Job.Guard);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(2.4f, 2.4f);
            Run(g, 30f);
            g.S.Cycle.SkipTo(Settlement.HideBefore - 1f);
            Run(g, Settlement.HideBefore, () => cutter.Inside != null);
            Assert.AreEqual(hut, cutter.Inside, cutter.Status);
            Assert.IsFalse(cutter.Exposed);
            Run(g, 200f, () => g.S.Kills > 0);
            Assert.AreEqual(1, g.S.Kills, $"стражник не справился с первым мертвецом: {guard.Status}, здоровье {guard.Health:0}");
            Run(g, 60f, () => g.S.Cycle.Phase == DayPhase.Day);
            Run(g, 20f);
            Assert.IsNull(cutter.Inside, "утром выходит на работу");
            Assert.That(g.S.Heart.Health, Is.GreaterThan(g.S.Heart.Def.MaxHealth * 0.8f));
        }

        [Test]
        public void WoundedGetsUpAtDawnAndNobodyDies()
        {
            var g = Camp();
            var v = Settle(g, 3, Job.None);
            g.S.Folk.Wound(v, 1000f);
            Assert.IsTrue(v.Wounded);
            Assert.IsFalse(v.Exposed);
            var at = v.Position;
            Run(g, 20f);
            Assert.AreEqual(at, v.Position, "раненый не ходит");
            Game.ToNight(g.S);
            Run(g, 5f);
            foreach (var e in g.S.Enemies.ToArray()) g.S.StrikeEnemy(e, 1e6f, e.Position);
            Run(g, 60f, () => g.S.Cycle.Phase == DayPhase.Day);
            Assert.IsFalse(v.Wounded);
            Assert.AreEqual(12, g.S.Folk.People.Count);
        }

        [Test]
        public void MorningMealsComeFromStoresAndHungerSlowsWork()
        {
            var g = Camp();
            var chest = Put(g, BuildingType.Chest, g.S.Heart.Position + new Vec2(4, 0));
            var a = Settle(g, 1, Job.None); var b = Settle(g, 2, Job.None);
            chest.Storage.Add(ItemId.Food, 3);
            chest.Storage.Add(ItemId.Water, 1);
            g.S.Bag.Restore(new List<ItemStack> { new ItemStack(ItemId.Food, 5) });
            g.S.Folk.Morning();
            Assert.AreEqual(1, chest.Storage.Count(ItemId.Food), "сначала едят из сундука");
            Assert.AreEqual(5, g.S.Bag.Count(ItemId.Food));
            Assert.AreEqual(0, chest.Storage.Count(ItemId.Water));
            Assert.AreEqual(1, new[] { a, b }.Count(v => v.Hungry));
            chest.Storage.Add(ItemId.Water, 1);
            Run(g, 15f);
            Assert.AreEqual(0, new[] { a, b }.Count(v => v.Hungry), "накормили позже: снова работает в полную силу");
        }

        [Test]
        public void SaveKeepsVillagersAndPlans()
        {
            var g = Camp();
            Put(g, BuildingType.Hut, g.S.Heart.Position + new Vec2(10, 0));
            Settle(g, 9, Job.Woodcutter);
            Settle(g, 10, Job.Builder);
            Assert.IsTrue(g.S.Folk.Call(g.S.Folk.Get(5), out _));
            g.S.Mark(BuildingDef.Get(BuildingType.Tower), g.S.Heart.Position + new Vec2(-7, 0), 30f, g.Map, out _);
            Run(g, 90f);
            string text = SaveCodec.Encode(g.S);
            var s = SaveCodec.Decode(text, g.S.Config, g.Map.Grid);
            Assert.AreEqual(text, SaveCodec.Encode(s), "загрузка и запись дают тот же файл");
            Assert.AreEqual(3, s.Folk.Count);
            Assert.AreEqual(Job.Builder, s.Folk.Get(10).Job);
            Assert.AreEqual(1, s.Folk.Plans.Count);
            // Партия продолжается с того же места.
            g.S = s;
            g.Map.Harvest = s.Harvest;
            s.Folk.Enter(g.Map);
            Run(g, 300f, () => s.Folk.Get(5).Settled);
            Assert.IsTrue(s.Folk.Get(5).Settled, s.Folk.Get(5).Status);
        }

        [Test]
        public void ReloadInsideHouseDoesNotTrapSurvivor()
        {
            var g = Camp();
            var v = g.S.Folk.Get(5);
            Assert.IsTrue(g.S.Folk.Call(v, out _));
            Run(g, 1.5f);
            var s = SaveCodec.Decode(SaveCodec.Encode(g.S), g.S.Config, g.Map.Grid);
            g.S = s;
            g.Map.Harvest = s.Harvest;
            s.Folk.Enter(g.Map);
            Run(g, 300f, () => s.Folk.Get(5).Settled);
            Assert.IsTrue(s.Folk.Get(5).Settled, s.Folk.Get(5).Status);
        }

        [Test]
        public void OldSaveWithoutVillagersLoads()
        {
            var g = Camp();
            string text = SaveCodec.Encode(g.S);
            int a = text.IndexOf("\"folk\"", StringComparison.Ordinal), b = text.IndexOf("\"opened\"", StringComparison.Ordinal);
            Assert.That(a, Is.GreaterThan(0));
            var s = SaveCodec.Decode(text.Substring(0, a) + text.Substring(b), g.S.Config, g.Map.Grid);
            Assert.AreEqual(0, s.Folk.Count);
            Assert.AreEqual(12, s.Folk.HiddenCount);
        }
    }
}
