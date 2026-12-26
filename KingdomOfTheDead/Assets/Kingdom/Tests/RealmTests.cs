using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Соседние королевства, торговля, казна, караваны и телеги.</summary>
    public class RealmTests
    {
        const float Dt = 0.05f;

        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        static HeadlessGame Fresh(int seed = 5, float day = 600f, bool heart = true)
        {
            var g = new HeadlessGame(TestMap.Fresh(), seed, new GameConfig { DayLength = day, Refugees = false }) { Bot = null };
            g.S.Folk.Enter(g.Map);
            if (!heart) return g;
            var camp = g.Map.Camps[0].Position;
            g.Heart(camp);
            Put(g, camp + new Vec2(5f, 0f));
            return g;
        }

        static void Put(HeadlessGame g, Vec2 at) { g.S.Hero.Position = at; g.S.Hero.Elevation = g.Map.Grid.Elevation(at); }
        static void Run(HeadlessGame g, float time, Action each = null) { for (float t = 0f; t < time; t += Dt) { each?.Invoke(); g.Step(Dt); } }

        static int _id = 700;
        static Building Raise(HeadlessGame g, BuildingType type, Vec2 at, float yaw = 0f, int level = 1)
        {
            var b = new Building(_id++, BuildingDef.Get(type), at, g.Map.Grid.Elevation(at), yaw, level);
            g.S.RestoreBuilding(b);
            return b;
        }

        static Cart Wagon(HeadlessGame g, CartKind kind, Vec2 at, float yaw = 0f)
        {
            var c = new Cart(_id++, CartDef.Get(kind), at, g.Map.Grid.Elevation(at), yaw);
            g.S.Carts.Admit(c);
            return c;
        }

        // ---------------------------------------------------------------- города

        [Test]
        public void AudienceReadsActualProgressWithoutGrantingOrSpending()
        {
            var g = Fresh(heart: false);
            var n = g.S.Realms.All[0];
            var south = g.S.Realms.All[1];
            var coins = n.Coins; int purse = g.S.Purse, visits = g.S.ResearchMask;
            for (int k = 0; k < 100; k++) { AudienceAdvice.Supply(n); AudienceAdvice.Clue(g.S, n); }
            Assert.AreEqual(visits, g.S.ResearchMask); Assert.AreEqual(coins, n.Coins); Assert.AreEqual(purse, g.S.Purse);
            Assert.That(AudienceAdvice.Clue(g.S, n), Does.Contain("застава"));
            g.S.RestoreResearch(1); Assert.That(AudienceAdvice.Clue(g.S, n), Does.Contain("кузнец"));
            Assert.That(AudienceAdvice.Clue(g.S, south), Does.Contain("травник"));
            g.S.RestoreResearch(ResearchDef.AllMask); Assert.That(AudienceAdvice.Clue(g.S, n), Does.Contain("уже знаешь"));
            n.Coins = 0; Assert.That(AudienceAdvice.Supply(n), Does.Contain("нет"));
        }

        [Test]
        public void ThroneRequiresSightAndOffersAudienceNotTrade()
        {
            var g = Fresh(heart: false);
            var use = new Interactor(g.Map);
            foreach (var r in g.S.Realms.All)
            {
                var t = r.Town;
                Put(g, t.Throne + new Vec2(0f, 1.5f));
                g.S.Hero.Elevation = t.Elevation + Town.KeepFloor;
                var visible = use.Find(g.S, (p, y) => true);
                Assert.AreEqual(InteractionKind.Audience, visible.Kind, r.Name);
                Assert.AreSame(r, visible.Venue.Realm);
                Assert.AreNotEqual(InteractionKind.Audience, use.Find(g.S, (p, y) => false).Kind);
                Put(g, t.Counters[0]);
                Assert.AreEqual(InteractionKind.Trade, use.Find(g.S).Kind);
            }
        }

        [Test]
        public void TownsAreWalledAndTheStreetsAreFree()
        {
            var g = Fresh(heart: false);
            Assert.AreEqual(2, g.S.Realms.All.Count);
            foreach (var r in g.S.Realms.All)
            {
                var t = r.Town;
                var solid = t.Pieces.SelectMany(p => p.Solid.Select(b => (p.Model, p.Id, Box: b))).ToList();
                for (int i = 0; i < solid.Count; i++)
                    for (int k = i + 1; k < solid.Count; k++)
                    {
                        string a = solid[i].Model, b = solid[k].Model;
                        // Части одной составной модели двора могут стыковаться или пересекаться.
                        if (solid[i].Id != null && solid[i].Id == solid[k].Id) continue;
                        // Стена входит в башню и в надвратную, стены замка сходятся в углах.
                        if (a == b && (a == "Keep" || a == "Wall" || a == "Gatehouse") || a == "Wall" && (b == "Tower" || b == "Gatehouse") || b == "Wall" && (a == "Tower" || a == "Gatehouse")) continue;
                        Assert.IsFalse(solid[i].Box.Grow(-0.05f).Overlaps(solid[k].Box), $"{r.Name}: {a} {solid[i].Box.Center} и {b} {solid[k].Box.Center}");
                    }
                foreach (var p in t.Pieces) Assert.That(MathF.Abs(g.Map.Grid.Elevation(p.At) - t.Elevation), Is.LessThan(0.6f), $"{r.Name}: {p.Model} на ровном месте");
                // От дороги через ворота по улице к площади, в замок и к каждому прилавку проходит человек, а по улице — телега.
                for (float v = -80f; v <= 10f; v += 0.5f)
                {
                    var p = t.Center + (t.Square - t.Center).Normalized * -(v + 4f) * (v < -4f ? 1f : -1f);
                    Assert.IsFalse(t.Solid(p, 1.1f) && Vec2.Distance(p, t.Gate) < 90f && v < 0f, $"{r.Name}: улица закрыта в {v}");
                }
                var nav = new GridNav(t.Center, 90f, 0.5f, p => !t.Solid(p, 0.35f));
                foreach (var goal in t.Counters.Concat(new[] { t.Throne }).Concat(t.People.Select(x => x.At(0, out _, out _))))
                {
                    Assert.IsNotNull(nav.Find(t.Gate + (t.Gate - t.Center).Normalized * 10f, goal, out bool complete, 1f));
                    Assert.IsTrue(complete, $"{r.Name}: нет прохода к {goal - t.Center}");
                }
                // Мимо ворот внутрь не войти.
                var side = t.Center + Vec2.FromYaw(t.GateYaw + 90f) * 75f;
                nav = new GridNav(t.Center, 90f, 0.5f, p => !t.Solid(p, 0.35f) && Vec2.Distance(p, t.Gate) > 9f && Vec2.Distance(p, t.Center - (t.Gate - t.Center)) > 9f);
                nav.Find(side, t.Center, out bool through, 1f);
                Assert.IsFalse(through, r.Name + ": в стене дыра");
                // Гуляющие не заходят в дома.
                foreach (var x in t.People)
                    for (double time = 0; time < 200; time += 0.7)
                        Assert.IsFalse(t.Solid(x.At(time, out _, out _), 0.25f), $"{r.Name}: {x.Role} {x.Number} в стене на {time:0} с");
                foreach (var b in new[] { BuildingType.Hut, BuildingType.Palisade }) Assert.IsFalse(g.S.CheckPlan(BuildingDef.Get(b), t.Square, 0f, g.Map).Ok);
            }
        }

        [Test]
        public void RoadsLeadFromBothTownsToEveryCorner()
        {
            var map = TestMap.Fresh();
            foreach (var t in map.Towns)
            {
                foreach (var o in map.Towns) if (o != t) Assert.IsNotNull(map.Lanes.Route(t.Gate, o.Gate), "между городами");
                var west = map.Lanes.Route(t.Gate, new Vec2(-151f, 22f));
                Assert.IsNotNull(west);
                Assert.That(Vec2.Distance(west[0], t.Gate), Is.LessThan(3f));
                float length = 0f, step = 0f;
                for (int i = 1; i < west.Count; i++) { float d = Vec2.Distance(west[i - 1], west[i]); length += d; step = MathF.Max(step, d); }
                TestContext.WriteLine($"{t.Key}: до старого острова {length:0} м, шаг до {step:0.0}");
                Assert.That(step, Is.LessThan(60f));
                Assert.That(length, Is.LessThan(5200f));
            }
        }

        [Test]
        public void CountersHideStockBelowOneLotAndUseTheActualFactionUsual()
        {
            var g = Fresh(heart: false);
            foreach (var r in g.S.Realms.All)
            foreach (var item in r.Def.Key == "Gold" ? new[] { ItemId.Food, ItemId.Cloth } : new[] { ItemId.Iron, ItemId.Stone })
            {
                var unsynced = new Realm(r.Index, r.Def, r.Town);
                Assert.IsFalse(unsynced.HasConfirmedDisplayCount(item, true));
                Assert.IsTrue(unsynced.HasConfirmedDisplayCount(item, false));
                unsynced.Restore(item, 0); Assert.IsTrue(unsynced.HasConfirmedDisplayCount(item, true));
                int lot = Trade.Lot(item), half = (int)r.Def.Goods.First(x => x.Item == item).Usual / 2;
                foreach (var t in new[] { (0,0), (lot-1,0), (lot,1), (half-1,1), (half,2), (half+1,2) }) {
                    r.Restore(item, t.Item1);
                    for (int i = 0; i < 100; i++) Assert.AreEqual(t.Item2, r.DisplayStock(item));
                    Assert.AreEqual(t.Item1, r.Count(item));
                }
            }
        }

        [Test] public void CastleWatchNeverLeaksUnannouncedRaidsAndFallsAfterTheLastEnemy()
        {
            var fresh = Fresh(heart:false);
            fresh.S.Raids.Summon(2); Assert.AreEqual(HeartWatchState.NoHeart, HeartWatch.Read(fresh.S));
            var g = Fresh(); var s = g.S;
            s.Raids.Summon(2); s.Cycle.Restore(DayPhase.Day, 1, 15);
            Assert.IsTrue(s.Raids.Tonight,"Hidden to the player."); Assert.AreEqual(HeartWatchState.NoWord, HeartWatch.Read(s));
            Raise(g, BuildingType.SignalPost, s.Heart.Position + new Vec2(12,0));
            Assert.AreEqual(HeartWatchState.Warned, HeartWatch.Read(s));
            var dusk = Fresh(); dusk.S.Raids.Summon(2); dusk.S.Cycle.Restore(DayPhase.Day,1,599);
            Assert.AreEqual(HeartWatchState.Warned, HeartWatch.Read(dusk.S));
            s.Cycle.Restore(DayPhase.Night,1,0); s.Wave.Begin(2,s.Seed);
            Assert.AreEqual(HeartWatchState.UnderAttack, HeartWatch.Read(s));
            s.Wave.Restore(s.Wave.Raid, s.Seed, s.Wave.Total, s.Wave.Total, s.Wave.Total);
            Assert.IsTrue(s.Wave.Cleared); Assert.AreEqual(HeartWatchState.NoWord,HeartWatch.Read(s));
            s.Cycle.Restore(DayPhase.Aftermath,1,0);s.Wave.End();Assert.AreEqual(HeartWatchState.NoWord,HeartWatch.Read(s));
            Assert.AreNotEqual(HeartWatch.Message(HeartWatchState.NoWord),HeartWatch.Message(HeartWatchState.Warned));
        }
        [Test]
        public void ExistingMarketWorkersWalkContinuouslyAndFitThroughBothRealTowns()
        {
            var g=Fresh(heart:false);
            foreach(var r in g.S.Realms.All){
                var t=r.Town;int n=t.People.Count;var host=new MarketWorkShift(t);var lateGuest=new MarketWorkShift(t);
                Assert.IsTrue(t.People.Contains(host.Worker));Assert.AreEqual(ResidentRole.Folk,host.Worker.Role);
                var start=host.At(3,DayPhase.Day,0,600);var was=start;var acts=new HashSet<MarketWorkAct>();
                for(int i=1;i<=6000;i++){
                    var p=host.At(3,DayPhase.Day,i*.1f,600);acts.Add(p.Act);
                    Assert.That(Vec2.Distance(was.At,p.At),Is.LessThanOrEqualTo(.123f),t.Key+" teleport "+i);
                    if(i%3==0) Assert.IsFalse(t.Solid(p.At,.33f),t.Key+" collider at "+p.At);
                    if(i%77==0){var other=lateGuest.At(3,DayPhase.Day,i*.1f,600);Assert.AreEqual(p.At,other.At);Assert.AreEqual(p.Act,other.Act);}
                    was=p;
                }
                Assert.AreEqual(5,acts.Count);Assert.AreEqual(start.At,was.At);
                foreach(var phase in new[]{DayPhase.Night,DayPhase.Aftermath,DayPhase.Dawn})
                    Assert.AreEqual(start.At,host.At(3,phase,0f,600).At);
                Assert.AreEqual(n,t.People.Count);Assert.IsFalse(start.Holding);
            }
        }
        // ---------------------------------------------------------------- цены

        [Test]
        public void PricesFollowStockAndNeverPrintMoney()
        {
            var g = Fresh(heart: false);
            foreach (var r in g.S.Realms.All)
            {
                foreach (var item in Items.All)
                {
                    if (!Trade.Sells(item)) continue;
                    foreach (float standing in new[] { 0f, 50f, 100f })
                    {
                        r.Standing = standing;
                        int ask = r.Ask(item), bid = r.Bid(item);
                        Assert.That(bid, Is.LessThan(ask), $"{r.Name}: {item}");
                        // Купил партию и тут же продал: запас сдвинул цену, но в плюсе остаться нельзя.
                        int lot = Trade.Lot(item);
                        if (r.Count(item) < lot) continue;
                        r.Put(item, -lot);
                        Assert.That(r.Bid(item), Is.LessThanOrEqualTo(ask), $"{r.Name}: {item} крутит деньги");
                        r.Put(item, lot);
                    }
                }
                r.Standing = 10f;
            }
            Realm north = g.S.Realms.Get(0), gold = g.S.Realms.Get(1);
            Assert.That(gold.Ask(ItemId.Iron), Is.GreaterThan(north.Ask(ItemId.Iron)), "железо дешевле там, где его делают");
            Assert.That(north.Ask(ItemId.Food), Is.GreaterThan(gold.Ask(ItemId.Food)));
            Assert.AreEqual(0, north.Count(ItemId.HealPotion));
            Assert.AreEqual(0, gold.Count(ItemId.SteelSword), "у каждого свой товар");
            int before = north.Ask(ItemId.Iron);
            north.Put(ItemId.Iron, -200);
            Assert.That(north.Ask(ItemId.Iron), Is.GreaterThan(before), "раскупили — подорожало");
        }

        [Test]
        public void RealmsLiveAndTradeWithoutTheHero()
        {
            var g = Fresh(heart: false);
            g.S.StartPosition = g.S.Hero.Position;
            var seen = new HashSet<int>();
            int day = g.S.Cycle.Day;
            for (int d = 0; d < 12; d++)
            {
                g.S.Realms.Morning(day + d);
                for (float t = 0f; t < 400f; t += 0.25f) { g.S.Realms.Tick(0.25f); foreach (var c in g.S.Realms.Caravans) seen.Add(c.Id); }
            }
            Assert.That(seen.Count, Is.GreaterThanOrEqualTo(8), "караваны ходят каждый день");
            Assert.That(g.S.Realms.News.Count, Is.GreaterThan(3));
            Assert.That(g.S.Realms.Caravans.Count, Is.LessThanOrEqualTo(Realms.Most));
            foreach (var line in g.S.Realms.News) TestContext.WriteLine(line);
            foreach (var r in g.S.Realms.All)
            {
                TestContext.WriteLine($"{r.Name}: монет {r.Coins:0}, " + string.Join(", ", r.Stock.Select(x => $"{x.Key} {x.Value:0}")));
                Assert.That(r.Coins, Is.InRange(200f, Realm.Rich * 1.6f));
                foreach (var good in r.Def.Goods) Assert.That(r.Count(good.Item), Is.LessThan(good.Usual * 2.6f + 90f), r.Name + ": " + good.Item);
                // Чего сам не делает, то привозит сосед: ни один нужный товар не кончился навсегда.
                Assert.That(r.Def.Goods.Count(x => r.Count(x.Item) == 0), Is.LessThan(5), r.Name);
            }
        }

        [Test]
        public void FriendshipFadesWithoutTrade()
        {
            var g = Fresh(heart: false);
            var r = g.S.Realms.All[0];
            r.Standing = 45f;
            int day = g.S.Cycle.Day, price = r.Ask(r.Def.Goods[0].Item);
            for (int d = 0; d < 5; d++) g.S.Realms.Morning(day + d);
            Assert.That(r.Standing, Is.LessThan(40f), "подарков больше не шлют");
            for (int d = 5; d < 40; d++) g.S.Realms.Morning(day + d);
            Assert.AreEqual(10f, r.Standing, 0.01f, "ниже обычного соседства не падает");
            Assert.AreEqual("сосед", r.Mood);
            r.Standing = 4f;
            g.S.Realms.Morning(day + 40);
            Assert.AreEqual(4f, r.Standing, 0.01f, "и сама не растёт");
            Assert.Greater(price, 0);
        }

        // ---------------------------------------------------------------- казна

        [Test]
        public void LedgerMatchesTheTreasuryToTheCoin()
        {
            var g = Fresh();
            var s = g.S;
            var home = s.Heart.Position;
            var vault = Raise(g, BuildingType.Treasury, home + new Vec2(-14f, 0f));
            Run(g, 1.2f);
            s.Bag.Add(ItemId.Gold, 100);
            Assert.AreEqual(80, s.Deposit(80));
            Run(g, 1.2f);
            Assert.AreEqual(80, s.Vault);
            Assert.AreEqual(100, s.Purse, "в кошельке и своё, и казённое");
            var north = s.Realms.Get(0);
            Put(g, north.Town.Counters[0]);
            Assert.IsTrue(s.Realms.Here(s.Hero.Position).Exists);
            var venue = s.Realms.Here(s.Hero.Position);
            int price = venue.Ask(ItemId.Iron), purse = s.Purse, stock = north.Count(ItemId.Iron);
            Assert.IsTrue(s.Realms.Buy(venue, ItemId.Iron, out string why), why);
            Assert.AreEqual(purse - price, s.Purse);
            Assert.AreEqual(10, s.Bag.Count(ItemId.Iron));
            Assert.AreEqual(stock - 10, north.Count(ItemId.Iron));
            s.Bag.Add(ItemId.Food, 20);
            int bid = venue.Bid(ItemId.Food);
            Assert.IsTrue(s.Realms.Sell(venue, ItemId.Food, out why), why);
            Assert.AreEqual(10, s.Bag.Count(ItemId.Food));
            Assert.AreEqual(purse - price + bid, s.Purse);
            Assert.AreEqual(30, s.Deposit(-30) * -1);
            Run(g, 1.2f);
            foreach (var e in s.Book.Entries) TestContext.WriteLine($"{e.Day} {e.Amount} {e.Reason}");
            Assert.AreEqual(s.Vault, s.Book.Entries.Sum(e => e.Amount), "книга сходится");
            Assert.IsTrue(s.Book.Entries.Any(e => e.Reason.StartsWith("Куплено")) && s.Book.Entries.Any(e => e.Reason.StartsWith("Продано")));
            // Казна платит и за стройку.
            Assert.IsTrue(s.Resources().Count(ItemId.Gold) == s.Purse);
            // Денег нет — сделки нет, и ничего не списалось.
            s.Deposit(-1000); s.Bag.Remove(ItemId.Gold, s.Bag.Count(ItemId.Gold));
            Assert.IsFalse(s.Realms.Buy(venue, ItemId.Iron, out why));
            Assert.AreEqual(10, s.Bag.Count(ItemId.Iron));
        }

        [Test]
        public void MissingMaterialsAreBoughtForGoldWhenThereIsAMarket()
        {
            var g = Fresh();
            var s = g.S;
            var hut = Raise(g, BuildingType.Hut, s.Heart.Position + new Vec2(12f, 0f));
            Put(g, hut.Position + new Vec2(0f, -5f));
            int price = s.Shortfall(hut);
            Assert.That(price, Is.InRange(5, 80));
            s.Bag.Add(ItemId.Gold, 100);
            Assert.IsFalse(s.BuyMissing(hut, out string why));
            Assert.AreEqual("Нужен рынок", why);
            Raise(g, BuildingType.Market, s.Heart.Position + new Vec2(-13f, 0f));
            Assert.IsTrue(s.BuyMissing(hut, out why), why);
            Assert.AreEqual(100 - price, s.Purse);
            Assert.AreEqual(0, s.Shortfall(hut));
            Assert.IsTrue(s.Upgrade(hut, out why), why);
        }

        // ---------------------------------------------------------------- караваны

        [Test]
        public void TraderComesBuysAtTheMarketPaysAndLeavesBeforeNight()
        {
            var g = Fresh(day: 720f);
            var s = g.S;
            var market = Raise(g, BuildingType.Market, s.Heart.Position + new Vec2(0f, 14f), 180f);
            var vault = Raise(g, BuildingType.Treasury, s.Heart.Position + new Vec2(-14f, 0f));
            market.Storage.Add(ItemId.Food, 40);
            market.Storage.Add(ItemId.Cloth, 20);
            var c = s.Realms.Send(s.Realms.Get(0), false, Rng.For(1, "t", 1), 1, 1f);
            int coins = c.Coins, food = market.Storage.Count(ItemId.Food);
            Caravan came = null, left = null;
            float when = 0f, gone = 0f, clock = 0f, jump = 0f;
            s.Realms.Arrived += x => { came = x; when = clock; };
            s.Realms.Left += x => { left = x; gone = clock; };
            var was = c.Position;
            Run(g, 640f, () =>
            {
                clock += Dt;
                if (s.Realms.Caravans.Contains(c)) jump = MathF.Max(jump, Vec2.Distance(was, c.Position));
                was = c.Position;
                if (c.Trading && when == 0f) when = clock;
            });
            TestContext.WriteLine($"приехал на {when:0} с, уехал на {gone:0} с, казна {s.Vault}, в книге: " + string.Join("; ", s.Book.Entries.Select(e => e.Amount + " " + e.Reason)));
            Assert.AreSame(c, came);
            Assert.AreSame(c, left);
            Assert.That(jump, Is.LessThan(0.7f), "едет, а не скачет");
            Assert.That(market.Storage.Count(ItemId.Food), Is.LessThan(food));
            Assert.That(s.Vault, Is.GreaterThan(0));
            Assert.That(s.Vault, Is.LessThanOrEqualTo(coins));
            Assert.AreEqual(s.Vault, s.Book.Entries.Sum(e => e.Amount));
            Assert.That(s.Cycle.Phase, Is.EqualTo(DayPhase.Day));
            Assert.That(c.Stage, Is.EqualTo(CaravanStage.Returning));
        }

        [Test]
        public void CaravanStandsOnTheRoadAndTheHeroTradesWithIt()
        {
            var g = Fresh(day: 720f);
            var s = g.S;
            var c = s.Realms.Send(s.Realms.Get(1), false, Rng.For(1, "t", 1), 1, 1f);
            for (int i = 0; i < 9000 && !c.Trading; i++) g.Step(Dt);
            Assert.IsTrue(c.Trading);
            Assert.That(Vec2.Distance(c.Position, s.Heart.Position), Is.InRange(5f, 40f));
            Put(g, c.Trader + new Vec2(0.8f, 0f));
            var hit = new Interactor(g.Map).Find(s);
            Assert.AreEqual(InteractionKind.Trade, hit.Kind);
            Assert.AreSame(c, hit.Venue.Caravan);
            var item = c.Goods.Keys.First();
            s.Bag.Add(ItemId.Gold, 100);
            int have = c.Count(item);
            Assert.IsTrue(s.Realms.Buy(hit.Venue, item, out string why), why);
            Assert.AreEqual(have - Trade.Lot(item), c.Count(item));
            // Пока герой торгует, торговец не уезжает.
            float wait = c.Wait;
            Run(g, 5f);
            Assert.AreEqual(wait, c.Wait, 0.01f);
        }

        // ---------------------------------------------------------------- телеги

        [Test]
        public void CartIsMadeHitchedLoadedAndFollowsTheHorse()
        {
            var g = Fresh();
            var s = g.S;
            var yard = Raise(g, BuildingType.CartYard, s.Heart.Position + new Vec2(16f, 0f), 90f);
            Assert.IsFalse(s.Carts.Make(CartDef.All[0], yard, out string why));
            Assert.That(why, Does.StartWith("Не хватает"));
            foreach (var p in CartDef.All[0].Cost.Parts) s.Bag.Add(p.Item, p.Count);
            Assert.IsTrue(s.Carts.Make(CartDef.All[0], yard, out why), why);
            Assert.AreEqual(0, s.Bag.Count(ItemId.Wood));
            var c = s.Carts.All.Single();
            Assert.IsFalse(s.Carts.Make(CartDef.All[0], yard, out why));

            Assert.AreEqual(0, c.Load(ItemId.Wood, 100));
            Assert.AreEqual(200f, c.Weight, 0.01f);
            Assert.AreEqual(34, c.Load(ItemId.Stone, 100), "400 кг и не больше");
            Assert.AreEqual(ItemId.Wood, c.Bulk);

            var h = s.Steed;
            h.Restore(c.Position + new Vec2(3f, 0f), c.Elevation, 0f, true, false, SteedErrand.Graze);
            Put(g, h.Position);
            Assert.IsTrue(h.Mount());
            Assert.AreEqual(InteractionKind.Hitch, new Interactor(g.Map).Find(s).Kind);
            Assert.IsTrue(s.Carts.Hitch(h, s.Carts.Free(h)));
            Assert.That(s.Carts.Pace(h), Is.InRange(3.4f, 6.6f));
            float worst = 0f, fold = 0f;
            var rng = Rng.For(3, "ride", 1);
            float course = 0f;
            for (float t = 0f; t < 60f; t += Dt)
            {
                if ((int)(t / 4f) != (int)((t - Dt) / 4f)) course = rng.Range(0f, 360f);
                SteedMotion.Ride(ref h.Speed, ref h.Yaw, 1f, true, course, Dt, true);
                h.Speed = MathF.Min(h.Speed, h.Held());
                var to = h.Position + Vec2.FromYaw(h.Yaw) * (h.Speed * Dt);
                if (Vec2.Distance(to, s.Heart.Position) < 45f && Trail.Passable(g.Map, to)) h.Carry(to, g.Map.Grid.Elevation(to));
                g.Step(Dt);
                worst = MathF.Max(worst, MathF.Abs(Vec2.Distance(c.Position, h.Position) - c.Def.Reach));
                fold = MathF.Max(fold, MathF.Abs(Angles.Delta(h.Yaw, c.Yaw)));
            }
            TestContext.WriteLine($"сцепка {worst:0.000} м, излом {fold:0}°, колёса прошли {c.Rolled:0} м");
            Assert.That(worst, Is.LessThan(0.3f));
            Assert.That(fold, Is.LessThan(101f));
            Assert.That(c.Rolled, Is.GreaterThan(60f));

            // Слез — конь с телегой стоят на месте.
            h.Dismount();
            var at = h.Position;
            for (float t = 0f; t < 30f; t += Dt) { h.Tick(Dt, false, false); g.Step(Dt); }
            Assert.That(Vec2.Distance(at, h.Position), Is.LessThan(0.01f));
            Assert.IsTrue(h.Mount());
            s.Carts.Unhitch(h);
            Assert.AreEqual(float.MaxValue, s.Carts.Pace(h));

            // Перегруз по силам коня: идёт шагом, но идёт.
            var big = Wagon(g, CartKind.Large, h.Position + new Vec2(0f, -3f));
            big.Load(ItemId.Stone, 330);
            Assert.That(big.Weight, Is.InRange(985f, 1000f));
            Assert.IsTrue(s.Carts.Hitch(h, big));
            Assert.That(s.Carts.Pace(h), Is.InRange(1f, 1.5f));
            s.Carts.Unhitch(h);
            int stones = big.Cargo.Count(ItemId.Stone);
            Assert.IsTrue(s.Carts.Scrap(big, out why), why);
            Assert.AreEqual(stones, s.Piles.Sum(p => p.Items.Where(i => i.Item == ItemId.Stone).Sum(i => i.Count)), "груз не пропал");
        }

        [Test]
        public void BoughtGoodsGoToTheCartNearby()
        {
            var g = Fresh();
            var s = g.S;
            var gold = s.Realms.Get(1);
            Put(g, gold.Town.Counters[0]);
            var c = Wagon(g, CartKind.Large, gold.Town.Square + Vec2.FromYaw(gold.Town.GateYaw) * 14f);
            s.Bag.Add(ItemId.Stone, 1250);
            Assert.AreEqual(0, s.Bag.SpaceFor(ItemId.Wood), "сумка полна");
            s.Bag.Remove(ItemId.Stone, 50); s.Bag.Add(ItemId.Gold, 100);
            var venue = s.Realms.Here(s.Hero.Position);
            Assert.IsTrue(s.Realms.Buy(venue, ItemId.Wood, out string why), why);
            Assert.AreEqual(20, c.Cargo.Count(ItemId.Wood));
            // И продают тоже из телеги.
            c.Load(ItemId.Iron, 10);
            Assert.IsTrue(s.Realms.Sell(venue, ItemId.Iron, out why), why);
            Assert.AreEqual(0, c.Cargo.Count(ItemId.Iron));
        }

        // ---------------------------------------------------------------- люди

        [Test]
        public void SettlersRideHomeAndVillagersMoveToAnotherKingdom()
        {
            var g = Fresh(day: 900f);
            var s = g.S;
            var north = s.Realms.Get(0);
            Raise(g, BuildingType.Hut, s.Heart.Position + new Vec2(12f, 0f));
            s.Bag.Add(ItemId.Gold, 100);
            Put(g, north.Town.Throne + new Vec2(0f, -1.5f));
            Assert.IsFalse(s.Realms.Hire(north, out string why));
            Assert.That(why, Does.Contain("повозку"));
            var c = Wagon(g, CartKind.People, north.Town.Square);
            Assert.IsTrue(s.Realms.Hire(north, out why), why);
            Assert.IsTrue(s.Realms.Hire(north, out why), why);
            Assert.AreEqual(100 - 2 * Realms.HirePrice, s.Purse);
            Assert.AreEqual(2, s.Carts.Aboard(c));
            Assert.AreEqual(2, s.Folk.Count);
            Assert.AreEqual(0, s.Folk.Settled);
            var rider = s.Folk.People.First(v => v.Riding);
            // Телегу привезли домой.
            c.Position = s.Heart.Position + new Vec2(0f, -22f);
            Run(g, 0.5f);
            Assert.That(Vec2.Distance(rider.Position, c.Position), Is.LessThan(2f), "сидит в повозке");
            Assert.IsFalse(rider.Exposed);
            Assert.IsTrue(s.Carts.Alight(c, out why), why);
            Assert.AreEqual(0, s.Carts.Aboard(c));
            Run(g, 60f);
            Assert.AreEqual(2, s.Folk.Settled);

            // Своего можно отвезти к соседям: он садится сам, а там его принимают.
            Assert.IsTrue(s.Carts.Board(rider, c, out why), why);
            Run(g, 40f);
            Assert.IsTrue(rider.Riding, rider.Status);
            c.Position = north.Town.Square;
            Run(g, 0.2f);
            float standing = north.Standing;
            int purse = s.Purse;
            Put(g, north.Town.Square + new Vec2(3f, 0f));
            Assert.IsTrue(s.Carts.Alight(c, out why), why);
            Assert.AreEqual(VillagerStage.Gone, rider.Stage);
            Assert.AreEqual(1, s.Folk.Count);
            Assert.AreEqual(purse + Realms.PartingPrice, s.Purse);
            Assert.That(north.Standing, Is.GreaterThan(standing));
            Run(g, 1f);
        }

        // ---------------------------------------------------------------- сохранение

        [Test]
        public void EverythingSurvivesSaving()
        {
            var g = Fresh(day: 720f);
            var s = g.S;
            Raise(g, BuildingType.Hut, s.Heart.Position + new Vec2(12f, 0f));
            var vault = Raise(g, BuildingType.Treasury, s.Heart.Position + new Vec2(-14f, 0f));
            s.Bag.Add(ItemId.Gold, 90);
            var gold = s.Realms.Get(1);
            var people = Wagon(g, CartKind.People, gold.Town.Square);
            Assert.IsTrue(s.Realms.Hire(gold, out string why), why);
            var c = Wagon(g, CartKind.Large, s.Heart.Position + new Vec2(0f, -14f), 40f);
            c.Load(ItemId.Iron, 25);
            var h = s.Stud.All[2];
            h.Restore(c.Position + new Vec2(3f, 0f), c.Elevation, 10f, true, false, SteedErrand.Graze);
            Assert.IsTrue(s.Carts.Hitch(h, c));
            s.Deposit(40);
            var trader = s.Realms.Send(s.Realms.Get(0), true, Rng.For(1, "t", 1), 1, 1f);
            s.Realms.Morning(3);
            Run(g, 20f);
            string text = SaveCodec.Encode(s);
            var r = SaveCodec.Decode(text, s.Config, g.Map.Grid);
            r.Folk.Enter(g.Map);
            Assert.AreEqual(2, r.Carts.All.Count);
            var again = r.Carts.Get(c.Id);
            Assert.AreEqual(25, again.Cargo.Count(ItemId.Iron));
            Assert.AreSame(r.Stud.All[2], again.Horse);
            Assert.AreEqual(1, r.Carts.Aboard(r.Carts.Get(people.Id)));
            Assert.AreEqual(s.Vault, r.Vault);
            Assert.AreEqual(s.Realms.Caravans.Count, r.Realms.Caravans.Count);
            var t = r.Realms.Find(trader.Id);
            CollectionAssert.AreEquivalent(trader.Goods, t.Goods);
            Assert.IsTrue(t.Gift);
            foreach (var x in s.Realms.All)
            {
                var y = r.Realms.Get(x.Index);
                Assert.AreEqual(x.Coins, y.Coins, 0.01f);
                Assert.AreEqual(x.Standing, y.Standing, 0.01f);
                foreach (var good in x.Def.Goods) Assert.AreEqual(x.Count(good.Item), y.Count(good.Item), good.Item.ToString());
            }
            Assert.AreEqual(s.Book.Entries.Count, r.Book.Entries.Count);
            for (int i = 0; i < 20; i++) r.Tick(Dt);
            Assert.AreEqual(r.Vault, r.Book.Entries.Sum(e => e.Amount), "после загрузки книга не дописывает лишнего");
            Assert.AreEqual(SaveCodec.Encode(r).Length, text.Length, 400);
        }
    }
}
