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

        /// <summary>Во сколько обойдётся купить недостающее для улучшения. 0 — всего хватает или купить нельзя.</summary>
        public int Shortfall(Building b)
        {
            var next = b.NextTier;
            if (next == null || Realms.All.Count == 0) return 0;
            var pool = UpgradeResources(Owner == null);
            float sum = 0f;
            foreach (var p in next.Cost.Parts)
            {
                int lack = p.Count - pool.Count(p.Item);
                if (lack <= 0) continue;
                if (!Trade.Sells(p.Item)) return 0;
                sum += lack * Trade.Worth(p.Item) * 1.5f;
            }
            return (int)MathF.Ceiling(sum);
        }

        /// <summary>Докупить недостающее за золото: его привозят на рынок поселения. Нужен рынок.</summary>
        public bool BuyMissing(Building b, out string problem)
        {
            int price = Shortfall(b);
            bool market = false;
            foreach (var m in Buildings) if (m.IsAlive && m.Def.Type == BuildingType.Market) market = true;
            problem = !market ? "Нужен рынок" : price == 0 ? "Всё уже есть" : Purse < price ? $"Нужно золота: {price}" : null;
            if (problem != null) return false;
            var pool = UpgradeResources(Owner == null);
            var lack = new List<ItemStack>();
            foreach (var p in b.NextTier.Cost.Parts) { int n = p.Count - pool.Count(p.Item); if (n > 0) lack.Add(new ItemStack(p.Item, n)); }
            Pay(price, "Материалы: " + b.Def.Name.ToLowerInvariant());
            foreach (var s in lack)
            {
                int left = s.Count;
                foreach (var x in Buildings) if (left > 0 && x.IsAlive && x.Storage != null && !ResearchDef.ReservedStorage(x.Def.Type)) left = x.Storage.Add(s.Item, left);
                if (left > 0) Gain(new ItemStack(s.Item, left));
            }
            return true;
        }
    }
}
