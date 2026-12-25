using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Лес отрастает, трава уходит под стройку, а запасы лежат там, где им место.</summary>
    public class RegrowthTests
    {
        static VhmpRecord Fell(GameSession s, MapData map, int index = 0)
        {
            map.Harvest = s.Harvest;
            var trees = new List<VhmpRecord>();
            map.Nearby(s.Hero.Position, 60, trees, null);
            trees.RemoveAll(t => s.Harvest.StateOf(t.Id) != HarvestState.Intact);
            var tree = trees[index];
            while (!s.Strike(tree, false, map.NameOf(tree)).Finished) { }
            return tree;
        }

        static void Wait(GameSession s, float seconds) { var none = new List<EntityId>(); for (float t = 0; t < seconds; t += 1f) s.Forest(1f); }

        [Test]
        public void Срубленное_дерево_отрастает_ростком_молодым_и_взрослым()
        {
            var map = TestMap.Fresh();
            var s = Game.New();
            var tree = Fell(s, map);
            Wait(s, HarvestLedger.StumpLife + 5f);
            Assert.AreEqual(HarvestState.Removed, s.Harvest.StateOf(tree.Id));
            Assert.IsFalse(s.Harvest.Growing(tree.Id), "сначала место пустое");
            Wait(s, HarvestLedger.SproutAfter);
            Assert.IsTrue(s.Harvest.Growing(tree.Id), "росток поднялся");
            Assert.That(s.Harvest.SizeOf(tree.Id), Is.LessThan(0.2f));
            Assert.AreEqual(HarvestState.Removed, s.Harvest.StateOf(tree.Id), "росток не мешает ни ходить, ни строить");
            Wait(s, HarvestLedger.GrowTime * 0.5f);
            float young = s.Harvest.SizeOf(tree.Id);
            Assert.That(young, Is.InRange(0.45f, 0.7f));
            Assert.AreEqual(HarvestState.Intact, s.Harvest.StateOf(tree.Id), "молодое дерево уже настоящее");
            var near = new List<VhmpRecord>();
            map.Nearby(tree.Position, 0.5f, near, null);
            Assert.AreEqual(tree.Scale * young, near.Find(t => t.Id.Key == tree.Id.Key).Scale, 1e-3f, "все правила видят его тонким");

            // Возраст переживает сохранение.
            s = SaveCodec.Decode(SaveCodec.Encode(s), new GameConfig(), map.Grid);
            map.Harvest = s.Harvest;
            Assert.AreEqual(young, s.Harvest.SizeOf(tree.Id), 1e-3f);
            Wait(s, HarvestLedger.GrowTime * 0.6f);
            Assert.AreEqual(1f, s.Harvest.SizeOf(tree.Id));
            Assert.AreEqual(HarvestState.Intact, s.Harvest.StateOf(tree.Id));
            // Выросшее рубится ещё раз, и всё повторяется.
            while (!s.Strike(tree, false, map.NameOf(tree)).Finished) { }
            Assert.AreEqual(HarvestState.Felled, s.Harvest.StateOf(tree.Id));
        }

        [Test]
        public void Два_игровых_дня_на_взрослое_дерево()
        {
            float days = (HarvestLedger.StumpLife + HarvestLedger.SproutAfter + HarvestLedger.GrowTime) / GameConfig.DefaultDayLength;
            Assert.That(days, Is.InRange(2f, 3.5f), "не за минуту и не за всю игру");
        }

        [Test]
        public void На_месте_дома_дерево_не_вырастет()
        {
            var map = TestMap.Fresh();
            var s = Game.New();
            var tree = Fell(s, map);
            Wait(s, HarvestLedger.StumpLife + 5f);
            s.Buildings.Add(new Building(900, BuildingDef.Get(BuildingType.Hut), tree.Position, 0f, 0f));
            Wait(s, HarvestLedger.SproutAfter + HarvestLedger.GrowTime);
            Assert.IsFalse(s.Harvest.Growing(tree.Id));
            Assert.AreEqual(HarvestState.Removed, s.Harvest.StateOf(tree.Id));
            s.Buildings.Clear();
            Wait(s, HarvestLedger.SproutAfter);
            Assert.IsTrue(s.Harvest.Growing(tree.Id), "дом снесли — лес вернулся");
        }

        static Building Put(GameSession s, BuildingType type, float x, int id)
        {
            var b = new Building(id, BuildingDef.Get(type), new Vec2(x, 0f), 0f, 0f);
            s.Buildings.Add(b);
            return b;
        }

        [Test]
        public void В_рудник_не_кладут_ни_еду_ни_дерево()
        {
            var s = Game.New();
            var mine = Put(s, BuildingType.Mine, 0f, 900);
            Assert.AreEqual(5, mine.Storage.Add(ItemId.Food, 5));
            Assert.AreEqual(5, mine.Storage.Add(ItemId.Wood, 5));
            Assert.AreEqual(0, mine.Storage.Add(ItemId.Iron, 5), "руду он держит сам");
            Assert.IsNull(Stores.Best(s.Buildings, ItemId.Stone, default(Vec2)), "и складом для камня рудник не служит");
        }

        [Test]
        public void Каждому_роду_вещей_свой_сундук_а_с_амбаром_всё_в_амбар()
        {
            var s = Game.New();
            var a = Put(s, BuildingType.Chest, 2f, 901);
            var b = Put(s, BuildingType.Chest, 6f, 902);
            Assert.AreEqual(0, Stores.Stow(s.Buildings, ItemId.Wood, 10, default(Vec2)));
            Assert.AreEqual(0, Stores.Stow(s.Buildings, ItemId.Food, 10, default(Vec2)));
            Assert.AreEqual(0, Stores.Stow(s.Buildings, ItemId.Wood, 10, new Vec2(6f, 0f)));
            Assert.AreEqual(10, a.Storage.Count(ItemId.Food));
            Assert.AreEqual(20, b.Storage.Count(ItemId.Wood));
            Assert.IsFalse(Stores.Misplaced(s.Buildings, null, out _, out _), "без амбара всё уже на местах");
            var barn = Put(s, BuildingType.Storage, 20f, 903);
            Stores.Stow(s.Buildings, ItemId.Stone, 7, default(Vec2));
            Assert.AreEqual(7, barn.Storage.Count(ItemId.Stone));
            Assert.IsTrue(Stores.Misplaced(s.Buildings, null, out var from, out var item), "запасы из сундуков переносят в амбар");
            Assert.AreEqual(a, from);
            Assert.AreEqual(ItemId.Food, item);
            // Порядок наводится за конечное число ходок.
            int trips = 0;
            while (Stores.Misplaced(s.Buildings, null, out from, out item))
            {
                int n = System.Math.Min(12, from.Storage.Count(item));
                from.Storage.Remove(item, n);
                Assert.AreEqual(0, Stores.Stow(s.Buildings, item, n, default(Vec2)));
                Assert.That(++trips, Is.LessThan(10));
            }
            Assert.AreEqual(20, barn.Storage.Count(ItemId.Wood));
            Assert.AreEqual(10, barn.Storage.Count(ItemId.Food));
        }

        [Test]
        public void Три_и_больше_сундуков_делят_запасы_и_не_меняются_ролями()
        {
            var s = Game.New();
            var chests = new List<Building>();
            for (int i = 0; i < 5; i++) chests.Add(Put(s, BuildingType.Chest, 2f + i * 4f, 901 + i));
            var rng = new System.Random(3);
            var goods = new[] { ItemId.Food, ItemId.Wood, ItemId.Stone, ItemId.Water, ItemId.Iron, ItemId.RawMeat };
            foreach (var c in chests) for (int i = 0; i < 5; i++) c.Storage.Add(goods[rng.Next(goods.Length)], 3 + rng.Next(20));
            int before = chests.Sum(c => goods.Sum(g => c.Storage.Count(g)));
            int trips = 0;
            while (Stores.Misplaced(s.Buildings, null, out var from, out var item))
            {
                int n = System.Math.Min(12, from.Storage.Count(item));
                from.Storage.Remove(item, n);
                Assert.AreEqual(0, Stores.Stow(s.Buildings, item, n, from.Position));
                Assert.That(++trips, Is.LessThan(120), "порядок наводится за конечное число ходок");
            }
            Assert.AreEqual(before, chests.Sum(c => goods.Sum(g => c.Storage.Count(g))), "ничего не пропало");
            foreach (var c in chests)
            {
                bool food = c.Storage.Count(ItemId.Food) + c.Storage.Count(ItemId.Water) + c.Storage.Count(ItemId.RawMeat) > 0, wood = c.Storage.Count(ItemId.Wood) > 0, ore = c.Storage.Count(ItemId.Stone) + c.Storage.Count(ItemId.Iron) > 0;
                Assert.That((food ? 1 : 0) + (wood ? 1 : 0) + (ore ? 1 : 0), Is.LessThan(2), "в сундуке один род вещей");
            }
        }

        [Test]
        public void Старое_сохранение_с_едой_в_руднике_разбирают()
        {
            var s = Game.New();
            var mine = Put(s, BuildingType.Mine, 0f, 900);
            mine.Storage.Restore(new List<ItemStack> { new ItemStack(ItemId.Food, 8), new ItemStack(ItemId.Iron, 2) });
            Put(s, BuildingType.Chest, 8f, 901);
            Assert.AreEqual(8, mine.Storage.Count(ItemId.Food), "загрузка ничего не теряет");
            Assert.IsTrue(Stores.Misplaced(s.Buildings, null, out var from, out var item, true));
            Assert.AreEqual(mine, from);
            Assert.AreEqual(ItemId.Food, item);
        }
    }
}
