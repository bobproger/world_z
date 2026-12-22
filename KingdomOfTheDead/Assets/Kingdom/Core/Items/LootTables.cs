using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Лут из данных карты. Имя таблицы само задаёт состав: food_cloth_rare_metal = еда + ткань + редкое железо.
    /// Результат зависит только от зерна мира и ID, поэтому не меняется при перезаходе.
    /// </summary>
    public static class LootTables
    {
        public static List<ItemStack> Roll(string table, int seed, string id)
        {
            var result = new List<ItemStack>();
            if (string.IsNullOrEmpty(table)) return result;
            var rng = Rng.For(seed, id, 0x100A);
            // По ТЗ часть ёмкостей может быть пустой. Брёвна и вода у колодцев видны игроку, поэтому не пустуют.
            bool natural = table == "wood" || table == "water" || table == "stone";
            if (!natural && rng.Chance(0.12f)) return result;
            bool rare = false;
            foreach (string token in table.Split('_'))
            {
                if (token == "rare") { rare = true; continue; }
                Append(result, token, rare, ref rng);
                rare = false;
            }
            return result;
        }

        public static bool IsKnown(string table)
        {
            foreach (string token in table.Split('_'))
                if (token != "rare" && ItemOf(token) == ItemId.None) return false;
            return true;
        }

        static void Append(List<ItemStack> result, string token, bool rare, ref Rng rng)
        {
            var item = ItemOf(token);
            if (item == ItemId.None) return;
            if (rare && !rng.Chance(0.45f)) return;
            int count;
            switch (item)
            {
                case ItemId.Wood: count = rng.RangeInclusive(3, 6); break;
                case ItemId.Stone: count = rng.RangeInclusive(3, 6); break;
                case ItemId.Iron: count = rng.RangeInclusive(rare ? 1 : 2, rare ? 2 : 4); break;
                case ItemId.Crystal: count = 1; break;
                case ItemId.Cloth: count = rng.RangeInclusive(1, 3); break;
                default: count = rng.RangeInclusive(1, 3); break;
            }
            result.Add(new ItemStack(item, count));
            // Изредка в тайниках встречается золото: задел для торговли.
            if (rare && rng.Chance(0.25f)) result.Add(new ItemStack(ItemId.Gold, rng.RangeInclusive(1, 4)));
        }

        static ItemId ItemOf(string token)
        {
            switch (token)
            {
                case "wood": return ItemId.Wood;
                case "stone": return ItemId.Stone;
                case "iron": case "metal": return ItemId.Iron;
                case "food": return ItemId.Food;
                case "water": return ItemId.Water;
                case "cloth": return ItemId.Cloth;
                case "crystal": return ItemId.Crystal;
                default: return ItemId.None;
            }
        }
    }
}
