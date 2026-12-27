using System;
using System.Collections.Generic;
using System.Threading;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Двое в одном мире: хозяин и гость, каждый со своей копией партии, говорят только сообщениями.</summary>
    public sealed class OnlineTests
    {
        /// <summary>Комната без сети: сообщения доходят с задержкой, как между двумя странами.</summary>
        sealed class Wire
        {
            public float Now, Delay = 0.12f;
            /// <summary>Слабая сеть: столько байт в секунду в каждую сторону, неровная задержка и редкие заминки.</summary>
            public float Speed, Jitter;
            public Func<float, bool> Stall;
            readonly Random _r = new Random(5);
            float Arrive(End to, int bytes)
            {
                if (Speed <= 0f) return Now + Delay;
                float at = Math.Max(Now, to.FreeAt);
                while (Stall != null && Stall(at)) at += 0.05f;
                to.FreeAt = at + (bytes + 78) / Speed;
                // TCP хранит порядок: поздний задерживает следующих.
                return to.LastAt = Math.Max(to.LastAt, to.FreeAt + Delay + Jitter * (float)_r.NextDouble());
            }
            public readonly End Host, Guest;
            public Wire() { Host = new End(this, 0); Guest = new End(this, 1); }

            public sealed class End : ILink
            {
                readonly Wire _w; readonly Queue<(float t, Packet p)> _in = new Queue<(float, Packet)>();
                public int Bytes, Count, Biggest;
                public End(Wire w, int n) { _w = w; Number = n; }
                public bool Open { get; set; } = true;
                public float Backlog { get; set; }
                public int Number { get; }
                public float FreeAt, LastAt, Queued;
                public void Put(Packet p) { float at = _w.Arrive(this, p.Data?.Length ?? 0); Queued = Math.Max(Queued, at - _w.Now); _in.Enqueue((at, p)); }
                public bool TryTake(out Packet p) { p = default; if (_in.Count == 0 || _in.Peek().t > _w.Now) return false; p = _in.Dequeue().p; return true; }
                public void Send(byte[] m)
                {
                    Bytes += m.Length; Count++; Biggest = Math.Max(Biggest, m.Length);
                    if (Number == 0) { var body = new byte[m.Length - 1]; Array.Copy(m, 1, body, 0, body.Length); _w.Guest.Put(new Packet(PacketKind.Data, 0, false, body)); }
                    else { var body = new byte[m.Length + 1]; body[0] = 1; Array.Copy(m, 0, body, 1, m.Length); _w.Host.Put(new Packet(PacketKind.Data, 1, false, body)); }
                }
            }
        }

        sealed class Pair
        {
            public readonly HeadlessGame Game;
            public readonly MapData There;
            public readonly HostSide Host;
            public readonly GuestSide Guest;
            public GameSession H => Game.S;
            public GameSession G => Guest.Session;
            public readonly Wire Wire;
            public bool GuestAiming;
            readonly ILink _host, _guest;

            public Pair(ILink host = null, ILink guest = null, MapData guestMap = null)
            {
                There = guestMap ?? TestMap.Fresh();
                Game = new HeadlessGame(TestMap.Fresh(), 11, new GameConfig { DayLength = 600f }) { Bot = null };
                H.Folk.Enter(Game.Map);
                var camp = Game.Map.Camps[0].Position;
                Game.Heart(camp);
                H.Hero.Position = camp + new Vec2(4f, 0f);
                if (host == null) { Wire = new Wire(); host = Wire.Host; guest = Wire.Guest; }
                _host = host; _guest = guest;
                Host = new HostSide(host, Game.Map, Game.Map, "Хозяин");
                Host.Bind(H);
                Guest = new GuestSide(guest, new GameConfig(), There, "device-0001", "Гость");
                Wire?.Guest.Put(new Packet(PacketKind.Hello, 1, true));
            }

            public float HostSpeed;
            Snap Pose(GameSession s) => new Snap { Speed = s == H ? HostSpeed : 0f, Position = s.Hero.Position, Elevation = s.Hero.Elevation, Yaw = s.Hero.Yaw, Flags = (s.Hero.Alive ? Snap.Alive : 0) | (s == G && GuestAiming ? Snap.Aim : 0) | (int)s.Hero.Tool << Snap.ToolShift };

            public void Run(float seconds, bool still = false)
            {
                const float dt = 1f / 30f;
                for (float t = 0; t < seconds; t += dt)
                {
                    if (Wire != null) Wire.Now += dt; else Thread.Sleep(10);
                    Host.Receive(dt);
                    if (!still) Game.Step(dt);
                    Host.Send(dt, Pose(H));
                    Guest.Receive(dt);
                    if (G == null || !Guest.Ready) continue;
                    G.Tick(dt);
                    Guest.Send(dt, Pose(G), new Snap { Position = G.Steed.Position, Elevation = G.Steed.Elevation, Yaw = G.Steed.Yaw, Speed = G.Steed.Speed });
                }
            }

            public void Enter() { for (int i = 0; i < 60 && (G == null || !Guest.Ready); i++) Run(0.2f); Assert.IsTrue(Guest.Ready, "гость вошёл: " + Guest.Refused); There.Harvest = G.Harvest; Run(0.6f); }
        }

        [TestCase(false), TestCase(true)]
        public void BothPlayersFinishTheSameRockOnlyOnce(bool guestFirst)
        {
            var p=new Pair(); p.Enter();
            var map=p.Game.Map; var rocks=new List<VhmpRecord>();
            map.Nearby(p.H.Heart.Position,120f,null,rocks);
            VhmpRecord rock=default; int total=0;
            foreach (var t in rocks)
            {
                float size=MapData.RockRadius(map.NameOf(t))*t.Scale;
                if (HarvestLedger.RockHealth(size)<=11f || HarvestLedger.RockStone(size)<3 || HarvestLedger.RockStone(size)>60) continue;
                rock=t;total=HarvestLedger.RockStone(size);break;
            }
            Assert.Greater(total,0);
            p.H.Hero.Position=rock.Position+new Vec2(1f,0f);
            p.G.Hero.Position=rock.Position+new Vec2(-1f,0f);
            p.H.Hero.Elevation=map.Elevation(p.H.Hero.Position);
            p.G.Hero.Elevation=map.Elevation(p.G.Hero.Position);
            float health=HarvestLedger.RockHealth(MapData.RockRadius(map.NameOf(rock))*rock.Scale);
            while (health-p.H.Harvest.DamageOf(rock.Id)>10.001f)
            {
                var r=p.H.Strike(rock,true,map.NameOf(rock));Assert.IsTrue(r.Hit);Assert.IsFalse(r.Finished);
                p.Run(1f,still:true);
            }
            Assert.AreEqual(p.H.Harvest.DamageOf(rock.Id),p.G.Harvest.DamageOf(rock.Id),.02f);
            int before=p.H.Bag.Count(ItemId.Stone)+p.G.Bag.Count(ItemId.Stone);
            HarvestResult host,guest;
            if(guestFirst){guest=p.G.Strike(rock,true,map.NameOf(rock));host=p.H.Strike(rock,true,map.NameOf(rock));}
            else{host=p.H.Strike(rock,true,map.NameOf(rock));guest=p.G.Strike(rock,true,map.NameOf(rock));}
            Assert.IsTrue(host.Finished,"host final hit"); Assert.IsTrue(guest.Finished,"guest final hit before network receives it");
            p.Run(3f,still:true);
            int count=p.H.Bag.Count(ItemId.Stone)+p.G.Bag.Count(ItemId.Stone);
            TestContext.WriteLine($"Both: guestFirst={guestFirst}, stone before={before} after={count} expected={total}, host={p.H.Bag.Count(ItemId.Stone)} guest={p.G.Bag.Count(ItemId.Stone)}");
            Assert.AreEqual(HarvestState.Removed,p.H.Harvest.StateOf(rock.Id));
            Assert.AreEqual(HarvestState.Removed,p.G.Harvest.StateOf(rock.Id));
            Assert.AreEqual(total,count,"Only one authoritative rock can yield once");
        }

        [TestCase(false), TestCase(true)]
        public void GuestRockRewardMustSurviveConnectionLossBeforeNews(bool loadSave)
        {
            var p=new Pair();p.Enter();
            var map=p.Game.Map;var rocks=new List<VhmpRecord>(); map.Nearby(p.H.Heart.Position,120f,null,rocks);
            VhmpRecord rock=default;int total=0;float health=0;
            foreach(var t in rocks)
            {
                float size=MapData.RockRadius(map.NameOf(t))*t.Scale;
                if (HarvestLedger.RockHealth(size)<=11f || HarvestLedger.RockStone(size)<3 || HarvestLedger.RockStone(size)>60) continue;
                rock=t;total=HarvestLedger.RockStone(size);health=HarvestLedger.RockHealth(size);break;
            }
            Assert.Greater(total,0);
            p.H.Hero.Position=rock.Position+new Vec2(1f,0f);p.G.Hero.Position=rock.Position+new Vec2(-1f,0f);
            while(health-p.H.Harvest.DamageOf(rock.Id)>10.001f)
            { Assert.IsFalse(p.H.Strike(rock,true,map.NameOf(rock)).Finished);p.Run(1f,still:true); }
            Assert.IsTrue(p.G.Strike(rock,true,map.NameOf(rock)).Finished);
            p.Guest.Goodbye(); // flush actual deed and own snapshot before connection ends
            p.Wire.Now+=.2f; p.Host.Receive(.2f); // host accepted final hit; no host Send yet
            Assert.AreEqual(HarvestState.Removed,p.H.Harvest.StateOf(rock.Id));
            p.Wire.Host.Put(new Packet(PacketKind.Left,1));
            p.Wire.Guest.Put(new Packet(PacketKind.Lost));
            p.Wire.Now+=.2f;p.Host.Receive(.2f);p.Guest.Receive(.2f);
            Assert.AreEqual(0,p.H.Friends.Count);Assert.IsFalse(p.Guest.Ready);
            if(loadSave)
            {
                var loaded=SaveCodec.Decode(SaveCodec.Encode(p.H),p.H.Config,map.Grid);
                loaded.Folk.Enter(map);p.Game.S=loaded;p.Host.Bind(loaded);
            }
            p.Wire.Guest.Put(new Packet(PacketKind.Hello,1,true));
            p.Run(5f,still:true);Assert.IsTrue(p.Guest.Ready);
            int count=p.H.Bag.Count(ItemId.Stone)+p.G.Bag.Count(ItemId.Stone);
            TestContext.WriteLine($"Lost after host commit: reload={loadSave}, stone after={count}, expected={total}, host={p.H.Bag.Count(ItemId.Stone)} guest={p.G.Bag.Count(ItemId.Stone)}");
            Assert.AreEqual(HarvestState.Removed,p.G.Harvest.StateOf(rock.Id));
            Assert.AreEqual(total,count,"authoritative harvest must not lose committed reward");
        }

        [Test] public void GuestCannotCallNightAndHostNoticeRemainsReadable()
        {
            var p = new Pair(); p.Enter();
            p.H.Folk.People[0].Stage = VillagerStage.Settled;
            p.H.Bag.Add(ItemId.Food,1);
            p.Run(0.6f, still:true);
            Assert.IsTrue(p.H.CanCallNight);
            StringAssert.Contains("Сейчас: еда 1, вода 0",p.H.CallNightNotice(out bool low));
            Assert.IsTrue(low);
            Assert.IsFalse(p.G.CanCallNight);
            StringAssert.Contains("хозяин мира",p.G.CallNightNotice(out low));
            Assert.IsFalse(low); Assert.IsFalse(p.G.CallNight());
            Assert.IsTrue(p.H.CallNight());
        }

        [Test] public void DragonIsTheSameForBothAndTheGuestCanShootItDown()
        {
            var p = new Pair(); p.Enter();
            p.H.Heart.SetLevel(3, true);
            p.H.ArmoryObstructed = (_, _, _, _) => false;
            // Ночь идёт, а мертвецы уже все вышли, кроме одного: небо живёт само.
            int total = WaveTable.Compose(9, p.H.Seed).Count;
            p.H.Cycle.Restore(DayPhase.Night, 9, 0f);
            p.H.Wave.Restore(9, p.H.Seed, total, total - 1);
            p.H.Sky.Restore(7, p.H.Heart.Position + new Vec2(0f, 24f), p.H.Heart.Elevation + 15f, 90f, 1700f, 3333f);
            int came = 0, fell = 0, hurt = 0;
            // Мир гостя появился раньше, поэтому прилёт он слышит сам.
            p.G.Sky.Came += _ => came++; p.G.Sky.Crashed += _ => fell++; p.G.Sky.Wounded += (_, _, _) => hurt++;
            p.Run(1.5f);
            Assert.AreEqual(1, came);
            var mine = p.H.Sky.Get(7); var seen = p.G.Sky.Get(7);
            float gap = 0f;
            for (int i = 0; i < 40; i++) { p.Run(1f / 30f); gap = MathF.Max(gap, Vec2.Distance(mine.Position, seen.Position)); }
            Assert.Less(gap, 4.5f, "у гостя дракон там же, с задержкой сети");
            Assert.AreEqual(3333f, seen.Most, 1f, "и полоска здоровья у него та же");
            int raged = 0; p.G.Sky.Enraged += _ => raged++;
            Assert.AreEqual(0, seen.Anger);
            while (mine.Anger == 0) p.H.Sky.Strike(mine, 40f, mine.Position);
            p.Run(1f);
            Assert.AreEqual(1, raged, "гость видит ярость"); Assert.AreEqual(1, seen.Anger); Assert.AreEqual(DragonState.Fury, seen.State);
            mine.Health = 20f;

            p.G.Bag.Add(ItemId.Bow, 1); p.H.GuestArmory["device-0001"].Grant(ItemId.Arrow, 10); p.G.Use(ItemId.Bow, out _);
            p.G.Hero.Position = p.H.Heart.Position + new Vec2(2f, 8f);
            p.G.Hero.Elevation = p.There.Elevation(p.G.Hero.Position);
            p.GuestAiming = true;
            p.Run(.6f);
            for (int i = 0; i < 6 && mine.Alive; i++)
            {
                var way = seen.Position - p.G.Hero.Position;
                float pitch = MathF.Atan2(seen.Elevation - p.G.Hero.Elevation - 1.2f, way.Length) * Angles.Rad2Deg;
                p.G.Hero.Yaw = way.Yaw;
                p.Run(.3f);
                p.Guest.Armory(ArmoryAction.Begin, ItemId.Bow, 0, way.Yaw, pitch); p.Run(.8f);
                way = seen.Position - p.G.Hero.Position;
                pitch = MathF.Atan2(seen.Elevation - p.G.Hero.Elevation - 1.2f, way.Length) * Angles.Rad2Deg;
                p.G.Hero.Yaw = way.Yaw;
                p.Run(.1f);
                p.Guest.Armory(ArmoryAction.Release, ItemId.Bow, seen.AimId, way.Yaw, pitch);
                p.Run(1.3f);
            }
            Assert.IsFalse(mine.Alive, $"здоровье {mine.Health}, стрел у гостя {p.H.GuestArmory["device-0001"].Arrows}");
            p.Run(6f);
            Assert.Greater(hurt, 0); Assert.AreEqual(1, fell); Assert.IsFalse(seen.Alive);
        }

        [Test] public void TheDeadOfASiteRiseForTheGuestToo()
        {
            var p = new Pair(); p.Enter();
            var lair = p.H.Lairs.Get("KD-E-GR");
            p.G.Hero.Position = lair.Site.Position + new Vec2(0f, 50f);
            p.G.Hero.Elevation = p.There.Elevation(p.G.Hero.Position);
            p.Run(5f);
            Assert.AreEqual(5, p.H.Enemies.Count); Assert.AreEqual(5, p.G.Enemies.Count);
            foreach (var e in p.G.Enemies) Assert.AreEqual(ZombieState.Asleep, e.Brain.State);
            var near = p.G.Enemies[0];
            p.G.Hero.Position = near.Position + new Vec2(3f, 0f);
            p.G.Hero.Elevation = p.There.Elevation(p.G.Hero.Position);
            p.Run(1.2f);
            Assert.AreEqual(ZombieState.Rise, near.Brain.State, "встаёт у обоих");
            Assert.That(p.G.Objective, Does.Contain("погост"));
            p.G.StrikeEnemy(near, 20f, p.G.Hero.Position);
            p.Run(1f);
            var same = p.H.Enemies.Find(e => e.Id == near.Id);
            Assert.Less(same.Health, same.Def.Health, "удар гостя дошёл");
            foreach (var e in p.H.Enemies.ToArray()) p.H.StrikeEnemy(e, 900f, p.H.Hero.Position);
            p.Run(1.5f);
            Assert.IsTrue(lair.Cleared); Assert.IsTrue(p.G.Lairs.Get("KD-E-GR").Cleared, "и оба знают, что место свободно");
            Assert.AreEqual(1, p.H.Piles.Count); Assert.AreEqual(1, p.G.Piles.Count);
        }

        // ---------------------------------------------------------------- телеги и торговля

        static Building Raise(GameSession s, int id, BuildingType type, Vec2 at, float y)
        {
            var b = new Building(id, BuildingDef.Get(type), at, y, 0f);
            s.RestoreBuilding(b);
            return b;
        }

        [Test] public void GuestMakesACartLoadsItAndDrivesItForBoth()
        {
            var p = new Pair(); p.Enter();
            var home = p.H.Heart.Position;
            Raise(p.H, 961, BuildingType.CartYard, home + new Vec2(16f, 0f), p.H.Heart.Elevation);
            var barn = Raise(p.H, 962, BuildingType.Storage, home + new Vec2(-16f, 0f), p.H.Heart.Elevation);
            foreach (var part in CartDef.All[0].Cost.Parts) barn.Storage.Add(part.Item, part.Count);
            p.Run(1f);
            var yard = p.G.Buildings.Find(b => b.Id == 961);
            Assert.IsTrue(p.G.Carts.Make(CartDef.All[0], yard, out string why), why);
            p.Run(1f);
            Assert.AreEqual(1, p.H.Carts.All.Count);
            Assert.AreEqual(0, barn.Storage.Count(ItemId.Wood), "заплачено со склада");
            var mine = p.G.Carts.All[0]; var his = p.H.Carts.All[0];
            Assert.AreEqual(his.Id, mine.Id);

            p.G.Bag.Add(ItemId.Stone, 30);
            p.G.Bag.Remove(ItemId.Stone, 30); Assert.AreEqual(0, mine.Load(ItemId.Stone, 30));
            p.Run(1f);
            Assert.AreEqual(30, his.Cargo.Count(ItemId.Stone)); Assert.AreEqual(30, mine.Cargo.Count(ItemId.Stone));

            var horse = p.H.Stud.All[0];
            horse.Restore(his.Position + new Vec2(3.5f, 0f), his.Elevation, 0f, true, false, SteedErrand.Graze);
            p.Run(1.5f);
            var h = p.G.Stud.All[0];
            p.G.Hero.Position = h.Position; p.G.Hero.Elevation = h.Elevation;
            Assert.IsTrue(h.Mount());
            p.Run(0.6f);
            Assert.IsTrue(p.G.Carts.Hitch(h, p.G.Carts.Free(h)));
            p.Run(0.6f);
            Assert.AreSame(horse, his.Horse, "у хозяина телега тоже запряжена");
            for (int i = 0; i < 90; i++)
            {
                SteedMotion.Ride(ref h.Speed, ref h.Yaw, 1f, false, 40f, 1f / 30f, true);
                var to = h.Position + Vec2.FromYaw(h.Yaw) * (h.Speed / 30f);
                h.Carry(to, p.There.Grid.Elevation(to));
                p.Run(1f / 30f);
                Assert.AreEqual(mine.Def.Reach, Vec2.Distance(his.Position, horse.Position), 0.35f);
            }
            h.Speed = 0f;
            p.Run(1f);
            Assert.Less(Vec2.Distance(mine.Position, his.Position), 0.6f, "оба видят её на одном месте");
            p.G.Carts.Unhitch(h);
            p.Run(1f);
            Assert.IsNull(his.Horse); Assert.IsNull(mine.Horse);
            Assert.Less(Vec2.Distance(mine.Position, his.Position), 0.1f);
            Assert.AreEqual(30, his.Cargo.Count(ItemId.Stone));
        }

        [Test] public void GuestAndHostSeeTheSameCounterOnlyWhenTradeIsConfirmed()
        {
            var p = new Pair(); p.Enter();
            var mine = p.H.Realms.Get(0); var mirror = p.G.Realms.Get(0);
            var vault = Raise(p.H, 763, BuildingType.Treasury, p.H.Heart.Position + new Vec2(-16, 0), p.H.Heart.Elevation);
            vault.Storage.Add(ItemId.Gold, 100);
            mine.Restore(ItemId.Iron, Trade.Lot(ItemId.Iron));
            p.G.Hero.Position = mirror.Town.Counters[2]; p.G.Hero.Elevation = mirror.Town.Elevation; p.Run(1.5f);
            var v = p.G.Realms.Here(p.G.Hero.Position); Assert.IsTrue(v.Exists);
            Assert.AreEqual(1, mine.DisplayStock(ItemId.Iron)); Assert.AreEqual(1, mirror.DisplayStock(ItemId.Iron, true));
            Assert.IsTrue(p.G.Realms.Buy(v, ItemId.Iron, out string why), why);
            Assert.AreEqual(1, mirror.DisplayStock(ItemId.Iron, true), "No speculative disappearance on a guest.");
            p.Run(1.5f); Assert.AreEqual(0, mine.DisplayStock(ItemId.Iron)); Assert.AreEqual(0, mirror.DisplayStock(ItemId.Iron, true));
            Assert.IsTrue(p.G.Realms.Sell(v, ItemId.Iron, out why), why);
            Assert.AreEqual(0, mirror.DisplayStock(ItemId.Iron, true), "No speculative reappearance on a guest.");
            p.Run(1.5f); Assert.AreEqual(1, mine.DisplayStock(ItemId.Iron)); Assert.AreEqual(1, mirror.DisplayStock(ItemId.Iron, true));
        }

        [Test] public void HostsMarketOrderConsumesBothRealStocksAndMirrors()
        {
            var p = new Pair(); p.Enter();
            p.H.Heart.SetLevel(4,true);
            var home=p.H.Heart.Position; float y=p.H.Heart.Elevation;
            Raise(p.H, 961, BuildingType.Market, home+new Vec2(-20,0),y);
            var chest=Raise(p.H,962,BuildingType.Chest,home+new Vec2(20,0),y);
            var vault=Raise(p.H,963,BuildingType.Treasury,home+new Vec2(-30,0),y);
            foreach (var part in p.H.Heart.NextTier.Cost.Parts)
                if (part.Item!=ItemId.Crystal) Assert.AreEqual(0,chest.Storage.Add(part.Item,part.Count));
            Assert.AreEqual(0,vault.Storage.Add(ItemId.Gold,200));
            p.H.Realms.Get(0).Restore(ItemId.Crystal,4);
            p.H.Realms.Get(1).Restore(ItemId.Crystal,2);
            p.Run(1.5f);
            Assert.AreEqual(4,p.G.Realms.Get(0).Count(ItemId.Crystal));
            Assert.AreEqual(2,p.G.Realms.Get(1).Count(ItemId.Crystal));
            Assert.IsFalse(p.G.BuyMissing(p.G.Heart,out _));
            Assert.AreEqual(144,p.H.Shortfall(p.H.Heart));
            Assert.IsTrue(p.H.BuyMissing(p.H.Heart,out var why),why);
            p.Run(1.5f);
            Assert.AreEqual(56,p.H.Vault); Assert.AreEqual(56,p.G.Vault);
            Assert.AreEqual(0,p.G.Realms.Get(0).Count(ItemId.Crystal));
            Assert.AreEqual(0,p.G.Realms.Get(1).Count(ItemId.Crystal));
            Assert.AreEqual(6,p.G.Resources().Count(ItemId.Crystal));
            Assert.AreEqual(6,p.H.Resources().Count(ItemId.Crystal));
        }

        [Test] public void GuestTradesOnceAndTheTreasuryIsShared()
        {
            var p = new Pair(); p.Enter();
            var vault = Raise(p.H, 963, BuildingType.Treasury, p.H.Heart.Position + new Vec2(-16f, 0f), p.H.Heart.Elevation);
            vault.Storage.Add(ItemId.Gold, 100);
            p.Run(1.5f);
            Assert.AreEqual(100, p.G.Vault);
            var north = p.G.Realms.Get(0); var there = p.H.Realms.Get(0);
            Assert.AreEqual(there.Count(ItemId.Iron), north.Count(ItemId.Iron));
            p.G.Hero.Position = north.Town.Counters[1]; p.G.Hero.Elevation = north.Town.Elevation;
            p.Run(1f);
            var venue = p.G.Realms.Here(p.G.Hero.Position);
            Assert.IsTrue(venue.Exists);
            int price = venue.Ask(ItemId.Iron), stock = there.Count(ItemId.Iron);
            Assert.IsTrue(p.G.Realms.Buy(venue, ItemId.Iron, out string why), why);
            p.Run(1.5f);
            Assert.AreEqual(10, p.G.Bag.Count(ItemId.Iron));
            Assert.AreEqual(0, p.H.Bag.Count(ItemId.Iron), "купленное получает тот, кто купил");
            Assert.AreEqual(stock - 10, there.Count(ItemId.Iron)); Assert.AreEqual(stock - 10, north.Count(ItemId.Iron));
            Assert.AreEqual(100 - price, p.H.Vault); Assert.AreEqual(100 - price, p.G.Vault);
            Assert.AreEqual(p.H.Vault - 100, p.H.Book.Entries.Find(e => e.Reason.StartsWith("Куплено")).Amount);

            p.G.Bag.Add(ItemId.Food, 20);
            int bid = venue.Bid(ItemId.Food);
            Assert.IsTrue(p.G.Realms.Sell(venue, ItemId.Food, out why), why);
            p.Run(1.5f);
            Assert.AreEqual(100 - price + bid, p.H.Vault); Assert.AreEqual(p.H.Vault, p.G.Vault);
            Assert.AreEqual(10, p.G.Bag.Count(ItemId.Food));

            // Последнюю партию хозяин отдал раньше, чем дошла покупка гостя: золото вернулось.
            there.Put(ItemId.Iron, -there.Count(ItemId.Iron));
            int purse = p.G.Purse, iron = p.G.Bag.Count(ItemId.Iron);
            Assert.IsTrue(p.G.Realms.Buy(venue, ItemId.Iron, out why), why);
            p.Run(1.5f);
            Assert.AreEqual(purse, p.G.Purse); Assert.AreEqual(iron, p.G.Bag.Count(ItemId.Iron));
        }

        [Test] public void CaravanAndRidersAreTheSameForTheGuest()
        {
            var p = new Pair(); p.Enter();
            var c = p.H.Realms.Send(p.H.Realms.Get(1), false, Rng.For(2, "t", 2), 1, 0f);
            c.Settle(p.H.Heart.Position + new Vec2(60f, 0f), 270f);
            p.Run(4f);
            Assert.AreEqual(1, p.G.Realms.Caravans.Count);
            var seen = p.G.Realms.Caravans[0];
            Assert.IsTrue(seen.Placed);
            Assert.Less(Vec2.Distance(seen.Position, c.Position), 1.5f); Assert.Less(Vec2.Distance(seen.Wagon, c.Wagon), 1.5f);
            CollectionAssert.AreEquivalent(c.Goods, seen.Goods);

            Raise(p.H, 964, BuildingType.Hut, p.H.Heart.Position + new Vec2(0f, 16f), p.H.Heart.Elevation);
            var wagon = new Cart(970, CartDef.Get(CartKind.People), p.H.Realms.Get(0).Town.Square, p.H.Realms.Get(0).Town.Elevation, 0f);
            p.H.Carts.Admit(wagon);
            p.G.Bag.Add(ItemId.Gold, 40);
            p.Run(1f);
            Assert.IsTrue(p.G.Realms.Hire(p.G.Realms.Get(0), out string why), why);
            p.Run(1f);
            Assert.AreEqual(1, p.H.Carts.Aboard(wagon));
            Assert.AreEqual(1, p.G.Carts.Aboard(p.G.Carts.Get(970)), "гость видит человека в повозке");
            Assert.AreEqual(10, p.G.Bag.Count(ItemId.Gold));
            p.H.Realms.Lose(c);
            p.Run(1f);
            Assert.AreEqual(0, p.G.Realms.Caravans.Count);
        }

        [Test] public void GuestReapsTheRipeGardenOnce()
        {
            var p = new Pair(); p.Enter();
            var at = p.H.Heart.Position + new Vec2(8f, 0f);
            p.H.RestoreBuilding(new Building(960, BuildingDef.Get(BuildingType.Farm), at, p.H.Heart.Elevation, 0f) { WorkProgress = 0.5f });
            p.G.Hero.Position = at + new Vec2(0f, 2.6f);
            p.Run(1f);
            Building Farm(GameSession s) { foreach (var b in s.Buildings) if (b.Id == 960) return b; return null; }
            Assert.AreEqual(0.5f, Farm(p.G).WorkProgress, 0.06f, "гость видит ту же зрелость");
            Farm(p.H).WorkProgress = 1f;
            p.Run(1f);
            int food = p.G.Bag.Count(ItemId.Food), host = p.H.Bag.Count(ItemId.Food);
            Assert.IsTrue(p.G.Reap(Farm(p.G))); Assert.IsFalse(p.G.Reap(Farm(p.G)));
            p.Run(1f);
            Assert.AreEqual(food + p.H.Config.FarmFood, p.G.Bag.Count(ItemId.Food)); Assert.AreEqual(host, p.H.Bag.Count(ItemId.Food));
            Assert.Less(Farm(p.H).WorkProgress, 0.1f); Assert.Less(Farm(p.G).WorkProgress, 0.1f);
        }

        [Test] public void GuestArmoryCraftAndShotAreConfirmedByHost()
        {
            var p = new Pair(); p.Enter();
            p.H.ArmoryObstructed = (_, _, _, _) => false;
            p.G.Bag.Add(ItemId.Bow, 1); p.G.Use(ItemId.Bow, out _);
            int shots = 0, guestEffects = 0;
            p.H.ArmoryLaunched += _ => shots++;
            p.G.ArmoryLaunched += _ => guestEffects++;
            p.GuestAiming = true;
            p.Guest.Armory(ArmoryAction.Begin, ItemId.Bow, 0, 0, 0);
            p.Run(.6f);
            p.Guest.Armory(ArmoryAction.Release, ItemId.Bow, 0, 0, 0);
            p.Run(.6f);
            Assert.AreEqual(0, shots, "a guest cannot shoot imaginary ammunition");

            var at = p.H.Heart.Position;
            p.H.Bag.Add(ItemId.Wood, 3); p.H.Bag.Add(ItemId.Stone, 2);
            for (int i = 0; i < p.H.Bag.SlotCount; i++)
                if (p.H.Bag[i].Item == ItemId.Wood || p.H.Bag[i].Item == ItemId.Stone)
                { p.H.Hero.Position = at; p.H.DropSlot(i); }
            p.Guest.Armory(ArmoryAction.Craft, ItemId.Arrow, 0, 0, 0);
            p.Run(.9f);
            Assert.AreEqual(6, p.G.Ammo(ItemId.Bow));

            p.G.Hero.Yaw = 0;
            p.Guest.Armory(ArmoryAction.Begin, ItemId.Bow, 0, 0, 0);
            p.Run(.85f);
            p.GuestAiming = false;
            p.Guest.Armory(ArmoryAction.Release, ItemId.Bow, 0, 0, 0);
            p.Guest.Armory(ArmoryAction.Release, ItemId.Bow, 0, 0, 0);
            p.Run(.9f);
            Assert.AreEqual(1, shots);
            Assert.AreEqual(1, guestEffects);
            Assert.AreEqual(5, p.G.Ammo(ItemId.Bow));
            Assert.AreEqual(0, p.G.Ammo(ItemId.Crossbow));
            var restored = SaveCodec.Decode(SaveCodec.Encode(p.H), new GameConfig(), p.Game.Map.Grid);
            p.Host.Bind(restored);
            p.Run(1.15f, still: true);
            Assert.AreEqual(5, p.G.Ammo(ItemId.Bow), "re-binding a deserialized host must restore reserve without free ammo");
            Assert.AreEqual(0, p.G.Ammo(ItemId.Crossbow));
        }

        [Test] public void HostAndJoiningGuestSeeExistingCarrierOnSameRoute()
        {
            var p=new Pair(); p.H.Cycle.Restore(DayPhase.Day,3,93f); p.Enter();
            for(int side=0;side<2;side++){
                var sh=new MarketWorkShift(p.H.Realms.Get(side).Town); var sg=new MarketWorkShift(p.G.Realms.Get(side).Town);
                float biggest=0f;int close=0;
                for(int i=0;i<100;i++){
                    p.Run(.25f);var h=p.H.Cycle;var g=p.G.Cycle;
                    var a=sh.At(h.Day,h.Phase,h.PhaseTime,p.H.Config.DayLength);var b=sg.At(g.Day,g.Phase,g.PhaseTime,p.G.Config.DayLength);
                    biggest=System.Math.Max(biggest,Vec2.Distance(a.At,b.At));if(a.Act==b.Act)close++;
                }
                Assert.Less(biggest,.6f,"120ms test wire; no new packets are sent for workers.");
                Assert.GreaterOrEqual(close,94);
            }
        }
        [Test] public void GuestHuntsCooksAndIsGoredLikeTheHost()
        {
            var p = new Pair(); p.Enter();
            Beast deer = null;
            foreach (var b in p.H.Wild.Beasts) if (b.Def.Kind == BeastKind.Deer && Vec2.Distance(b.Home, p.H.StartPosition) > 150f) { deer = b; break; }
            p.G.Hero.Position = deer.Position + new Vec2(14f, 0f);
            p.G.Hero.Elevation = p.There.Elevation(p.G.Hero.Position);
            p.Run(2f);
            var seen = p.G.Wild.Get(deer.Id);
            Assert.IsTrue(deer.Present, "зверь просыпается и рядом с гостем"); Assert.IsTrue(seen.Present); Assert.AreEqual(BeastKind.Deer, seen.Def.Kind);
            Assert.Less(Vec2.Distance(seen.Position, deer.Position), 3f);
            int wounds = 0; p.H.Wild.Wounded += (_, _, _) => wounds++;
            for (int i = 0; i < 4 && deer.Alive; i++) { p.G.HeroStrike(seen, 24f, p.G.Hero.Position); p.Run(0.5f); p.G.Hero.Position = seen.Position + new Vec2(12f, 0f); p.Run(0.3f); }
            Assert.IsFalse(deer.Alive); Assert.IsFalse(seen.Alive); Assert.AreEqual(3, wounds);
            p.Run(0.6f);
            Assert.AreEqual(1, p.H.Piles.Count); Assert.AreEqual(1, p.G.Piles.Count);
            Assert.IsTrue(p.G.PickUp(p.G.Piles[0]));
            p.Run(1f);
            Assert.AreEqual(0, p.H.Piles.Count); Assert.AreEqual(BeastDef.Get(BeastKind.Deer).Meat, p.G.Bag.Count(ItemId.RawMeat)); Assert.AreEqual(0, p.H.Bag.Count(ItemId.RawMeat));

            var at = p.H.Heart.Position + new Vec2(7f, 0f);
            p.H.RestoreBuilding(new Building(950, BuildingDef.Get(BuildingType.Campfire), at, p.H.Heart.Elevation, 0f));
            p.G.Hero.Position = at + new Vec2(1.3f, 0f);
            p.Run(1f);
            Building Fire(GameSession s) { foreach (var b in s.Buildings) if (b.Id == 950) return b; return null; }
            p.G.Bag.Add(ItemId.Wood, 5);
            Assert.IsTrue(p.G.Tend(Fire(p.G), out _)); Assert.IsTrue(p.G.Tend(Fire(p.G), out _));
            p.Run(1f);
            int meat = BeastDef.Get(BeastKind.Deer).Meat;
            Assert.AreEqual(meat, Hearth.Raw(Fire(p.H))); Assert.IsTrue(Hearth.Lit(Fire(p.H))); Assert.IsTrue(Hearth.Lit(Fire(p.G)));
            p.Run(Hearth.CookTime * meat + 2f);
            Assert.AreEqual(2 * meat, Hearth.Ready(Fire(p.G)));
            int food = p.G.Bag.Count(ItemId.Food);
            Assert.IsTrue(p.G.Tend(Fire(p.G), out _));
            p.Run(1f);
            Assert.AreEqual(food + 2 * meat, p.G.Bag.Count(ItemId.Food)); Assert.AreEqual(0, Hearth.Ready(Fire(p.H)));

            Beast boar = null;
            foreach (var b in p.H.Wild.Beasts) if (b.Def.Kind == BeastKind.Boar) { boar = b; break; }
            p.G.Hero.Position = boar.Position + new Vec2(2.8f, 0f);
            p.G.Hero.Elevation = p.There.Elevation(p.G.Hero.Position);
            bool gored = false; p.G.Gored += (_, r) => gored |= r.Landed;
            for (int i = 0; i < 20 && !gored; i++) p.Run(0.5f);
            Assert.IsTrue(gored, "кабан достаёт и гостя"); Assert.AreEqual(100f, p.H.Hero.Health, 0.1f);
        }

        [Test] public void GuestSiegeUsesHostLeaseAndEjectsWhenDestroyed()
        {
            var p = new Pair(); p.Enter();
            var b = SiegeTests.Create(p.H, BuildingType.Ballista);
            p.H.ArmoryObstructed = (_, _, _, _) => false;
            p.Run(1f);
            Assert.That(Same(p.G, b), Is.Not.Null, "buildings synchronize by type and id");
            p.Guest.Station(b.Id); p.Run(.5f);
            Assert.Null(p.G.HeroStation, "remote trigger cannot claim the seat from out of range");
            SiegeTests.AtEntrance(p.G, Same(p.G, b)); p.Run(.5f);
            p.Guest.Station(b.Id); p.Run(.75f);
            Assert.That(p.G.HeroStation?.Id, Is.EqualTo(b.Id));
            Assert.That(Vec2.Distance(p.G.Hero.Position, p.H.Anchor(b).Hold), Is.LessThan(.02f));
            Assert.That(p.G.Hero.Elevation, Is.EqualTo(p.H.Anchor(b).Deck).Within(.02f));
            SiegeTests.AtEntrance(p.H, b);
            Assert.That(p.H.ToggleStation(b), Does.Contain("занята"), "one operator per station");
            var guest = p.H.Friends[0];
            // New guest reserve comes from real shared materials only; simulate delivery to the yard.
            p.H.Hero.Position = p.H.Heart.Position; p.H.Bag.Add(ItemId.Wood, 2); p.H.Bag.Add(ItemId.Iron, 1);
            for (int i = 0; i < p.H.Bag.SlotCount; i++)
                if (p.H.Bag[i].Item == ItemId.Iron || p.H.Bag[i].Item == ItemId.Wood) p.H.DropSlot(i);
            p.Guest.Armory(ArmoryAction.Craft, ItemId.Bolt, 0, 0f, 0f); p.Run(.75f);
            Assert.That(p.G.Ammo(ItemId.Crossbow), Is.EqualTo(4));
            int shots = 0;
            p.H.ArmoryLaunched += a => { if (a.Siege) shots++; };
            p.G.Hero.Yaw = 180f;
            p.GuestAiming = true;
            p.Guest.Armory(ArmoryAction.Begin, ItemId.Crossbow, 0, 180, 0); p.Run(1.15f);
            p.GuestAiming = false;
            p.Guest.Armory(ArmoryAction.Release, ItemId.Crossbow, 0, 180, 0);
            p.Guest.Armory(ArmoryAction.Release, ItemId.Crossbow, 0, 180, 0);
            p.Run(.8f);
            Assert.That(shots, Is.EqualTo(1));
            Assert.That(p.G.Ammo(ItemId.Crossbow), Is.EqualTo(4), "у баллисты свой запас");
            Assert.That(p.H.StationFor(guest.Device), Is.SameAs(b));
            p.H.DamageBuilding(b, b.Health + 1f); p.Run(1f);
            Assert.Null(p.H.StationFor(guest.Device));
            Assert.Null(p.G.HeroStation);
            Assert.That(p.G.Hero.Elevation, Is.EqualTo(p.H.Anchor(b).Floor).Within(.02f));
            Assert.That(p.G.Ammo(ItemId.Crossbow), Is.EqualTo(4));
        }

        static Building Same(GameSession s, Building b) => s.Buildings.Find(x => x.Id == b.Id);

        [Test] public void GuestBlueprintIsSharedAndCannotBeDuplicated()
        {
            var p=new Pair();p.Enter();
            var r=ResearchDef.All[0]; var prop=p.There.Props.Find(x=>x.Id==r.PropId);
            int guest=p.G.Bag.Count(r.Reward.Item), host=p.H.Bag.Count(r.Reward.Item);
            p.G.Owner.Study(r.PropId);p.Run(1f);
            Assert.IsFalse(p.H.HasResearch(r),"out of reach");
            p.G.Hero.Position=prop.Position;p.G.Hero.Elevation=prop.Elevation;p.Run(1f);
            Assert.IsTrue(p.G.StudyResearch(r.PropId,out var why),why);
            p.G.Owner.Study(r.PropId);p.Run(1.5f);
            Assert.IsTrue(p.H.HasResearch(r));Assert.IsTrue(p.G.HasResearch(r));
            Assert.AreEqual(guest+r.Reward.Count,p.G.Bag.Count(r.Reward.Item));
            Assert.AreEqual(host,p.H.Bag.Count(r.Reward.Item));
            p.G.Owner.Study(r.PropId);p.Run(1f);
            Assert.AreEqual(guest+r.Reward.Count,p.G.Bag.Count(r.Reward.Item));
        }

        [Test] public void GuestUpgradeIsHostAuthoritative()
        {
            var p = new Pair();
            var h = p.H.Heart;
            var chest = new Building(444, BuildingDef.Get(BuildingType.Storage), h.Position + new Vec2(10f,0f), h.Elevation, 0f);
            p.H.Buildings.Add(chest);
            foreach (var part in h.NextTier.Cost.Parts) chest.Storage.Add(part.Item, part.Count);
            p.Enter();
            p.G.Hero.Position = h.Position + new Vec2(2.5f,0f);
            p.Run(0.8f);
            Assert.IsTrue(p.G.Upgrade(p.G.Heart, out string reason), reason);
            // Send duplicate request before world snapshot arrives; only expected level 1 can be applied.
            Assert.IsTrue(p.G.Upgrade(p.G.Heart, out _));
            p.Run(2f);
            Assert.AreEqual(2,p.H.Heart.Level);
            Assert.AreEqual(2,p.G.Heart.Level);
            Assert.AreEqual(p.H.Heart.MaxHealth,p.G.Heart.MaxHealth);
            Assert.True(chest.Storage.IsEmpty);
        }

        [Test] public void GuestTrainsSoldiersThroughHost()
        {
            var p = new Pair();
            var h = p.H.Heart;
            var camp = new Building(445, BuildingDef.Get(BuildingType.Camp), h.Position + new Vec2(14f, 0f), h.Elevation, 0f);
            var store = new Building(446, BuildingDef.Get(BuildingType.Storage), h.Position + new Vec2(-12f, 0f), h.Elevation, 0f);
            p.H.Buildings.Add(camp); p.H.Buildings.Add(store);
            foreach (int id in new[] { 1, 101 }) { var v = p.H.Folk.Admit(id); v.Stage = VillagerStage.Settled; v.Position = h.Position + new Vec2(4f, id * 0.02f); }
            foreach (var part in CampRules.Price(Job.Archer).Parts) store.Storage.Add(part.Item, part.Count);
            p.Enter();
            p.Run(0.8f);
            var there = p.G.Buildings.Find(b => b.Id == 445);
            var stranger = p.G.Folk.Get(101);
            Assert.IsNotNull(stranger, "беженец виден гостю");
            Assert.AreEqual(VillagerDef.Get(101).Name, stranger.Name);
            Assert.IsTrue(p.G.Folk.Train(there, stranger, Job.Archer, out string problem), problem);
            Assert.IsFalse(stranger.Training, "решает хозяин");
            p.Run(1.5f);
            Assert.AreEqual(Job.Archer, p.H.Folk.Get(101).Trade);
            Assert.AreEqual(Job.Archer, stranger.Trade);
            Assert.AreEqual(there, stranger.Camp);
            Assert.AreEqual(1, p.G.Folk.Enlisted(there));
            Assert.IsTrue(store.Storage.IsEmpty, "плата из хранилища");
            p.G.Folk.Command(there, CampOrder.Follow);
            p.Run(1f);
            Assert.AreEqual(CampOrder.Follow, camp.Order);
            Assert.AreEqual(CampOrder.Follow, there.Order);
            Assert.IsTrue(p.G.Folk.CancelTraining(stranger, out problem), problem);
            p.Run(1.5f);
            Assert.IsFalse(p.H.Folk.Get(101).Training);
            Assert.IsFalse(stranger.Training);
            Assert.IsNull(stranger.Camp);
            p.H.Folk.Get(101).Camp = camp; p.H.Folk.Get(101).Job = Job.Swordsman;
            p.Run(1f);
            Assert.AreEqual(Job.Swordsman, stranger.Job);
            Assert.AreEqual(1, p.G.Folk.Soldiers);
        }

        [Test] public void GuestSeesTheWorldAndTheHost()
        {
            var p = new Pair();
            p.Enter();
            Assert.AreEqual(p.H.Buildings.Count, p.G.Buildings.Count);
            Assert.IsNotNull(p.G.Heart);
            Assert.AreEqual(p.H.Seed, p.G.Seed);
            Assert.AreEqual(600f, p.G.Config.DayLength);
            Assert.That(p.G.Cycle.PhaseTime, Is.EqualTo(p.H.Cycle.PhaseTime).Within(1.2f));
            Assert.That(Vec2.Distance(p.G.Hero.Position, p.H.Hero.Position), Is.LessThan(6f), "гость появляется рядом");
            Assert.That(Vec2.Distance(p.G.Friends[0].Position, p.H.Hero.Position), Is.LessThan(0.05f));
            for (int i = 0; i < 30; i++) { p.H.Hero.Position += new Vec2(0.1f, 0f); p.G.Hero.Position += new Vec2(0f, 0.1f); p.Run(0.034f); }
            p.Run(1f);
            Assert.That(Vec2.Distance(p.G.Friends[0].Position, p.H.Hero.Position), Is.LessThan(0.05f));
            Assert.That(Vec2.Distance(p.H.Friends[0].Position, p.G.Hero.Position), Is.LessThan(0.05f));
        }

        [Test] public void InterruptedWorkerHarvestIsSharedAndPickedUpOnlyOnce()
        {
            var p=new Pair();p.Enter();
            var map=p.Game.Map;var trees=new List<VhmpRecord>();
            map.Nearby(p.H.Heart.Position,100f,trees,null);
            VhmpRecord tree=default;Species kind=default;int partial=0;
            foreach(var t in trees)
            {
                var spec=map.SpeciesOf(t);var ledger=new HarvestLedger();
                var first=ledger.HitTree(t.Id,spec.Trunk*t.Scale,ChopTree.Damage);
                if(first.Finished||first.Yield.IsEmpty)continue;
                tree=t;kind=spec;partial=first.Yield.Count;break;
            }
            Assert.Greater(partial,0);
            var v=p.H.Folk.Get(1);v.Stage=VillagerStage.Settled;v.Job=Job.Woodcutter;
            v.Position=tree.Position+new Vec2(kind.Trunk*tree.Scale+.7f,0);v.Elevation=map.Elevation(v.Position);
            int Piled(GameSession s)
            {
                int n=0;foreach(var pile in s.Piles)foreach(var t in pile.Items)if(t.Item==ItemId.Wood)n+=t.Count;
                return n;
            }
            var task=new ChopTree(p.H,v,tree,kind);v.Brain.Take(task);
            Assert.IsFalse(task.Strike());
            p.Run(1.5f,still:true);
            Assert.AreEqual(partial,Piled(p.H));Assert.AreEqual(partial,Piled(p.G));

            // Гость забрал первую щепу; после прерывания рабочий возобновил работу по тому же дереву.
            p.G.Hero.Position=p.G.Piles[0].Position;p.G.Hero.Elevation=p.G.Piles[0].Elevation;
            Assert.IsTrue(p.G.PickUp(p.G.Piles[0]));p.Run(1.5f,still:true);
            Assert.AreEqual(0,Piled(p.H));Assert.AreEqual(partial,p.G.Bag.Count(ItemId.Wood));
            v.Brain.Reconsider();task=new ChopTree(p.H,v,tree,kind);v.Brain.Take(task);
            bool done=false;for(int i=0;i<1000;i++)if(task.Strike()){done=true;break;}
            Assert.IsTrue(done);p.Run(1.5f,still:true);
            int total=HarvestLedger.TreeWood(kind.Trunk*tree.Scale);
            Assert.AreEqual(total-partial,Piled(p.H));Assert.AreEqual(total-partial,Piled(p.G));
            Assert.IsTrue(p.G.PickUp(p.G.Piles[0]));p.Run(1.5f,still:true);
            Assert.AreEqual(0,Piled(p.H));Assert.AreEqual(0,Piled(p.G));
            Assert.AreEqual(total,p.G.Bag.Count(ItemId.Wood));Assert.AreEqual(0,p.H.Bag.Count(ItemId.Wood));
        }

        [Test] public void GuestChopsAndBuildsInTheSameWorld()
        {
            var p = new Pair();
            p.Enter();
            var trees = new List<VhmpRecord>();
            p.There.Nearby(p.G.Hero.Position, 60f, trees, null);
            var tree = trees[0];
            int hits = 0;
            while (!p.G.Strike(tree, false, p.There.NameOf(tree)).Finished) { hits++; p.Run(0.1f); }
            int wood = p.G.Bag.Count(ItemId.Wood);
            Assert.That(wood, Is.GreaterThan(0), "дерево дал тому, кто рубил");
            p.Run(1f);
            Assert.AreEqual(HarvestState.Felled, p.H.Harvest.StateOf(tree.Id), "у хозяина упало то же дерево");
            Assert.AreEqual(0, p.H.Bag.Count(ItemId.Wood), "хозяину чужое дерево не досталось");

            // Хозяин рубит — гость видит каждый удар.
            var other = trees[1];
            int seen = 0;
            p.G.WorkSeen += (r, rock, res, from) => seen++;
            int struck = 0;
            for (; struck < 3; struck++) { p.H.Strike(other, false, p.Game.Map.NameOf(other)); p.Run(0.3f); }
            p.Run(0.8f);
            Assert.AreEqual(struck, seen);
            Assert.That(p.G.Harvest.DamageOf(other.Id), Is.EqualTo(p.H.Harvest.DamageOf(other.Id)).Within(0.02f));

            // Гость строит из своей сумки.
            p.G.Bag.Add(ItemId.Wood, 30);
            var def = BuildingDef.Get(BuildingType.Chest);
            Vec2 at = default;
            for (int i = 0; i < 40; i++) { at = p.G.Heart.Position + Vec2.FromYaw(i * 27f) * (5f + i * 0.2f); if (p.G.CheckPlacement(def, at, 20f, p.There).Ok) break; }
            int had = p.G.Bag.Count(ItemId.Wood);
            Assert.IsNotNull(p.G.Build(def, at, 20f, p.There, out var result), result.Message);
            p.Run(1.2f);
            Assert.AreEqual(2, p.H.Buildings.Count);
            Assert.AreEqual(2, p.G.Buildings.Count);
            Assert.That(p.G.Bag.Count(ItemId.Wood), Is.LessThan(had));
            var chest = p.H.Buildings.Find(b => b.Def.Type == BuildingType.Chest);

            // Общий сундук: оба кладут и берут, ничего не теряется и не двоится.
            var mine = Same(p.G, chest);
            p.H.Bag.Add(ItemId.Stone, 7); chest.Storage.Add(ItemId.Stone, 7); p.H.Bag.Remove(ItemId.Stone, 7);
            mine.Storage.Add(ItemId.Wood, 5); p.G.Bag.Remove(ItemId.Wood, 5);
            p.Run(1.5f);
            Assert.AreEqual(5, chest.Storage.Count(ItemId.Wood));
            Assert.AreEqual(7, mine.Storage.Count(ItemId.Stone));
            // Последнее взяли оба сразу: достанется одному.
            chest.Storage.Remove(ItemId.Stone, 7); p.H.Bag.Add(ItemId.Stone, 7);
            mine.Storage.Remove(ItemId.Stone, 7); p.G.Bag.Add(ItemId.Stone, 7);
            p.Run(1.5f);
            Assert.AreEqual(7, p.H.Bag.Count(ItemId.Stone) + p.G.Bag.Count(ItemId.Stone) + chest.Storage.Count(ItemId.Stone));

            // Чинит, открывает, бросает, поднимает, сносит.
            p.H.Heart.Health -= 300f;
            p.Run(1f);
            p.G.Bag.Add(ItemId.Wood, 20); p.G.Bag.Add(ItemId.Stone, 20);
            Assert.IsTrue(p.G.Repair(p.G.Heart, out _));
            p.Run(1f);
            Assert.That(p.H.Heart.Health, Is.GreaterThan(1100f));
            Assert.That(p.G.Heart.Health, Is.EqualTo(p.H.Heart.Health).Within(0.1f));
            p.G.DropSlot(0);
            p.Run(1f);
            Assert.AreEqual(1, p.H.Piles.Count);
            Assert.AreEqual(1, p.G.Piles.Count);
            Assert.IsTrue(p.G.PickUp(p.G.Piles[0]));
            p.Run(1f);
            Assert.AreEqual(0, p.H.Piles.Count);
            chest.Storage.Restore(new ItemStack[0]);
            p.Run(1f);
            // Гость переставляет: место проверяет хозяин, видят оба.
            Vec2 spot = default;
            for (int i = 0; i < 40; i++) { spot = p.G.Heart.Position + Vec2.FromYaw(i * 31f) * (6f + i * 0.2f); if (Vec2.Distance(spot, at) > 2f && p.G.CheckMove(mine, spot, 75f, p.There).Ok) break; }
            Assert.IsTrue(p.G.Move(mine, spot, 75f, p.There, out var moved), moved.Message);
            p.Run(1.2f);
            Assert.That(Vec2.Distance(chest.Position, spot), Is.LessThan(0.05f), "у хозяина");
            Assert.That(Vec2.Distance(mine.Position, spot), Is.LessThan(0.05f), "у гостя");
            Assert.That(mine.Yaw, Is.EqualTo(75f).Within(1f));
            Assert.IsTrue(p.G.Demolish(mine, out string problem), problem);
            p.Run(1.2f);
            Assert.AreEqual(1, p.H.Buildings.Count);
            Assert.AreEqual(1, p.G.Buildings.Count);
        }

        [Test] public void DeadAttackBothAndBothCanKill()
        {
            var p = new Pair();
            p.Enter();
            p.H.Hero.Position = p.H.Heart.Position + new Vec2(4f, 0f);
            p.G.Hero.Position = p.G.Heart.Position + new Vec2(-4f, 0f);
            p.H.Raids.Summon(1);
            p.H.Cycle.SkipTo(0.5f);
            p.Run(2f);
            Assert.AreEqual(DayPhase.Night, p.G.Cycle.Phase, "ночь у обоих");
            int came = p.H.Wave.Total;
            Assert.AreEqual(came, p.G.Wave.Total);
            int blows = 0, seen = 0;
            p.G.BlowTaken += (e, r) => blows++;
            p.G.EnemySpawned += e => seen++;
            for (int i = 0; i < 400 && blows == 0; i++) { p.Run(0.5f); p.H.Hero.Health = 100f; p.H.Heart.Health = 1200f; }
            Assert.That(blows, Is.GreaterThan(0), "мертвецы бьют и гостя");
            Assert.That(p.G.Hero.Health, Is.LessThan(100f));
            Assert.That(seen, Is.GreaterThan(0));
            foreach (var e in p.G.Enemies) { var o = p.H.Enemies.Find(x => x.Id == e.Id); if (o != null && e.Alive) Assert.That(Vec2.Distance(e.Position, o.Position), Is.LessThan(1.5f)); }
            for (int i = 0; i < 600 && p.H.Cycle.IsNight && p.H.Cycle.Phase == DayPhase.Night; i++)
            {
                foreach (var e in p.G.Enemies.ToArray()) if (e.Alive) p.G.StrikeEnemy(e, 60f, p.G.Hero.Position);
                p.G.Hero.Health = p.H.Hero.Health = 100f;
                p.Run(0.5f);
            }
            Assert.AreEqual(came, p.H.Kills, "всех убил гость");
            Assert.AreEqual(1, p.H.Raids.Repelled);
            p.Run(7f);
            Assert.AreEqual(p.H.Cycle.Phase, p.G.Cycle.Phase);
            Assert.AreEqual(came, p.G.Kills);
            Assert.AreEqual(1, p.G.Raids.Repelled); Assert.AreEqual(p.H.Raids.NextDay, p.G.Raids.NextDay); Assert.AreEqual(p.H.Raids.Next.Strength, p.G.Raids.Next.Strength);
        }

        [Test] public void GuestComesBackWithTheSameBagAndHostSaveKeepsIt()
        {
            var p = new Pair();
            p.Enter();
            p.G.Bag.Add(ItemId.Iron, 9);
            p.Run(4f);
            var loaded = SaveCodec.Decode(SaveCodec.Encode(p.H), p.H.Config, p.Game.Map.Grid);
            Assert.AreEqual(1, loaded.Guests.Count);
            // Хозяин загрузил партию: гость переходит в неё с той же сумкой.
            GameSession entered = null;
            p.Guest.Entered += s => entered = s;
            loaded.Folk.Enter(p.Game.Map);
            p.Game.S = loaded;
            p.Host.Bind(loaded);
            p.Run(2f);
            Assert.AreSame(entered, p.G);
            Assert.AreEqual(9, p.G.Bag.Count(ItemId.Iron));
            // Обрыв: мир тот же, гость догоняет его на месте.
            entered = null;
            p.Wire.Host.Put(new Packet(PacketKind.Left, 1));
            p.Wire.Guest.Put(new Packet(PacketKind.Lost));
            p.Run(1f);
            Assert.IsFalse(p.Guest.Ready);
            Assert.AreEqual(0, p.H.Friends.Count);
            p.H.Opened.Add("дом");
            p.Wire.Guest.Put(new Packet(PacketKind.Hello, 1, true));
            p.Run(2f);
            Assert.IsTrue(p.Guest.Ready);
            Assert.IsNull(entered);
            Assert.IsTrue(p.G.Opened.Contains("дом"));
        }

        (Building foundation, Vec2 elsewhere, Villager worker) PrepareFoundation(Pair p)
        {
            var s=p.H;var map=p.Game.Map;var home=s.Heart.Position;
            s.Hero.Position=home+new Vec2(-5,0);p.G.Hero.Position=home+new Vec2(0,-5);
            var worker=s.Folk.People[0];worker.Stage=VillagerStage.Settled;worker.Job=Job.Builder;worker.Position=home+new Vec2(-5,-5);
            worker.Elevation=map.Elevation(worker.Position);
            s.Bag.Add(ItemId.Wood,60);s.Bag.Add(ItemId.Stone,30);
            p.Run(1.2f,still:true);
            var floor=BuildingDef.Get(BuildingType.Foundation);var workbench=BuildingDef.Get(BuildingType.Workbench);
            Building foundation=null;
            for(int i=0;i<200&&foundation==null;i++)
            {
                var at=home+Vec2.FromYaw(17f*i)*(7f+.08f*i);
                var check=s.CheckPlacement(floor,at,0,map);if(!check.Ok)continue;
                var b=new Building(9000,floor,at,check.Elevation,0);
                var buildings=new List<Building>(s.Buildings){b};
                var plan=PlacementRules.Check(workbench,at,0,map,buildings,new List<Obstacle>());
                if(!plan.Ok || plan.Elevation<=map.Elevation(at)+.1f)continue;
                foundation=s.Build(floor,at,0,map,out _);
            }
            Assert.IsNotNull(foundation,"valid floor and workshop site on actual terrain");
            Vec2 elsewhere=default;bool valid=false;
            for(int i=0;i<200&&!valid;i++)
            {
                var at=home+Vec2.FromYaw(19f*i)*(12f+.1f*i);
                if(Vec2.Distance(at,foundation.Position)<6f)continue;
                if(!s.CheckMove(foundation,at,0,map).Ok)continue;
                elsewhere=at;valid=true;
            }
            Assert.IsTrue(valid,"free destination before plan");
            p.Run(1.2f,still:true);
            Assert.IsTrue(p.G.Folk.CanPlan);
            return(foundation,elsewhere,worker);
        }

        [TestCase(false,false),TestCase(false,true),TestCase(true,false),TestCase(true,true)]
        public void FoundationSupportsGuestPlanUntilCancelled(bool paid,bool demolish)
        {
            var p=new Pair();p.Enter();var s=p.H;var map=p.Game.Map;
            var (foundation,elsewhere,worker)=PrepareFoundation(p);
            var at=foundation.Position;var d=BuildingDef.Get(BuildingType.Workbench);
            int before=s.Resources().Count(ItemId.Wood);
            int guestBefore=p.G.Bag.Count(ItemId.Wood);
            p.G.Mark(d,at,0,p.There,out var marked);Assert.IsTrue(marked.Ok,marked.Message);
            p.Run(1.2f,still:true);Assert.AreEqual(1,s.Folk.Plans.Count);
            var plan=s.Folk.Plans[0];Assert.That(plan.Site.Elevation,Is.EqualTo(foundation.Elevation+foundation.Def.Height).Within(.01f));
            var job=new RaisePlan(s,worker,plan);
            if(paid){Assert.IsFalse(job.Strike());Assert.IsTrue(plan.Paid);}
            p.Run(1.2f,still:true);
            int pendingWood=s.Resources().Count(ItemId.Wood);
            Assert.AreEqual(before-(paid?d.Cost.Parts[0].Count:0),pendingWood);
            var guestFloor=Same(p.G,foundation);
            var preview=p.G.CheckMove(guestFloor,elsewhere,0,p.There);
            bool allowed=demolish?s.Demolish(foundation,out _):s.Move(foundation,elsewhere,0,map,out _);
            if(allowed)
            {
                // Baseline: actual builder can finish the orphaned site at the saved top elevation.
                for(int i=0;i<100 && s.Folk.Plans.Contains(plan);i++)job.Strike();
                float height=plan.Site.Elevation-map.Elevation(at);
                TestContext.WriteLine($"Orphan plan: paid={paid} demolish={demolish} finished={s.Buildings.Contains(plan.Site)} elevationAboveGround={height:F3}");
            }
            Assert.IsFalse(allowed,"foundation must not be removed or moved while a planned building depends on it");
            Assert.AreEqual(PlacementError.Locked,preview.Error,"guest preview rejects moving supporting foundation");
            Assert.AreEqual(pendingWood,s.Resources().Count(ItemId.Wood),"failed removal costs nothing");
            Assert.AreEqual(at,foundation.Position);Assert.AreEqual(1,s.Folk.Plans.Count);

            // Existing save data preserves the dependency and paid status; guest cancellation refunds at most once.
            var loaded=SaveCodec.Decode(SaveCodec.Encode(s),s.Config,map.Grid);loaded.Folk.Enter(map);
            var savedFloor=Same(loaded,foundation);
            Assert.AreEqual(PlacementError.Locked,loaded.CheckMove(savedFloor,elsewhere,0,map).Error);
            Assert.IsFalse(loaded.Demolish(savedFloor,out _));
            Assert.AreEqual(paid,loaded.Folk.Plans[0].Paid);
            p.G.Cancel(p.G.Folk.Plans[0]);p.Run(1.2f,still:true);
            Assert.AreEqual(0,s.Folk.Plans.Count);Assert.AreEqual(0,p.G.Folk.Plans.Count);
            int returned=paid?d.Cost.Parts[0].Count:0;
            Assert.AreEqual(before-returned,s.Resources().Count(ItemId.Wood));
            Assert.AreEqual(guestBefore+returned,p.G.Bag.Count(ItemId.Wood),"guest who cancelled receives actual refund");
            Assert.AreEqual(before+guestBefore,s.Resources().Count(ItemId.Wood)+p.G.Bag.Count(ItemId.Wood),"cancelled paid plan returns exact wood once");
            s.Cancel(plan);p.Run(1.2f,still:true);
            Assert.AreEqual(before+guestBefore,s.Resources().Count(ItemId.Wood)+p.G.Bag.Count(ItemId.Wood));
            Assert.IsTrue(s.CheckMove(foundation,elsewhere,0,map).Ok);
            if(demolish)Assert.IsTrue(s.Demolish(foundation,out _));
            else Assert.IsTrue(s.Move(foundation,elsewhere,0,map,out _));
            p.Run(1.2f,still:true);
            Assert.AreEqual(demolish?0:1,s.Buildings.FindAll(x=>x.Def.Type==BuildingType.Foundation).Count);
            Assert.AreEqual(demolish?0:1,p.G.Buildings.FindAll(x=>x.Def.Type==BuildingType.Foundation).Count);
        }

        [TestCase(false),TestCase(true)]
        public void GuestCannotRemoveFoundationBeforeItsOwnPlanArrives(bool demolish)
        {
            var p=new Pair();p.Enter();var s=p.H;
            var (foundation,elsewhere,worker)=PrepareFoundation(p);
            var at=foundation.Position;var guestFloor=Same(p.G,foundation);
            p.G.Mark(BuildingDef.Get(BuildingType.Workbench),at,0,p.There,out var marked);
            Assert.IsTrue(marked.Ok);Assert.AreEqual(0,p.G.Folk.Plans.Count,"planned site still in transit");
            int before=s.Resources().Count(ItemId.Wood);
            // The two deeds arrive together at the host. The guest cannot see its own plan yet.
            bool queued=demolish?p.G.Demolish(guestFloor,out _):p.G.Move(guestFloor,elsewhere,0,p.There,out _);
            Assert.IsTrue(queued,"local mirror has not received the plan");
            p.Run(2f,still:true);
            TestContext.WriteLine($"Stale guest: demolish={demolish}, foundationExists={s.Buildings.Contains(foundation)}, moved={!at.Equals(foundation.Position)}, plans={s.Folk.Plans.Count}");
            Assert.IsTrue(s.Buildings.Contains(foundation),"host rejects demolition of support");
            Assert.AreEqual(at,foundation.Position,"host rejects stale pending move");
            Assert.AreEqual(before,s.Resources().Count(ItemId.Wood));
            Assert.AreEqual(1,s.Folk.Plans.Count);Assert.AreEqual(1,p.G.Folk.Plans.Count);
        }

        [Test] public void HorseCarriesOnlyOne()
        {
            var p = new Pair();
            p.Enter();
            Assert.IsTrue(p.G.Steed.Mount());
            p.Run(0.6f);
            Assert.AreSame(p.H.Friends[0], p.H.Steed.Rider);
            Assert.IsFalse(p.H.Steed.Mount(), "на занятого не сесть");
            p.G.Steed.Dismount();
            p.Run(0.6f);
            Assert.IsNull(p.H.Steed.Rider);
            Assert.IsTrue(p.H.Steed.Mount());
            p.Run(0.6f);
            Assert.AreSame(p.G.Friends[0], p.G.Steed.Rider);
            Assert.IsFalse(p.G.Steed.Mount());
        }

        [Test] public void EveryPlayerRidesTheirOwnHorse()
        {
            var p = new Pair();
            p.Enter();
            var wild = p.H.Stud.All[2];
            p.G.Hero.Position = wild.Position + new Vec2(1.5f, 0f);
            p.H.Hero.Position = p.H.Steed.Position;
            p.G.Bag.Add(ItemId.Food, 5);
            Assert.IsTrue(p.H.Steed.Mount());
            p.Run(6f);
            for (int i = 0; i < 1200 && p.G.Stud.All[2].Wild; i++)
            {
                // Подходит шагом: от рывка она унеслась бы.
                var to = p.G.Stud.All[2].Position - p.G.Hero.Position;
                if (to.Length > 1.7f) p.G.Hero.Position += to.Normalized * 0.17f;
                else p.G.Stud.Treat(p.G.Stud.All[2]);
                p.Run(0.1f);
            }
            Assert.IsTrue(wild.Owned && p.G.Stud.All[2].Owned, $"доверие {wild.Trust}");
            Assert.IsTrue(p.G.Stud.All[2].Mount(), "друг едет на своей");
            p.Run(0.8f);
            Assert.AreSame(p.H.Friends[0], wild.Rider);
            Assert.IsTrue(p.H.Steed.Ridden, "а хозяин на своей");
            Assert.AreSame(p.G.Friends[0], p.G.Stud.All[0].Rider);
            p.G.Steed.Carry(p.G.Steed.Position + new Vec2(3f, 0f), p.G.Steed.Elevation);
            p.Run(0.6f);
            Assert.That(Vec2.Distance(wild.Position, p.G.Steed.Position), Is.LessThan(1f));
            p.G.Steed.Dismount();
            p.Run(0.6f);
            Assert.IsNull(wild.Rider);
            Assert.IsTrue(p.H.Steed.Ridden);
        }

        [Test] public void PoseDeltasNeverAccumulateCentimetreError()
        {
            var old=new Snap { Position=new Vec2(850.267f,-500.125f), Elevation=41.512f, Yaw=359.8f, Extra=100f, Speed=1.5f };
            Snap wire=default;
            int total=0, complete=0;
            for(int i=0;i<500;i++)
            {
                var next=old;
                next.Position+=new Vec2(.034f,-.073f);
                next.Yaw=(next.Yaw+1.7f)%360f;
                next.Time+=.0833f;
                if(i%50==0){next.Part++;next.Extra-=3.25f;}
                var w=new WireWriter(); PoseDelta.Write(w,old,next,i%12==0);
                var full=new WireWriter(); next.Write(full);
                total+=w.Length;complete+=full.Length;
                var r=new WireReader(w.ToArray());
                wire=PoseDelta.Read(r,wire,i,i!=0,out bool valid);
                Assert.IsTrue(valid); Assert.IsTrue(r.End);
                Assert.That(Vec2.Distance(next.Position,wire.Position),Is.LessThan(.009f));
                Assert.That(MathF.Abs(Angles.Delta(next.Yaw,wire.Yaw)),Is.LessThan(.006f));
                Assert.AreEqual(next.Part,wire.Part);Assert.That(wire.Extra,Is.EqualTo(next.Extra).Within(.01f));
                old=next;
            }
            TestContext.WriteLine($"500 поз: {total} Б вместо {complete} Б");
            Assert.That(total,Is.LessThan(complete*.65f));
        }

        [Test] public void CadencePreservesActionAndThrottlesDistantMotion()
        {
            var old = new Snap { Position = new Vec2(10, 20), Yaw = 359, Extra = 100, Flags = 1 };
            var move = old; move.Position += new Vec2(0.3f, 0); move.Yaw = 1;
            Assert.IsTrue(PoseCadence.Due(old, 0, move, 0.09f, true));
            Assert.IsFalse(PoseCadence.Due(old, 0, move, 0.09f, false));
            Assert.IsTrue(PoseCadence.Due(old, 0, move, 0.31f, false));
            move.Act = 1;
            Assert.IsTrue(PoseCadence.Due(old, 0, move, 0.09f, false), "атака передаётся немедленно");
            move = old; move.Extra = 95;
            Assert.IsTrue(PoseCadence.Due(old, 0, move, 0.09f, false), "ранение передаётся немедленно");
            Assert.IsFalse(PoseCadence.Due(old, 0, old, 0.1f, true));
            Assert.IsTrue(PoseCadence.Due(old, 0, old, 0.36f, true), "периодический абсолютный кадр");
        }

        [Test] public void SparseFramesDoNotDeleteIdleOrFarEnemies()
        {
            var p = new Pair();
            p.Enter();
            var at = p.H.Hero.Position + new Vec2(200f, 0f);
            var def=ZombieDef.Get(ZombieType.Ordinary);
            for(int i=0;i<30;i++) p.H.Enemies.Add(new Enemy { Id=9000+i, Def=def, Brain=new ZombieBrain(def,(ulong)i+1),
                Position=at+new Vec2(i,0f), Elevation=10f, Health=100f });
            p.Run(1.5f, true);
            Assert.AreEqual(30,p.G.Enemies.FindAll(e=>e.Alive).Count);
            int hostBefore=p.Wire.Host.Bytes, guestBefore=p.Wire.Guest.Bytes;
            p.Run(6f, true);
            float down=(p.Wire.Host.Bytes-hostBefore)/6f, up=(p.Wire.Guest.Bytes-guestBefore)/6f;
            TestContext.WriteLine($"30 неподвижных врагов: хозяин {down:0} Б/с, гость {up:0} Б/с");
            Assert.That(down,Is.LessThan(4000f));
            Assert.That(up,Is.LessThan(250f));
            Assert.AreEqual(30,p.G.Enemies.FindAll(e=>e.Alive).Count,"пропущенная поза не удаляет врага");
            var e0=p.H.Enemies.Find(e=>e.Id==9000);
            e0.Position += new Vec2(2f,0);
            p.Run(1.4f,true);
            var mirrored=p.G.Enemies.Find(e=>e.Id==9000);
            Assert.That(Vec2.Distance(e0.Position,mirrored.Position),Is.LessThan(.1f));
            p.H.Enemies.Remove(e0);
            p.Run(1.5f,true);
            Assert.IsFalse(p.G.Enemies.Exists(e=>e.Id==9000 && e.Alive),"полный кадр удаляет ушедший объект");
        }

        sealed class EditedMap : IMapFiles
        {
            readonly IMapFiles _files=TestMap.Files;
            public byte[] Bytes(string name) => _files.Bytes(name);
            public string Text(string name) { var t=_files.Text(name); return name=="Asset_Catalog.json"?t+"\n":t; }
        }

        [Test] public void MismatchedMapIsRefusedBeforeGuestEnters()
        {
            var same=TestMap.Fresh();
            Assert.AreEqual(same.NetworkFingerprint,TestMap.Fresh().NetworkFingerprint);
            var changed=new MapData(new EditedMap());
            Assert.AreNotEqual(same.NetworkFingerprint,changed.NetworkFingerprint);
            var p=new Pair(guestMap:changed);
            p.Run(2f);
            Assert.IsFalse(p.Guest.Ready);
            StringAssert.Contains("Карты игры различаются",p.Guest.Refused);
        }

        [Test] public void TrafficFitsAPhone()
        {
            var p = new Pair();
            p.Enter();
            p.H.Cycle.Restore(DayPhase.Day, 10, 599.5f); p.H.Raids.Summon(16); // Толпа, какая бывает после победы: самый большой поток.
            p.Run(40f);
            Assert.That(p.H.Enemies.Count, Is.GreaterThan(20));
            int bytes = p.Wire.Host.Bytes, count = p.Wire.Host.Count;
            for (int i = 0; i < 10; i++) { p.H.Heart.Health = 1200f; p.H.Hero.Health = p.G.Hero.Health = 100f; p.Run(1f); }
            float rate = (p.Wire.Host.Bytes - bytes) / 10240f, messages = (p.Wire.Host.Count - count) / 10f;
            TestContext.WriteLine($"{rate:0.0} КБ/с, {messages:0} сообщений/с, самое большое {p.Wire.Host.Biggest} Б");
            Assert.That(rate, Is.LessThan(24f));
            Assert.That(messages, Is.LessThan(40f));
        }

        static byte[] Say(VoiceEncoder e, float[] pcm) { var all = new List<byte[]>(); e.Encode(pcm, 0f, all); return all.Count > 0 ? VoiceBundle.Join(all) : null; }
        static byte[] Last(VoiceEncoder e, float[] pcm) { var all = new List<byte[]>(); e.Encode(pcm, 0f, all); return all.Count > 0 ? all[all.Count - 1] : null; }

        /// <summary>Сеть 2G: 7 КБ/с, полсекунды туда и обратно, рывки. Идёт десятая ночь, оба бегут и говорят без остановки.</summary>
        [Test] public void WeakNetworkKeepsTheFriendMovingAndTalking()
        {
            var p = new Pair();
            p.Enter();
            p.H.Cycle.Restore(DayPhase.Day, 10, 599.5f); p.H.Raids.Summon(10);
            p.Run(30f);
            p.Wire.Speed = 7000f; p.Wire.Delay = 0.25f; p.Wire.Jitter = 0.15f;
            p.Wire.Stall = t => t % 20f > 18.8f;
            var home = p.H.Hero.Position;
            var enc = new[] { new VoiceEncoder(), new VoiceEncoder() };
            var dec = new[] { new VoiceDecoder(), new VoiceDecoder() };
            var ear = new[] { new VoiceQueue(), new VoiceQueue() };
            var pack = new[] { new List<byte[]>(), new List<byte[]>() };
            p.Host.Heard += (n, d) => { foreach (var x in VoiceBundle.Split(d)) ear[0].Push(dec[0].Decode(x), dec[0].Started); };
            p.Guest.Heard += (n, d) => { foreach (var x in VoiceBundle.Split(d)) ear[1].Push(dec[1].Decode(x), dec[1].Started); };
            var pcm = new float[VoiceEncoder.Frame];
            float worst = 0f, gap = 0f, jump = 0f, hush = 0f, talk = 0f, sum = 0f; int steps = 0, k = 0;
            Vec2 seen = default; float voice = 0f; int from = p.Wire.Host.Bytes, back = p.Wire.Guest.Bytes;
            var out48 = new float[1600];
            var history = new Queue<Vec2>();
            for (float t = 0f; t < 60f; t += 1f / 30f)
            {
                p.H.Heart.Health = 1200f; p.H.Hero.Health = p.G.Hero.Health = 100f;
                // Хозяин бежит по кругу, гость смотрит на него.
                float a = t * 0.8f;
                p.HostSpeed = 4f;
                p.H.Hero.Position = home + new Vec2(MathF.Cos(a) * 5f, MathF.Sin(a) * 5f);
                for (voice += 1f / 30f; voice >= 0.04f; voice -= 0.04f, k++)
                {
                    for (int i = 0; i < pcm.Length; i++) pcm[i] = 0.15f * MathF.Sin((k * pcm.Length + i) * 0.09f) * (0.6f + 0.4f * MathF.Sin(k * 0.7f));
                    for (int s = 0; s < 2; s++)
                    {
                        enc[s].Weak = s == 0 ? p.Host.Weak : p.Guest.Weak;
                        enc[s].Encode(pcm, 0f, pack[s]);
                        if (enc[s].Weak && pack[s].Count < 2 || pack[s].Count == 0) continue;
                        if (s == 0) p.Host.Speak(VoiceBundle.Join(pack[s])); else p.Guest.Speak(VoiceBundle.Join(pack[s]));
                        pack[s].Clear();
                    }
                }
                p.Run(1f / 31f);
                foreach (var q in ear) { Array.Clear(out48, 0, out48.Length); q.Mix(out48, 1, 48000); if (t > 5f) { talk += 1f; if (!q.Speaking) hush += 1f; } }
                history.Enqueue(p.H.Hero.Position);
                var at = p.G.Friends[0].Position;
                if (t > 5f)
                {
                    float moved = Vec2.Distance(at, seen);
                    gap = moved < 0.01f ? gap + 1f / 30f : 0f;
                    worst = Math.Max(worst, gap);
                    jump = Math.Max(jump, moved);
                    float lag = 99f; foreach (var h in history) lag = Math.Min(lag, Vec2.Distance(h, at));
                    sum += lag; steps++;
                }
                seen = at;
            }
            TestContext.WriteLine($"друг стоял самое долгое {worst:0.00} с, самый большой шаг {jump:0.00} м, в стороне от пути {sum / steps:0.00} м, провалы голоса {hush / talk * 100f:0}%, запас голоса {ear[0].Spare:0.00}/{ear[1].Spare:0.00} с");
            TestContext.WriteLine($"от хозяина {(p.Wire.Host.Bytes - from) / 61440f:0.0} КБ/с, от гостя {(p.Wire.Guest.Bytes - back) / 61440f:0.0} КБ/с, письмо туда и обратно {p.Host.Round:0.00} с, самая долгая дорога {p.Wire.Guest.Queued:0.0} с");
            Assert.That(worst, Is.LessThan(1.6f), "друг замирает только в самой заминке");
            Assert.That(jump, Is.LessThan(1.2f), "и не телепортируется");
            Assert.That(hush / talk, Is.LessThan(0.12f), "речь слышна");
            Assert.That(p.Wire.Guest.Queued, Is.LessThan(3f), "очередь не копится");
        }

        /// <summary>Свой голос из динамика друга назад не уходит, а живая речь поверх него проходит.</summary>
        [Test] public void EchoIsNotSentBackButSpeechIs()
        {
            var e = new VoiceEncoder();
            var pcm = new float[VoiceEncoder.Frame];
            var packets = new List<byte[]>();
            float[] Tone(int k, float loud) { for (int i = 0; i < pcm.Length; i++) pcm[i] = loud * MathF.Sin((k * pcm.Length + i) * 0.1f); return pcm; }
            for (int k = 0; k < 50; k++) e.Encode(Tone(k, 0.012f), 0.1f, packets);
            packets.Clear();
            for (int k = 0; k < 50; k++) e.Encode(Tone(k, 0.012f), 0.1f, packets);
            Assert.AreEqual(0, packets.Count, "остаток эха");
            for (int k = 0; k < 25; k++) e.Encode(Tone(k, 0.08f), 0.1f, packets);
            Assert.That(packets.Count, Is.GreaterThan(23), "говорят оба");
        }

        /// <summary>Первый слог не теряется, а запас голоса растёт только от провалов.</summary>
        [Test] public void VoiceKeepsTheFirstSyllableAndAdaptsItsReserve()
        {
            var e = new VoiceEncoder(); var d = new VoiceDecoder();
            var pcm = new float[VoiceEncoder.Frame];
            var packets = new List<byte[]>();
            for (int k = 0; k < 5; k++) e.Encode(pcm, 0f, packets);
            Assert.AreEqual(0, packets.Count);
            for (int i = 0; i < pcm.Length; i++) pcm[i] = 0.2f * MathF.Sin(i * 0.1f);
            e.Encode(pcm, 0f, packets);
            Assert.AreEqual(3, packets.Count);
            Assert.AreEqual(1, packets[0][6]); Assert.AreEqual(0, packets[1][6]);
            var q = new VoiceQueue();
            float calm = q.Spare;
            foreach (var x in packets) { var s = d.Decode(x); q.Push(s, d.Started); }
            var sound = new float[4800];
            q.Mix(sound, 1, 48000);
            Assert.IsTrue(q.Speaking);
            for (int i = 0; i < 6; i++) q.Mix(new float[4800], 1, 48000);
            Assert.IsFalse(q.Speaking);
            packets.Clear();
            e.Encode(pcm, 0f, packets);
            q.Push(d.Decode(packets[0]), d.Started);
            Assert.That(q.Spare, Is.GreaterThan(calm), "провал посреди фразы");
            for (int i = 0; i < 40; i++) q.Push(new float[VoiceDecoder.Frame], true);
            Assert.That(q.Spare, Is.EqualTo(0.08f).Within(0.001f));
            Assert.That(q.Waiting, Is.LessThan(0.9f), "лишнее не копится");
        }

        /// <summary>Слоги с гласными и паузами: громкость как у живой речи, а не ровный гул.</summary>
        static void Syllables(float[] pcm, int k, float level)
        {
            for (int i = 0; i < pcm.Length; i++)
            {
                float t = (k * pcm.Length + i) / (float)VoiceEncoder.Rate, word = MathF.Max(0f, MathF.Sin(t * 14f)) * (t % 2.4f < 1.9f ? 1f : 0f);
                pcm[i] = level * 2f * word * (0.7f * MathF.Sin(t * 1130f) + 0.45f * MathF.Sin(t * 3390f) + 0.2f * MathF.Sin(t * 9300f)) + level * 0.01f * MathF.Sin(t * 5100f);
            }
        }

        /// <summary>Микрофоны телефонов отличаются по громкости в десятки раз, а друг обязан звучать одинаково хорошо.</summary>
        [Test] public void QuietMicrophoneSoundsAsLoudAsALoudOne()
        {
            float low = 9f, high = 0f;
            foreach (float level in new[] { 0.08f, 0.02f, 0.006f, 0.002f })
            {
                var e = new VoiceEncoder(); var d = new VoiceDecoder(); var q = new VoiceQueue();
                var pcm = new float[VoiceEncoder.Frame]; var ear = new float[VoiceDecoder.Frame]; var packs = new List<byte[]>();
                double sum = 0; int n = 0; float top = 0f;
                for (int k = 0; k < 250; k++)
                {
                    Syllables(pcm, k, level);
                    packs.Clear(); e.Encode(pcm, 0f, packs);
                    foreach (var x in packs) q.Push(d.Decode(x), d.Started);
                    Array.Clear(ear, 0, ear.Length); q.Mix(ear, 1, VoiceDecoder.Rate);
                    if (k < 60) continue;
                    foreach (float v in ear) { sum += v * v; n++; top = MathF.Max(top, MathF.Abs(v)); }
                }
                float loud = (float)Math.Sqrt(sum / n);
                TestContext.WriteLine($"микрофон {level}: друг слышит {loud:0.000}, пик {top:0.00}");
                Assert.That(loud, Is.GreaterThan(level > 0.005f ? 0.1f : 0.055f), $"микрофон {level}"); Assert.That(top, Is.LessThanOrEqualTo(1f));
                low = MathF.Min(low, loud); high = MathF.Max(high, loud);
            }
            // Микрофоны различались в сорок раз.
            Assert.That(high / low, Is.LessThan(2.5f), "громкость почти не зависит от телефона");
        }

        [Test] public void SteadyNoiseIsNotSentAsSpeech()
        {
            var e = new VoiceEncoder(); var rng = new Random(5); var pcm = new float[VoiceEncoder.Frame]; var packs = new List<byte[]>();
            for (int k = 0; k < 400; k++) { for (int i = 0; i < pcm.Length; i++) pcm[i] = (float)(rng.NextDouble() - 0.5) * 0.02f; if (k == 200) packs.Clear(); e.Encode(pcm, 0f, packs); }
            Assert.That(packs.Count, Is.LessThan(10), "ровный шум вентилятора другу не нужен");
        }

        [Test] public void FriendLearnsWhyTheMicrophoneIsSilent()
        {
            foreach (MicState state in Enum.GetValues(typeof(MicState)))
                foreach (var x in VoiceBundle.Split(VoiceBundle.Join(state))) { Assert.IsTrue(VoiceBundle.IsState(x, out var got)); Assert.AreEqual(state, got); }
            var e = new VoiceEncoder(); var pcm = new float[VoiceEncoder.Frame]; Syllables(pcm, 3, 0.05f);
            foreach (var x in VoiceBundle.Split(Say(e, pcm))) Assert.IsFalse(VoiceBundle.IsState(x, out _), "речь состоянием не считается");
            Assert.Throws<FormatException>(() => new VoiceDecoder().Decode(new[] { (byte)MicState.Muted }), "старая версия такой отрезок пропускает");
        }

        [Test] public void VoiceReachesTheOtherSide()
        {
            var p = new Pair();
            p.Enter();
            var pcm = new float[VoiceEncoder.Frame];
            float[] fromGuest = null, fromHost = null;
            var guestDecoder = new VoiceDecoder(); var hostDecoder = new VoiceDecoder();
            p.Host.Heard += (n, d) => { Assert.AreEqual(1, n); foreach (var x in VoiceBundle.Split(d)) fromGuest = guestDecoder.Decode(x); };
            p.Guest.Heard += (n, d) => { Assert.AreEqual(0, n); foreach (var x in VoiceBundle.Split(d)) fromHost = hostDecoder.Decode(x); };
            VoiceEncoder a = new VoiceEncoder(), b = new VoiceEncoder();
            Assert.IsNull(Say(a, pcm), "тишина не передаётся");
            for (int k = 0; k < 20; k++)
            {
                for (int i = 0; i < pcm.Length; i++) pcm[i] = 0.2f * MathF.Sin((k * pcm.Length + i) * 0.13f);
                p.Guest.Speak(Say(a, pcm));
                p.Host.Speak(Say(b, pcm));
                p.Run(0.04f);
            }
            p.Run(0.5f);
            foreach (var heard in new[] { fromGuest, fromHost })
            {
                Assert.IsNotNull(heard);
                Assert.AreEqual(VoiceDecoder.Frame, heard.Length);
                // Opus has algorithmic delay: an unshifted waveform comparison would be incorrect.
                float max = 0;
                for (int i = 0; i < heard.Length; i++) max = MathF.Max(max, MathF.Abs(heard[i]));
                Assert.That(max, Is.GreaterThan(0.03f), "оба голоса декодированы");
            }
            var q = new VoiceQueue();
            for (int i = 0; i < 4; i++) q.Push(fromHost);
            var sound = new float[2048];
            q.Mix(sound, 2, 48000);
            Assert.IsTrue(q.Speaking);
            Assert.That(Array.Exists(sound, f => MathF.Abs(f) > 0.05f), "голос попал в звук");
            for (int i = 0; i < 20; i++) q.Mix(new float[2048], 2, 48000);
            Assert.IsFalse(q.Speaking);
        }

        [Test] public void FullDuplexQuietSpeechAndSmallPackets()
        {
            var a = new VoiceEncoder(); var b = new VoiceEncoder();
            var pcm = new float[VoiceEncoder.Frame];
            Assert.IsNull(Say(a, pcm));
            int bytes = 0;
            var decode = new VoiceDecoder();
            byte[] previous = null;
            for (int k = 0; k < 25; k++)
            {
                for (int i = 0; i < pcm.Length; i++) pcm[i] = 0.012f * MathF.Sin((k * pcm.Length + i) * 0.1f);
                var packet = Last(a, pcm);
                Assert.IsNotNull(packet, "собеседник не должен отключать тихий голос");
                Assert.IsNotNull(Say(b, pcm));
                bytes += packet.Length;
                var samples = decode.Decode(packet);
                Assert.AreEqual(VoiceDecoder.Frame, samples.Length);
                if (previous != null) Assert.AreEqual(0, decode.Decode(previous).Length, "дубликат не проигрывается");
                previous = packet;
            }
            Assert.That(bytes, Is.LessThan(3000), "меньше 3 КБ за секунду речи без транспорта");
        }

        [Test] public void StereoMicrophoneDownmixIsNotInterleavedAsMono()
        {
            var raw = new float[VoiceEncoder.Frame * 2];
            var mono = new float[VoiceEncoder.Frame];
            for (int i = 0; i < mono.Length; i++) { raw[2*i] = 0.2f; raw[2*i+1] = 0.4f; }
            VoiceCapture.ToMono(raw, 2, mono);
            foreach (float f in mono) Assert.That(f, Is.EqualTo(0.3f).Within(1e-6f));
        }

        [Test] public void VoiceLossAndRestartDoNotBuildALongQueue()
        {
            var e = new VoiceEncoder(); var d = new VoiceDecoder();
            var pcm = new float[VoiceEncoder.Frame];
            for (int i = 0; i < pcm.Length; i++) pcm[i] = 0.1f * MathF.Sin(i * 0.17f);
            var first = Last(e, pcm);
            Assert.AreEqual(VoiceDecoder.Frame, d.Decode(first).Length);
            Last(e, pcm); // deliberately drop a frame
            var next = Last(e, pcm);
            Assert.AreEqual(2 * VoiceDecoder.Frame, d.Decode(next).Length);
            Assert.AreEqual(0, d.Decode(next).Length);
            for (int i = 0; i < 8; i++) Last(e, pcm);
            Assert.AreEqual(VoiceDecoder.Frame, d.Decode(Last(e, pcm)).Length, "длинный провал не проигрывается заново");
            e.Reset();
            Assert.AreEqual(VoiceDecoder.Frame, d.Decode(Last(e, pcm)).Length, "новая сессия после mute/reconnect");
        }

        /// <summary>Тот же сервер, что в Cloudflare, запущенный рядом. Без него тест пропускается: KOTD_ROOM=ws://127.0.0.1:8787.</summary>
        [Test] public void RealRoomCarriesTheGame()
        {
            string server = Environment.GetEnvironmentVariable("KOTD_ROOM");
            if (string.IsNullOrEmpty(server)) Assert.Ignore("сервер не запущен");
            using (var host = RoomLink.Host(server, "Хозяин"))
            {
                for (int i = 0; i < 100 && !host.Open; i++) Thread.Sleep(100);
                Assert.IsTrue(host.Open, host.Problem);
                Assert.AreEqual(8, host.Id.Length);
                using (var guest = RoomLink.Join(server, "Гость", host.Id, "device-0001"))
                {
                    var p = new Pair(host, guest);
                    p.Enter();
                    p.G.Bag.Add(ItemId.Wood, 5);
                    p.G.DropSlot(0);
                    p.Run(3f);
                    Assert.AreEqual(1, p.H.Piles.Count);
                    Assert.AreEqual(1, p.G.Piles.Count);
                }
            }
            using (var stray = RoomLink.Join(server, "Чужой", "00000001"))
            {
                for (int i = 0; i < 100 && stray.State != LinkState.Refused; i++) Thread.Sleep(100);
                Assert.AreEqual(LinkState.Refused, stray.State);
                StringAssert.Contains("ID", stray.Problem);
            }
        }

        /// <summary>Хозяин возвращается в ту же комнату: после обрыва и после перезапуска игры.</summary>
        [Test] public void HostReturnsToHisRoom()
        {
            string server = Environment.GetEnvironmentVariable("KOTD_ROOM");
            if (string.IsNullOrEmpty(server)) Assert.Ignore("сервер не запущен");
            void Opened(RoomLink l) { for (int i = 0; i < 180 && !l.Open; i++) Thread.Sleep(100); Assert.IsTrue(l.Open, l.State + ": " + l.Problem); }
            string id, key;
            using (var host = RoomLink.Host(server, "Хозяин")) { Opened(host); id = host.Id; key = host.Key; }
            for (int k = 0; k < 3; k++)
                using (var again = RoomLink.Host(server, "Хозяин", id, key)) { Opened(again); Assert.AreEqual(id, again.Id); if (k == 1) Thread.Sleep(9000); Assert.IsTrue(again.Open, "связь держится: " + again.Problem); }
        }
    }
}
