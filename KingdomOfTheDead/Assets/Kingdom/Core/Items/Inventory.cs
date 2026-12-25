using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Ячейки со стопками. Любая операция либо проходит целиком, либо честно возвращает остаток: предметы не появляются и не исчезают.</summary>
    public sealed class Inventory
    {
        ItemStack[] _slots;
        public event Action Changed;
        /// <summary>Что сюда можно класть; null — что угодно. Уже лежащего это не касается.</summary>
        public Func<ItemId, bool> Accepts;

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
            if (Accepts != null && !Accepts(item)) return 0;
            int max = Items.MaxStack(item), n = 0;
            foreach (var s in _slots) n += s.IsEmpty ? max : s.Item == item ? max - s.Count : 0;
            return n;
        }

        /// <summary>Кладёт предметы и возвращает то, что не поместилось.</summary>
        public int Add(ItemId item, int count)
        {
            if (item == ItemId.None || count <= 0) return 0;
            if (Accepts != null && !Accepts(item)) return count;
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
        /// <summary>Бесконечный запас: всего вдоволь, и ничего не убывает.</summary>
        readonly bool _endless;
        const int Plenty = 999;
        public ResourcePool(IEnumerable<Inventory> sources, Func<ItemId, int> loose = null, Action<ItemId, int> take = null, bool endless = false) { _endless = endless; _sources.AddRange(sources); _loose = loose; _take = take; }

        public int Count(ItemId item)
        {
            if (_endless) return Plenty;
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
            if (_endless) return true;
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

    public enum RecipeKind { Tool, Weapon, Armor, Supply }

    public sealed class Recipe
    {
        public readonly ItemStack Result;
        public readonly Cost Cost;
        public readonly bool NeedsWorkbench;
        public readonly RecipeKind Kind;
        Recipe(RecipeKind kind, ItemId item, int count, Cost cost, bool bench) { Kind = kind; Result = new ItemStack(item, count); Cost = cost; NeedsWorkbench = bench; }

        static Cost Parts(params (ItemId Item, int Count)[] parts)
        {
            var list = new ItemStack[parts.Length];
            for (int i = 0; i < parts.Length; i++) list[i] = new ItemStack(parts[i].Item, parts[i].Count);
            return new Cost(list);
        }

        public static readonly Recipe[] All =
        {
            // Первые инструменты делаются руками, без верстака: мечом рубить можно, но тяжело.
            new Recipe(RecipeKind.Tool, ItemId.StoneAxe, 1, Cost.Of(ItemId.Wood, 3, ItemId.Stone, 2), false),
            new Recipe(RecipeKind.Tool, ItemId.StonePickaxe, 1, Cost.Of(ItemId.Wood, 3, ItemId.Stone, 3), false),
            new Recipe(RecipeKind.Tool, ItemId.Axe, 1, Cost.Of(ItemId.Wood, 4, ItemId.Iron, 2), true),
            new Recipe(RecipeKind.Tool, ItemId.Pickaxe, 1, Cost.Of(ItemId.Wood, 4, ItemId.Iron, 3), true),
            new Recipe(RecipeKind.Tool, ItemId.RepairKit, 1, Cost.Of(ItemId.Wood, 6, ItemId.Iron, 1), true),

            new Recipe(RecipeKind.Weapon, ItemId.Bow, 1, Cost.Of(ItemId.Wood, 6, ItemId.Cloth, 2), false),
            new Recipe(RecipeKind.Weapon, ItemId.Arrow, 6, Cost.Of(ItemId.Wood, 2, ItemId.Stone, 1), false),
            new Recipe(RecipeKind.Weapon, ItemId.Crossbow, 1, Cost.Of(ItemId.Wood, 8, ItemId.Iron, 3), true),
            new Recipe(RecipeKind.Weapon, ItemId.Bolt, 4, Cost.Of(ItemId.Wood, 2, ItemId.Iron, 1), false),
            new Recipe(RecipeKind.Weapon, ItemId.SteelSword, 1, Cost.Of(ItemId.Wood, 2, ItemId.Iron, 6), true),
            new Recipe(RecipeKind.Weapon, ItemId.KnightSword, 1, Parts((ItemId.SteelSword, 1), (ItemId.Iron, 8), (ItemId.Gold, 4), (ItemId.Crystal, 1)), true),

            new Recipe(RecipeKind.Armor, ItemId.IronShield, 1, Cost.Of(ItemId.Wood, 6, ItemId.Iron, 5), true),
            new Recipe(RecipeKind.Armor, ItemId.Gambeson, 1, Cost.Of(ItemId.Cloth, 6), true),
            new Recipe(RecipeKind.Armor, ItemId.Mail, 1, Cost.Of(ItemId.Iron, 10, ItemId.Cloth, 3), true),
            new Recipe(RecipeKind.Armor, ItemId.Plate, 1, Parts((ItemId.Mail, 1), (ItemId.Iron, 12), (ItemId.Gold, 3)), true),

            new Recipe(RecipeKind.Supply, ItemId.Bandage, 1, Cost.Of(ItemId.Cloth, 2), false),
            new Recipe(RecipeKind.Supply, ItemId.Stew, 1, Cost.Of(ItemId.Food, 2, ItemId.Water, 1), false),
            new Recipe(RecipeKind.Supply, ItemId.Ration, 2, Cost.Of(ItemId.Food, 3, ItemId.Cloth, 1), false),
            new Recipe(RecipeKind.Supply, ItemId.HealPotion, 1, Cost.Of(ItemId.Water, 1, ItemId.Food, 2, ItemId.Gold, 1), true),
            new Recipe(RecipeKind.Supply, ItemId.VigorPotion, 1, Cost.Of(ItemId.Water, 2, ItemId.Food, 1, ItemId.Gold, 1), true),
            new Recipe(RecipeKind.Supply, ItemId.WrathPotion, 2, Cost.Of(ItemId.Water, 1, ItemId.Food, 1, ItemId.Crystal, 1), true),
            new Recipe(RecipeKind.Supply, ItemId.StonePotion, 2, Cost.Of(ItemId.Water, 1, ItemId.Stone, 6, ItemId.Crystal, 1), true),

            // Из одного сердца выходит одно: сердце редкое, поэтому выбор настоящий.
            new Recipe(RecipeKind.Supply, ItemId.DragonPotion, 3, Parts((ItemId.DragonHeart, 1), (ItemId.Water, 3), (ItemId.Gold, 5), (ItemId.Crystal, 1)), true),
            new Recipe(RecipeKind.Supply, ItemId.GuardElixir, 3, Parts((ItemId.DragonHeart, 1), (ItemId.Water, 3), (ItemId.Iron, 6), (ItemId.Crystal, 1)), true),
            new Recipe(RecipeKind.Supply, ItemId.LifePotion, 3, Parts((ItemId.DragonHeart, 1), (ItemId.Water, 3), (ItemId.Food, 6), (ItemId.Cloth, 3)), true),
            new Recipe(RecipeKind.Weapon, ItemId.FireSword, 1, Parts((ItemId.DragonHeart, 1), (ItemId.KnightSword, 1), (ItemId.Iron, 16), (ItemId.Crystal, 3)), true),
            new Recipe(RecipeKind.Armor, ItemId.DragonArmor, 1, Parts((ItemId.DragonHeart, 1), (ItemId.Plate, 1), (ItemId.Cloth, 10), (ItemId.Gold, 12)), true)
        };
    }
}
