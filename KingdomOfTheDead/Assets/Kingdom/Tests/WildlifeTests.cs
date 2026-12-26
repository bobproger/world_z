using System;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Звери, сырое мясо, костёр и верша: по требованиям владельца.</summary>
    public class WildlifeTests
    {
        const float Dt = 1f / 30f;

        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        static HeadlessGame Fresh(GameConfig config = null)
        {
            var g = new HeadlessGame(TestMap.Fresh(), 5, config ?? new GameConfig { Refugees = false }) { Bot = null };
            g.S.Folk.Enter(g.Map);
            return g;
        }

        static HeadlessGame Yard()
        {
            var g = Fresh();
            g.Heart(g.Map.Camps[0].Position);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(2.6f, 0f);
            return g;
        }

        static float Run(HeadlessGame g, float limit, Func<bool> done = null, Action every = null, float dt = Dt)
        {
            float t = 0f;
            for (; t < limit && (done == null || !done()); t += dt) { every?.Invoke(); g.Step(dt); }
            return t;
        }

        static Beast First(HeadlessGame g, BeastKind kind) => g.S.Wild.Beasts.First(b => b.Def.Kind == kind && Vec2.Distance(b.Home, g.Map.VillageCenter) > 90f);

        static void Approach(HeadlessGame g, Beast b, float distance, float yaw = 0f)
        {
            g.S.Hero.Position = b.Position + Vec2.FromYaw(yaw) * distance;
            g.S.Hero.Elevation = g.Map.Elevation(g.S.Hero.Position);
            Run(g, 0.7f);
        }

        static Building Put(HeadlessGame g, BuildingType type, Vec2 at, float step = 0.12f)
        {
            var def = BuildingDef.Get(type);
            foreach (var p in def.Cost.Parts) g.S.Bag.Add(p.Item, p.Count);
            for (int i = 0; i < 900; i++)
            {
                var b = g.S.Build(def, at + Vec2.FromYaw(i * 137.5f) * (i * step), 0f, g.Map, out _);
                if (b != null) return b;
            }
            throw new Exception(def.Name + ": места нет");
        }

        [Test]
        public void IslandIsInhabitedTheSameWayEveryTime()
        {
            var a = Fresh(); var b = Fresh();
            Assert.AreEqual(a.S.Wild.Beasts.Count, b.S.Wild.Beasts.Count);
            for (int i = 0; i < a.S.Wild.Beasts.Count; i++) { Assert.AreEqual(a.S.Wild.Beasts[i].Home, b.S.Wild.Beasts[i].Home); Assert.AreEqual(a.S.Wild.Beasts[i].Def.Kind, b.S.Wild.Beasts[i].Def.Kind); }
            string count = string.Join(", ", BeastDef.All.Select(d => $"{d.Name}: {a.S.Wild.Beasts.Count(x => x.Def == d)}"));
            TestContext.WriteLine(count);
            foreach (var d in BeastDef.All) Assert.GreaterOrEqual(a.S.Wild.Beasts.Count(x => x.Def == d), 3, d.Name);
            Assert.LessOrEqual(a.S.Wild.Beasts.Count(x => x.Home.X < 1280f), 60);
            Assert.That(a.S.Wild.Beasts.Count(x => x.Home.X > 1280f), Is.InRange(8, 48), "и на новых землях есть на кого охотиться");
            // Поодиночке: двух зверей в одном месте не бывает.
            float gap = float.MaxValue;
            for (int i = 0; i < a.S.Wild.Beasts.Count; i++) for (int j = 0; j < i; j++) gap = Math.Min(gap, Vec2.Distance(a.S.Wild.Beasts[i].Home, a.S.Wild.Beasts[j].Home));
            TestContext.WriteLine($"ближе всего друг к другу: {gap:0} м, у старта в 80 м: {a.S.Wild.Beasts.Count(x => Vec2.Distance(x.Home, a.Map.Camps[0].Position) < 80f)}");
            Assert.GreaterOrEqual(gap, Wildlife.Apart - 0.01f);
            foreach (var x in a.S.Wild.Beasts) Assert.LessOrEqual(a.Map.WaterDepth(x.Home), 0f, "зверь живёт не в воде");
            // У старта и у каждого места для лагеря есть на кого охотиться.
            foreach (var c in a.Map.Camps.Select(c => c.Position).Append(a.Map.Start.Position)) Assert.GreaterOrEqual(a.S.Wild.Beasts.Count(x => Vec2.Distance(x.Home, c) < 125f), 2);
            var settled = Fresh(); settled.S.Folk.Enter(settled.Map);
            Assert.AreEqual(a.S.Wild.Beasts.Count, settled.S.Wild.Beasts.Count, "второй вход на карту не удваивает зверей");
        }

        [Test]
        public void OnlyBeastsNearTheHeroAreAlive()
        {
            var g = Fresh();
            var deer = First(g, BeastKind.Deer);
            Approach(g, deer, 40f);
            Assert.IsTrue(deer.Present);
            int awake = g.S.Wild.Beasts.Count(b => b.Present);
            TestContext.WriteLine("рядом живут: " + awake);
            Assert.LessOrEqual(awake, 8);
            foreach (var b in g.S.Wild.Beasts.Where(b => b.Present)) Assert.LessOrEqual(Vec2.Distance(b.Position, g.S.Hero.Position), Wildlife.Sleep + 6f);
            var far = g.S.Wild.Beasts.First(b => Vec2.Distance(b.Home, g.S.Hero.Position) > 200f);
            var was = far.Position;
            Run(g, 20f);
            Assert.AreEqual(was, far.Position, "далёкий зверь не ходит");
        }

        [Test]
        public void DeerRunsAwayFastAndCalmsDown()
        {
            var g = Fresh();
            var deer = First(g, BeastKind.Deer);
            Approach(g, deer, 30f);
            Assert.AreNotEqual(BeastState.Flee, deer.State);
            g.S.Hero.Position = deer.Position + new Vec2(4f, 0f);
            float top = 0f, from = Vec2.Distance(deer.Position, g.S.Hero.Position);
            Run(g, 4f, null, () => top = Math.Max(top, deer.Speed));
            Assert.Greater(top, HeroMotion.Run, "олень быстрее бегущего героя");
            Assert.Greater(Vec2.Distance(deer.Position, g.S.Hero.Position), from + 6f);
            g.S.Hero.Position = deer.Position + new Vec2(40f, 0f);
            float t = Run(g, 12f, () => deer.State != BeastState.Flee);
            Assert.Less(t, 6f, "вечной погони нет");
        }

        [Test]
        public void BoarWarnsThenChargesAndHurts()
        {
            var g = Fresh();
            var boar = First(g, BeastKind.Boar);
            Approach(g, boar, 20f);
            float full = g.S.Hero.Health;
            bool warned = false, gored = false;
            g.S.Gored += (b, r) => gored |= b == boar && r.Landed && r.Dealt > 0f;
            g.S.Hero.Position = boar.Position + new Vec2(3f, 0f);
            Run(g, 12f, () => gored, () => warned |= boar.State == BeastState.Alert);
            Assert.IsTrue(warned, "сперва предупреждает");
            Assert.IsTrue(gored, $"кабан не достал: {boar.State}, {Vec2.Distance(boar.Position, g.S.Hero.Position):0.0} м");
            Assert.Less(g.S.Hero.Health, full);
            Assert.Greater(BeastDef.Get(BeastKind.Boar).Damage, BeastDef.Get(BeastKind.Deer).Damage, "кабан опаснее оленя");
        }

        [Test]
        public void RunningIsHeardFromFartherThanSneaking()
        {
            float Heard(float speed)
            {
                var g = Fresh();
                var deer = First(g, BeastKind.Deer);
                Approach(g, deer, 26f);
                float d = 26f;
                Run(g, 30f, () => deer.State == BeastState.Flee || d < 1f, () => { d = Vec2.Distance(deer.Position, g.S.Hero.Position); g.S.Hero.Position += (deer.Position - g.S.Hero.Position).Normalized * speed * Dt; });
                return d;
            }
            float slow = Heard(1.5f), run = Heard(HeroMotion.Sprint);
            TestContext.WriteLine($"крадётся — {slow:0.0} м, бежит — {run:0.0} м");
            Assert.Greater(run, slow + 5f);
        }

        [Test]
        public void ShieldStopsTheBoar()
        {
            var g = Fresh();
            var boar = First(g, BeastKind.Boar);
            Approach(g, boar, 20f);
            HitReport hit = default;
            g.S.Gored += (b, r) => hit = r;
            g.S.Hero.Position = boar.Position + new Vec2(3f, 0f);
            Run(g, 12f, () => hit.Landed, () => { g.S.Hero.Blocking = true; g.S.Hero.Yaw = (boar.Position - g.S.Hero.Position).Yaw; });
            Assert.IsTrue(hit.Landed);
            Assert.IsTrue(hit.Blocked);
            Assert.Less(hit.Dealt, boar.Def.Damage * 0.5f);
        }

        [Test]
        public void HareStaysCalmAndDiesFromOneBlow()
        {
            var g = Fresh();
            var hare = First(g, BeastKind.Hare);
            Approach(g, hare, 1.5f);
            Run(g, 6f);
            Assert.AreNotEqual(BeastState.Flee, hare.State, "заяц не убегает от героя");
            var r = g.S.HeroStrike(hare, HeroAttack.All[0].Windows[0].Damage, g.S.Hero.Position);
            Assert.IsTrue(r.Killed);
            Assert.IsFalse(hare.Alive);
        }

        [Test]
        public void HenRunsAFewStepsAndStops()
        {
            var g = Fresh();
            var hen = First(g, BeastKind.Hen);
            Approach(g, hen, 20f);
            g.S.Hero.Position = hen.Position + new Vec2(1.2f, 0f);
            var from = hen.Position;
            Run(g, 0.4f);
            Assert.AreEqual(BeastState.Flee, hen.State);
            Run(g, 4f, () => hen.State != BeastState.Flee);
            float ran = Vec2.Distance(from, hen.Position);
            Assert.That(ran, Is.InRange(0.8f, 7f), "отбегает недалеко");
            // Подошли снова сразу же — вторую погоню не затевает.
            g.S.Hero.Position = hen.Position + new Vec2(1.2f, 0f);
            Run(g, 2.5f);
            Assert.AreNotEqual(BeastState.Flee, hen.State);
        }

        [Test]
        public void MeatWaitsWhereARunningBeastFalls()
        {
            var g = Fresh();
            var deer = First(g, BeastKind.Deer);
            Approach(g, deer, 20f);
            g.S.Hero.Position = deer.Position + new Vec2(3f, 0f);
            Run(g, 6f, () => deer.Speed > 5f);
            Assert.That(deer.Speed, Is.GreaterThan(5f), "олень разбежался");
            var at = deer.Position;
            g.S.HeroStrike(deer, 999f, at + new Vec2(1f, 0f));
            Assert.AreEqual(1, g.S.Piles.Count);
            float ahead = Vec2.Dot(g.S.Piles[0].Position - at, Vec2.FromYaw(deer.Yaw));
            Assert.That(ahead, Is.InRange(-0.01f, 2.4f), "добыча впереди, у туши, а не за спиной");
            Assert.That(MathF.Abs(g.S.Piles[0].Elevation - g.Map.Elevation(g.S.Piles[0].Position)), Is.LessThan(0.3f), "и лежит на земле");
        }

        [Test]
        public void KilledBeastLeavesMeatOnce()
        {
            var g = Fresh();
            var deer = First(g, BeastKind.Deer);
            Approach(g, deer, 20f);
            int blows = 0;
            while (deer.Alive && blows++ < 20) g.S.HeroStrike(deer, 24f, deer.Position + new Vec2(1f, 0f));
            Assert.LessOrEqual(blows, 4);
            g.S.HeroStrike(deer, 24f, deer.Position);
            Assert.AreEqual(1, g.S.Piles.Count);
            Assert.AreEqual(ItemId.RawMeat, g.S.Piles[0].Items[0].Item);
            Assert.AreEqual(deer.Def.Meat, g.S.Piles[0].Items[0].Count);
            Assert.AreEqual(deer.Def.Cloth, g.S.Piles.Sum(p => p.Items.Where(i => i.Item == ItemId.Cloth).Sum(i => i.Count)), "и шкура на ткань");
            foreach (var b in BeastDef.All) { Assert.Greater(b.Cloth, 0, b.Name); Assert.Greater(b.Meat, 0, b.Name); }
            g.S.Hero.Position = g.S.Piles[0].Position;
            var pile = g.S.Piles[0];
            Assert.IsTrue(g.S.PickUp(pile));
            Assert.AreEqual(deer.Def.Meat, g.S.Bag.Count(ItemId.RawMeat));
            Assert.AreEqual(0, g.S.Piles.Count);
            // Мясо забрали — тело скоро исчезает, а сырое не едят.
            Run(g, 6f, () => !deer.Present);
            Assert.IsFalse(deer.Present);
            g.S.Hero.Health = 50f;
            Assert.IsFalse(g.S.Use(ItemId.RawMeat, out string why));
            StringAssert.Contains("костре", why);
        }

        [Test]
        public void ArrowReachesTheDeer()
        {
            var g = Fresh();
            var deer = First(g, BeastKind.Deer);
            g.S.ArmoryObstructed = (a, h, b, j) => false;
            Approach(g, deer, 14f);
            var s = g.S;
            s.Bag.Add(ItemId.Bow, 1); s.Bag.Add(ItemId.Arrow, 10); s.Hero.Tool = ItemId.Bow;
            float before = deer.Health;
            for (int shot = 0; shot < 3 && deer.Health >= before; shot++)
            {
                float yaw = (deer.Position - s.Hero.Position).Yaw, pitch = MathF.Atan2(deer.Elevation + deer.Def.Aim - s.Hero.Elevation - 1.2f, Vec2.Distance(deer.Position, s.Hero.Position)) * Angles.Rad2Deg;
                s.Hero.Yaw = yaw;
                s.UseArmory(ArmoryAction.Begin, ItemId.Bow, 0, yaw, pitch);
                Run(g, 1.6f, null, () => { yaw = (deer.Position - s.Hero.Position).Yaw; s.Hero.Yaw = yaw; });
                Assert.AreEqual(ArmoryResult.Fired, s.UseArmory(ArmoryAction.Release, ItemId.Bow, deer.AimId, yaw, pitch));
                Run(g, 1.2f);
            }
            Assert.Less(deer.Health, before);
        }

        [Test]
        public void BeastsWalkAroundWallsAndWater()
        {
            var g = Yard();
            var home = g.S.Heart.Position;
            for (int i = 0; i < 4; i++) Put(g, BuildingType.Palisade, home + Vec2.FromYaw(i * 90f) * 9f);
            int bad = 0, checks = 0;
            foreach (var kind in new[] { BeastKind.Deer, BeastKind.Hen, BeastKind.Boar })
            {
                var b = g.S.Wild.Beasts.Where(x => x.Def.Kind == kind).OrderBy(x => Vec2.Distance(x.Home, home)).First();
                g.S.Hero.Position = b.Position + new Vec2(5f, 0f);
                Run(g, 40f, null, () =>
                {
                    g.S.Hero.Health = 100f;
                    if (Vec2.Distance(b.Position, g.S.Hero.Position) > 25f) g.S.Hero.Position = b.Position + Vec2.FromYaw(b.Yaw) * 4f;
                    foreach (var x in g.S.Wild.Beasts)
                    {
                        if (!x.Present || !x.Alive) continue;
                        checks++;
                        if (g.Map.WaterDepth(x.Position) > MapData.WadeDepth) bad++;
                        foreach (var w in g.S.Buildings) if (w.BlocksPath && w.Footprint.Contains(x.Position)) bad++;
                        foreach (var h in g.Map.Village) if (h.Footprint.Contains(x.Position)) bad++;
                    }
                });
            }
            Assert.Greater(checks, 1000);
            Assert.AreEqual(0, bad, "внутри стены, дома или в глубокой воде");
        }

        [Test]
        public void NewBeastComesAfterTheHunt()
        {
            var g = Fresh();
            var hare = First(g, BeastKind.Hare);
            Approach(g, hare, 10f);
            g.S.HeroStrike(hare, 50f, g.S.Hero.Position);
            var body = hare.Position;
            g.S.Hero.Position = body + new Vec2(150f, 0f);
            var home = hare.Home;
            Run(g, Wildlife.Return * 0.8f, null, null, 0.1f);
            Assert.IsFalse(hare.Alive, "сразу новый не появляется");
            Run(g, Wildlife.Return * 0.5f, () => hare.Alive, null, 0.1f);
            Assert.IsTrue(hare.Alive, "скоро в лесу другой");
            Assert.Greater(Vec2.Distance(home, hare.Home), 25f, "но не на том же месте");
            Assert.Greater(Vec2.Distance(g.S.Hero.Position, hare.Position), Wildlife.Sleep - 0.01f, "и не на глазах");
            foreach (var b in g.S.Wild.Beasts) if (b != hare) Assert.GreaterOrEqual(Vec2.Distance(b.Home, hare.Home), Wildlife.Apart - 0.01f);
        }

        [Test]
        public void SaveKeepsBeastsMeatFireAndCatch()
        {
            var g = Yard();
            var hare = First(g, BeastKind.Hare);
            Approach(g, hare, 10f);
            g.S.HeroStrike(hare, 50f, g.S.Hero.Position);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(2.6f, 0f);
            var fire = Put(g, BuildingType.Campfire, g.S.Heart.Position + new Vec2(6f, 0f));
            g.S.Bag.Add(ItemId.RawMeat, 5); g.S.Bag.Add(ItemId.Wood, 10);
            Assert.IsTrue(g.S.Tend(fire, out _)); Assert.IsTrue(g.S.Tend(fire, out _));
            Run(g, Hearth.CookTime * 1.5f);
            string text = SaveCodec.Encode(g.S);
            var s = SaveCodec.Decode(text, g.S.Config, g.Map.Grid);
            s.Folk.Enter(g.Map);
            Assert.AreEqual(text, SaveCodec.Encode(s));
            Assert.IsFalse(s.Wild.Get(hare.Id).Alive);
            Assert.AreEqual(1, s.Piles.Count(p => p.Items.Any(i => i.Item == ItemId.RawMeat)));
            var same = s.Buildings.First(b => b.Id == fire.Id);
            Assert.AreEqual(4, Hearth.Raw(same)); Assert.AreEqual(Hearth.Yield, Hearth.Ready(same));
            Assert.AreEqual(fire.Burn, same.Burn, 0.01f); Assert.AreEqual(fire.WorkProgress, same.WorkProgress, 0.01f);
        }

        [Test]
        public void CampfireCooksWaitsWithoutWoodAndLosesNothing()
        {
            var g = Yard();
            var s = g.S;
            var fire = Put(g, BuildingType.Campfire, s.Heart.Position + new Vec2(6f, 0f));
            s.Hero.Position = fire.Position + new Vec2(1.2f, 0f);
            foreach (var item in new[] { ItemId.Wood, ItemId.Food, ItemId.RawMeat }) s.Bag.Remove(item, s.Bag.Count(item));
            Assert.IsTrue(Hearth.Lit(fire), "новый костёр сразу горит на одном полене");
            Run(g, Hearth.LogTime + 1f);
            Assert.AreEqual(HearthStep.Light, s.HearthNext(fire));
            Assert.IsFalse(s.Tend(fire, out string cold)); StringAssert.Contains("дрова", cold);
            s.Bag.Add(ItemId.RawMeat, 6); s.Bag.Add(ItemId.Wood, 1);
            Assert.AreEqual(HearthStep.Put, s.HearthNext(fire));
            Assert.IsTrue(s.Tend(fire, out _));
            Assert.AreEqual(6, Hearth.Raw(fire)); Assert.AreEqual(0, s.Bag.Count(ItemId.RawMeat));
            Run(g, 20f);
            Assert.AreEqual(6, Hearth.Raw(fire), "без огня не готовится");
            Assert.AreEqual(HearthStep.Light, s.HearthNext(fire));
            Assert.IsTrue(s.Tend(fire, out _));
            Assert.IsTrue(Hearth.Lit(fire)); Assert.AreEqual(0, s.Bag.Count(ItemId.Wood));
            Run(g, Hearth.LogTime + 5f);
            Assert.IsFalse(Hearth.Lit(fire), "одного полена на всё не хватает");
            int done = (int)(Hearth.LogTime / Hearth.CookTime);
            Assert.AreEqual(done * Hearth.Yield, Hearth.Ready(fire)); Assert.AreEqual(6 - done, Hearth.Raw(fire), "сырое осталось на месте");
            float paused = fire.WorkProgress;
            Run(g, 10f);
            Assert.AreEqual(paused, fire.WorkProgress, "потух — готовка ждёт");
            Assert.AreEqual(HearthStep.Take, s.HearthNext(fire));
            Assert.IsTrue(s.Tend(fire, out _));
            Assert.AreEqual(done * Hearth.Yield, s.Bag.Count(ItemId.Food));
            s.Bag.Add(ItemId.Wood, 10);
            Assert.IsTrue(s.Tend(fire, out _));
            Run(g, Hearth.CookTime * 6f);
            Assert.AreEqual(0, Hearth.Raw(fire)); Assert.AreEqual((6 - done) * Hearth.Yield, Hearth.Ready(fire));
        }

        [Test]
        public void SettlementNeverSpendsWoodOrFoodFromTheFire()
        {
            var g = Yard();
            var s = g.S;
            var fire = Put(g, BuildingType.Campfire, s.Heart.Position + new Vec2(6f, 0f));
            fire.Storage.Add(ItemId.Wood, 5); fire.Storage.Add(ItemId.Food, 4);
            foreach (var item in new[] { ItemId.Wood, ItemId.Food }) s.Bag.Remove(item, s.Bag.Count(item));
            Assert.AreEqual(0, s.Resources().Count(ItemId.Wood)); Assert.AreEqual(0, s.Resources().Count(ItemId.Food));
        }

        [Test]
        public void FishTrapStandsAtWaterFillsUpAndStops()
        {
            var g = Yard();
            var s = g.S;
            var def = BuildingDef.Get(BuildingType.FishTrap);
            foreach (var p in def.Cost.Parts) s.Bag.Add(p.Item, p.Count * 2);
            Assert.IsNull(s.Build(def, s.Heart.Position + new Vec2(6f, 0f), 0f, g.Map, out var dry), "вдали от воды не ставится");
            StringAssert.Contains("воды", dry.Message);
            // Берег у каждого из ближайших к лагерям подходов к воде.
            Building trap = null;
            int shores = 0;
            foreach (var water in g.Map.WaterAccess.Where(w => Vec2.Distance(w.Position, s.Heart.Position) < 170f))
            {
                bool any = false;
                for (int i = 0; i < 500 && !any; i++)
                {
                    var at = water.Position + Vec2.FromYaw(i * 137.5f) * (i * 0.025f);
                    any = s.AtShore(at) && PlacementRules.Check(def, at, i * 10f, g.Map, Array.Empty<Building>(), new System.Collections.Generic.List<Obstacle>()).Error is PlacementError.None;
                }
                if (any) shores++;
            }
            TestContext.WriteLine("берегов, где встаёт верша: " + shores);
            Assert.Greater(shores, 0);
            var shore = g.Map.WaterAccess.OrderBy(w => Vec2.Distance(w.Position, s.Heart.Position)).First().Position;
            trap = new Building(900, def, shore, g.Map.Elevation(shore), 0f);
            s.RestoreBuilding(trap);
            Assert.IsTrue(s.AtShore(shore));
            Run(g, GameSession.CatchTime * (GameSession.CatchMax + 3), null, null, 0.1f);
            Assert.AreEqual(GameSession.CatchMax, trap.Storage.Count(ItemId.Food), "ловит до полной и останавливается");
            s.Hero.Position = trap.Position;
            s.Bag.Remove(ItemId.Food, s.Bag.Count(ItemId.Food));
            Assert.AreEqual(GameSession.CatchMax, s.TakeCatch(trap)); Assert.AreEqual(0, s.TakeCatch(trap));
            Assert.AreEqual(GameSession.CatchMax, s.Bag.Count(ItemId.Food));
        }

        [Test]
        public void FarmerEmptiesTheTrap()
        {
            var g = Yard();
            var s = g.S;
            var chest = Put(g, BuildingType.Chest, s.Heart.Position + new Vec2(-5f, 0f));
            var at = s.Heart.Position + new Vec2(9f, 0f);
            var trap = new Building(900, BuildingDef.Get(BuildingType.FishTrap), at, g.Map.Elevation(at), 0f);
            s.RestoreBuilding(trap);
            trap.Storage.Add(ItemId.Food, 6);
            var v = s.Folk.Admit(1);
            v.Stage = VillagerStage.Settled; v.Job = Job.Farmer;
            v.Position = s.Heart.Position + new Vec2(4f, 2f); v.Elevation = g.Map.Elevation(v.Position);
            Run(g, 120f, () => chest.Storage.Count(ItemId.Food) >= 4, null, 0.1f);
            Assert.AreEqual(4, chest.Storage.Count(ItemId.Food), $"фермер: {v.Status}");
            Assert.AreEqual(2, trap.Storage.Count(ItemId.Food));
        }

        [Test]
        public void ManyBeastsCostLittle()
        {
            var g = Fresh();
            g.S.Hero.Position = g.Map.VillageCenter;
            Run(g, 1f);
            foreach (var b in g.S.Wild.Beasts.Take(0)) { }
            int n = g.S.Wild.Beasts.Count(b => b.Present);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 900; i++) g.S.Wild.Tick(Dt);
            double each = watch.Elapsed.TotalMilliseconds / 900;
            TestContext.WriteLine($"{n} зверей рядом, шаг {each:0.000} мс");
            Assert.Less(each, 1.5);
        }
    }
}
