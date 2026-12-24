using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа хранятся в сохранениях: не менять и не переиспользовать.</summary>
    public enum ItemId { None = 0, Wood = 1, Stone = 2, Iron = 3, Food = 4, Water = 5, Cloth = 6, Crystal = 7, Gold = 8, RawMeat = 9, Axe = 20, Pickaxe = 21, StoneAxe = 22, StonePickaxe = 23, Bandage = 30, Bow = 41, Crossbow = 42, Arrow = 43, Bolt = 44,
        SteelSword = 50, KnightSword = 51, IronShield = 52, Gambeson = 53, Mail = 54, Plate = 55,
        Stew = 60, Ration = 61, HealPotion = 62, VigorPotion = 63, WrathPotion = 64, StonePotion = 65, RepairKit = 67,
        DragonHeart = 68, DragonPotion = 69, GuardElixir = 70, LifePotion = 71, FireSword = 72, DragonArmor = 73 }

    public readonly struct ItemStack
    {
        public readonly ItemId Item;
        public readonly int Count;
        public ItemStack(ItemId item, int count) { Item = item; Count = count; }
        public bool IsEmpty => Item == ItemId.None || Count <= 0;
        public override string ToString() => $"{Items.Name(Item)} ×{Count}";
    }

    public static class Items
    {
        public static readonly ItemId[] All = { ItemId.Wood, ItemId.Stone, ItemId.Iron, ItemId.Food, ItemId.Water, ItemId.Cloth, ItemId.Crystal, ItemId.Gold, ItemId.StoneAxe, ItemId.StonePickaxe, ItemId.Axe, ItemId.Pickaxe, ItemId.Bandage, ItemId.Bow, ItemId.Crossbow, ItemId.Arrow, ItemId.Bolt,
            ItemId.SteelSword, ItemId.KnightSword, ItemId.IronShield, ItemId.Gambeson, ItemId.Mail, ItemId.Plate,
            ItemId.Stew, ItemId.Ration, ItemId.HealPotion, ItemId.VigorPotion, ItemId.WrathPotion, ItemId.StonePotion, ItemId.RepairKit, ItemId.RawMeat,
            ItemId.DragonHeart, ItemId.DragonPotion, ItemId.GuardElixir, ItemId.LifePotion, ItemId.FireSword, ItemId.DragonArmor };

        public static string Name(ItemId id)
        {
            switch (id)
            {
                case ItemId.Wood: return "Дерево";
                case ItemId.Stone: return "Камень";
                case ItemId.Iron: return "Железо";
                case ItemId.Food: return "Еда";
                case ItemId.Water: return "Вода";
                case ItemId.Cloth: return "Ткань";
                case ItemId.Crystal: return "Кристалл";
                case ItemId.Gold: return "Золото";
                case ItemId.RawMeat: return "Сырое мясо";
                case ItemId.Axe: return "Топор";
                case ItemId.Pickaxe: return "Кирка";
                case ItemId.StoneAxe: return "Каменный топор";
                case ItemId.StonePickaxe: return "Каменная кирка";
                case ItemId.Bandage: return "Повязка";
                case ItemId.Bow: return "Лук";
                case ItemId.Crossbow: return "Арбалет";
                case ItemId.Arrow: return "Стрелы";
                case ItemId.Bolt: return "Болты";
                case ItemId.SteelSword: return "Стальной меч";
                case ItemId.KnightSword: return "Рыцарский меч";
                case ItemId.IronShield: return "Окованный щит";
                case ItemId.Gambeson: return "Стёганка";
                case ItemId.Mail: return "Кольчуга";
                case ItemId.Plate: return "Латы";
                case ItemId.Stew: return "Похлёбка";
                case ItemId.Ration: return "Дорожный паёк";
                case ItemId.HealPotion: return "Целебный отвар";
                case ItemId.VigorPotion: return "Бодрящий отвар";
                case ItemId.WrathPotion: return "Зелье ярости";
                case ItemId.StonePotion: return "Зелье каменной кожи";
                case ItemId.RepairKit: return "Ремонтный набор";
                case ItemId.DragonHeart: return "Сердце дракона";
                case ItemId.DragonPotion: return "Зелье дракона";
                case ItemId.GuardElixir: return "Эликсир защиты";
                case ItemId.LifePotion: return "Зелье восстановления";
                case ItemId.FireSword: return "Огненный меч";
                case ItemId.DragonArmor: return "Драконья броня";
                default: return "Пусто";
            }
        }

        /// <summary>Вес одной штуки, кг: важен только для телег.</summary>
        public static float Weight(ItemId id)
        {
            switch (id)
            {
                case ItemId.Gold: return 0.02f;
                case ItemId.Arrow: case ItemId.Bolt: return 0.1f;
                case ItemId.Cloth: case ItemId.Bandage: return 0.4f;
                case ItemId.Food: case ItemId.Water: case ItemId.RawMeat: return 1f;
                case ItemId.Wood: return 2f;
                case ItemId.Stone: case ItemId.Iron: return 3f;
                case ItemId.Axe: case ItemId.Pickaxe: case ItemId.SteelSword: case ItemId.Bow: case ItemId.Gambeson: return 3f;
                case ItemId.Crossbow: case ItemId.IronShield: case ItemId.KnightSword: case ItemId.FireSword: return 5f;
                case ItemId.Mail: return 12f;
                case ItemId.Plate: case ItemId.DragonArmor: return 20f;
                default: return 0.6f;
            }
        }

        public static int MaxStack(ItemId id)
        {
            switch (id)
            {
                case ItemId.Wood: return 100;
                case ItemId.Stone: return 50;
                case ItemId.Iron: case ItemId.Cloth: return 30;
                case ItemId.Food: case ItemId.Water: case ItemId.RawMeat: return 20;
                case ItemId.Arrow: case ItemId.Bolt: return 30;
                case ItemId.Gold: return 100;
                case ItemId.Crystal: case ItemId.Bandage: return 10;
                case ItemId.Stew: case ItemId.Ration: return 10;
                case ItemId.HealPotion: case ItemId.VigorPotion: case ItemId.WrathPotion: case ItemId.StonePotion: case ItemId.RepairKit:
                case ItemId.DragonHeart: case ItemId.DragonPotion: case ItemId.GuardElixir: case ItemId.LifePotion: return 5;
                default: return 1;
            }
        }

        public static bool IsTool(ItemId id) => ToolOf(id) != Tool.Sword;
        /// <summary>Чем работает герой с этим предметом в руке. Всё, что не инструмент, — меч: он всегда при нём.</summary>
        public static Tool ToolOf(ItemId id) => id == ItemId.Axe || id == ItemId.StoneAxe ? Tool.Axe : id == ItemId.Pickaxe || id == ItemId.StonePickaxe ? Tool.Pickaxe : Tool.Sword;
        public static bool IsEquipment(ItemId id) => IsTool(id) || ArmoryRules.Ranged(id);
        public static bool IsUsable(ItemId id) => id == ItemId.Food || id == ItemId.Water || id == ItemId.Bandage || id == ItemId.RepairKit || Provision.Of(id) != null || IsEquipment(id);
        public static bool IsKnown(ItemId id) => Array.IndexOf(All, id) >= 0;
    }

    /// <summary>Набор «предмет → количество» для цен, рецептов и добычи.</summary>
    public sealed class Cost
    {
        public static readonly Cost Free = new Cost();
        public readonly ItemStack[] Parts;
        public Cost(params ItemStack[] parts) { Parts = parts; }

        public static Cost Of(ItemId a, int na, ItemId b = ItemId.None, int nb = 0, ItemId c = ItemId.None, int nc = 0)
        {
            var list = new List<ItemStack>(3);
            if (na > 0) list.Add(new ItemStack(a, na));
            if (nb > 0) list.Add(new ItemStack(b, nb));
            if (nc > 0) list.Add(new ItemStack(c, nc));
            return new Cost(list.ToArray());
        }

        /// <summary>Доля цены с округлением вверх (ремонт) или вниз (возврат при сносе).</summary>
        public Cost Scaled(float k, bool roundUp)
        {
            var list = new List<ItemStack>(Parts.Length);
            foreach (var p in Parts)
            {
                float v = p.Count * k;
                int n = roundUp ? (int)MathF.Ceiling(v - 1e-4f) : (int)MathF.Floor(v + 1e-4f);
                if (n > 0) list.Add(new ItemStack(p.Item, n));
            }
            return new Cost(list.ToArray());
        }

        public override string ToString()
        {
            if (Parts.Length == 0) return "бесплатно";
            var names = new string[Parts.Length];
            for (int i = 0; i < names.Length; i++) names[i] = $"{Items.Name(Parts[i].Item)} {Parts[i].Count}";
            return string.Join(", ", names);
        }
    }
}
