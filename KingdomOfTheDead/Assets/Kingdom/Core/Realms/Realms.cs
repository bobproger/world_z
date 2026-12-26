using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Соседи и торговля: два королевства живут своей жизнью, меняются товаром между собой и сами приезжают к герою.
    /// Считает только хозяин мира; гость видит те же запасы, цены и караваны.
    /// </summary>
    public sealed class Realms
    {
        /// <summary>Больше этого караванов сразу не бывает: каждый — это конь, телега и люди на экране.</summary>
        public const int Most = 4, MostHere = 2;
        /// <summary>Уезжают домой за столько до ночи, с.</summary>
        const float LeaveBefore = 80f;
        public const int HirePrice = 30, PartingPrice = 18;

        readonly GameSession _s;
        public readonly List<Realm> All = new List<Realm>();
        public readonly List<Caravan> Caravans = new List<Caravan>();
        /// <summary>Последнее, что случилось в торговле соседей: показывается на рынке.</summary>
        public readonly List<string> News = new List<string>();
        /// <summary>День последнего приезда торговца к герою, день последнего подарка каждого королевства.</summary>
        public int LastVisit, LastBarter;
        public readonly int[] LastGift = new int[RealmDef.All.Length];
        public event Action<Caravan> Arrived, Left;
        int _next = 1;

        public Realms(GameSession s) { _s = s; }

        public void Enter(MapData map)
        {
            if (All.Count > 0) return;
            foreach (var town in map.Towns)
                for (int i = 0; i < RealmDef.All.Length; i++)
                    if (RealmDef.All[i].Key == town.Key) All.Add(new Realm(i, RealmDef.All[i], town));
            All.Sort((a, b) => a.Index.CompareTo(b.Index));
            Unpack();
        }

        public Realm Get(int index) { foreach (var r in All) if (r.Index == index) return r; return null; }
        public Caravan Find(int id) { foreach (var c in Caravans) if (c.Id == id) return c; return null; }
        /// <summary>В чьём городе это место.</summary>
        public Realm At(Vec2 p, float radius = Town.Radius) { foreach (var r in All) if (Vec2.SqrDistance(p, r.Town.Center) < radius * radius) return r; return null; }

        // ---------------------------------------------------------------- время

        internal void Tick(float dt)
        {
            for (int i = Caravans.Count - 1; i >= 0; i--) Tick(Caravans[i], dt);
        }

        internal void Morning(int day)
        {
            if (All.Count == 0) return;
            foreach (var r in All) r.Day();
            Taxes();
            Dispatch(day);
        }

        /// <summary>Жители платят налог в казну: монета в день с каждых трёх.</summary>
        void Taxes()
        {
            if (_s.Vaults == 0) return;
            int tax = (_s.Folk.Settled + 1) / 3;
            if (tax > 0) _s.Bank(tax, "Налоги");
        }

        Building Market { get { Building best = null; foreach (var b in _s.Buildings) if (b.IsAlive && b.Def.Type == BuildingType.Market && (best == null || b.Level > best.Level)) best = b; return best; } }

        void Dispatch(int day)
        {
            var rng = Rng.For(_s.Seed, "trade", day);
            // Дружба без торговли остывает: кого не видно, того забывают.
            foreach (var r in All) r.Standing = MathF.Max(MathF.Min(10f, r.Standing), r.Standing - 1.5f);
            // Соседи торгуют между собой и без героя.
            if (All.Count > 1 && Caravans.Count < Most && day - LastBarter >= 1)
            {
                var from = All[day % All.Count];
                var to = All[(day + 1) % All.Count];
                if (Barter(from, to, rng)) LastBarter = day;
            }
            if (_s.Heart == null || day < 2) return;
            var market = Market;
            int here = 0;
            foreach (var c in Caravans) if (c.To == null) here++;
            foreach (var r in All)
            {
                if (here >= MostHere || Caravans.Count >= Most) break;
                bool gift = r.Standing >= 40f && day - LastGift[r.Index] >= 4;
                bool due = day - LastVisit >= (market != null ? 2 : 4);
                float chance = market != null ? 0.5f + 0.02f * market.Level : 0.2f;
                if (!gift && !due && !rng.Chance(chance)) continue;
                Send(r, gift, rng, market != null ? market.Level : 0, 10f + here * 60f + rng.Range(0f, 25f));
                LastVisit = day;
                if (gift) LastGift[r.Index] = day;
                here++;
            }
        }

        bool Barter(Realm from, Realm to, Rng rng)
        {
            Caravan c = null;
            foreach (var g in from.Def.Goods)
            {
                if (from.Excess(g.Item) < 0.8f || to.Excess(g.Item) >= from.Excess(g.Item) * 0.8f) continue;
                int n = (int)MathF.Min(from.Count(g.Item) * 0.3f, 80f), cost = (int)MathF.Ceiling(n * Trade.Worth(g.Item));
                if (n <= 0 || to.Coins < cost + (c?.Coins ?? 0)) continue;
                c ??= New(from, to);
                from.Put(g.Item, -n);
                c.Put(g.Item, n);
                if (c.Goods.Count >= 4) break;
            }
            if (c == null) return false;
            Start(c, rng.Range(5f, 40f));
            return true;
        }

        Caravan New(Realm from, Realm to) => new Caravan(_next++, from, to);

        void Start(Caravan c, float wait)
        {
            var street = c.From.Town.Street;
            c.Settle(street[2], (street[0] - street[2]).Yaw);
            c.Elevation = c.From.Town.Elevation;
            c.Wait = wait;
            Caravans.Add(c);
        }

        /// <summary>Снарядить караван к герою: часть склада и монеты на закупку.</summary>
        public Caravan Send(Realm r, bool gift, Rng rng, int market, float wait)
        {
            var c = New(r, null);
            c.Gift = gift;
            foreach (var item in r.Def.Export)
            {
                int lot = Trade.Lot(item), have = r.Count(item);
                int n = lot > 1 ? Math.Min(have / 3, lot * rng.RangeInclusive(2, 4 + market / 3)) / lot * lot : have > 0 && rng.Chance(0.7f) ? 1 : 0;
                if (n <= 0) continue;
                r.Put(item, -n);
                c.Put(item, n);
            }
            c.Coins = (int)MathF.Min(r.Coins * 0.3f, 70f + 18f * market + r.Standing);
            r.Coins -= c.Coins;
            Start(c, wait);
            return c;
        }

        void Tick(Caravan c, float dt)
        {
            float was = c.Speed;
            c.Speed = 0f;
            if (c.Stage == CaravanStage.Trading) { Bargain(c, dt); return; }
            bool late = c.To == null && c.Stage == CaravanStage.Going && (_s.Cycle.Phase != DayPhase.Day || _s.Cycle.Evening(LeaveBefore));
            if (late) TurnBack(c);
            if ((c.Wait -= dt) > 0f) return;
            bool seen = _s.NearestHero(c.Position, out var hero, out _) && Vec2.SqrDistance(hero, c.Position) < Caravan.Sight * Caravan.Sight;
            // Уехавшего с глаз долой дальше считать незачем: товар и выручка уже дома.
            if (!seen && c.Stage == CaravanStage.Returning && _s.Heart != null && (c.To != null || Vec2.Distance(c.Position, _s.Heart.Position) > 200f)) { Home(c); return; }
            var goal = Goal(c);
            c.Way ??= new Haul(_s.Folk.Map, _s.Buildings, c.Position, goal);
            float pace = seen ? Num.MoveTowards(was, Caravan.Pace, dt * 1.5f) : Caravan.Unseen;
            var next = c.Way.Go(c.Position, pace * dt);
            float moved = Vec2.Distance(next, c.Position);
            if (moved > 1e-4f)
            {
                float course = (next - c.Position).Yaw;
                c.Yaw = seen ? Angles.MoveTowards(c.Yaw, course, 75f * dt) : course;
                c.Position = next;
                c.Elevation = _s.Grid.Elevation(next);
                c.Speed = moved / dt;
                c.Pull();
            }
            if (!c.Way.Arrived && !c.Way.Stuck) return;
            bool stuck = c.Way.Stuck;
            c.Way = null;
            if (c.Stage == CaravanStage.Returning) { Home(c); return; }
            if (c.To != null) { Deliver(c); return; }
            c.Stage = CaravanStage.Trading;
            c.Wait = 170f;
            c.Deal = 6f;
            LastVisit = _s.Cycle.Day;
            _s.Tell(stuck ? $"Торговец {c.From.Def.From} не проехал к тебе и ждёт у дороги" : $"Торговец {c.From.Def.From} приехал");
            if (c.Gift) Present(c);
            Arrived?.Invoke(c);
        }

        Vec2 Goal(Caravan c)
        {
            if (c.Stage == CaravanStage.Returning) return c.From.Town.Street[2];
            if (c.To != null) return c.To.Town.Street[2];
            var market = Market;
            var center = market ?? _s.Heart;
            if (center == null) return c.From.Town.Street[2];
            if (market != null) return market.Position + Vec2.FromYaw(market.Yaw) * (market.Def.Depth * 0.5f + 3.2f) + Vec2.FromYaw(market.Yaw + 90f) * 1.5f;
            _s.Folk.Map.Lanes.Nearest(center.Position, out float far);
            var road = _s.Folk.Map.Lanes.Nearest(center.Position, out _);
            return center.Position + (far > 14f ? (road - center.Position) * (9f / far) : Vec2.FromYaw(center.Yaw) * 9f);
        }

        void TurnBack(Caravan c)
        {
            c.Stage = CaravanStage.Returning;
            c.Way = null;
            c.Wait = 0f;
            Left?.Invoke(c);
        }

        void Home(Caravan c)
        {
            foreach (var kv in c.Goods) c.From.Put(kv.Key, kv.Value);
            c.From.Coins = MathF.Min(Realm.Rich * 1.5f, c.From.Coins + c.Coins);
            Caravans.Remove(c);
        }

        void Deliver(Caravan c)
        {
            int total = 0;
            var goods = new List<string>();
            foreach (var kv in c.Goods)
            {
                c.To.Put(kv.Key, kv.Value);
                total += (int)MathF.Ceiling(kv.Value * Trade.Worth(kv.Key));
                if (goods.Count < 3) goods.Add(Items.Name(kv.Key).ToLowerInvariant() + " " + kv.Value);
            }
            c.Goods.Clear();
            total = (int)MathF.Min(total, c.To.Coins);
            c.To.Coins -= total;
            c.Coins += total;
            Report($"{c.From.Name} → {c.To.Name}: {string.Join(", ", goods)} за {total}");
            TurnBack(c);
            c.Wait = 25f;
        }

        void Report(string line)
        {
            News.Insert(0, $"День {_s.Cycle.Day}. {line}");
            while (News.Count > 6) News.RemoveAt(News.Count - 1);
        }

        void Present(Caravan c)
        {
            var item = c.From.Index == 0 ? new ItemStack(ItemId.Iron, 15) : new ItemStack(ItemId.Food, 25);
            item = new ItemStack(item.Item, Stores.Stow(_s.Buildings, item.Item, item.Count, c.Trader));
            if (item.Count > 0) _s.Drop(item, c.Trader, c.Elevation);
            _s.Tell($"{c.From.Def.Ruler}: дар другу");
            c.Gift = false;
        }

        // ---------------------------------------------------------------- рынок героя

        /// <summary>Торговец сам обходит рынок: берёт выставленное, пока есть монеты, и платит в казну.</summary>
        void Bargain(Caravan c, float dt)
        {
            bool night = _s.Cycle.Phase != DayPhase.Day || _s.Cycle.Evening(LeaveBefore);
            bool hero = _s.NearestHero(c.Trader, out var at, out _) && Vec2.SqrDistance(at, c.Trader) < 25f;
            if (!hero || night) c.Wait -= dt;
            if (night || c.Wait <= 0f)
            {
                if (c.Earned > 0) _s.Tell($"{c.From.Name}: куплено на {c.Earned} золота");
                c.Earned = 0;
                TurnBack(c);
                return;
            }
            if ((c.Deal -= dt) > 0f) return;
            c.Deal = 5f;
            var market = Market;
            if (market == null || Vec2.Distance(market.Position, c.Position) > 45f) return;
            int best = -1;
            float top = 0f;
            for (int i = 0; i < market.Storage.SlotCount; i++)
            {
                var s = market.Storage[i];
                if (s.IsEmpty || !Trade.Sells(s.Item) || market.Storage.Count(s.Item) < Trade.Lot(s.Item)) continue;
                int bid = c.From.Bid(s.Item);
                if (bid <= 0 || bid > c.Coins) continue;
                // Сначала то, чего дома не хватает.
                float want = 1f / (0.15f + c.From.Excess(s.Item));
                if (want > top) { top = want; best = i; }
            }
            if (best < 0) return;
            var item = market.Storage[best].Item;
            int lot = Trade.Lot(item), price = c.From.Bid(item);
            if (!market.Storage.Remove(item, lot)) return;
            c.Put(item, lot);
            c.Coins -= price;
            c.Earned += price;
            c.From.Standing = MathF.Min(100f, c.From.Standing + price * 0.04f);
            int left = _s.Bank(price, "Рынок: " + c.From.Name);
            if (left > 0) left = market.Storage.Add(ItemId.Gold, left);
            if (left > 0) _s.Drop(new ItemStack(ItemId.Gold, left), c.Trader, c.Elevation);
        }

        // ---------------------------------------------------------------- герой

        /// <summary>С кем герой может торговать, стоя здесь.</summary>
        public Venue Here(Vec2 p)
        {
            foreach (var c in Caravans) if (c.Trading && Vec2.Distance(c.Trader, p) < 6f) return new Venue(null, c);
            var realm = At(p);
            if (realm != null) foreach (var spot in realm.Town.Counters) if (Vec2.Distance(spot, p) < 6f) return new Venue(realm);
            return default;
        }

        public bool Buy(Venue v, ItemId item, out string problem)
        {
            int lot = Trade.Lot(item), price = v.Ask(item);
            problem = !_s.Hero.Alive ? "Герой не может торговать" : v.Count(item) < lot ? "Закончилось" : _s.Purse < price ? $"Нужно золота: {price}" : null;
            if (problem != null) return false;
            _s.Pay(price, "Куплено: " + Items.Name(item).ToLowerInvariant());
            v.Put(item, -lot);
            v.Pay(price);
            if (_s.Owner != null) { _s.Owner.Trade(v, item, true, price); return true; }
            Please(v.Realm, price);
            _s.Receive(new ItemStack(item, lot));
            return true;
        }

        public bool Sell(Venue v, ItemId item, out string problem)
        {
            int lot = Trade.Lot(item), price = v.Bid(item);
            var pool = _s.Wares();
            problem = !_s.Hero.Alive ? "Герой не может торговать" : price <= 0 ? "Это им не нужно" : pool.Count(item) < lot ? "Не хватает на партию: " + lot : v.Coins < price ? "У них кончились монеты" : null;
            if (problem != null) return false;
            pool.Spend(new Cost(new ItemStack(item, lot)));
            v.Put(item, lot);
            v.Pay(-price);
            if (_s.Owner != null) { _s.Owner.Trade(v, item, false, price); return true; }
            Please(v.Realm, price);
            _s.Income(price, "Продано: " + Items.Name(item).ToLowerInvariant());
            return true;
        }

        void Please(Realm r, int price) => r.Standing = MathF.Min(100f, r.Standing + price * 0.05f);

        /// <summary>Сделка гостя: он уже отдал монеты или товар, а запас королевства меняется здесь. false — вернуть ему отданное.</summary>
        internal bool TradeFor(Venue v, ItemId item, bool buy, int price)
        {
            int lot = Trade.Lot(item);
            if (!v.Exists || !Trade.Sells(item)) return false;
            // Цена могла чуть измениться, пока письмо шло: верим той, что видел гость, если она не выдумана.
            if (buy) { if (v.Count(item) < lot || price < v.Ask(item) * 0.7f) return false; }
            else if (v.Coins < price || price > MathF.Max(1f, v.Bid(item) * 1.4f + 1f)) return false;
            v.Put(item, buy ? -lot : lot);
            v.Pay(buy ? price : -price);
            Please(v.Realm, price);
            // Гость уже заплатил, и казна изменилась до этого письма: осталось записать за что.
            if (buy) _s.Audit("Куплено: " + Items.Name(item).ToLowerInvariant());
            return true;
        }

        // ---------------------------------------------------------------- переселенцы

        public string HireProblem(Realm r)
        {
            if (r.Settlers < 1f) return "Пока никто не хочет ехать: загляни через день";
            if (_s.Heart == null || _s.Folk.Count >= _s.Folk.Beds) return "Дома негде жить: построй хижину";
            if (Wagon(r) == null) return "Подгони повозку для людей: в ней нужно свободное место";
            return _s.Purse < HirePrice ? $"Нужно золота: {HirePrice}" : null;
        }

        Cart Wagon(Realm r) { foreach (var c in _s.Carts.All) if (c.Def.Seats > 0 && r.Town.Contains(c.Position, 30f) && _s.Carts.FreeBench(c) >= 0) return c; return null; }

        /// <summary>Позвать семью к себе: человек садится в повозку, и её надо довезти домой.</summary>
        public bool Hire(Realm r, out string problem)
        {
            problem = HireProblem(r);
            if (problem != null) return false;
            _s.Pay(HirePrice, "Переселенец");
            if (_s.Owner != null) { _s.Owner.Hire(r); return true; }
            return HireFor(r);
        }

        /// <summary>Посадить переселенца в повозку у города. Плата уже взята.</summary>
        internal bool HireFor(Realm r)
        {
            var wagon = Wagon(r);
            if (wagon == null || r.Settlers < 1f || _s.Folk.Count >= _s.Folk.Beds) return false;
            var v = _s.Folk.Newcomer();
            if (v == null) return false;
            r.Settlers -= 1f;
            v.Position = wagon.Position;
            v.Elevation = wagon.Elevation;
            _s.Carts.Sit(v, wagon);
            _s.Tell($"{v.Name} в повозке. Отвези домой");
            return true;
        }

        /// <summary>Люди героя остались жить здесь.</summary>
        internal void Welcome(Realm r, int people)
        {
            r.Standing = MathF.Min(100f, r.Standing + 3f * people);
            r.Coins += 40f * people;
            _s.Income(PartingPrice * people, "Переселение: " + r.Name);
            _s.Tell($"{r.Name} принял людей: {people}");
        }

        // ---------------------------------------------------------------- сохранение

        /// <summary>Записи о королевствах из сохранения ждут карту: города строятся по ней.</summary>
        internal readonly List<Action> Packed = new List<Action>();
        internal object Sealed;
        void Unpack() { foreach (var a in Packed) a(); Packed.Clear(); Sealed = null; }

        internal int NextId => _next;
        internal void RestoreNext(int next) => _next = Math.Max(1, next);
        internal void Restore(Caravan c) { Caravans.Add(c); _next = Math.Max(_next, c.Id + 1); }
        internal void Lose(Caravan c) => Caravans.Remove(c);
        internal void MirrorStage(Caravan c, CaravanStage stage)
        {
            if (c.Stage == stage) return;
            c.Stage = stage;
            if (stage == CaravanStage.Trading) Arrived?.Invoke(c);
            else if (stage == CaravanStage.Returning) Left?.Invoke(c);
        }
        internal int Wagons => Caravans.Count;
    }
}
