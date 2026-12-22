using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class ItemTests
    {
        [Test]
        public void InventoryNeverCreatesOrLosesItems()
        {
            var a = new Inventory(6); var b = new Inventory(4);
            var rng = new Rng(11);
            var expected = new Dictionary<ItemId, int>();
            foreach (var id in Items.All) expected[id] = 0;
            for (int step = 0; step < 20000; step++)
            {
                var id = Items.All[rng.RangeInclusive(0, Items.All.Length - 1)];
                var target = rng.Chance(0.5f) ? a : b;
                switch (rng.RangeInclusive(0, 3))
                {
                    case 0: { int n = rng.RangeInclusive(1, 60); expected[id] += n - target.Add(id, n); break; }
                    case 1: { int n = rng.RangeInclusive(1, 20); int had = target.Count(id); bool ok = target.Remove(id, n); Assert.AreEqual(had >= n, ok); if (ok) expected[id] -= n; break; }
                    case 2: a.MoveSlotTo(rng.RangeInclusive(0, a.SlotCount - 1), b); break;
                    default: b.MoveSlotTo(rng.RangeInclusive(0, b.SlotCount - 1), a); break;
                }
                Assert.AreEqual(expected[id], a.Count(id) + b.Count(id), $"шаг {step}, {id}");
            }
            foreach (var id in Items.All) Assert.AreEqual(expected[id], a.Count(id) + b.Count(id), id.ToString());
            for (int i = 0; i < a.SlotCount; i++) Assert.That(a[i].Count, Is.LessThanOrEqualTo(Items.MaxStack(a[i].Item) * (a[i].IsEmpty ? 0 : 1)));
        }

        [Test]
        public void PriceIsPaidWhollyOrNotAtAll()
        {
            var bag = new Inventory(4); var chest = new Inventory(4);
            bag.Add(ItemId.Wood, 7); chest.Add(ItemId.Wood, 5); chest.Add(ItemId.Stone, 2);
            var pool = new ResourcePool(new[] { bag, chest });
            Assert.IsFalse(pool.Spend(Cost.Of(ItemId.Wood, 12, ItemId.Stone, 3)));
            Assert.AreEqual(12, pool.Count(ItemId.Wood), "неудачная покупка ничего не списала");
            Assert.AreEqual("Камень 1", pool.Missing(Cost.Of(ItemId.Wood, 12, ItemId.Stone, 3)));
            Assert.IsTrue(pool.Spend(Cost.Of(ItemId.Wood, 10, ItemId.Stone, 2)));
            Assert.AreEqual(0, bag.Count(ItemId.Wood), "сначала сумка");
            Assert.AreEqual(2, chest.Count(ItemId.Wood));
        }

        [Test]
        public void LootIsFixedBySeedAndId()
        {
            var map = TestMap.Shared;
            int empty = 0, chests = 0;
            foreach (var p in map.Props)
            {
                if (!p.HasLoot) continue;
                var a = LootTables.Roll(p.LootTable, 42, p.Id);
                var b = LootTables.Roll(p.LootTable, 42, p.Id);
                Assert.AreEqual(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].Item, b[i].Item); Assert.AreEqual(a[i].Count, b[i].Count); Assert.That(a[i].Count, Is.GreaterThan(0)); }
                if (p.LootTable == "wood" || p.LootTable == "water") Assert.That(a.Count, Is.GreaterThan(0), p.Id);
            }
            for (int i = 0; i < 4000; i++) { chests++; if (LootTables.Roll("food_cloth", 5, "test-" + i).Count == 0) empty++; }
            Assert.That(empty / (float)chests, Is.EqualTo(0.12f).Within(0.02f), "доля пустых ёмкостей");
        }

        [Test]
        public void TakenLootNeverComesBackAndLeftoverStays()
        {
            var ledger = new LootLedger(3);
            var bag = new Inventory(1);
            string id = null;
            for (int i = 0; id == null; i++) if (LootTables.Roll("wood_cloth", 3, "crate-" + i).Count == 2) id = "crate-" + i;
            var first = ledger.Take(id, "wood_cloth", bag, out bool left);
            Assert.AreEqual(1, first.Count, "в сумку влезла одна стопка");
            Assert.IsTrue(left);
            Assert.IsFalse(ledger.IsEmptied(id));
            Assert.AreEqual(0, ledger.Take(id, "wood_cloth", bag, out left).Count);
            bag.ClearSlot(0);
            Assert.AreEqual(1, ledger.Take(id, "wood_cloth", bag, out left).Count, "остаток дождался места");
            Assert.IsFalse(left);
            Assert.IsTrue(ledger.IsEmptied(id));
            bag.ClearSlot(0);
            Assert.AreEqual(0, ledger.Take(id, "wood_cloth", bag, out left).Count, "повторно не выпадает");
        }

        [Test]
        public void SwordChopsSlowerThanAxe()
        {
            int Hits(Tool tool, bool rock)
            {
                var ledger = new HarvestLedger(); int n = 0;
                while (true)
                {
                    n++;
                    var r = rock ? ledger.HitRock(new EntityId(EntityId.RockPrefix, 1), 1f, tool) : ledger.HitTree(new EntityId(EntityId.TreePrefix, 1), "ElderOak", 1f, tool);
                    if (r.Finished) return n;
                }
            }
            Assert.That(Hits(Tool.Sword, false), Is.GreaterThan(2 * Hits(Tool.Axe, false)));
            Assert.That(Hits(Tool.Sword, true), Is.GreaterThan(2 * Hits(Tool.Pickaxe, true)));
        }

        [Test]
        public void TreeBecomesStumpThenGround()
        {
            var ledger = new HarvestLedger();
            var id = new EntityId(EntityId.TreePrefix, 77);
            HarvestResult r;
            do r = ledger.HitTree(id, "StreamAlder", 1f, Tool.Axe); while (!r.Finished);
            Assert.AreEqual(HarvestState.Felled, r.State);
            Assert.AreEqual(ItemId.Wood, r.Yield.Item);
            Assert.AreEqual(9, r.Yield.Count);
            do r = ledger.HitTree(id, "StreamAlder", 1f, Tool.Axe); while (!r.Finished);
            Assert.AreEqual(HarvestState.Removed, r.State);
            Assert.IsFalse(ledger.HitTree(id, "StreamAlder", 1f, Tool.Axe).Hit, "убранный пень больше ничего не даёт");
        }
    }
}
