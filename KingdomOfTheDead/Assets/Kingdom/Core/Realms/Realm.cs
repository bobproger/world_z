using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Что королевство делает и тратит за день.</summary>
    public readonly struct Good
    {
        public readonly ItemId Item;
        /// <summary>Обычный запас, прирост и расход за день.</summary>
        public readonly float Usual, Make, Use;
        public Good(ItemId item, float usual, float make, float use) { Item = item; Usual = usual; Make = make; Use = use; }
    }

    public sealed class RealmDef
    {
        public string Key, Name, From, Ruler, Hint;
        public Good[] Goods;
        /// <summary>Что обычно везут его караваны.</summary>
        public ItemId[] Export;

        /// <summary>Порядок хранится в сохранениях: не менять.</summary>
        public static readonly RealmDef[] All =
        {
            new RealmDef
            {
                Key = "North", Name = "Стальгард", From = "из Стальгарда", Ruler = "Король Торвальд", Hint = "Железо, камень, оружие и доспехи",
                Export = new[] { ItemId.Iron, ItemId.Stone, ItemId.Bolt, ItemId.SteelSword, ItemId.IronShield, ItemId.Mail, ItemId.Pickaxe, ItemId.Axe, ItemId.Crossbow, ItemId.RepairKit },
                Goods = new[]
                {
                    new Good(ItemId.Stone, 400, 130, 60), new Good(ItemId.Iron, 220, 70, 30), new Good(ItemId.Wood, 160, 0, 60), new Good(ItemId.Food, 160, 10, 60), new Good(ItemId.Cloth, 70, 0, 22),
                    new Good(ItemId.RawMeat, 40, 0, 14), new Good(ItemId.Arrow, 80, 30, 10), new Good(ItemId.Bolt, 120, 40, 15), new Good(ItemId.Axe, 4, 1, 0.3f), new Good(ItemId.Pickaxe, 5, 1.2f, 0.4f),
                    new Good(ItemId.SteelSword, 3, 0.8f, 0.2f), new Good(ItemId.KnightSword, 1, 0.25f, 0f), new Good(ItemId.IronShield, 3, 0.7f, 0.1f), new Good(ItemId.Mail, 2, 0.5f, 0.05f), new Good(ItemId.Plate, 1, 0.2f, 0f),
                    new Good(ItemId.Crossbow, 2, 0.4f, 0f), new Good(ItemId.RepairKit, 4, 1f, 0.2f), new Good(ItemId.Crystal, 4, 0.5f, 0.2f)
                }
            },
            new RealmDef
            {
                Key = "Gold", Name = "Златополье", From = "из Златополья", Ruler = "Королева Мирана", Hint = "Еда, ткань, дерево и зелья",
                Export = new[] { ItemId.Food, ItemId.Cloth, ItemId.Wood, ItemId.Arrow, ItemId.HealPotion, ItemId.VigorPotion, ItemId.Stew, ItemId.Bandage, ItemId.Bow, ItemId.Gambeson },
                Goods = new[]
                {
                    new Good(ItemId.Food, 420, 150, 70), new Good(ItemId.Cloth, 200, 60, 20), new Good(ItemId.Wood, 420, 120, 50), new Good(ItemId.Water, 200, 60, 40), new Good(ItemId.Stone, 160, 0, 45), new Good(ItemId.Iron, 80, 0, 24),
                    new Good(ItemId.Arrow, 160, 50, 15), new Good(ItemId.Bow, 3, 0.8f, 0.1f), new Good(ItemId.Gambeson, 3, 0.8f, 0.1f), new Good(ItemId.Bandage, 14, 4, 2), new Good(ItemId.Stew, 10, 4, 2), new Good(ItemId.Ration, 14, 4, 1),
                    new Good(ItemId.HealPotion, 6, 1.6f, 0.4f), new Good(ItemId.VigorPotion, 5, 1.2f, 0.3f), new Good(ItemId.WrathPotion, 2, 0.6f, 0f), new Good(ItemId.StonePotion, 2, 0.6f, 0f), new Good(ItemId.RawMeat, 30, 0, 8)
                }
            }
        };
    }

    /// <summary>Слова правителя только читают существующий мир; не выдают вещи и не раскрывают карту.</summary>
    public static class AudienceAdvice
    {
        public static string Clue(GameSession s, Realm r)
        {
            bool north = r.Def.Key == "North";
            if (north && !s.ResearchTaken("KD-BP-NW")) return "«Старая дозорная застава. Ищи там чертёж сигнального поста, пока мертвецы не вышли на дорогу».";
            if (north && !s.ResearchTaken("KD-BP-BU")) return "«В сожжённом дворе жил кузнец. Его чертежи могли уцелеть».";
            if (!north && !s.ResearchTaken("KD-BP-S")) return "«Наш лекарь оставил травник в часовне Последнего света. Хочешь открыть лазарет — ищи там».";
            if (!north && !s.ResearchTaken("KD-BP-SE")) return "«У приюта Тихой воды рыбаки оставили промысловый чертёж».";
            return "«Эти места ты уже знаешь. Лучше спроси, чего не хватает городу».";
        }

        public static string Supply(Realm r)
        {
            foreach (var g in r.Def.Goods)
            {
                if (g.Usual <= 0 || r.Count(g.Item) >= g.Usual * .65f || !Trade.Sells(g.Item)) continue;
                int gold = r.Bid(g.Item);
                if (gold <= 0 || r.Coins < gold) continue;
                return $"«Нам нужен товар: {Items.Name(g.Item)}. На рынке сейчас дадут {gold} золотых за {Trade.Lot(g.Item)} шт. Цены меняются вместе с запасами».";
            }
            return "«Срочных закупок сейчас нет. На площади по-прежнему торгуют».";
        }
    }

    /// <summary>Only already announced danger at the player's own settlement. No knowledge of future raids or new network data.</summary>
    public enum HeartWatchState { NoHeart, NoWord, Warned, UnderAttack }
    public static class HeartWatch
    {
        public static HeartWatchState Read(GameSession session)
        {
            if (session?.Heart == null || !session.Heart.IsAlive) return HeartWatchState.NoHeart;
            if (session.Wave.Active) return session.Wave.Cleared ? HeartWatchState.NoWord : HeartWatchState.UnderAttack;
            if (session.Cycle.Phase == DayPhase.Aftermath || session.Cycle.Phase == DayPhase.Dawn) return HeartWatchState.NoWord;
            return session.Raids.Warned ? HeartWatchState.Warned : HeartWatchState.NoWord;
        }
        public static string Message(HeartWatchState state) => state == HeartWatchState.UnderAttack
            ? "Дозор: у твоего Сердца идёт бой." : state == HeartWatchState.Warned
            ? "Дозор: к твоему Сердцу идут мертвецы." : state == HeartWatchState.NoHeart
            ? "Дозор: твой лагерь ещё не подаёт знаков." : "Дозор: от твоего Сердца пока нет вестей.";
    }

    /// <summary>Цены: сколько стоит вещь сама по себе и какими партиями её берут.</summary>
    public static class Trade
    {
        /// <summary>Обычная цена одной штуки, золотых.</summary>
        public static float Worth(ItemId id)
        {
            switch (id)
            {
                case ItemId.Water: return 0.1f;
                case ItemId.Arrow: return 0.15f;
                case ItemId.Wood: case ItemId.Bolt: return 0.2f;
                case ItemId.Stone: return 0.25f;
                case ItemId.RawMeat: return 0.4f;
                case ItemId.Food: return 0.5f;
                case ItemId.Cloth: return 0.6f;
                case ItemId.Iron: return 1f;
                case ItemId.Stew: case ItemId.Ration: case ItemId.Bandage: return 2f;
                case ItemId.StoneAxe: case ItemId.StonePickaxe: return 3f;
                case ItemId.HealPotion: case ItemId.VigorPotion: return 6f;
                case ItemId.RepairKit: return 8f;
                case ItemId.WrathPotion: case ItemId.StonePotion: return 9f;
                case ItemId.Axe: case ItemId.Pickaxe: return 12f;
                case ItemId.Gambeson: return 14f;
                case ItemId.Bow: case ItemId.Crystal: return 16f;
                case ItemId.IronShield: return 18f;
                case ItemId.SteelSword: return 26f;
                case ItemId.Crossbow: return 32f;
                case ItemId.Mail: return 36f;
                case ItemId.KnightSword: return 75f;
                case ItemId.DragonPotion: case ItemId.GuardElixir: case ItemId.LifePotion: return 70f;
                case ItemId.Plate: return 85f;
                case ItemId.DragonHeart: return 260f;
                case ItemId.FireSword: return 380f;
                case ItemId.DragonArmor: return 420f;
                default: return 0f;
            }
        }

        /// <summary>Сколько штук в одной партии.</summary>
        public static int Lot(ItemId id)
        {
            switch (id)
            {
                case ItemId.Wood: case ItemId.Stone: case ItemId.Arrow: case ItemId.Bolt: return 20;
                case ItemId.Iron: case ItemId.Food: case ItemId.Cloth: case ItemId.RawMeat: case ItemId.Water: return 10;
                default: return 1;
            }
        }

        public static bool Sells(ItemId id) => Worth(id) > 0f;
    }

    /// <summary>Соседнее королевство: казна, склад, отношение к герою и город.</summary>
    public sealed class Realm
    {
        public const float Rich = 2600f;
        public readonly int Index;
        public readonly RealmDef Def;
        public readonly Town Town;
        public float Coins;
        /// <summary>Отношение к герою, 0…100: выше — дешевле покупать и дороже продавать.</summary>
        public float Standing;
        /// <summary>Сколько семей готовы переехать к герою.</summary>
        public float Settlers;
        readonly Dictionary<ItemId, float> _stock = new Dictionary<ItemId, float>();

        public Realm(int index, RealmDef def, Town town)
        {
            Index = index; Def = def; Town = town;
            Coins = 1200f;
            Standing = 10f;
            Settlers = 3f;
            foreach (var g in def.Goods) _stock[g.Item] = g.Usual;
        }

        public string Name => Def.Name;
        public int Count(ItemId item) => _stock.TryGetValue(item, out float n) ? (int)n : 0;
        public IEnumerable<KeyValuePair<ItemId, float>> Stock => _stock;
        internal void Put(ItemId item, float n) => _stock[item] = MathF.Max(0f, (_stock.TryGetValue(item, out float was) ? was : 0f) + n);
        internal void Restore(ItemId item, float n)
        {
            _stock[item] = MathF.Max(0f, n);
            _seenStock[item] = (int)_stock[item]; // save-load and authoritative realm snapshots only
        }

        /// <summary>Read-only visual bucket for a sample counter: no trade, prediction or new network data.</summary>
        readonly Dictionary<ItemId, int> _seenStock = new Dictionary<ItemId, int>();
        public bool HasConfirmedDisplayCount(ItemId item, bool networkGuest) => !networkGuest || _seenStock.ContainsKey(item);
        public int ConfirmedDisplayCount(ItemId item, bool networkGuest)
        {
            if (!networkGuest) return Count(item);
            return _seenStock.TryGetValue(item, out var count) ? count : 0;
        }

        public int DisplayStock(ItemId item, bool networkGuest = false)
        {
            float usual = Usual(item); int count = ConfirmedDisplayCount(item, networkGuest);
            if (usual <= 0 || count < Trade.Lot(item)) return 0;
            return count * 2f < usual ? 1 : 2;
        }

        public string Mood => Standing >= 70f ? "союзник" : Standing >= 40f ? "друг" : Standing >= 20f ? "добрый сосед" : "сосед";

        float Usual(ItemId item) { foreach (var g in Def.Goods) if (g.Item == item) return g.Usual; return 0f; }

        /// <summary>Редкое здесь дороже, лишнее дешевле.</summary>
        float Scarcity(ItemId item, int more = 0)
        {
            float usual = 0f, home = 1f;
            // Своё дешевле привозного: на этом и держится торговля.
            foreach (var g in Def.Goods) if (g.Item == item) { usual = g.Usual; home = g.Make > g.Use ? 0.85f : 1.35f; }
            if (usual <= 0f) return 0.8f;
            return home * Num.Clamp(MathF.Pow(usual / (Count(item) + more + usual * 0.08f + 0.2f), 0.4f), 0.65f, 1.7f);
        }

        /// <summary>За партию просят с героя.</summary>
        public int Ask(ItemId item) => Math.Max(1, (int)MathF.Ceiling(Trade.Worth(item) * Trade.Lot(item) * Scarcity(item) * 1.2f * (1f - 0.15f * Standing / 100f) - 0.01f));
        /// <summary>За партию дают герою. Считается так, будто она уже у них: купить и тут же вернуть с выгодой нельзя.</summary>
        public int Bid(ItemId item) => Math.Min(Ask(item) - 1, (int)MathF.Floor(Trade.Worth(item) * Trade.Lot(item) * Scarcity(item, Trade.Lot(item)) * 0.75f * (1f + 0.12f * Standing / 100f) + 0.01f));

        /// <summary>День прошёл: сделали, съели, собрали налоги.</summary>
        internal void Day()
        {
            foreach (var g in Def.Goods)
            {
                float have = _stock[g.Item];
                if (have < g.Usual * 1.8f) have += g.Make;
                _stock[g.Item] = MathF.Max(0f, have - g.Use);
            }
            Coins = MathF.Min(Rich, Coins + 160f);
            Settlers = MathF.Min(5f, Settlers + 0.5f);
        }

        /// <summary>Чего здесь больше обычного или меньше обычного, в долях запаса.</summary>
        internal float Excess(ItemId item) { float usual = Usual(item); return usual <= 0f ? 0f : Count(item) / usual; }
    }
}
