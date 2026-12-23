using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Ячейки со стопками. Любая операция либо проходит целиком, либо честно возвращает остаток: предметы не появляются и не исчезают.</summary>
    public sealed class Inventory
    {
        ItemStack[] _slots;
        public event Action Changed;

        public Inventory(int slots) { _slots = new ItemStack[slots]; }
        public int SlotCount => _slots.Length;
        public void Expand(int slots)
        {
            if (slots <= _slots.Length) return;
            Array.Resize(ref _slots, slots);
            Changed?.Invoke();
        }
        public ItemStack this[int i] => _slots[i];

        public int Count(ItemId item)
        {
            int n = 0;
            foreach (var s in _slots) if (s.Item == item) n += s.Count;
            return n;
        }

        public bool IsEmpty { get { foreach (var s in _slots) if (!s.IsEmpty) return false; return true; } }

        public int SpaceFor(ItemId item)
        {
            int max = Items.MaxStack(item), n = 0;
            foreach (var s in _slots) n += s.IsEmpty ? max : s.Item == item ? max - s.Count : 0;
            return n;
        }

        /// <summary>Кладёт предметы и возвращает то, что не поместилось.</summary>
        public int Add(ItemId item, int count)
        {
            if (item == ItemId.None || count <= 0) return 0;
            int max = Items.MaxStack(item), left = count;
            for (int i = 0; i < _slots.Length && left > 0; i++)
                if (_slots[i].Item == item && _slots[i].Count < max)
                {
                    int take = Math.Min(left, max - _slots[i].Count);
                    _slots[i] = new ItemStack(item, _slots[i].Count + take);
                    left -= take;
                }
            for (int i = 0; i < _slots.Length && left > 0; i++)
                if (_slots[i].IsEmpty)
                {
                    int take = Math.Min(left, max);
                    _slots[i] = new ItemStack(item, take);
                    left -= take;
                }
            if (left != count) Changed?.Invoke();
            return left;
        }

        public bool Remove(ItemId item, int count)
        {
            if (count <= 0) return true;
            if (Count(item) < count) return false;
            for (int i = _slots.Length - 1; i >= 0 && count > 0; i--)
                if (_slots[i].Item == item)
                {
                    int take = Math.Min(count, _slots[i].Count);
                    _slots[i] = _slots[i].Count == take ? default : new ItemStack(item, _slots[i].Count - take);
                    count -= take;
                }
            Changed?.Invoke();
            return true;
        }

        /// <summary>Переносит ячейку в другой инвентарь; остаток, который не влез, остаётся на месте.</summary>
        public int MoveSlotTo(int slot, Inventory target)
        {
            var s = _slots[slot];
            if (s.IsEmpty || target == this) return 0;
            int left = target.Add(s.Item, s.Count);
            _slots[slot] = left == 0 ? default : new ItemStack(s.Item, left);
            if (left != s.Count) Changed?.Invoke();
            return s.Count - left;
        }

        public void ClearSlot(int slot)
        {
            if (_slots[slot].IsEmpty) return;
            _slots[slot] = default;
            Changed?.Invoke();
        }

        public List<ItemStack> Snapshot()
        {
            var list = new List<ItemStack>(_slots.Length);
            foreach (var s in _slots) list.Add(s);
            return list;
        }

        public void Restore(IReadOnlyList<ItemStack> slots)
        {
            Array.Clear(_slots, 0, _slots.Length);
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].IsEmpty) continue;
                if (i < _slots.Length && slots[i].Count <= Items.MaxStack(slots[i].Item)) _slots[i] = slots[i];
                else Add(slots[i].Item, slots[i].Count);
            }
            Changed?.Invoke();
        }
    }

    /// <summary>Несколько хранилищ, которые вместе оплачивают стройку: сумка героя, затем сундуки и амбары поселения.</summary>
    public sealed class ResourcePool
    {
        readonly List<Inventory> _sources = new List<Inventory>();
        /// <summary>Сложенное на земле: сколько там предметов и как их забрать.</summary>
        readonly Func<ItemId, int> _loose;
        readonly Action<ItemId, int> _take;
        public ResourcePool(IEnumerable<Inventory> sources, Func<ItemId, int> loose = null, Action<ItemId, int> take = null) { _sources.AddRange(sources); _loose = loose; _take = take; }

        public int Count(ItemId item)
        {
            int n = 0;
            foreach (var s in _sources) n += s.Count(item);
            return n + (_loose?.Invoke(item) ?? 0);
        }

        public bool Has(Cost cost)
        {
            foreach (var p in cost.Parts) if (Count(p.Item) < p.Count) return false;
            return true;
        }

        /// <summary>Списывает цену целиком или не списывает ничего.</summary>
        public bool Spend(Cost cost)
        {
            if (!Has(cost)) return false;
            foreach (var p in cost.Parts)
            {
                // Сначала то, что лежит на земле: сумка героя остаётся полной дольше.
                int left = p.Count, loose = Math.Min(left, _loose?.Invoke(p.Item) ?? 0);
                if (loose > 0) { _take(p.Item, loose); left -= loose; }
                foreach (var s in _sources)
                {
                    if (left == 0) break;
                    int take = Math.Min(left, s.Count(p.Item));
                    if (take > 0) s.Remove(p.Item, take);
                    left -= take;
                }
            }
            return true;
        }

        public string Missing(Cost cost)
        {
            var parts = new List<string>();
            foreach (var p in cost.Parts)
            {
                int lack = p.Count - Count(p.Item);
                if (lack > 0) parts.Add($"{Items.Name(p.Item)} {lack}");
            }
            return string.Join(", ", parts);
        }
    }

    public sealed class Recipe
    {
        public readonly ItemStack Result;
        public readonly Cost Cost;
        public readonly bool NeedsWorkbench;
        Recipe(ItemId item, int count, Cost cost, bool bench) { Result = new ItemStack(item, count); Cost = cost; NeedsWorkbench = bench; }

        public static readonly Recipe[] All =
        {
            // Первые инструменты делаются руками, без верстака: мечом рубить можно, но тяжело.
            new Recipe(ItemId.StoneAxe, 1, Cost.Of(ItemId.Wood, 3, ItemId.Stone, 2), false),
            new Recipe(ItemId.StonePickaxe, 1, Cost.Of(ItemId.Wood, 3, ItemId.Stone, 3), false),
            new Recipe(ItemId.Axe, 1, Cost.Of(ItemId.Wood, 4, ItemId.Iron, 2), true),
            new Recipe(ItemId.Pickaxe, 1, Cost.Of(ItemId.Wood, 4, ItemId.Iron, 3), true),
            new Recipe(ItemId.Bandage, 1, Cost.Of(ItemId.Cloth, 2), false),
            new Recipe(ItemId.Arrow, 6, Cost.Of(ItemId.Wood, 2, ItemId.Stone, 1), false),
            new Recipe(ItemId.Bolt, 4, Cost.Of(ItemId.Wood, 2, ItemId.Iron, 1), false),
            new Recipe(ItemId.Bow, 1, Cost.Of(ItemId.Wood, 6, ItemId.Cloth, 2), false),
            new Recipe(ItemId.Crossbow, 1, Cost.Of(ItemId.Wood, 8, ItemId.Iron, 3), true)
        };
    }
}
