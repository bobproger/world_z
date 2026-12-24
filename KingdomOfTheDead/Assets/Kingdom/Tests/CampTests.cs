using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Военный лагерь, лучники, мечники и беженцы: по списку проверок из требований владельца.</summary>
    public class CampTests
    {
        const float Dt = 0.1f;

        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        static HeadlessGame Yard(GameConfig config = null)
        {
            var g = new HeadlessGame(TestMap.Fresh(), 5, config) { Bot = null };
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

        /// <summary>Ставит постройку на ближайшее свободное место.</summary>
        static Building Put(HeadlessGame g, BuildingType type, Vec2 at)
        {
            var def = BuildingDef.Get(type);
            foreach (var p in def.Cost.Parts) g.S.Bag.Add(p.Item, p.Count);
            for (int i = 0; i < 400; i++)
            {
                var b = g.S.Build(def, at + Vec2.FromYaw(i * 137.5f) * (i * 0.12f), 0f, g.Map, out _);
                if (b != null) return b;
            }
            throw new Exception(def.Name + ": места нет");
        }

        static Building Camp(HeadlessGame g, float x = 14f) => Put(g, BuildingType.Camp, g.S.Heart.Position + new Vec2(x, 0f));

        static Villager Settle(HeadlessGame g, int id)
        {
            var v = g.S.Folk.Admit(id);
            v.Stage = VillagerStage.Settled;
            v.Position = g.S.Heart.Position + Vec2.FromYaw(id * 60f) * 4f;
            v.Elevation = g.Map.Elevation(v.Position);
            return v;
        }

        static void Pay(HeadlessGame g, Job trade) { foreach (var p in CampRules.Price(trade).Parts) Assert.AreEqual(0, g.S.Bag.Add(p.Item, p.Count), "сумка мала"); }

        static bool Teach(HeadlessGame g, Building camp, Villager v, Job trade, out string problem) { Pay(g, trade); return g.S.Folk.Train(camp, v, trade, out problem); }

        static Villager Soldier(HeadlessGame g, Building camp, int id, Job trade)
        {
            var v = Settle(g, id);
            Assert.IsTrue(Teach(g, camp, v, trade, out string problem), problem);
            g.S.Folk.Graduate(v);
            return v;
        }

        static Enemy Dead(HeadlessGame g, Vec2 at, ZombieType type = ZombieType.Ordinary) => g.S.RestoreEnemy(type, at, g.Map.Elevation(at), 180f, ZombieDef.Get(type).Health, 9000 + g.S.Enemies.Count);

        static HeadlessGame Reload(HeadlessGame g)
        {
            string text = SaveCodec.Encode(g.S);
            var s = SaveCodec.Decode(text, g.S.Config, g.Map.Grid);
            Assert.AreEqual(text, SaveCodec.Encode(s), "загрузка и запись дают тот же файл");
            g.S = s;
            g.Map.Harvest = s.Harvest;
            s.Folk.Enter(g.Map);
            return g;
        }

        // ---------------------------------------------------------------- лагерь

        [TestCase(1, 5)] [TestCase(2, 10)] [TestCase(3, 20)] [TestCase(4, 30)] [TestCase(5, 50)]
        public void CampHoldsExactlyItsCapacity(int level, int places)
        {
            var g = Yard();
            var camp = Camp(g);
            camp.SetLevel(level, false);
            Assert.AreEqual(places, CampRules.Capacity(level));
            for (int i = 0; i < places; i++)
            {
                var v = Settle(g, 200 + i);
                Assert.IsTrue(Teach(g, camp, v, i % 2 == 0 ? Job.Archer : Job.Swordsman, out string problem), $"{i}: {problem}");
                // Готовые бойцы и ученики занимают одни и те же места.
                if (i % 3 == 0) g.S.Folk.Graduate(v);
            }
            Assert.AreEqual(places, g.S.Folk.Enlisted(camp));
            Assert.IsFalse(Teach(g, camp, Settle(g, 900), Job.Archer, out string full));
            StringAssert.Contains("Лагерь полон", full);
            Assert.AreEqual(places, g.S.Folk.Enlisted(camp));
        }

        [Test]
        public void ThreeArchersAndTwoSwordsmenFillFirstLevel()
        {
            var g = Yard();
            var camp = Camp(g);
            var people = Enumerable.Range(1, 6).Select(id => Settle(g, id)).ToArray();
            int all = g.S.Folk.People.Count;
            for (int i = 0; i < 5; i++) Assert.IsTrue(Teach(g, camp, people[i], i < 3 ? Job.Archer : Job.Swordsman, out string problem), problem);
            int wood = g.S.Bag.Count(ItemId.Wood);
            Pay(g, Job.Archer);
            Assert.IsFalse(g.S.Folk.Train(camp, people[5], Job.Archer, out string sixth));
            Assert.AreEqual("Лагерь полон: 5 из 5", sixth);
            Assert.Greater(g.S.Bag.Count(ItemId.Wood), wood, "за отказ не берут");
            float time = Run(g, 400f, () => g.S.Folk.Soldiers == 5);
            TestContext.WriteLine($"Пятеро обучены за {time:0} с; двое занимаются сразу");
            Assert.AreEqual(5, g.S.Folk.Soldiers, string.Join("; ", people.Select(v => v.Name + ": " + v.Status)));
            Assert.AreEqual(3, people.Count(v => v.Job == Job.Archer));
            Assert.AreEqual(2, people.Count(v => v.Job == Job.Swordsman));
            Assert.AreEqual(all, g.S.Folk.People.Count, "бойцы — те же люди, а не новые");
            Assert.AreEqual(5, g.S.Folk.Enlisted(camp));
            Assert.IsFalse(Teach(g, camp, people[5], Job.Swordsman, out _));
        }

        [Test]
        public void SecondCampOpensAtFifthHeartAndThirdNever()
        {
            var g = Yard();
            var def = BuildingDef.Get(BuildingType.Camp);
            Camp(g);
            var far = g.S.Heart.Position + new Vec2(-16f, 0f);
            for (int level = 1; level <= 4; level++)
            {
                g.S.Heart.SetLevel(level, false);
                var r = g.S.CheckPlan(def, far, 0f, g.Map);
                Assert.AreEqual(PlacementError.Locked, r.Error, "сердце " + level);
                StringAssert.Contains("уровня 5", r.Message);
            }
            g.S.Heart.SetLevel(5, false);
            Assert.AreEqual(5, g.S.Heart.Level, "пятый уровень сердца есть");
            var second = Camp(g, -16f);
            Assert.AreEqual(2, g.S.Buildings.Count(b => b.Def.Type == BuildingType.Camp));
            var third = g.S.CheckPlan(def, g.S.Heart.Position + new Vec2(0f, 22f), 0f, g.Map);
            Assert.AreEqual(PlacementError.Locked, third.Error);
            Assert.AreEqual("Больше двух лагерей не бывает", third.Message);
            // Снесли второй — на его место можно поставить другой.
            Assert.IsTrue(g.S.Demolish(second, out string problem), problem);
            Assert.AreEqual(1, g.S.Buildings.Count(b => b.Def.Type == BuildingType.Camp));
            Camp(g, -16f);
        }

        [Test]
        public void PlannedCampTakesThePlaceToo()
        {
            var g = Yard();
            Settle(g, 1);
            var def = BuildingDef.Get(BuildingType.Camp);
            Plan plan = null;
            for (int i = 0; i < 400 && plan == null; i++) plan = g.S.Mark(def, g.S.Heart.Position + new Vec2(14f, 0f) + Vec2.FromYaw(i * 137.5f) * (i * 0.12f), 0f, g.Map, out _);
            Assert.IsNotNull(plan);
            Assert.AreEqual(PlacementError.Locked, g.S.CheckPlan(def, g.S.Heart.Position + new Vec2(-16f, 0f), 0f, g.Map).Error);
            g.S.Cancel(plan);
            Assert.AreNotEqual(PlacementError.Locked, g.S.CheckPlan(def, g.S.Heart.Position + new Vec2(-16f, 0f), 0f, g.Map).Error);
        }

        [Test]
        public void CancelReturnsMaterialsAndPlaceButGraduatesStay()
        {
            var g = Yard();
            var camp = Camp(g);
            var v = Settle(g, 1);
            Assert.AreEqual(0, g.S.Bag.Count(ItemId.Cloth));
            Assert.IsFalse(g.S.Folk.Train(camp, v, Job.Archer, out string poor));
            StringAssert.Contains("Не хватает", poor);
            Assert.IsTrue(Teach(g, camp, v, Job.Archer, out string problem), problem);
            Assert.AreEqual(0, g.S.Bag.Count(ItemId.Cloth), "плата вперёд");
            Assert.IsFalse(Teach(g, camp, v, Job.Swordsman, out string twice));
            StringAssert.Contains("уже учится", twice);
            Run(g, 40f);
            Assert.Greater(v.Drill, 0.05f, v.Status);
            int cloth = g.S.Bag.Count(ItemId.Cloth);
            Assert.IsTrue(g.S.Folk.CancelTraining(v, out problem), problem);
            Assert.AreEqual(cloth + 2, g.S.Bag.Count(ItemId.Cloth), "материал вернулся");
            Assert.AreEqual(Job.None, v.Job);
            Assert.AreEqual(0, g.S.Folk.Enlisted(camp));
            Assert.IsFalse(g.S.Folk.CancelTraining(v, out _));
            Assert.IsTrue(Teach(g, camp, v, Job.Swordsman, out problem), problem);
            Assert.AreEqual(0f, v.Drill, "сначала, а не с середины");
            g.S.Folk.Graduate(v);
            Assert.IsFalse(g.S.Folk.CancelTraining(v, out string late));
            Assert.AreEqual("Обучение уже закончено", late);
            Assert.AreEqual(Job.Swordsman, v.Job);
        }

        [Test]
        public void OrdinaryJobsNeverTouchSoldiers()
        {
            var g = Yard();
            var camp = Camp(g);
            var v = Settle(g, 1);
            g.S.Folk.Assign(v, Job.Archer);
            Assert.AreEqual(Job.None, v.Job, "бойцом делает только лагерь");
            CollectionAssert.IsSubsetOf(Jobs.All, new[] { Job.Woodcutter, Job.Builder, Job.Farmer, Job.WaterCarrier, Job.Miner });
            Assert.IsTrue(Teach(g, camp, v, Job.Swordsman, out string problem), problem);
            g.S.Folk.Assign(v, Job.Farmer);
            Assert.AreEqual(Job.None, v.Job, "ученик сначала отменяет обучение");
            g.S.Folk.Graduate(v);
            g.S.Folk.Assign(v, Job.Farmer);
            Assert.AreEqual(Job.Swordsman, v.Job, "специальность навсегда");
            Assert.IsFalse(Teach(g, camp, v, Job.Archer, out _));
            Assert.IsFalse(Teach(g, camp, Settle(g, 2), Job.Guard, out _), "третьей военной специальности нет");
            Assert.IsFalse(Teach(g, camp, g.S.Folk.Get(3), Job.Archer, out _), "учат только своих жителей");
            Assert.IsFalse(Teach(g, g.S.Heart, Settle(g, 4), Job.Archer, out _), "сердце не учит");
        }

        [Test]
        public void SaveKeepsCampTradeProgressAndOrder()
        {
            var g = Yard();
            var camp = Camp(g);
            g.S.Heart.SetLevel(2, false);
            camp.SetLevel(2, false);
            Soldier(g, camp, 1, Job.Archer); Soldier(g, camp, 105, Job.Swordsman);
            var pupil = Settle(g, 107);
            Assert.IsTrue(Teach(g, camp, pupil, Job.Archer, out _));
            Run(g, 40f);
            g.S.Folk.Command(camp, CampOrder.Stay);
            float drill = pupil.Drill;
            Assert.Greater(drill, 0f);
            string name = pupil.Name;
            Reload(g);
            camp = g.S.Buildings.Find(b => b.Def.Type == BuildingType.Camp);
            Assert.AreEqual(CampOrder.Stay, camp.Order);
            Assert.AreEqual(2, camp.Level);
            Assert.AreEqual(3, g.S.Folk.Enlisted(camp));
            Assert.AreEqual(Job.Archer, g.S.Folk.Get(1).Job);
            Assert.AreEqual(Job.Swordsman, g.S.Folk.Get(105).Job);
            pupil = g.S.Folk.Get(107);
            Assert.AreEqual(name, pupil.Name);
            Assert.AreEqual(Job.Archer, pupil.Trade);
            Assert.AreEqual(drill, pupil.Drill, 1e-3f);
            Run(g, 200f, () => pupil.Soldier);
            Assert.AreEqual(Job.Archer, pupil.Job, "доучился после загрузки: " + pupil.Status);
        }

        [Test]
        public void LostCampSendsPupilsHomeAndSoldiersToTheOther()
        {
            var g = Yard();
            g.S.Heart.SetLevel(5, false);
            var first = Camp(g);
            var soldier = Soldier(g, first, 1, Job.Swordsman);
            var pupil = Settle(g, 2);
            Assert.IsTrue(Teach(g, first, pupil, Job.Archer, out _));
            Assert.IsTrue(g.S.Demolish(first, out string problem), problem);
            Assert.IsFalse(pupil.Training);
            Assert.IsNull(pupil.Camp);
            Assert.IsTrue(soldier.Soldier);
            Assert.IsNull(soldier.Camp);
            var second = Camp(g, -16f);
            Run(g, 1f);
            Assert.AreEqual(second, soldier.Camp, "бойца принял другой лагерь");
        }

        // ---------------------------------------------------------------- бойцы

        [Test]
        public void SwordsmenObeyTheOrder()
        {
            var g = Yard();
            var camp = Camp(g);
            var v = Soldier(g, camp, 1, Job.Swordsman);
            g.S.Folk.Command(camp, CampOrder.Stay);
            Run(g, 40f);
            Assert.Less(Vec2.Distance(v.Position, camp.Position), 9f, v.Status);
            g.S.Folk.Command(camp, CampOrder.Follow);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(-22f, -6f);
            Run(g, 60f, () => Vec2.Distance(v.Position, g.S.Hero.Position) < 4.5f);
            Assert.Less(Vec2.Distance(v.Position, g.S.Hero.Position), 4.6f, "идёт за героем: " + v.Status);
            // Рядом с героем появляется мертвец: мечник бросает строй и рубит.
            var e = Dead(g, g.S.Hero.Position + new Vec2(-5f, 0f));
            float hp = e.Health;
            Run(g, 40f, () => !e.Alive);
            Assert.IsFalse(e.Alive, $"{v.Status}, осталось {e.Health:0} из {hp:0}");
            // До дальнего мертвеца, который не угрожает герою, ему дела нет.
            var other = Dead(g, g.S.Heart.Position + new Vec2(26f, 0f));
            Run(g, 3f);
            Assert.IsFalse(v.Brain.Errand is Fight, v.Status);
            other.Health = 0f;
            g.S.Folk.Command(camp, CampOrder.Guard);
            Run(g, 60f, () => Vec2.Distance(v.Position, g.S.Heart.Position) < 11f);
            Assert.Less(Vec2.Distance(v.Position, g.S.Heart.Position), 11f, "вернулся охранять: " + v.Status);
        }

        [Test]
        public void ArchersTakeSeparateFreeSeatsClimbAndShoot()
        {
            var g = Yard();
            var camp = Camp(g);
            var tower = Put(g, BuildingType.Tower, g.S.Heart.Position + new Vec2(-7f, 0f));
            var archers = new[] { 1, 2, 3 }.Select(id => Soldier(g, camp, id, Job.Archer)).ToArray();
            Run(g, 20f);
            Assert.IsTrue(archers.All(v => v.Perch == null), "днём на башне делать нечего");
            g.S.Cycle.SkipTo(Settlement.HideBefore);
            float floor = g.S.Anchor(tower).Floor, deck = g.S.Anchor(tower).Deck, jump = 0f;
            var last = archers.ToDictionary(v => v, v => v.Position);
            for (float t = 0f; t < 60f && archers.Count(v => v.Perch == tower && !v.Brain.OnLadder) < 2; t += 0.05f)
            {
                g.Step(0.05f);
                foreach (var v in archers) { jump = Math.Max(jump, Vec2.Distance(last[v], v.Position)); last[v] = v.Position; }
            }
            TestContext.WriteLine($"Самый большой шаг за 0,05 с: {jump:0.00} м");
            Assert.Less(jump, 0.4f, "никто не телепортируется на башню");
            var up = archers.Where(v => v.Perch == tower).ToArray();
            Assert.AreEqual(2, CampRules.Seats(tower));
            Assert.AreEqual(2, up.Length, "на первой башне два места: " + string.Join("; ", archers.Select(v => v.Status)));
            Assert.AreNotEqual(up[0].Seat, up[1].Seat);
            Assert.Greater(Vec2.Distance(up[0].Position, up[1].Position), 1f, "стоят порознь");
            Assert.Greater(deck - floor, 3f);
            foreach (var v in up)
            {
                Assert.AreEqual(deck, v.Elevation, 0.01f);
                Assert.IsFalse(v.Exposed, "снизу их не достать");
                Assert.Greater(Vec2.Distance(v.Position, g.S.Anchor(tower).Hold), 0.9f, "середина площадки остаётся герою");
            }
            // Герой поднимается к ним: его место свободно.
            var entry = g.S.Anchor(tower);
            g.S.Hero.Position = entry.Entry; g.S.Hero.Elevation = entry.Floor;
            Assert.IsNull(g.S.ToggleStation(tower));
            g.S.ToggleStation(null);
            // Сохранение на башне.
            Reload(g);
            tower = g.S.Buildings.Find(b => b.Def.Type == BuildingType.Tower);
            Assert.AreEqual(2, g.S.Folk.People.Count(v => v.Perch == tower));
            // Стрельба: стрела вылетает и ранит.
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(3f, 0f);
            int shots = 0;
            g.S.ArmoryLaunched += _ => shots++;
            var target = Dead(g, tower.Position + new Vec2(-13f, 0f), ZombieType.Mutant);
            Run(g, 12f, () => target.Health < target.Def.Health * 0.6f);
            Assert.Greater(shots, 2);
            Assert.Less(target.Health, target.Def.Health, "стрелы ранят");
            // Башню сломали: лучники внизу, живы.
            g.S.MirrorRemove(tower);
            foreach (var v in g.S.Folk.People.Where(v => v.Job == Job.Archer))
            {
                Assert.IsNull(v.Perch);
                Assert.AreEqual(g.Map.Elevation(v.Position), v.Elevation, 0.6f);
            }
        }

        [Test]
        public void FiveArchersManFiveOfTenTowersAndOnlyThoseShoot()
        {
            var g = Yard();
            var camp = Camp(g);
            var towers = new List<Building>();
            for (int i = 0; i < 10; i++) towers.Add(Put(g, BuildingType.Tower, g.S.Heart.Position + Vec2.FromYaw(i * 36f + 18f) * 13f));
            var archers = new[] { 1, 2, 3, 4, 5 }.Select(id => Soldier(g, camp, id, Job.Archer)).ToArray();
            g.S.Cycle.SkipTo(Settlement.HideBefore);
            Run(g, 80f, () => archers.All(v => v.Perch != null && !v.Brain.OnLadder));
            var manned = towers.Where(g.S.Folk.Manned).ToArray();
            Assert.AreEqual(5, manned.Length, "каждый на своей башне: " + string.Join("; ", archers.Select(v => v.Status)));
            var from = new List<Vec2>();
            g.S.ArmoryLaunched += a => from.Add(a.From);
            foreach (var t in towers) Dead(g, t.Position + (t.Position - g.S.Heart.Position).Normalized * 6f, ZombieType.Mutant);
            Run(g, 12f);
            Assert.Greater(from.Count, 5);
            foreach (var p in from) Assert.IsTrue(manned.Any(t => Vec2.Distance(t.Position, p) < 1.6f), "стрела вылетела с пустой башни");
        }

        [Test]
        public void ArchersComeDownWhenItIsQuiet()
        {
            var g = Yard();
            var camp = Camp(g);
            var tower = Put(g, BuildingType.Tower, g.S.Heart.Position + new Vec2(-7f, 0f));
            var v = Soldier(g, camp, 1, Job.Archer);
            g.S.Cycle.SkipTo(Settlement.HideBefore);
            Run(g, 60f, () => v.Perch != null && !v.Brain.OnLadder);
            Assert.AreEqual(tower, v.Perch, v.Status);
            Run(g, 200f, () => g.S.Cycle.Phase == DayPhase.Night);
            Run(g, 200f, () => { foreach (var e in g.S.Enemies.ToArray()) if (e.Alive) g.S.StrikeEnemy(e, 1e6f, e.Position); return g.S.Cycle.Phase == DayPhase.Day; });
            Run(g, 40f, () => v.Perch == null);
            Assert.IsNull(v.Perch, "утром спускается: " + v.Status);
            Run(g, 30f);
            Assert.Less(Vec2.Distance(v.Position, camp.Position), 12f, v.Status);
            Assert.Less(MathF.Abs(v.Elevation - g.Map.Elevation(v.Position)), 0.6f);
        }

        [Test]
        public void ArmyDefendsTheHeartAtNight()
        {
            var g = Yard();
            var camp = Camp(g);
            Put(g, BuildingType.Tower, g.S.Heart.Position + new Vec2(-7f, 0f));
            for (int id = 1; id <= 5; id++) Soldier(g, camp, id, id <= 2 ? Job.Archer : Job.Swordsman);
            Game.ToNight(g.S);
            Run(g, 240f, () => g.S.Cycle.Phase == DayPhase.Day);
            TestContext.WriteLine($"Убито {g.S.Kills} из {g.S.Wave.Total}, сердце {g.S.Heart.Health:0}, раненых {g.S.Folk.People.Count(v => v.Wounded)}");
            Assert.AreEqual(DayPhase.Day, g.S.Cycle.Phase, "первая ночь отбита без героя");
            Assert.Greater(g.S.Heart.Health, g.S.Heart.MaxHealth * 0.8f);
        }

        // ---------------------------------------------------------------- беженцы

        [Test]
        public void RefugeesComeOnlyForFreeBedsAndFood()
        {
            var g = Yard();
            var s = g.S;
            Assert.AreEqual(2, s.Folk.Beds);
            s.Bag.Remove(ItemId.Food, 999);
            Run(g, 220f);
            Assert.AreEqual(0, s.Folk.Count, "без еды никто не идёт");
            s.Bag.Add(ItemId.Food, 12);
            float seen = 999f;
            s.Folk.Called += v => seen = Math.Min(seen, Vec2.Distance(v.Position, s.Hero.Position));
            float first = Run(g, 300f, () => s.Folk.Settled == 1);
            Assert.AreEqual(1, s.Folk.Settled, "пришёл первый");
            Assert.Greater(seen, 34f, "не появляется на глазах");
            Assert.GreaterOrEqual(s.Folk.People.Find(v => v.Settled).Def.Id, VillagerDef.FirstStranger);
            s.Cycle.SkipTo(500f);
            Run(g, 350f, () => s.Folk.Settled == 2);
            Assert.AreEqual(2, s.Folk.Settled);
            s.Cycle.SkipTo(500f);
            Run(g, 300f);
            Assert.AreEqual(2, s.Folk.Count, "мест больше нет — больше никто не идёт");
            Assert.AreEqual(12, s.Folk.HiddenCount, "выжившие деревни остались на своих местах");
            TestContext.WriteLine($"Первый беженец пришёл через {first:0} с после появления еды");
        }

        [Test]
        public void StrangersHaveOwnNamesAndSuitableBodies()
        {
            var people = Enumerable.Range(VillagerDef.FirstStranger, 110).Select(VillagerDef.Get).ToArray();
            var names = people.Select(v => v.Name).Concat(VillagerDef.All.Select(v => v.Name)).ToArray();
            Assert.AreEqual(names.Length, names.Distinct().Count(), "имена не повторяются: " + string.Join(", ", names.GroupBy(n => n).Where(n => n.Count() > 1).Select(n => n.Key)));
            foreach (var v in people) { Assert.AreEqual(v.Woman, VillagerDef.All[v.Body - 1].Woman, v.Name); Assert.LessOrEqual(v.Name.Length, 20, v.Name); }
            Assert.That(people.Count(v => v.Woman), Is.InRange(35, 75));
            Assert.IsNull(VillagerDef.Get(50));
            Assert.IsNull(VillagerDef.Get(-3));
        }
    }
}
