using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Хижина изнутри: мебель, уют, ночёвка в кроватях; снаряжение и зелья; стая и слабое место стены.</summary>
    public class HomeTests
    {
        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        /// <summary>Сердце у первого лагеря, день длинный, герой ни во что не вмешивается.</summary>
        static HeadlessGame Camp()
        {
            var g = new HeadlessGame(TestMap.Fresh(), 5, new GameConfig { DayLength = 3000f }) { Bot = null };
            g.S.Folk.Enter(g.Map);
            g.Heart(g.Map.Camps[0].Position);
            g.S.Hero.Position = g.Map.Camps[0].Position + new Vec2(3f, 3f);
            return g;
        }

        static Building Put(HeadlessGame g, BuildingType type, Vec2 at)
        {
            var def = BuildingDef.Get(type);
            foreach (var p in def.Cost.Parts) g.S.Bag.Add(p.Item, p.Count);
            for (int i = 0; i < 200; i++)
            {
                var b = g.S.Build(def, at + Vec2.FromYaw(i * 137.5f) * (i * 0.12f), 0f, g.Map, out _);
                if (b != null) return b;
            }
            throw new System.Exception(def.Name + ": места нет");
        }

        /// <summary>Лагерь с хижиной нужного уровня.</summary>
        static (HeadlessGame Game, Building Hut) Home(int level = 1)
        {
            var g = Camp();
            var hut = Put(g, BuildingType.Hut, g.S.Heart.Position + new Vec2(11f, 0f));
            if (level > 1) hut.SetLevel(level, true);
            return (g, hut);
        }

        /// <summary>Вещь в дом ставят только его жители.</summary>
        static Building Place(HeadlessGame g, Building hut, BuildingType type, Vec2 at, float turn = 0f)
        {
            var b = g.S.Furnish(hut, BuildingDef.Get(type), HutRoom.Place(hut, at), hut.Yaw + turn);
            Assert.IsNotNull(b, type.ToString());
            return b;
        }

        static int next = 5000;
        static Enemy Dead(HeadlessGame g, ZombieType type, Vec2 at) => g.S.RestoreEnemy(type, at, g.Map.Elevation(at), 180f, ZombieDef.Get(type).Health, next++);

        [Test]
        public void OnlyResidentsFurnishTheHome()
        {
            var (g, hut) = Home();
            var s = g.S;
            var corner = new Vec2(-2.38f, -1.18f);
            foreach (var def in BuildingDef.All)
            {
                foreach (var p in def.Cost.Parts) s.Bag.Add(p.Item, p.Count);
                if (def.FitsIndoors)
                {
                    var inside = s.CheckPlacement(def, HutRoom.Place(hut, new Vec2(1.42f, 1.86f)), hut.Yaw, g.Map);
                    Assert.IsFalse(inside.Ok, "герой поставил в доме: " + def.Name);
                    StringAssert.Contains("сами жители", inside.Message);
                    Assert.IsFalse(s.CheckPlan(def, HutRoom.Place(hut, new Vec2(1.42f, 1.86f)), hut.Yaw, g.Map).Ok, "намечено в доме: " + def.Name);
                }
                if (def.Furniture) Assert.IsFalse(s.CheckPlacement(def, hut.Door + Vec2.FromYaw(hut.Yaw) * 3f, 0f, g.Map).Ok, "мебель на улице: " + def.Name);
            }
            var bed = s.Furnish(hut, BuildingDef.Get(BuildingType.Bed), HutRoom.Place(hut, corner), hut.Yaw);
            Assert.AreSame(hut, bed.Host);
            Assert.IsFalse(bed.BlocksPath, "мертвец ломает дом, а не кровать в нём");
            Assert.AreEqual(HutRoom.Floor(hut), bed.Elevation, 0.001f);
            Assert.IsNull(s.Furnish(hut, BuildingDef.Get(BuildingType.Bed), HutRoom.Place(hut, corner), hut.Yaw), "вторая кровать поверх первой");
            Assert.IsNull(s.Furnish(hut, BuildingDef.Get(BuildingType.Table), HutRoom.Place(hut, new Vec2(1.8f, -1.7f)), hut.Yaw), "стол в очаге");
        }

        [Test]
        public void TrialHasEndlessSuppliesFastNightsAndPeople()
        {
            var g = new HeadlessGame(TestMap.Fresh(), 7, GameConfig.Trial()) { Bot = null };
            g.S.Folk.Enter(g.Map);
            var s = g.S;
            var camp = g.Map.Camps[0].Position;
            s.Hero.Position = camp + new Vec2(3f, 0f);
            Assert.IsNotNull(s.Build(BuildingDef.Get(BuildingType.Heart), camp, 0f, g.Map, out var heart), heart.Message);
            Building hut = null;
            for (int i = 0; i < 60 && hut == null; i++) hut = s.Build(BuildingDef.Get(BuildingType.Hut), camp + Vec2.FromYaw(i * 24f) * (8f + i * 0.1f), i * 24f, g.Map, out _);
            Assert.IsNotNull(hut, "хижина");
            s.Bag.Remove(ItemId.Arrow, 30);
            float night = 0f, first = 0f;
            for (; s.Cycle.Phase == DayPhase.Day && night < 90f; night += 0.05f)
            {
                g.Step(0.05f);
                if (first == 0f && s.Inner(hut).Count > 0) first = night;
            }
            TestContext.WriteLine($"Ночь на {night:0} с, людей {s.Folk.Settled}, вещей в доме {s.Inner(hut).Count}, первая на {first:0} с");
            Assert.That(night, Is.InRange(58f, 62f));
            Assert.AreEqual(30, s.Bag.Count(ItemId.Arrow), "стрелы вернулись");
            Assert.AreEqual(s.Folk.Beds, s.Folk.Settled, "все места заняты");
            Assert.GreaterOrEqual(s.Inner(hut).Count, 1, "жители начали обставлять дом");
            Assert.IsNull(s.ResearchProblem(BuildingType.Farm, 4));
        }

        [Test]
        public void FurnitureFollowsHutAndFallsWithIt()
        {
            var (g, hut) = Home();
            var s = g.S;
            var local = new Vec2(1.42f, 1.86f);
            var chest = Place(g, hut, BuildingType.Chest, local, 180f);
            chest.Storage.Add(ItemId.Iron, 7);
            s.Shift(hut, hut.Position + new Vec2(5f, 3f), hut.Elevation + 0.5f, hut.Yaw + 90f);
            Assert.Less(Vec2.Distance(HutRoom.Place(hut, local), chest.Position), 0.01f, "сундук остался на своём месте в комнате");
            Assert.AreSame(hut, chest.Host);
            Assert.AreEqual(HutRoom.Floor(hut), chest.Elevation, 0.001f);

            var loaded = SaveCodec.Decode(SaveCodec.Encode(s), new GameConfig(), g.Map.Grid);
            Assert.AreEqual(1, loaded.Buildings.FindAll(b => b.Host != null).Count, "после загрузки сундук снова в доме");

            s.DamageBuilding(hut, 99999f);
            Assert.IsFalse(s.Buildings.Contains(chest), "дом разрушен вместе с вещами");
            int iron = 0;
            foreach (var p in s.Piles) foreach (var i in p.Items) if (i.Item == ItemId.Iron) iron += i.Count;
            Assert.AreEqual(7, iron, "содержимое сундука высыпалось");
        }

        [Test]
        public void EveryLayoutFitsAndResidentsSleepInBeds([Values(1, 3)] int level)
        {
            var (g, hut) = Home(level);
            var s = g.S;
            int people = Settlement.HutBeds + level - 1, made = 0;
            while (HutRoom.Next(hut, people, s.Buildings, out var def, out var at, out float yaw)) { Assert.IsNotNull(s.Furnish(hut, def, at, yaw), def.Name); Assert.Less(++made, 20); }
            Assert.AreEqual(people, s.Buildings.FindAll(b => b.Def.Type == BuildingType.Bed).Count, "кровать каждому");
            Assert.AreEqual(5, HutRoom.Comfort(hut, s.Buildings));
            var beds = new HashSet<Building>();
            for (int i = 0; i < people; i++)
            {
                var v = s.Folk.People[i];
                v.Stage = VillagerStage.Settled;
                v.Brain.Enter(hut, s);
                Assert.IsNotNull(v.Bunk, "у каждого своя кровать");
                Assert.IsTrue(beds.Add(v.Bunk));
            }
        }

        [Test]
        public void ResidentsFurnishTheirHome()
        {
            var (g, hut) = Home();
            var s = g.S;
            var v = s.Folk.People[0];
            v.Stage = VillagerStage.Settled;
            v.Position = s.Heart.Position + new Vec2(4f, 0f);
            float spent = 0f;
            while (spent < 200f && s.Buildings.FindAll(b => b.Host == hut).Count < 2) { g.Step(0.05f); spent += 0.05f; }
            TestContext.WriteLine($"Две вещи за {spent:0} с, теперь: {v.Status}");
            Assert.GreaterOrEqual(s.Buildings.FindAll(b => b.Host == hut).Count, 2, v.Status);
            Assert.IsNotNull(s.Buildings.Find(b => b.Host == hut && b.Def.Type == BuildingType.Bed));
        }

        // ---------------------------------------------------------------- снаряжение

        static bool Drink(GameSession s, ItemId item) { s.Bag.Add(item, 1); return s.Use(item, out _); }

        [Test]
        public void BladeArmorAndShieldWork()
        {
            var s = Game.New();
            Assert.AreEqual(1f, s.Might);
            s.Bag.Add(ItemId.SteelSword, 1);
            Assert.AreEqual(1.3f, s.Might, 0.001f);
            s.Bag.Add(ItemId.KnightSword, 1);
            Assert.AreEqual(1.65f, s.Might, 0.001f);
            Assert.AreEqual(0f, s.Ward);
            s.Bag.Add(ItemId.Mail, 1); s.Bag.Add(ItemId.Gambeson, 1);
            Assert.AreEqual(0.25f, s.Ward, 0.001f, "действует лучший доспех");
            Assert.IsTrue(Drink(s, ItemId.StonePotion));
            Assert.AreEqual(1f - 0.75f * 0.6f, s.Ward, 0.001f);
            Assert.IsTrue(Drink(s, ItemId.WrathPotion));
            Assert.AreEqual(1.65f * 1.5f, s.Might, 0.001f);
            for (int i = 0; i < 50; i++) s.Hero.Tick(1f);
            Assert.AreEqual(1.65f, s.Might, 0.001f, "зелье кончилось");
            Assert.AreEqual(0.25f, s.Ward, 0.001f);
        }

        [Test]
        public void HealButtonTakesWeakestThatIsEnough()
        {
            var s = Game.New();
            foreach (var i in new[] { ItemId.Food, ItemId.Bandage, ItemId.HealPotion }) s.Bag.Add(i, 1);
            s.Hero.Hurt(20f);
            Assert.AreEqual(ItemId.Food, s.BestHeal());
            s.Hero.Hurt(30f);
            Assert.AreEqual(ItemId.Bandage, s.BestHeal());
            s.Hero.Hurt(35f);
            Assert.AreEqual(ItemId.HealPotion, s.BestHeal());
            Assert.IsTrue(s.Use(ItemId.HealPotion, out _));
            Assert.Greater(s.Hero.Health, 95f);
        }

        [Test]
        public void EveryRecipeCanBeMadeAtTheWorkbench()
        {
            var g = Camp();
            var s = g.S;
            var bench = Put(g, BuildingType.Workbench, s.Heart.Position + new Vec2(6f, 0f));
            s.Hero.Position = bench.Position + new Vec2(0f, 1.4f);
            foreach (var r in Recipe.All)
            {
                for (int i = 0; i < s.Bag.SlotCount; i++) s.Bag.ClearSlot(i);
                foreach (var p in r.Cost.Parts) s.Bag.Add(p.Item, p.Count);
                Assert.IsTrue(s.Craft(r, out string why), $"{r.Result}: {why}");
                Assert.AreEqual(r.Result.Count, s.Bag.Count(r.Result.Item));
                Assert.AreNotEqual("Пусто", Items.Name(r.Result.Item));
            }
        }

        // ---------------------------------------------------------------- умные мертвецы

        [Test]
        public void PackSurroundsHero()
        {
            var g = Camp();
            var s = g.S;
            var hero = s.Hero.Position = s.Heart.Position + new Vec2(9f, 0f);
            for (int i = 0; i < 5; i++) Dead(g, ZombieType.Ordinary, hero + new Vec2(-1.6f + i * 0.8f, 7f));
            float widest = 0f;
            var seen = new List<float>();
            var struck = new HashSet<int>();
            for (int i = 0; i < 400; i++)
            {
                s.Hero.Health = 100f;
                g.Step(0.05f);
                foreach (var e in s.Enemies) if (e.Brain.State == ZombieState.Attack) struck.Add(e.Id);
                float now = Spread(s, hero);
                if (now > 0f) seen.Add(now);
                widest = System.MathF.Max(widest, now);
            }
            float mean = 0f;
            foreach (var x in seen) mean += x / seen.Count;
            TestContext.WriteLine($"Охват {widest:0}°, в среднем {mean:0}°");
            // Без стаи эта же толпа занимает 50°: все лезут с той стороны, откуда пришли.
            Assert.Greater(widest, 150f, "толпа стоит с одной стороны");
            Assert.GreaterOrEqual(struck.Count, 4, "окружили, но не бьют");
        }

        /// <summary>Какую дугу вокруг героя занимают мертвецы, стоящие вплотную.</summary>
        static float Spread(GameSession s, Vec2 hero)
        {
            var yaws = new List<float>();
            foreach (var e in s.Enemies) if (e.Alive && Vec2.Distance(e.Position, hero) < 2.6f) yaws.Add((e.Position - hero).Yaw);
            if (yaws.Count < 3) return 0f;
            yaws.Sort();
            float gap = 360f - yaws[yaws.Count - 1] + yaws[0];
            for (int i = 1; i < yaws.Count; i++) gap = System.MathF.Max(gap, yaws[i] - yaws[i - 1]);
            return 360f - gap;
        }

        [Test]
        public void KnightsWalkAroundRaisedShield()
        {
            var g = Camp();
            var s = g.S;
            var hero = s.Hero.Position = s.Heart.Position + new Vec2(9f, 0f);
            for (int i = 0; i < 4; i++) Dead(g, ZombieType.Knight, hero + new Vec2(-1.5f + i, 5f));
            int behind = 0, blows = 0;
            for (int i = 0; i < 300; i++)
            {
                s.Hero.Health = 100f; s.Hero.Stamina = 100f; s.Hero.Blocking = true; s.Hero.Yaw = 0f;
                g.Step(0.05f);
                if (s.Hero.Health < 100f) blows++;
                int now = 0;
                foreach (var e in s.Enemies) if (Vec2.Distance(e.Position, hero) < 2.8f && System.MathF.Abs(Angles.Delta(0f, (e.Position - hero).Yaw)) > 75f) now++;
                behind = System.Math.Max(behind, now);
            }
            TestContext.WriteLine($"Сбоку и сзади оказалось {behind} из 4");
            Assert.GreaterOrEqual(behind, 2, "рыцари так и бьют в щит");
            Assert.Greater(blows, 5, "обошли, но не бьют");
        }

        [Test]
        public void WeakestSectionIsChosen()
        {
            var g = Camp();
            var s = g.S;
            var heart = s.Heart.Position;
            var walls = new List<Building>();
            // Сплошной ряд секций к северу от сердца: крайняя почти сломана.
            for (int i = -3; i <= 3; i++) { var w = new Building(900 + i, BuildingDef.Get(BuildingType.Palisade), heart + new Vec2(i * 3f, 9f), 0f, 0f); s.RestoreBuilding(w); walls.Add(w); }
            foreach (var w in walls) { w.SetLevel(3, true); w.Health = w.MaxHealth; }
            walls[5].Health = 25f;
            var from = heart + new Vec2(0f, 15f);
            var knight = Dead(g, ZombieType.Knight, from);
            Assert.AreSame(walls[5], WeakSpot.Pick(knight, heart, s, null), "сломанная секция рядом");
            Assert.AreSame(walls[3], BarrierPicker.Pick(from, heart, s.Buildings), "раньше бил ту, что на пути");
            walls[5].Health = walls[5].MaxHealth;
            Assert.AreSame(walls[3], WeakSpot.Pick(knight, heart, s, null), "все целы: незачем идти в обход");
        }
    }
}
