using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Где чему лежать. Правило одно на всех: есть амбар — запасы идут в амбар; нет его или полон — у каждого рода
    /// вещей свой сундук; в рудник не кладут ничего, оттуда только забирают то, что он добыл.
    /// </summary>
    public static class Stores
    {
        enum Kind { Food, Timber, Ore, Gear }

        static Kind KindOf(ItemId item)
        {
            switch (item)
            {
                case ItemId.Food: case ItemId.Water: case ItemId.RawMeat: case ItemId.Stew: case ItemId.Ration: return Kind.Food;
                case ItemId.Wood: return Kind.Timber;
                case ItemId.Stone: case ItemId.Iron: case ItemId.Gold: case ItemId.Crystal: return Kind.Ore;
                default: return Kind.Gear;
            }
        }

        /// <summary>То, что жители носят и раскладывают сами. Оружие, зелья и прочее добро героя они не трогают.</summary>
        public static readonly ItemId[] Goods = { ItemId.Food, ItemId.Wood, ItemId.Stone, ItemId.Iron, ItemId.Water, ItemId.RawMeat };

        /// <summary>Что вообще можно положить в эту постройку. null — что угодно.</summary>
        public static Func<ItemId, bool> Filter(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Mine: return item => KindOf(item) == Kind.Ore;
                case BuildingType.FishTrap: return item => item == ItemId.Food;
                default: return null;
            }
        }

        /// <summary>Общее хранилище поселения: амбар или сундук под открытым небом.</summary>
        public static bool Shared(Building b) => b.IsAlive && b.Storage != null && b.Host == null && (b.Def.Type == BuildingType.Storage || b.Def.Type == BuildingType.Chest || b.Def.Type == BuildingType.Shelf);

        /// <summary>Насколько это место подходит вещи: 0 — лучше некуда, 4 — лишь бы не на землю.</summary>
        public static int Rank(Building b, ItemId item)
        {
            if (b.Def.Type == BuildingType.Storage) return 0;
            bool any = false;
            int own = 0, foreign = 0, same = 0;
            var kind = KindOf(item);
            for (int i = 0; i < b.Storage.SlotCount; i++)
            {
                var s = b.Storage[i];
                if (s.IsEmpty) continue;
                any = true;
                if (s.Item == item) same++;
                if (KindOf(s.Item) == kind) own++; else foreign++;
            }
            if (!any) return 3;
            return own > foreign ? same > 0 ? 1 : 2 : 4;
        }

        /// <summary>Лучшее хранилище со свободным местом. Один шаг в порядке стоит столько же, сколько крюк в 40 метров.</summary>
        public static Building Best(IReadOnlyList<Building> buildings, ItemId item, Vec2 from, Func<Building, bool> refused = null)
        {
            Building best = null;
            float least = float.MaxValue;
            foreach (var b in buildings)
            {
                if (!Shared(b) || b.Storage.SpaceFor(item) == 0 || refused != null && refused(b)) continue;
                float score = Vec2.Distance(b.Position, from) + 40f * Rank(b, item);
                if (score < least) { least = score; best = b; }
            }
            return best;
        }

        /// <summary>Разложить по местам. Возвращает то, что никуда не влезло.</summary>
        public static int Stow(IReadOnlyList<Building> buildings, ItemId item, int count, Vec2 from)
        {
            for (int guard = 0; count > 0 && guard < 64; guard++)
            {
                var b = Best(buildings, item, from);
                if (b == null) break;
                count = b.Storage.Add(item, count);
            }
            return count;
        }

        /// <summary>
        /// Что лежит не на своём месте: добыча рудника, чужое в руднике, запасы, раскиданные по сундукам при живом амбаре.
        /// false — порядок уже наведён.
        /// </summary>
        public static bool Misplaced(IReadOnlyList<Building> buildings, Func<Building, bool> refused, out Building from, out ItemId item, bool minesOnly = false)
        {
            foreach (var b in buildings)
            {
                if (!b.IsAlive || b.Storage == null || refused != null && refused(b)) continue;
                bool mine = b.Def.Type == BuildingType.Mine, chest = b.Def.Type == BuildingType.Chest && b.Host == null;
                if (!mine && (!chest || minesOnly)) continue;
                foreach (var good in Goods)
                {
                    int have = b.Storage.Count(good);
                    if (have == 0) continue;
                    var home = Best(buildings, good, b.Position, refused);
                    if (home == null || home == b) continue;
                    // Своё рудник отдаёт, когда набралась ноша; чужое из него выносят сразу. Из сундука — только в амбар.
                    if (mine ? KindOf(good) == Kind.Ore && have < 6 : home.Def.Type != BuildingType.Storage) continue;
                    from = b;
                    item = good;
                    return true;
                }
            }
            from = null;
            item = ItemId.None;
            return false;
        }
    }
}
