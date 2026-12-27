using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Гость в мире друга. Здесь живёт копия мира: свой герой ходит и бьёт сразу, его дела уходят хозяину, а всё остальное показывается
    /// таким, каким его прислал хозяин.
    /// </summary>
    public sealed class GuestSide : IWorldOwner
    {
        sealed class Body { public Enemy Enemy; public readonly Track Track = new Track(); public float Health; }

        readonly ILink _link;
        readonly GameConfig _config;
        readonly MapData _map;
        readonly string _device, _name;
        readonly WorldSections _sections = new WorldSections();
        readonly Dictionary<int, Body> _bodies = new Dictionary<int, Body>();
        readonly Dictionary<int, Track> _folk = new Dictionary<int, Track>();
        readonly Dictionary<int,Snap> _enemyWire = new Dictionary<int,Snap>(), _folkWire = new Dictionary<int,Snap>();
        readonly Track[] _horses = NewTracks();
        readonly Dictionary<int, Snap> _horseWire = new Dictionary<int, Snap>();
        static Track[] NewTracks() { var t = new Track[Stud.Count]; for (int i = 0; i < t.Length; i++) t[i] = new Track(); return t; }
        readonly Queue<(float t, WireReader body, bool world)> _news = new Queue<(float, WireReader, bool)>();
        readonly Dictionary<int, int[]> _stock = new Dictionary<int, int[]>();
        readonly WireWriter _deeds = new WireWriter();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>(), _rocks = new List<VhmpRecord>();
        readonly List<int> _gone = new List<int>();
        readonly HashSet<int> _heard = new HashSet<int>(), _presentPlayers = new HashSet<int>();
        Snap _sentHero, _sentHorse;
        bool _poseSent, _sentRiding, _armoryPending;
        float _sentPoseAt;
        RemoteClock _clock = new RemoteClock();
        readonly LinkPace _pace = new LinkPace();
        float _hostTime = -1f, _hostAt;
        uint _epoch;
        float _now = 1f, _pose, _flush, _own, _knock;
        string _saved;
        bool _hostOn, _welcome;

        public GameSession Session { get; private set; }
        /// <summary>Хозяин на связи и прислал мир: можно играть.</summary>
        public bool Ready => _link.Open && _hostOn && _welcome;
        /// <summary>Мир молчит: хозяин свернул игру.</summary>
        public bool Silent => Ready && _now - _heardAt > 2.5f;
        float _heardAt;
        public bool HostHere => _hostOn;
        /// <summary>Почему хозяин не пустил.</summary>
        public string Refused { get; private set; }
        /// <summary>Сеть не успевает: голос пора упростить.</summary>
        public bool Weak => _link.Backlog > 0.2f || _pace.Weak(_now);
        /// <summary>За сколько письмо доходит до хозяина и обратно, с.</summary>
        public float Round => _pace.Round;
        public string HostName { get; private set; } = "Друг";
        /// <summary>Мир готов: новый или другой, чем был.</summary>
        public event Action<GameSession> Entered;
        /// <summary>Заговорил кто-то из игроков: номер и сжатая речь.</summary>
        public event Action<int, byte[]> Heard;
        public void Speak(byte[] speech) { if (!Ready) return; var w = new WireWriter(Msg.Voice); w.Bytes(speech); _link.Send(w.ToArray()); }

        public GuestSide(ILink link, GameConfig config, MapData map, string device, string name) { _link = link; _config = config; _map = map; _device = device; _name = name; }

        readonly Dictionary<int, Track> _beasts = new Dictionary<int, Track>();
        readonly Dictionary<int, Snap> _beastWire = new Dictionary<int, Snap>();
        readonly Dictionary<int, Track> _dragons = new Dictionary<int, Track>(), _wagons = new Dictionary<int, Track>();

        // ---------------------------------------------------------------- кадр

        /// <summary>До шага игры: что прислал хозяин.</summary>
        public void Receive(float dt)
        {
            _now += dt;
            if (Ready) Stock();
            while (_link.TryTake(out var p))
                try { Take(p); }
                catch (FormatException) { }
            // Хозяин мог ещё не вернуться в игру из мессенджера: стучимся, пока не ответит.
            if (_link.Open && _hostOn && !_welcome && Refused == null && (_knock -= dt) <= 0f) Knock();
            if (Session == null || !Ready) return;
            float t = _clock.At(_now, dt);
            foreach (var f in Session.Friends) if (f.Track.Any) f.Shown = f.Track.At(t);
            Bodies(t, dt);
            foreach (var kv in _beasts) if (kv.Value.Any && Session.Wild.Get(kv.Key) is Beast beast) Session.Wild.Mirror(beast, kv.Value.At(t), dt);
            foreach (var kv in _dragons) if (kv.Value.Any) Session.Sky.Mirror(kv.Key, kv.Value.At(t));
            foreach (var v in Session.Folk.People)
            {
                if (!_folk.TryGetValue(v.Def.Id, out var track) || !track.Any) continue;
                v.Shown = track.At(t);
                v.Position = v.Shown.Position;
                v.Elevation = v.Shown.Elevation;
                v.Yaw = v.Shown.Yaw;
            }
            foreach (var steed in Session.Stud.All)
            {
                if (steed.Ridden || !_horses[steed.Index].Any) continue;
                steed.Shown = _horses[steed.Index].At(t);
                steed.Position = steed.Shown.Position;
                steed.Elevation = steed.Shown.Elevation;
                steed.Yaw = steed.Shown.Yaw;
                steed.Speed = steed.Shown.Speed;
            }
            foreach (var c in Session.Realms.Caravans)
            {
                if (!_wagons.TryGetValue(c.Id, out var track) || !track.Any) continue;
                c.Shown = track.At(t);
                if (!c.Placed) c.Settle(c.Shown.Position, c.Shown.Yaw);
                c.Position = c.Shown.Position;
                c.Elevation = c.Shown.Elevation;
                c.Yaw = c.Shown.Yaw;
                c.Speed = c.Shown.Speed;
            }
            while (_news.Count > 0 && _news.Peek().t <= t)
                try { var n = _news.Dequeue(); if (n.world) { _sections.Read(Session, n.body, false); Remember(); } else while (!n.body.End) Hear((News)n.body.Byte(), n.body); }
                catch (FormatException) { }
        }

        void Bodies(float t, float dt)
        {
            foreach (var b in _bodies.Values)
            {
                var e = b.Enemy;
                if (!e.Alive || !b.Track.Any) continue;
                var s = e.Shown = b.Track.At(t);
                e.Position = s.Position;
                e.Elevation = s.Elevation;
                e.Yaw = s.Yaw;
                e.Speed = s.Speed;
                e.Struck -= dt;
                e.Health = e.Struck > 0f ? MathF.Min(e.Health, MathF.Max(0.05f, s.Extra)) : MathF.Max(0.05f, s.Extra);
                // Ранил кто-то другой: свой удар уже показан.
                if (s.Extra < b.Health - 0.5f && e.Struck <= 0f) Session.OnWoundSeen(e, new HitReport(true, b.Health - s.Extra, false, false), e.Position + Vec2.FromYaw(e.Yaw));
                b.Health = s.Extra;
                if (s.Act == (int)ZombieState.Dead) Session.MirrorDeath(e);
                else e.Brain.Mirror((ZombieState)s.Act, s.Part - 1, s.Time);
            }
        }

        /// <summary>После шага игры: своя поза и дела. horse — поза коня, если герой в седле.</summary>
        public void Send(float dt, Snap hero, Snap horse)
        {
            if (Session == null || !Ready) return;
            _flush -= dt;
            _pose -= dt;
            _own -= dt;
            // Выстрел уходит следом за позой, из которой он сделан: хозяин сверяет одно с другим.
            if (_flush <= 0f && !_armoryPending) { _flush = 1f / 15f; Stock(); Flush(); }
            // Прежнее ещё не ушло: вместо очереди из старых поз потом уйдёт одна свежая.
            if (_pose <= 0f && _link.Backlog < 0.2f || _armoryPending)
            {
                _pose = MathF.Max(0f, _pose + _pace.Every(_now));
                bool riding = Session.Steed.Ridden;
                if (!_poseSent || _armoryPending || riding != _sentRiding || PoseCadence.Due(_sentHero, _sentPoseAt, hero, _now, true)
                    || riding && PoseCadence.Due(_sentHorse, _sentPoseAt, horse, _now, true))
                {
                    var w = new WireWriter(Msg.Pose);
                    Online.Time(w, _now); hero.Write(w); w.Bool(riding);
                    if (riding) horse.Write(w);
                    Online.Time(w, _hostTime < 0f ? 0f : _hostTime + _now - _hostAt);
                    _link.Send(w.ToArray());
                    _poseSent = true; _sentPoseAt = _now; _sentRiding = riding; _sentHero = hero; _sentHorse = horse;
                }
            }
            if (_armoryPending) { _flush = 1f / 15f; _armoryPending = false; Stock(); Flush(); }
            if (_own <= 0f) { _own = 3f; SendOwn(); }
        }

        void Flush()
        {
            if (_deeds.Length == 0) return;
            var w = new WireWriter(Msg.Deeds);
            w.Append(_deeds);
            _deeds.Clear();
            _link.Send(w.ToArray());
        }

        /// <summary>Уходя, гость оставляет хозяину свою сумку: с ней он вернётся.</summary>
        public void Goodbye() { if (Session == null || !Ready) return; Stock(); Flush(); SendOwn(); }

        // ---------------------------------------------------------------- своё: сумка и здоровье

        void SendOwn()
        {
            var own = new WireWriter(1);
            var h = Session.Hero;
            own.Cm(h.Health);
            own.Cm(h.Stamina);
            own.Byte((int)h.Tool);
            var station = Session.HeroStation;
            var exit = station == null ? default : Session.Anchor(station);
            own.Place(station == null ? h.Position : exit.Entry);
            own.Cm(station == null ? h.Elevation : exit.Floor);
            own.Angle(h.Yaw);
            own.Stacks(Session.Bag.Snapshot());
            string text = Convert.ToBase64String(own.ToArray());
            if (text == _saved) return;
            _saved = text;
            var w = new WireWriter(Msg.Own);
            w.Bytes(own.ToArray());
            _link.Send(w.ToArray());
        }

        static void ReadOwn(GameSession s, WireReader r)
        {
            if (r.Byte() != 1) return;
            var h = s.Hero;
            h.Health = Num.Clamp(r.Cm(), 0f, HeroState.MaxHealth);
            h.Stamina = Num.Clamp(r.Cm(), 0f, HeroState.MaxStamina);
            var tool = (ItemId)r.Byte();
            h.Position = r.Place();
            h.Elevation = r.Cm();
            h.Yaw = r.Angle();
            s.Bag.Restore(r.Stacks());
            h.Tool = tool != ItemId.None && s.Bag.Count(tool) > 0 ? tool : ItemId.None;
            if (!h.Alive) h.Revive(s.Config.RespawnHealth);
        }

        /// <summary>Что изменилось в сундуках от рук гостя: в запас уходит разница, а не содержимое, поэтому двое не мешают друг другу.</summary>
        void Stock()
        {
            if (Session == null) return;
            foreach (var (id, store) in Stores())
            {
                if (!_stock.TryGetValue(id, out var known)) continue;
                for (int i = 0; i < Items.All.Length; i++)
                {
                    int now = store.Count(Items.All[i]), delta = now - known[i];
                    if (delta == 0) continue;
                    known[i] = now;
                    _deeds.Byte((int)Deed.Stock);
                    _deeds.UInt((uint)id);
                    _deeds.UInt((uint)Items.All[i]);
                    _deeds.Int(delta);
                }
            }
        }

        void Remember()
        {
            _stock.Clear();
            foreach (var (id, store) in Stores())
            {
                var known = new int[Items.All.Length];
                for (int i = 0; i < known.Length; i++) known[i] = store.Count(Items.All[i]);
                _stock[id] = known;
            }
        }

        /// <summary>Сундуки, амбары и кузова телег: номера у них общие.</summary>
        IEnumerable<(int Id, Inventory Store)> Stores()
        {
            foreach (var b in Session.Buildings) if (b.Storage != null) yield return (b.Id, b.Storage);
            foreach (var c in Session.Carts.All) yield return (c.Id, c.Cargo);
        }

        // ---------------------------------------------------------------- сообщения

        void Knock()
        {
            _knock = 3f;
            var w = new WireWriter(Msg.Hello, Online.Version);
            w.Text(_device);
            w.Text(_name);
            w.Text(Online.ContentRevision + "/" + _map.NetworkFingerprint);
            _link.Send(w.ToArray());
        }

        void Take(in Packet p)
        {
            switch (p.Kind)
            {
                case PacketKind.Hello: _welcome = false; _hostOn = p.HostOn; _knock = 0f; return;
                case PacketKind.Host: _hostOn = p.HostOn; _welcome = false; _knock = 0f; return;
                case PacketKind.Lost: _welcome = false; return;
                case PacketKind.Data: break;
                default: return;
            }
            var r = new WireReader(p.Data);
            switch (r.Byte())
            {
                case Msg.Refuse: Refused = r.Text(); break;
                case Msg.Welcome: Welcome(r); break;
                case Msg.World: World(r); break;
                case Msg.Voice: int who = r.Byte(); Heard?.Invoke(who, r.Bytes()); break;
                case Msg.Frame: if (Session != null && _welcome) Frame(r); break;
                case Msg.News: if (Session != null && _welcome) { float t = Online.Time(r); _news.Enqueue((t, r, false)); } break;
            }
        }

        GameSession _coming;
        void Welcome(WireReader r)
        {
            uint epoch = (uint)r.UInt();
            int seed = r.Int();
            _config.DayLength = MathF.Max(1f, r.Cm());
            HostName = Companion.CleanName(r.Text(), "Друг");
            var own = r.Bytes();
            var place = r.Place();
            float y = r.Cm(), yaw = r.Angle();
            _clock = new RemoteClock();
            _poseSent = false;
            _pace.Forget();
            _hostTime = -1f;
            _news.Clear();
            _deeds.Clear();
            _armoryPending = false;
            _folk.Clear();
            _enemyWire.Clear(); _folkWire.Clear();
            _beasts.Clear(); _beastWire.Clear();
            foreach (var h in _horses) h.Clear();
            _horseWire.Clear();
            _wagons.Clear();
            _coming = null;
            if (Session != null && epoch == _epoch) { foreach (var b in _bodies.Values) b.Track.Clear(); foreach (var f in Session.Friends) f.Track.Clear(); return; }
            _epoch = epoch;
            _saved = null;
            _bodies.Clear();
            var s = _coming = new GameSession(_config, seed, _map.Grid) { StartPosition = _map.Start.Position, Owner = this };
            s.Folk.Enter(_map);
            s.Hero.Position = place;
            s.Hero.Elevation = y;
            s.Hero.Yaw = yaw;
            if (own.Length > 0) ReadOwn(s, new WireReader(own));
        }

        void World(WireReader r)
        {
            bool all = r.Bool();
            float t = Online.Time(r);
            var s = _coming ?? Session;
            if (s == null || !all && !_welcome) return;
            if (!all) { _news.Enqueue((t, r, true)); return; }
            _sections.Read(s, r, true);
            bool entered = _coming != null;
            _coming = null;
            Session = s;
            Remember();
            _welcome = true;
            _heardAt = _now;
            if (entered) Entered?.Invoke(s);
        }

        void Frame(WireReader r)
        {
            float t = Online.Time(r);
            _clock.Hear(t, _now);
            _heardAt = _now;
            _hostTime = t; _hostAt = _now;
            float phase = r.Cm();
            bool full = r.Bool();
            if (full) { _enemyWire.Clear(); _folkWire.Clear(); _beastWire.Clear(); _horseWire.Clear(); }
            var c = Session.Cycle;
            if (MathF.Abs(c.PhaseTime - phase) > 1f) c.Restore(c.Phase, c.Day, phase);

            _presentPlayers.Clear();
            for (int n = r.Count(16); n > 0; n--)
            {
                int number = r.Byte();
                var snap = Snap.Read(r, t);
                if (number > 0) { float echo = Online.Time(r); if (number == _link.Number) _pace.Hear(_now - echo, _now); }
                if (number == _link.Number) continue;
                _presentPlayers.Add(number);
                Companion f = null;
                foreach (var x in Session.Friends) if (x.Number == number) f = x;
                if (f == null) Session.Friends.Add(f = new Companion(number, number == 0 ? HostName : "Друг " + number, ""));
                f.Track.Push(snap);
            }

            Session.Friends.RemoveAll(f => !_presentPlayers.Contains(f.Number));
            _heard.Clear();
            for (int n = r.Count(2000); n > 0; n--)
            {
                int id = (int)r.UInt();
                var type = (ZombieType)Num.Clamp(r.Byte(), 1, ZombieDef.All.Length);
                bool have = _enemyWire.TryGetValue(id, out var last);
                var snap = PoseDelta.Read(r,last,t,have,out bool valid);
                _heard.Add(id);
                if(!valid) continue;
                _enemyWire[id]=snap;
                if (!_bodies.TryGetValue(id, out var b))
                {
                    if (snap.Act == (int)ZombieState.Dead) continue;
                    _bodies[id] = b = new Body { Enemy = Session.RestoreEnemy(type, snap.Position, snap.Elevation, snap.Yaw, MathF.Max(0.05f, snap.Extra), id), Health = snap.Extra };
                }
                b.Track.Push(snap);
            }
            if (full)
            {
                _gone.Clear();
                foreach (var kv in _bodies) if (!_heard.Contains(kv.Key)) _gone.Add(kv.Key);
                foreach (int id in _gone) { Session.MirrorDeath(_bodies[id].Enemy); _bodies.Remove(id); }
            }

            _heard.Clear();
            for (int n = r.Count(200); n > 0; n--)
            {
                int id = (int)r.UInt(); _heard.Add(id);
                bool have = _folkWire.TryGetValue(id, out var last);
                var snap=PoseDelta.Read(r,last,t,have,out bool valid);
                if(!valid)continue;
                _folkWire[id]=snap;
                if (!_folk.TryGetValue(id, out var track)) _folk[id] = track = new Track();
                track.Push(snap);
            }
            if (full)
            {
                _gone.Clear(); foreach (var kv in _folk) if (!_heard.Contains(kv.Key)) _gone.Add(kv.Key);
                foreach (int id in _gone) _folk.Remove(id);
            }

            _heard.Clear();
            for (int n = r.Count(500); n > 0; n--)
            {
                int id = (int)r.UInt(); _heard.Add(id);
                var kind = (BeastKind)Num.Clamp(r.Byte(), 1, BeastDef.All.Length);
                bool have = _beastWire.TryGetValue(id, out var last);
                var snap = PoseDelta.Read(r, last, t, have, out bool valid);
                if (!valid) continue;
                _beastWire[id] = snap;
                Session.Wild.Admit(id, kind);
                if (!_beasts.TryGetValue(id, out var track)) _beasts[id] = track = new Track();
                track.Push(snap);
            }
            if (full)
            {
                _gone.Clear(); foreach (var kv in _beasts) if (!_heard.Contains(kv.Key)) _gone.Add(kv.Key);
                foreach (int id in _gone) { _beasts.Remove(id); if (Session.Wild.Get(id) is Beast b) Session.Wild.Lose(b); }
            }
            foreach (var h in Session.Stud.All) h.Rider = null;
            for (int n = r.Count(16); n > 0; n--)
            {
                int i = r.Byte(), rider = r.Byte();
                if (i >= Session.Stud.All.Count || rider == _link.Number || Session.Stud.All[i].Ridden) continue;
                foreach (var x in Session.Friends) if (x.Number == rider) Session.Stud.All[i].Rider = x;
            }
            for (int n = r.Count(32); n > 0; n--)
            {
                int i = (int)r.UInt();
                bool have = _horseWire.TryGetValue(i, out var last);
                var snap = PoseDelta.Read(r, last, t, have, out bool valid);
                if (!valid) continue;
                _horseWire[i] = snap;
                if (i < _horses.Length) { _horses[i].Push(snap); continue; }
                if (!_wagons.TryGetValue(i - HostSide.CaravanRow, out var track)) _wagons[i - HostSide.CaravanRow] = track = new Track();
                track.Push(snap);
            }

            _heard.Clear();
            for (int n = r.Count(8); n > 0; n--)
            {
                int id = (int)r.UInt();
                Session.Sky.Mirror(id, (float)r.UInt());
                _heard.Add(id);
                if (!_dragons.TryGetValue(id, out var track)) _dragons[id] = track = new Track();
                track.Push(Snap.Read(r, t));
            }
            if (_dragons.Count == 0) return;
            _gone.Clear();
            foreach (var kv in _dragons) if (!_heard.Contains(kv.Key)) _gone.Add(kv.Key);
            foreach (int id in _gone) _dragons.Remove(id);
            if (_gone.Count > 0) Session.Sky.Lose(d => _gone.Contains(d.Id));
        }

        Building Site(int id) { foreach (var b in Session.Buildings) if (b.Id == id) return b; return null; }

        void Hear(News kind, WireReader r)
        {
            var s = Session;
            switch (kind)
            {
                case News.Worked:
                {
                    ulong key = r.UInt();
                    var at = r.Place();
                    bool rock = r.Bool();
                    float damage = r.Cm();
                    var from = r.Place();
                    if (HostSide.Find(_map, key, at, rock, _trees, _rocks, out var record, out float size)) s.WorkSeenAt(record, rock, size, damage, from);
                    break;
                }
                case News.Battered:
                {
                    int id = (int)r.UInt();
                    var site = Site((int)r.UInt());
                    if (site != null && _bodies.TryGetValue(id, out var b)) s.OnBattered(b.Enemy, site);
                    break;
                }
                case News.Blow:
                {
                    int id = (int)r.UInt(), attack = r.Byte();
                    if (_bodies.TryGetValue(id, out var b)) s.TakeBlow(b.Enemy, attack);
                    break;
                }
                case News.Gore: s.TakeGore(s.Wild.Get((int)r.UInt()), 0.45f); break;
                case News.Say: s.Say(r.Text()); break;
                case News.Give: { var item = r.Stack(); if (!item.IsEmpty) s.Gain(item); break; }
                case News.Goods: { var item = r.Stack(); if (!item.IsEmpty) s.Receive(item); break; }
                case News.Owe: { var item = r.Stack(); int n = Math.Min(item.Count, s.Bag.Count(item.Item)); if (n > 0) s.Bag.Remove(item.Item, n); break; }
                case News.Armory:
                    s.OnArmoryLaunched(new ArmoryShot((ItemId)r.Byte(),r.Place(),r.Cm(),r.Place(),r.Cm(),r.Cm(),r.Bool())); break;
                case News.Station:
                {
                    uint id = (uint)r.UInt();
                    var p = r.Place(); float y = r.Cm();
                    var b = s.Buildings.Find(x => x.Id == id);
                    if (b != null || id == 0) s.ApplyStation(b, p, y);
                    break;
                }
                case News.Quiver: s.Armory.Sync(r.Byte(),r.Byte()); break;
                case News.Unseat: if (s.Steed.Ridden) s.Steed.Dismount(); break;
                default: throw new FormatException("Неизвестная новость");
            }
        }

        // ---------------------------------------------------------------- дела гостя

        void Do(Deed d) => _deeds.Byte((int)d);
        public void Station(int id)
        {
            if (!Ready) return;
            Do(Deed.Station); _deeds.UInt((uint)Math.Max(0, id));
            _armoryPending = true;
        }

        public void Armory(ArmoryAction action, ItemId weapon, int enemy, float yaw, float pitch)
        {
            if (!Ready) return;
            Do(Deed.Armory); _deeds.Byte((int)action); _deeds.Byte((int)weapon);
            _deeds.UInt((uint)Math.Max(0,enemy)); _deeds.Angle(yaw); _deeds.Cm(pitch);
            _armoryPending = true;
        }
        public void Struck(Enemy e, float damage, Vec2 from, bool fire) { Do(Deed.Struck); _deeds.UInt((uint)e.Id); _deeds.Cm(damage); _deeds.Place(from); _deeds.Bool(fire); }
        public void Hunted(Beast b, float damage, Vec2 from) { Do(Deed.Hunted); _deeds.UInt((uint)b.Id); _deeds.Cm(damage); _deeds.Place(from); }
        public void Reap(Building farm) { Do(Deed.Reap); _deeds.UInt((uint)farm.Id); }
        public void Kindle(Building campfire) { Stock(); Do(Deed.Kindle); _deeds.UInt((uint)campfire.Id); }
        public void Worked(in VhmpRecord r, bool rock, float damage, Vec2 from, ItemStack got, ItemStack extra) { Do(Deed.Worked); _deeds.UInt(r.Id.Key); _deeds.Place(r.Position); _deeds.Bool(rock); _deeds.Cm(damage); _deeds.Place(from); _deeds.Stack(got); _deeds.Stack(extra); }
        public void Build(BuildingDef def, Vec2 p, float yaw) { Stock(); Do(Deed.Build); Site(def, p, yaw); }
        public void Mark(BuildingDef def, Vec2 p, float yaw) { Do(Deed.Mark); Site(def, p, yaw); }
        void Site(BuildingDef def, Vec2 p, float yaw) { _deeds.Byte((int)def.Type); _deeds.Place(p); _deeds.Angle(yaw); }
        public void Cancel(Plan plan) { Do(Deed.Cancel); _deeds.UInt((uint)plan.Site.Id); }
        public void Upgrade(Building b, int expectedLevel) { Stock(); Do(Deed.Upgrade); _deeds.UInt((uint)b.Id); _deeds.Byte(expectedLevel); }
        public void Repaired(Building b, float add) { Do(Deed.Repaired); _deeds.UInt((uint)b.Id); _deeds.Cm(add); }
        public void Demolish(Building b) { Do(Deed.Demolish); _deeds.UInt((uint)b.Id); }
        public void Move(Building b, Vec2 p, float yaw) { Do(Deed.Move); _deeds.UInt((uint)b.Id); _deeds.Place(p); _deeds.Angle(yaw); }
        public void Door(Building b) { Do(Deed.Door); _deeds.UInt((uint)b.Id); _deeds.Byte((b.DoorOpen ? 1 : 0) | (b.DoorBack ? 2 : 0)); }
        public void Toggled(string id, bool on) { Do(Deed.Toggled); _deeds.Text(id); _deeds.Bool(on); }
        public void Looted(string id, List<ItemStack> left) { Do(Deed.Looted); _deeds.Text(id); _deeds.Stacks(left); }
        public void TookFromPile(Pile pile, ItemId item, int count) { Do(Deed.Pile); _deeds.UInt((uint)pile.Id); _deeds.Stack(new ItemStack(item, count)); }
        public void Dropped(ItemStack s, Vec2 p, float elevation) { Do(Deed.Dropped); _deeds.Stack(s); _deeds.Place(p); _deeds.Cm(elevation); }
        public void Call(Villager v) { Do(Deed.Call); _deeds.UInt((uint)v.Def.Id); }
        public void Assign(Villager v, Job job) { Do(Deed.Assign); _deeds.UInt((uint)v.Def.Id); _deeds.Byte((int)job); }
        public void Train(Building camp, Villager v, Job trade) { Stock(); Do(Deed.Train); _deeds.UInt((uint)camp.Id); _deeds.UInt((uint)v.Def.Id); _deeds.Byte((int)trade); }
        public void CancelTraining(Villager v) { Do(Deed.CancelTraining); _deeds.UInt((uint)v.Def.Id); }
        public void Command(Building camp, CampOrder order) { Do(Deed.Command); _deeds.UInt((uint)camp.Id); _deeds.Byte((int)order); }
        public void Mounted(Steed h, bool on) { Do(Deed.Mounted); _deeds.Byte(on ? h.Index + 1 : 0); }
        public void Treated(Steed h, bool fed) { Stock(); Do(Deed.Treat); _deeds.Byte(h.Index); _deeds.Bool(fed); }
        public void Study(string id) { Do(Deed.Study);_deeds.Text(id); }
        public void Hitched(Steed h, Cart c, bool on) { Do(Deed.Hitch); _deeds.Byte(h.Index); _deeds.UInt((uint)(on ? c.Id : 0)); _deeds.Place(c.Position); _deeds.Angle(c.Yaw); }
        public void MakeCart(CartKind kind, Building yard) { Stock(); Do(Deed.MakeCart); _deeds.Byte((int)kind); _deeds.UInt((uint)yard.Id); }
        public void ScrapCart(Cart c) { Stock(); Do(Deed.ScrapCart); _deeds.UInt((uint)c.Id); }
        public void Board(Villager v, Cart c) { Do(Deed.Board); _deeds.UInt((uint)v.Def.Id); _deeds.UInt((uint)c.Id); }
        public void Alight(Cart c) { Do(Deed.Alight); _deeds.UInt((uint)c.Id); }
        public void Trade(Venue v, ItemId item, bool buy, int price) { Stock(); Do(Deed.Trade); _deeds.UInt((uint)(v.Caravan?.Id ?? 0)); _deeds.Byte(v.Realm.Index); _deeds.UInt((uint)item); _deeds.Bool(buy); _deeds.Int(price); }
        public void Hire(Realm r) { Stock(); Do(Deed.Hire); _deeds.Byte(r.Index); }
        public void CallSteed(Steed h) { Do(Deed.CallSteed); _deeds.Byte(h.Index); }
    }
}
