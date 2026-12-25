using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Где чему лежать. Правило одно на всех: есть амбар — запасы идут в амбар; нет его или полон — у каждого рода
    /// вещей свой сундук; в рудник не кладут ничего, оттуда только забирают то, что он добыл.
    /// Два сундука — еда с водой отдельно, остальное отдельно; три — ещё и дрова отдельно; четыре — каждому роду свой.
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

        static readonly int[][] Groups =
        {
            new[] { 15 },
            new[] { 1 << (int)Kind.Food, 1 << (int)Kind.Timber | 1 << (int)Kind.Ore | 1 << (int)Kind.Gear },
            new[] { 1 << (int)Kind.Food, 1 << (int)Kind.Timber, 1 << (int)Kind.Ore | 1 << (int)Kind.Gear },
            new[] { 1 << (int)Kind.Food, 1 << (int)Kind.Timber, 1 << (int)Kind.Ore, 1 << (int)Kind.Gear },
        };

        /// <summary>
        /// Какой сундук под что: по числу сундуков запасы делятся на части, и каждой достаётся тот, где её уже больше всего
        /// и меньше чужого. Решение зависит только от того, что где лежит, поэтому одно и то же у всех носильщиков, а
        /// каждая ходка его лишь закрепляет.
        /// </summary>
        static List<(Building chest, int kinds)> Homes(IReadOnlyList<Building> buildings)
        {
            var homes = new List<(Building chest, int kinds)>();
            foreach (var b in buildings) if (Shared(b) && b.Def.Type != BuildingType.Storage) homes.Add((b, 0));
            if (homes.Count == 0) return homes;
            var groups = Groups[Math.Min(homes.Count, Groups.Length) - 1];
            var amount = new int[homes.Count, 4];
            for (int c = 0; c < homes.Count; c++)
            {
                var store = homes[c].chest.Storage;
                for (int i = 0; i < store.SlotCount; i++) if (!store[i].IsEmpty) amount[c, (int)KindOf(store[i].Item)] += store[i].Count;
            }
            int Gain(int c, int kinds)
            {
                int gain = 0;
                for (int k = 0; k < 4; k++) gain += (kinds & 1 << k) != 0 ? amount[c, k] : -amount[c, k];
                return gain;
            }
            int given = 0;
            for (int step = 0; step < groups.Length; step++)
            {
                int chest = -1, group = -1, best = int.MinValue;
                for (int g = 0; g < groups.Length; g++)
                {
                    if ((given & 1 << g) != 0) continue;
                    for (int c = 0; c < homes.Count; c++)
                    {
                        if (homes[c].kinds != 0) continue;
                        int gain = Gain(c, groups[g]);
                        if (gain < best || gain == best && chest >= 0 && (homes[c].chest.Id > homes[chest].chest.Id || c == chest)) continue;
                        best = gain; chest = c; group = g;
                    }
                }
                given |= 1 << group;
                homes[chest] = (homes[chest].chest, groups[group]);
            }
            // Лишние сундуки продолжают то, чего в них уже больше; пустые ждут, пока не переполнится какой-нибудь свой.
            for (int c = 0; c < homes.Count; c++)
            {
                if (homes[c].kinds != 0) continue;
                int most = 0, kind = -1;
                for (int k = 0; k < 4; k++) if (amount[c, k] > most) { most = amount[c, k]; kind = k; }
                if (kind >= 0) homes[c] = (homes[c].chest, 1 << kind);
            }
            return homes;
        }

        const int Barn = 0, Own = 1, Spare = 2, Foreign = 4;

        /// <summary>Насколько это место подходит вещи: 0 — лучше некуда, 4 — лишь бы не на землю.</summary>
        static int Rank(List<(Building chest, int kinds)> homes, Building b, ItemId item)
        {
            if (b.Def.Type == BuildingType.Storage) return Barn;
            foreach (var h in homes) if (h.chest == b) return h.kinds == 0 ? Spare : (h.kinds & 1 << (int)KindOf(item)) != 0 ? Own : Foreign;
            return Foreign;
        }

        /// <summary>Лучшее хранилище со свободным местом. Один шаг в порядке стоит столько же, сколько крюк в 40 метров.</summary>
        public static Building Best(IReadOnlyList<Building> buildings, ItemId item, Vec2 from, Func<Building, bool> refused = null) => Best(Homes(buildings), buildings, item, from, refused);

        static Building Best(List<(Building chest, int kinds)> homes, IReadOnlyList<Building> buildings, ItemId item, Vec2 from, Func<Building, bool> refused)
        {
            Building best = null;
            float least = float.MaxValue;
            foreach (var b in buildings)
            {
                if (!Shared(b) || b.Storage.SpaceFor(item) == 0 || refused != null && refused(b)) continue;
                float score = Vec2.Distance(b.Position, from) + 40f * Rank(homes, b, item);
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
        /// Что лежит не на своём месте: добыча рудника, чужое в руднике, запасы, раскиданные по сундукам при живом амбаре,
        /// и то, что попало в чужой сундук.
        /// false — порядок уже наведён.
        /// </summary>
        public static bool Misplaced(IReadOnlyList<Building> buildings, Func<Building, bool> refused, out Building from, out ItemId item, bool minesOnly = false, bool chestsOnly = false)
        {
            var homes = Homes(buildings);
            foreach (var b in buildings)
            {
                if (!b.IsAlive || b.Storage == null || refused != null && refused(b)) continue;
                bool mine = b.Def.Type == BuildingType.Mine, chest = b.Def.Type == BuildingType.Chest && b.Host == null;
                if (mine ? chestsOnly : !chest || minesOnly) continue;
                foreach (var good in Goods)
                {
                    int have = b.Storage.Count(good);
                    if (have == 0) continue;
                    var home = Best(homes, buildings, good, b.Position, refused);
                    if (home == null || home == b) continue;
                    // Своё рудник отдаёт, когда набралась ноша; чужое из него выносят сразу. Из сундука — в амбар или из чужого в свой.
                    if (mine ? KindOf(good) == Kind.Ore && have < 6 : home.Def.Type != BuildingType.Storage && !(Rank(homes, b, good) == Foreign && Rank(homes, home, good) < Foreign)) continue;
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
