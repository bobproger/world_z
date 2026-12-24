using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Книга казны: последние доходы и расходы.</summary>
    public sealed class Ledger
    {
        public readonly struct Entry
        {
            public readonly int Day, Amount;
            public readonly string Reason;
            public Entry(int day, int amount, string reason) { Day = day; Amount = amount; Reason = reason; }
        }
        public const int Lines = 12;
        public readonly List<Entry> Entries = new List<Entry>();

        /// <summary>Доход — больше нуля, расход — меньше. Одинаковое за день складывается в одну строку.</summary>
        public void Write(int day, int amount, string reason)
        {
            if (amount == 0) return;
            for (int i = 0; i < Entries.Count && Entries[i].Day == day; i++)
            {
                if (Entries[i].Reason != reason) continue;
                int sum = Entries[i].Amount + amount;
                Entries.RemoveAt(i);
                Entries.Insert(0, new Entry(day, sum, reason));
                return;
            }
            Entries.Insert(0, new Entry(day, amount, reason));
            while (Entries.Count > Lines) Entries.RemoveAt(Entries.Count - 1);
        }
    }

    public sealed partial class GameSession
    {
        public readonly Carts Carts;
        public readonly Realms Realms;
        public readonly Ledger Book = new Ledger();

        /// <summary>Номера построек и телег общие.</summary>
        internal int TakeId() => _nextBuilding++;

        static bool IsVault(Building b) => b.IsAlive && b.Def.Type == BuildingType.Treasury;
        /// <summary>Сколько казначейств стоит.</summary>
        public int Vaults { get { int n = 0; foreach (var b in Buildings) if (IsVault(b)) n++; return n; } }
        /// <summary>Золото в казне.</summary>
        public int Vault { get { int n = 0; foreach (var b in Buildings) if (IsVault(b)) n += b.Storage.Count(ItemId.Gold); return n; } }
        /// <summary>Сколько герой может заплатить: своё и казённое.</summary>
        public int Purse => Config.Endless ? 9999 : Bag.Count(ItemId.Gold) + Vault;

        // Книга сходится с казной до монеты: в неё пишется только то, на что казна в самом деле изменилась.
        int _known = -1;
        float _audit;
        void AuditTick(float dt) { if ((_audit -= dt) <= 0f) { _audit = 1f; Audit(null); } }
        /// <summary>Записать, почему изменилась казна. null — причину никто не назвал: её тронули руками или на стройке.</summary>
        internal void Audit(string reason)
        {
            if (Owner != null) return;
            int now = Vault, change = now - _known;
            bool first = _known < 0;
            _known = now;
            if (!first && change != 0) Book.Write(Cycle.Day, change, reason ?? (change > 0 ? "Вклад" : Vaults == 0 ? "Казна разорена" : "Стройка и ремесло"));
        }

        /// <summary>Кладёт в казну и возвращает то, чему не нашлось места.</summary>
        internal int Bank(int gold, string reason)
        {
            Audit(null);
            foreach (var b in Buildings) if (gold > 0 && IsVault(b)) gold = b.Storage.Add(ItemId.Gold, gold);
            Audit(reason);
            return gold;
        }

        /// <summary>Платит казна, а если её нет или не хватило — герой из сумки. Вызывающий уже проверил, что денег хватает.</summary>
        internal bool Pay(int gold, string reason)
        {
            if (Purse < gold) return false;
            if (Config.Endless) return true;
            Audit(null);
            int left = gold;
            foreach (var b in Buildings)
            {
                if (left <= 0 || !IsVault(b)) continue;
                int take = Math.Min(left, b.Storage.Count(ItemId.Gold));
                if (take > 0) { b.Storage.Remove(ItemId.Gold, take); left -= take; }
            }
            if (left > 0) Bag.Remove(ItemId.Gold, left);
            Audit(reason);
            return true;
        }

        /// <summary>Выручка: в казну, а без неё или сверх места — герою.</summary>
        internal void Income(int gold, string reason)
        {
            int left = Bank(gold, reason);
            if (left > 0) Receive(new ItemStack(ItemId.Gold, left));
        }

        /// <summary>Переложить золото между сумкой и казной. Больше нуля — в казну.</summary>
        public int Deposit(int gold)
        {
            Audit(null);
            int moved = Move(gold);
            Audit(moved > 0 ? "Вклад" : "Взято из казны");
            return moved;
        }

        int Move(int gold)
        {
            if (gold > 0)
            {
                int put = Math.Min(gold, Bag.Count(ItemId.Gold)), left = put;
                foreach (var b in Buildings) if (left > 0 && IsVault(b)) left = b.Storage.Add(ItemId.Gold, left);
                if (put - left > 0) Bag.Remove(ItemId.Gold, put - left);
                return put - left;
            }
            int want = -gold, got = 0;
            foreach (var b in Buildings)
            {
                if (want <= 0 || !IsVault(b)) continue;
                int take = Math.Min(Math.Min(want, b.Storage.Count(ItemId.Gold)), Bag.SpaceFor(ItemId.Gold));
                if (take <= 0) continue;
                b.Storage.Remove(ItemId.Gold, take);
                Bag.Add(ItemId.Gold, take);
                want -= take;
                got += take;
            }
            return -got;
        }

        /// <summary>Купленное: в сумку, потом в свою телегу рядом, а лишнее — на землю.</summary>
        internal void Receive(ItemStack s)
        {
            int left = Bag.Add(s.Item, s.Count);
            foreach (var c in Carts.All) if (left > 0 && Vec2.Distance(c.Position, Hero.Position) < Carts.MarketReach) left = c.Load(s.Item, left);
            if (s.Count - left > 0) ItemGained?.Invoke(new ItemStack(s.Item, s.Count - left));
            if (left <= 0) return;
            Drop(new ItemStack(s.Item, left), Hero.Position, Hero.Elevation);
            Say($"Нести больше некуда: {Items.Name(s.Item)} {left} на земле");
        }

        /// <summary>Что герой может продать здесь: сумка, телеги рядом, а дома — и всё со складов.</summary>
        public ResourcePool Wares()
        {
            var list = new List<Inventory> { Bag };
            foreach (var c in Carts.All) if (Vec2.Distance(c.Position, Hero.Position) < Carts.MarketReach) list.Add(c.Cargo);
            if (Heart != null && Vec2.Distance(Hero.Position, Heart.Position) < 70f)
                foreach (var b in Buildings) if (b.IsAlive && b.Storage != null && !ResearchDef.ReservedStorage(b.Def.Type)) list.Add(b.Storage);
            return new ResourcePool(list);
        }

        // ---------------------------------------------------------------- золото вместо материалов

        // Заказ только из имеющихся запасов соседей; доставка на рынок сохраняет прежнюю наценку.
        string MissingOrder(Building b, out List<(Realm From, ItemId Item, int Count)> order, out int price)
        {
            order = new List<(Realm, ItemId, int)>();
            price = 0;
            if (Owner != null) return "Заказать может хозяин мира";
            if (!Hero.Alive) return "Герой не может строить";
            if (Config.Endless) return "Всё уже есть"; // проба не расходует конечные запасы городов
            string why = UpgradeAccessProblem(b, Hero.Position);
            if (why != null) return why;
            var pool = UpgradeResources();
            var need = new Dictionary<ItemId, int>();
            foreach (var p in b.NextTier.Cost.Parts)
            {
                need.TryGetValue(p.Item, out int n);
                need[p.Item] = n + p.Count;
            }
            float sum = 0f;
            foreach (var p in need)
            {
                int lack = p.Value - pool.Count(p.Key);
                if (lack <= 0) continue;
                if (!Trade.Sells(p.Key)) return "Нет у соседей: " + Items.Name(p.Key);
                // Та же стоимость недостающего предмета, независимо от числа поставщиков.
                sum += lack * Trade.Worth(p.Key) * 1.5f;
                var sellers = new List<Realm>(Realms.All);
                sellers.Sort((a, z) =>
                {
                    int cmp = a.Ask(p.Key).CompareTo(z.Ask(p.Key));
                    return cmp != 0 ? cmp : a.Index.CompareTo(z.Index);
                });
                foreach (var seller in sellers)
                {
                    int take = Math.Min(lack, seller.Count(p.Key));
                    if (take <= 0) continue;
                    order.Add((seller, p.Key, take));
                    lack -= take;
                    if (lack == 0) break;
                }
                if (lack > 0) return $"Нет у соседей: {Items.Name(p.Key)} ({lack})";
            }
            if (order.Count == 0) return "Всё уже есть";
            price = (int)MathF.Ceiling(sum);
            return null;
        }

        /// <summary>Цена прежней доставки. Нулевой результат: нет недостачи либо заказ невозможен.</summary>
        public int Shortfall(Building b) => Shortfall(b, out _);
        public int Shortfall(Building b, out string problem)
        {
            problem = MissingOrder(b, out _, out int price);
            return problem == null ? price : 0;
        }

        /// <summary>Закупка для ближайшего допустимого улучшения; цену и весь заказ проверяем до оплаты.</summary>
        public bool BuyMissing(Building b, out string problem)
        {
            bool market = false;
            foreach (var m in Buildings) if (m.IsAlive && m.Def.Type == BuildingType.Market) market = true;
            if (!market) { problem = "Нужен рынок"; return false; }
            problem = MissingOrder(b, out var order, out int price);
            if (problem != null) return false;
            if (Purse < price) { problem = $"Нужно золота: {price}"; return false; }

            // Проверяем все ячейки вместе (а не отдельно для каждого товара), учитывая монеты из сумки.
            // Без места заказ не оплачиваем и не выбрасываем товар на землю вне общего запаса.
            var stores = new List<Inventory>();
            foreach (var x in Buildings)
                if (x.IsAlive && x.Storage != null && !ResearchDef.ReservedStorage(x.Def.Type)) stores.Add(x.Storage);
            stores.Add(Bag);
            var copies = new List<Inventory>();
            foreach (var inv in stores) { var copy = new Inventory(inv.SlotCount); copy.Restore(inv.Snapshot()); copies.Add(copy); }
            if (!copies[copies.Count - 1].Remove(ItemId.Gold, Math.Max(0, price - Vault))) { problem = "Не хватает золота"; return false; }
            foreach (var line in order)
            {
                int left = line.Count;
                foreach (var inv in copies) if (left > 0) left = inv.Add(line.Item, left);
                if (left > 0) { problem = "Освободи место в сумке или амбаре"; return false; }
            }

            if (!Pay(price, "Материалы: " + b.Def.Name.ToLowerInvariant())) { problem = "Не хватает золота"; return false; }
            // Весь заказ сформирован, деньги есть, места хватит. Ни один частичный заказ не исполнится.
            float sum = 0f;
            int paid = 0;
            for (int i = 0; i < order.Count; i++)
            {
                var line = order[i];
                line.From.Put(line.Item, -line.Count);
                sum += line.Count * Trade.Worth(line.Item) * 1.5f;
                // Делим ровно уплаченное целое число монет; не создаём золото округлением каждой партии.
                int through = i == order.Count - 1 ? price : Math.Min(price, (int)MathF.Floor(sum));
                line.From.Coins += through - paid;
                paid = through;
                int left = line.Count;
                foreach (var x in stores) if (left > 0) left = x.Add(line.Item, left);
            }
            return true;
        }
    }
}
