using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Виды сообщений игры. Первые три байта разговора: кому (только от хозяина), вид, дальше содержимое.</summary>
    static class Msg
    {
        public const int Hello = 1, Welcome = 2, Refuse = 3, World = 4, Frame = 5, News = 6, Pose = 7, Deeds = 8, Own = 9, Voice = 10;
    }
    enum News { Worked = 1, Battered = 3, Blow = 4, Say = 5, Give = 6, Owe = 7, Unseat = 8, Armory = 9, Quiver = 10, Station = 11, Gore = 12, Goods = 13 }
    enum Deed { Struck = 1, Worked = 2, Build = 3, Mark = 4, Cancel = 5, Repaired = 6, Demolish = 7, Door = 8, Toggled = 9, Looted = 10, Pile = 11, Dropped = 12, Call = 13, Assign = 14, Mounted = 15, CallSteed = 16, Stock = 17, Upgrade = 18, Study = 19, Armory = 20, Station = 21, Move = 22, Train = 23, CancelTraining = 24, Command = 25, Hunted = 26, Kindle = 27, Reap = 28, Treat = 29, Hitch = 30, MakeCart = 31, ScrapCart = 32, Board = 33, Alight = 34, Trade = 35, Hire = 36 }

    public static class Online
    {
        /// <summary>Растёт, когда меняются сообщения: игроки с разными версиями друг друга не поймут.</summary>
        public const int Version = 19; // Дракон крепче и звереет: полное здоровье и состояние «ярость» идут по сети. 18: охота, голод, древний дракон.
        public const string ContentRevision = "vey-20261226-sleipner"; // Increment whenever shared model/map assets change.
        internal const float FrameEvery = 1f / 12f, WorldEvery = 0.3f;
        internal static void Time(WireWriter w, float t) => w.UInt((ulong)MathF.Max(0f, t * 1000f));
        internal static float Time(WireReader r) => (float)(r.UInt() * 0.001);
    }

    /// <summary>
    /// Мир живёт здесь. Хозяин играет как обычно, а эта сторона показывает гостям, что происходит, и выполняет их дела по тем же правилам.
    /// </summary>
    public sealed class HostSide
    {
        sealed class Guest
        {
            public Companion Who;
            public readonly Track Horse = new Track();
            public readonly WireWriter News = new WireWriter();
            public ArmoryState Quiver;
            public Building Station;
            public float LastPoseAt;
        }

        readonly ILink _link;
        readonly MapData _map;
        readonly IPlacementWorld _world;
        readonly string _name;
        readonly WorldSections _sections = new WorldSections();
        readonly Dictionary<int, Guest> _guests = new Dictionary<int, Guest>();
        readonly WireWriter _w = new WireWriter();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>(), _rocks = new List<VhmpRecord>();
        GameSession _s;
        uint _epoch;
        float _now = 1f, _frame, _scan, _nextFull;
        readonly Dictionary<int, (Snap pose, float at)> _enemySent = new Dictionary<int, (Snap, float)>();
        readonly Dictionary<int, (Snap pose, float at)> _folkSent = new Dictionary<int, (Snap, float)>();
        readonly Dictionary<int, (Snap pose, float at)> _beastSent = new Dictionary<int, (Snap, float)>();
        readonly Dictionary<int, (Snap pose, float at)> _horseSent = new Dictionary<int, (Snap, float)>();
        readonly WireWriter _saddles = new WireWriter();
        readonly WireWriter _actorRows = new WireWriter();

        /// <summary>Кто пришёл и кто ушёл.</summary>
        public event Action<string> Notice;
        /// <summary>Заговорил гость: номер и сжатая речь.</summary>
        public event Action<int, byte[]> Heard;
        public int Count => _guests.Count;

        /// <summary>Речь: своя (from = 0) или гостя, которую надо передать остальным.</summary>
        public void Speak(byte[] speech, int from = 0)
        {
            foreach (int n in _guests.Keys)
            {
                if (n == from) continue;
                var w = new WireWriter(n, Msg.Voice);
                w.Byte(from);
                w.Bytes(speech);
                _link.Send(w.ToArray());
            }
        }

        public HostSide(ILink link, MapData map, IPlacementWorld world, string name) { _link = link; _map = map; _world = world; _name = name; }

        /// <summary>Новая или загруженная партия: гости, которые уже здесь, переходят в неё.</summary>
        public void Bind(GameSession s)
        {
            if (_s != null)
            {
                _s.Worked -= OnWorked; _s.Battered -= OnBattered; _s.BlowAtFriend -= OnBlow; _s.GoreAtFriend -= OnGore; _s.Told -= OnTold; _s.ArmoryLaunched -= OnArmory;
                _s.Friends.Clear();
            }
            _s = s;
            _epoch = _epoch == 0 ? (uint)(DateTime.UtcNow.Ticks & 0x3FFFFFFF) | 1u : _epoch + 1;
            _sections.Reset();
            _enemySent.Clear(); _folkSent.Clear(); _beastSent.Clear(); _horseSent.Clear(); _nextFull = 0f;
            if (s == null) return;
            s.Worked += OnWorked; s.Battered += OnBattered; s.BlowAtFriend += OnBlow; s.GoreAtFriend += OnGore; s.Told += OnTold; s.ArmoryLaunched += OnArmory;
            foreach (var g in _guests.Values) { g.Who.Track.Clear(); g.Who.Shown = default; g.Horse.Clear(); g.News.Clear(); g.Station = null; g.Quiver = Quiver(g.Who.Device); s.Friends.Add(g.Who); Welcome(g); }
        }

        // ---------------------------------------------------------------- кадр

        /// <summary>До шага игры: пришедшие дела гостей и их позы.</summary>
        public void Receive(float dt)
        {
            _now += dt;
            while (_link.TryTake(out var p))
                try { Take(p); }
                catch (FormatException) { }
            if (_s == null) return;
            foreach (var g in _guests.Values)
            {
                g.Who.Tick(_now, dt);
                if (g.Station != null && (!g.Station.IsAlive || !g.Who.Alive)) LeaveStation(g, true);

                var steed = _s.Stud.Of(g.Who);
                if (steed == null || !g.Horse.Any) continue;
                steed.Shown = g.Horse.At(g.Who.Shown.T);
                steed.Position = steed.Shown.Position;
                steed.Elevation = steed.Shown.Elevation;
                steed.Yaw = steed.Shown.Yaw;
                steed.Speed = steed.Shown.Speed;
            }
        }

        /// <summary>После шага игры: что изменилось в мире. hero — поза героя хозяина.</summary>
        public void Send(float dt, Snap hero)
        {
            if (_s == null || _guests.Count == 0) return;
            _frame -= dt;
            _scan -= dt;
            // Прежнее ещё не ушло: новое только встало бы в очередь за ним. Уйдёт сразу самое свежее.
            if (_link.Backlog > 0.2f) return;
            if (_scan <= 0f) { _scan = Weak ? Online.WorldEvery * 2f : Online.WorldEvery; Tidings(); Changes(); }
            if (_frame > 0f) return;
            float every = Online.FrameEvery;
            foreach (var g in _guests.Values) every = MathF.Max(every, g.Who.Pace.Every(_now));
            _frame = MathF.Max(0f, _frame + every);
            Tidings();
            Frame(hero);
        }

        /// <summary>Сеть не успевает: голос пора упростить.</summary>
        public bool Weak { get { if (_link.Backlog > 0.2f) return true; foreach (var g in _guests.Values) if (g.Who.Pace.Weak(_now)) return true; return false; } }
        /// <summary>За сколько письмо доходит до самого далёкого гостя и обратно, с.</summary>
        public float Round { get { float r = 0f; foreach (var g in _guests.Values) r = MathF.Max(r, g.Who.Pace.Round); return r; } }

        /// <summary>Сначала новость об ударе, потом итог: иначе удар посчитался бы дважды.</summary>
        void Tidings()
        {
            foreach (var g in _guests.Values)
            {
                if (g.News.Length == 0) continue;
                _w.Clear();
                _w.Byte(g.Who.Number);
                _w.Byte(Msg.News);
                Online.Time(_w, _now);
                _w.Append(g.News);
                g.News.Clear();
                _link.Send(_w.ToArray());
            }
        }

        void Changes()
        {
            _w.Clear();
            _w.Byte(0);
            _w.Byte(Msg.World);
            _w.Bool(false);
            Online.Time(_w, _now);
            if (_sections.Scan(_s, _w)) _link.Send(_w.ToArray());
        }

        void Frame(Snap hero)
        {
            _w.Clear();
            _w.Byte(0);
            _w.Byte(Msg.Frame);
            Online.Time(_w, _now);
            _w.Cm(_s.Cycle.PhaseTime);
            bool full = _now >= _nextFull;
            _w.Bool(full);
            if (full)
            {
                _nextFull = _now + (Weak ? 2.5f : 1f) * PoseCadence.KeyframeSeconds;
                _enemySent.Clear(); _folkSent.Clear(); _beastSent.Clear(); _horseSent.Clear();
            }
            int players = 1;
            foreach (var g in _guests.Values) if (g.Who.Here) players++;
            _w.UInt((uint)players);
            _w.Byte(0); hero.Write(_w);
            foreach (var g in _guests.Values) if (g.Who.Here) 
                {
                    _w.Byte(g.Who.Number);
                    g.Who.Shown.Write(_w);
                    // Его время сейчас, каким оно видно отсюда: по нему гость узнаёт, долго ли идут письма.
                    Online.Time(_w, g.Who.SentAt + _now - g.Who.HeardAt);
                }
            int sent = 0;
            _actorRows.Clear();
            foreach (var e in _s.Enemies)
            {
                var snap = new Snap
                {
                    Position = e.Position, Elevation = e.Elevation, Yaw = e.Yaw, Speed = e.Speed, Act = (int)(e.Alive ? e.Brain.State : ZombieState.Dead),
                    Part = e.Brain.AttackIndex + 1, Time = e.Brain.StateTime, Extra = e.Health
                };
                if (!ShouldSend(_enemySent, e.Id, snap, full, out var old, out bool absolute)) continue;
                sent++;
                _actorRows.UInt((uint)e.Id); _actorRows.Byte((int)e.Def.Type); PoseDelta.Write(_actorRows, old, snap, absolute);
            }
            _w.UInt((uint)sent); _w.Append(_actorRows);
            sent = 0; _actorRows.Clear();
            foreach (var v in _s.Folk.People)
            {
                if (!v.Ours || !ShouldSend(_folkSent, v.Def.Id, v.Shown, full, out var old, out bool absolute)) continue;
                sent++;
                _actorRows.UInt((uint)v.Def.Id); PoseDelta.Write(_actorRows, old, v.Shown, absolute);
            }
            _w.UInt((uint)sent); _w.Append(_actorRows);
            sent = 0; _actorRows.Clear();
            foreach (var b in _s.Wild.Beasts)
            {
                if (!b.Present) continue;
                var snap = Wildlife.Pose(b);
                if (!ShouldSend(_beastSent, b.Id, snap, full, out var old, out bool absolute)) continue;
                sent++;
                _actorRows.UInt((uint)b.Id); _actorRows.Byte((int)b.Def.Kind); PoseDelta.Write(_actorRows, old, snap, absolute);
            }
            _w.UInt((uint)sent); _w.Append(_actorRows);
            sent = 0; _actorRows.Clear();
            int saddled = 0;
            _saddles.Clear();
            foreach (var h in _s.Stud.All)
            {
                if (h.Ridden || h.Rider != null) { saddled++; _saddles.Byte(h.Index); _saddles.Byte(h.Ridden ? 0 : h.Rider.Number); }
                var pose = h.Shown;
                pose.Position = h.Position; pose.Elevation = h.Elevation; pose.Yaw = h.Yaw;
                if (!ShouldSend(_horseSent, h.Index, pose, full, out var old, out bool absolute)) continue;
                sent++;
                _actorRows.UInt((uint)h.Index); PoseDelta.Write(_actorRows, old, pose, absolute);
            }
            // Кони караванов идут той же строкой, их номера начинаются после своих.
            foreach (var c in _s.Realms.Caravans)
            {
                var pose = new Snap { Position = c.Position, Elevation = c.Elevation, Yaw = c.Yaw, Speed = c.Speed };
                if (!ShouldSend(_horseSent, CaravanRow + c.Id, pose, full, out var old, out bool absolute)) continue;
                sent++;
                _actorRows.UInt((uint)(CaravanRow + c.Id)); PoseDelta.Write(_actorRows, old, pose, absolute);
            }
            _w.UInt((uint)saddled); _w.Append(_saddles);
            _w.UInt((uint)sent); _w.Append(_actorRows);
            _w.UInt((uint)_s.Sky.Dragons.Count);
            foreach (var d in _s.Sky.Dragons) { _w.UInt((uint)d.Id); _w.UInt((uint)d.Most); Skies.Pose(d).Write(_w); }
            _link.Send(_w.ToArray());
        }

        internal const int CaravanRow = 32;

        bool ShouldSend(Dictionary<int, (Snap pose, float at)> last, int id, Snap snap, bool full, out Snap old, out bool absolute)
        {
            bool had=last.TryGetValue(id,out var before);
            old=before.pose; absolute=full || !had;
            // The host broadcasts a single packet; proximity is measured to every participating player.
            bool near = Vec2.SqrDistance(_s.Hero.Position, snap.Position) < PoseCadence.NearMetres * PoseCadence.NearMetres;
            if (!near) foreach(var g in _guests.Values)
                if (g.Who.Here && Vec2.SqrDistance(g.Who.Position, snap.Position) < PoseCadence.NearMetres * PoseCadence.NearMetres) { near = true; break; }
            if (!absolute && !PoseCadence.Due(before.pose, before.at, snap, _now, near)) return false;
            last[id] = (snap, _now);
            return true;
        }

        // ---------------------------------------------------------------- новости

        void Post(News kind, Action<WireWriter> body, Guest except = null)
        {
            foreach (var g in _guests.Values) if (g != except) { g.News.Byte((int)kind); body(g.News); }
        }

        Guest _author;
        void OnWorked(VhmpRecord r, bool rock, float damage, Vec2 from) => Post(News.Worked, w => { w.UInt(r.Id.Key); w.Place(r.Position); w.Bool(rock); w.Cm(damage); w.Place(from); }, _author);
        void OnBattered(Enemy e, Building b) => Post(News.Battered, w => { w.UInt((uint)e.Id); w.UInt((uint)b.Id); });
        void OnArmory(ArmoryShot shot) => Post(News.Armory, w => {
            w.Byte((int)shot.Weapon); w.Place(shot.From); w.Cm(shot.FromHeight); w.Place(shot.To); w.Cm(shot.ToHeight); w.Cm(shot.Duration); w.Bool(shot.Siege);
        });
        ArmoryState Quiver(string device)
        {
            if (!_s.GuestArmory.TryGetValue(device, out var q))
                _s.GuestArmory.Add(device, q = new ArmoryState());
            q.Cancel(); return q;
        }
        void SendQuiver(Guest g)
        {
            g.News.Byte((int)News.Quiver); g.News.Byte(g.Quiver.Arrows); g.News.Byte(g.Quiver.Bolts);
        }
        void StationNews(Guest g, Building b, Vec2 p, float y)
        {
            g.News.Byte((int)News.Station); g.News.UInt((uint)(b?.Id ?? 0)); g.News.Place(p); g.News.Cm(y);
        }

        void LeaveStation(Guest g, bool emergency = false)
        {
            var b = g.Station;
            if (b == null) return;
            var a = emergency ? _s.EmergencyExit(b) : _s.Anchor(b);
            if (!a.Valid) { Tell(g, "Выход перекрыт"); return; }
            g.Station = null;
            _s.ExitStation(g.Who.Device);
            g.Quiver?.Cancel();
            StationNews(g, null, a.Entry, a.Floor);
        }

        void OnTold(string text) => Post(News.Say, w => w.Text(text));
        void OnBlow(Enemy e, Companion who, int attack)
        {
            if (!_guests.TryGetValue(who.Number, out var g)) return;
            g.News.Byte((int)News.Blow);
            g.News.UInt((uint)e.Id);
            g.News.Byte(attack);
        }

        void OnGore(Beast b, Companion who)
        {
            if (!_guests.TryGetValue(who.Number, out var g)) return;
            g.News.Byte((int)News.Gore);
            g.News.UInt((uint)b.Id);
        }

        static void Tell(Guest g, string text) { if (text == null) return; g.News.Byte((int)News.Say); g.News.Text(text); }
        static void Give(Guest g, ItemStack s) { if (s.IsEmpty) return; g.News.Byte((int)News.Give); g.News.Stack(s); }
        /// <summary>Купленное: гость складывает его в сумку и свою телегу, а не на склад дома.</summary>
        static void Goods(Guest g, ItemStack s) { if (s.IsEmpty) return; g.News.Byte((int)News.Goods); g.News.Stack(s); }
        static void Owe(Guest g, ItemId item, int count) { g.News.Byte((int)News.Owe); g.News.Stack(new ItemStack(item, count)); }

        // ---------------------------------------------------------------- гости

        void Take(in Packet p)
        {
            switch (p.Kind)
            {
                case PacketKind.Left: Leave(p.From); return;
                case PacketKind.Lost: foreach (int n in new List<int>(_guests.Keys)) Leave(n); return;
                case PacketKind.Data: break;
                default: return;
            }
            var r = new WireReader(p.Data, 1);
            int kind = r.Byte();
            if (kind == Msg.Hello) { Join(p.From, r); return; }
            if (_s == null || !_guests.TryGetValue(p.From, out var g)) return;
            switch (kind)
            {
                case Msg.Pose:
                    float t = Online.Time(r);
                    var pose = Snap.Read(r, t);
                    g.Who.Clock.Hear(t, _now, pose.Speed > 0.3f && g.Who.Track.Any && g.Who.Track.Last.Speed > 0.3f);
                    g.Who.SentAt = t; g.Who.HeardAt = _now;
                    pose.Flags &= ~Snap.Ballista;
                    if (g.Station != null)
                    {
                        if (g.Station.Def.Type == BuildingType.Ballista) pose.Flags |= Snap.Ballista;
                        var anchor = _s.Anchor(g.Station);
                        // While the lease is still settling, share intermediate ladder poses within
                        // the one authorized corridor. Settled shots always use the fixed anchor.
                        var lane = anchor.Entry - anchor.Hold;
                        float along = Num.Clamp(Vec2.Dot(pose.Position - anchor.Hold, lane) / MathF.Max(.001f, lane.SqrLength), 0f, 1f);
                        bool climbing = g.Station.Def.Type == BuildingType.Tower && !_s.StationReady(g.Who.Device, _now)
                            && Vec2.Distance(pose.Position, anchor.Hold + lane * along) <= 1.25f
                            && pose.Elevation >= anchor.Floor - .25f && pose.Elevation <= anchor.Deck + .20f;
                        if (!climbing) { pose.Position = anchor.Hold; pose.Elevation = anchor.Deck; }
                        pose.Speed = 0f;
                    }
                    if (!g.Who.Track.Any || t > g.Who.Track.Last.T)
                    {
                        g.Who.Track.Push(pose); g.LastPoseAt = _now;
                        if (g.Quiver != null && (!pose.Has(Snap.Alive) || pose.Has(Snap.Riding) ||
                            g.Quiver.Charging != ItemId.None && g.Quiver.Charging != (g.Station?.Def.Type == BuildingType.Ballista ? ItemId.Crossbow : pose.Tool))) g.Quiver.Cancel();
                    }
                    if (r.Bool()) g.Horse.Push(Snap.Read(r, t));
                    float echo = Online.Time(r);
                    if (echo > 0f) g.Who.Pace.Hear(_now - echo, _now);
                    break;
                case Msg.Voice: var speech = r.Bytes(); Speak(speech, p.From); Heard?.Invoke(p.From, speech); break;
                case Msg.Own: _s.Guests[g.Who.Device] = Convert.ToBase64String(r.Bytes()); break;
                case Msg.Deeds:
                    _author = g;
                    _s.Receiver = item => Give(g, item);
                    try { while (!r.End) Do(g, (Deed)r.Byte(), r); }
                    finally { _author = null; _s.Receiver = null; }
                    break;
            }
        }

        void Join(int n, WireReader r)
        {
            int version = r.Byte();
            string device = r.Text(), name = Companion.CleanName(r.Text(), "Друг");
            if (version != Online.Version)
            {
                var no = new WireWriter(n, Msg.Refuse);
                no.Text(version < Online.Version ? "У тебя старая версия игры: поставь ту же, что у друга" : "У друга старая версия игры: ему нужно обновиться");
                _link.Send(no.ToArray());
                return;
            }
            if (device.Length < 8 || device.Length > 64 || _s == null) return;
            if (r.Text() != Online.ContentRevision + "/" + _map.NetworkFingerprint)
            {
                var no = new WireWriter(n, Msg.Refuse);
                no.Text("Карты игры различаются: установите одинаковую версию APK");
                _link.Send(no.ToArray());
                return;
            }
            // Тот же телефон вернулся под новым номером раньше, чем сервер заметил обрыв.
            foreach (var old in new List<Guest>(_guests.Values)) if (old.Who.Device == device || old.Who.Number == n) Leave(old.Who.Number, true);
            var g = new Guest { Who = new Companion(n, name, device), Quiver = Quiver(device) };
            _guests[n] = g;
            _s.Friends.Add(g.Who);
            Notice?.Invoke(name + " в игре");
            Welcome(g);
        }

        void Leave(int n, bool quiet = false)
        {
            if (!_guests.TryGetValue(n, out var g)) return;
            _guests.Remove(n);
            if (_s != null)
            {
                _s.ExitStation(g.Who.Device);
                _s.Friends.Remove(g.Who);
                _s.Stud.Of(g.Who)?.Return();
                foreach (var e in _s.Enemies) if (e.Quarry == g.Who) e.Quarry = null;
            }
            if (!quiet) Notice?.Invoke(g.Who.Name + ": связь пропала");
        }

        void Welcome(Guest g)
        {
            // Остальные получают накопившееся раньше, чем сверка сдвинется.
            Tidings();
            Changes();
            _s.Guests.TryGetValue(g.Who.Device, out string own);
            var w = new WireWriter(g.Who.Number, Msg.Welcome);
            w.UInt(_epoch);
            w.Int(_s.Seed);
            w.Cm(_s.Config.DayLength);
            w.Text(_name);
            w.Bytes(own != null ? Convert.FromBase64String(own) : Array.Empty<byte>());
            var near = Beside();
            w.Place(near);
            w.Cm(_s.Grid.Elevation(near));
            w.Angle(_s.Hero.Yaw);
            _link.Send(w.ToArray());
            var full = new WireWriter(g.Who.Number, Msg.World);
            full.Bool(true);
            Online.Time(full, _now);
            _sections.Full(full);
            _link.Send(full.ToArray());
            _frame = _nextFull = 0f;
            SendQuiver(g);
        }

        /// <summary>Свободное место в двух шагах от хозяина.</summary>
        Vec2 Beside()
        {
            var home = _s.Hero.Alive || _s.Heart == null ? _s.Hero.Position : _s.Heart.Position;
            for (int i = 0; i < 24; i++)
            {
                var p = home + Vec2.FromYaw(_s.Hero.Yaw + 90f + i * 45f) * (2.2f + i / 8 * 1.2f);
                if (!PlanningGrid.InBounds(p) || _s.Grid.NearWater(p) || MathF.Abs(_s.Grid.Elevation(p) - _s.Grid.Elevation(home)) > 1.5f) continue;
                bool free = true;
                foreach (var b in _s.Buildings) free &= !(b.IsAlive && b.Def.Blocks && b.Footprint.Distance(p) < 0.6f);
                foreach (var h in _map.Village) free &= !(h.Footprint.Distance(p) < 0.6f);
                if (free) return p;
            }
            return home;
        }

        // ---------------------------------------------------------------- дела гостей

        Enemy FindEnemy(int id) { foreach (var e in _s.Enemies) if (e.Id == id) return e; return null; }
        Building FindBuilding(int id) { foreach (var b in _s.Buildings) if (b.Id == id) return b; return null; }

        /// <summary>Дерево или камень карты по номеру и месту.</summary>
        internal static bool Find(MapData map, ulong key, Vec2 at, bool rock, List<VhmpRecord> trees, List<VhmpRecord> rocks, out VhmpRecord record, out float size)
        {
            trees.Clear();
            rocks.Clear();
            map.Nearby(at, 1.5f, trees, rocks);
            foreach (var r in rock ? rocks : trees)
            {
                if (r.Id.Key != key) continue;
                record = r;
                size = rock ? MapData.RockRadius(map.NameOf(r)) * r.Scale : map.SpeciesOf(r).Trunk * r.Scale;
                return true;
            }
            record = default;
            size = 0f;
            return false;
        }

        void Do(Guest g, Deed deed, WireReader r)
        {
            string problem = null;
            switch (deed)
            {
                case Deed.Station:
                {
                    uint id = (uint)r.UInt();
                    if (id == 0) { LeaveStation(g); break; }
                    var b = _s.Buildings.Find(x => x.Id == id);
                    var from = g.Who.Track.Last;
                    var reason = _s.EnterStation(g.Who.Device, b, from.Position, from.Elevation,
                        g.Who.Track.Any && _now - g.LastPoseAt <= 1f && from.Has(Snap.Alive), from.Has(Snap.Riding), _now);
                    if (reason != null) { Tell(g, reason); break; }
                    g.Station = b;
                    g.Quiver?.Cancel();
                    var anchor = _s.Anchor(b);
                    StationNews(g, b, anchor.Hold, anchor.Deck);
                    break;
                }
                case Deed.Armory:
                {
                    var action = (ArmoryAction)r.Byte(); var weapon = (ItemId)r.Byte();
                    int target = (int)r.UInt(); float aim = r.Angle(), pitch = r.Cm();
                    var pose = g.Who.Track.Last;
                    if (action == ArmoryAction.Cancel) { g.Quiver?.Cancel(); break; }
                    if (action == ArmoryAction.Craft)
                    {
                        if (_s.Status != SessionStatus.Playing || !pose.Has(Snap.Alive) || _now - g.LastPoseAt > 1f || !ArmoryRules.IsAmmo(weapon)) break;
                        foreach (var recipe in Recipe.All)
                        {
                            if (recipe.Result.Item != weapon) continue;
                            int have = weapon == ItemId.Arrow ? g.Quiver.Arrows : g.Quiver.Bolts;
                            if (have + recipe.Result.Count > ArmoryRules.GuestCapacity) { Tell(g, "Колчан полон"); break; }
                            var pool = _s.UpgradeResources(false);
                            if (!pool.Spend(recipe.Cost)) { Tell(g, "Не хватает общих припасов: " + pool.Missing(recipe.Cost)); break; }
                            g.Quiver.Grant(weapon, recipe.Result.Count);
                            SendQuiver(g);
                            Tell(g, "Готово: " + recipe.Result);
                            break;
                        }
                        break;
                    }
                    if (!_s.StationReady(g.Who.Device, _now) || _s.Status != SessionStatus.Playing || !g.Who.Track.Any || _now - g.LastPoseAt > 1f
                        || !pose.Has(Snap.Alive) || pose.Has(Snap.Riding) || action == ArmoryAction.Begin && !pose.Has(Snap.Aim) || g.Quiver == null || (g.Station?.Def.Type == BuildingType.Ballista ? ItemId.Crossbow : pose.Tool) != weapon)
                    { g.Quiver?.Cancel(); break; }
                    var result = _s.ApplyArmory(g.Quiver, action, weapon, target, pose.Position, pose.Elevation, pose.Yaw, aim, pitch, _now, g.Station);
                    if (result == ArmoryResult.Fired || result == ArmoryResult.NoAmmo || action == ArmoryAction.Release)
                        SendQuiver(g);
                    if (result == ArmoryResult.NoAmmo) Tell(g, "Колчан пуст. Сделай боеприпасы");
                    break;
                }
                case Deed.Study: { string id=r.Text(); if(g.Who.Alive && g.Who.Here && !_s.StudyFor(id,g.Who.Position,g.Who.Elevation,out problem))Tell(g,problem);break; }
                case Deed.Struck:
                {
                    var e = FindEnemy((int)r.UInt());
                    float damage = Num.Clamp(r.Cm(), 0f, 260f);
                    var from = r.Place();
                    bool fire = r.Bool();
                    if (g.Station != null) break;
                    if (e != null && e.Alive) _s.OnWoundSeen(e, _s.StrikeEnemy(e, damage, from, g.Who, fire), from);
                    break;
                }
                case Deed.Hunted:
                {
                    var b = _s.Wild.Get((int)r.UInt());
                    float damage = Num.Clamp(r.Cm(), 0f, 200f);
                    var from = r.Place();
                    if (g.Station == null) _s.Wild.Strike(b, damage, from);
                    break;
                }
                case Deed.Reap: _s.Reap(FindBuilding((int)r.UInt())); break;
                case Deed.Kindle: _s.Kindle(FindBuilding((int)r.UInt())); break;
                case Deed.Worked:
                {
                    ulong key = r.UInt();
                    var at = r.Place();
                    bool rock = r.Bool();
                    float damage = Num.Clamp(r.Cm(), 0f, 100f);
                    var from = r.Place();
                    ItemStack got = r.Stack(), extra = r.Stack();
                    if (!Find(_map, key, at, rock, _trees, _rocks, out var record, out float size)) break;
                    var done = _s.WorkSeenAt(record, rock, size, damage, from);
                    if (done.Hit) OnWorked(record, rock, damage, from);
                    // Двое ударили одновременно: у гостя валун дал больше, чем в нём осталось у хозяина. Лишнее гость вернёт, недоданное получит.
                    // Остаток уходит вычетом, а не выдачей: оборвись связь здесь, добыча гостя не пропадёт.
                    int fair = done.Hit ? done.Yield.Count : 0;
                    var kind = got.IsEmpty ? done.Yield.Item : got.Item;
                    if (got.Count > fair) Owe(g, kind, got.Count - fair);
                    else if (fair > got.Count) Give(g, new ItemStack(kind, fair - got.Count));
                    if (!extra.IsEmpty && !(done.Hit && done.Finished)) Owe(g, extra.Item, extra.Count);
                    break;
                }
                case Deed.Build: case Deed.Mark:
                {
                    var type = (BuildingType)r.Byte();
                    var at = r.Place();
                    float yaw = r.Angle();
                    if (!BuildingDef.Exists(type)) throw new FormatException("Неизвестная постройка");
                    var def = BuildingDef.Get(type);
                    PlacementResult result;
                    if (deed == Deed.Mark) { _s.Mark(def, at, yaw, _world, out result); if (!result.Ok) Tell(g, result.Message); break; }
                    if (_s.BuildFor(def, at, yaw, _world, out result) != null) break;
                    foreach (var part in def.Cost.Parts) Give(g, part);
                    Tell(g, result.Message);
                    break;
                }
                case Deed.Cancel: { int id = (int)r.UInt(); foreach (var p in _s.Folk.Plans) if (p.Site.Id == id) { _s.Cancel(p); break; } break; }
                case Deed.Upgrade:
                {
                    var b = FindBuilding((int)r.UInt());
                    int expected = r.Byte();
                    if (!g.Who.Alive) break;
                    if (!_s.UpgradeFor(b, expected, g.Who.Position, false, out problem)) Tell(g, problem);
                    break;
                }
                case Deed.Repaired: { var b = FindBuilding((int)r.UInt()); float add = Num.Clamp(r.Cm(), 0f, 1000f); if (b != null) _s.Mend(b, add); break; }
                case Deed.Demolish: { var b = FindBuilding((int)r.UInt()); if (b != null && !_s.Demolish(b, out problem)) Tell(g, problem); break; }
                case Deed.Move:
                {
                    var b = FindBuilding((int)r.UInt());
                    var at = r.Place();
                    float yaw = r.Angle();
                    if (b != null && !_s.Move(b, at, yaw, _world, out var moved)) Tell(g, moved.Message);
                    break;
                }
                case Deed.Door:
                {
                    var b = FindBuilding((int)r.UInt());
                    int bits = r.Byte();
                    if (b == null || !b.Def.HasDoor) break;
                    b.DoorOpen = (bits & 1) != 0;
                    b.DoorBack = (bits & 2) != 0;
                    _s.MirrorDoors();
                    break;
                }
                case Deed.Toggled: { string id = r.Text(); if (r.Bool()) _s.Opened.Add(id); else _s.Opened.Remove(id); break; }
                case Deed.Looted: { string id = r.Text(); _s.Loot.Restore(id, r.Stacks()); _s.OnPropChanged(id); break; }
                case Deed.Pile:
                {
                    int id = (int)r.UInt();
                    var s = r.Stack();
                    int took = 0;
                    foreach (var p in _s.Piles) if (p.Id == id) { took = _s.TakeFromPile(p, s.Item, s.Count); break; }
                    // Вещь успел взять другой: второй раз она не появится.
                    if (took < s.Count) Owe(g, s.Item, s.Count - took);
                    break;
                }
                case Deed.Dropped: { var s = r.Stack(); var at = r.Place(); float y = r.Cm(); if (!s.IsEmpty) _s.Drop(s, at, y); break; }
                case Deed.Call: { var v = _s.Folk.Get((int)r.UInt()); if (v != null && !_s.Folk.Call(v, out problem)) Tell(g, problem); break; }
                case Deed.Assign: { var v = _s.Folk.Get((int)r.UInt()); var job = (Job)Num.Clamp(r.Byte(), 0, Jobs.Last); if (v != null) _s.Folk.Assign(v, job); break; }
                case Deed.Train:
                {
                    var camp = FindBuilding((int)r.UInt());
                    var v = _s.Folk.Get((int)r.UInt());
                    var trade = (Job)Num.Clamp(r.Byte(), 0, Jobs.Last);
                    // Гость платит из хранилищ поселения, чужая сумка ему не видна.
                    if (g.Who.Alive && !_s.Folk.Train(camp, v, trade, out problem, false)) Tell(g, problem);
                    break;
                }
                case Deed.CancelTraining: { var v = _s.Folk.Get((int)r.UInt()); if (!_s.Folk.CancelTraining(v, out problem)) Tell(g, problem); break; }
                case Deed.Command: { var camp = FindBuilding((int)r.UInt()); int order = r.Byte(); if (order <= (int)CampOrder.Follow) _s.Folk.Command(camp, (CampOrder)order); break; }
                case Deed.Mounted:
                {
                    int seat = r.Byte();
                    _s.Stud.Of(g.Who)?.Return();
                    if (seat == 0) break;
                    g.Horse.Clear();
                    if (seat > _s.Stud.All.Count || !_s.Stud.All[seat - 1].Lend(g.Who)) g.News.Byte((int)News.Unseat);
                    break;
                }
                case Deed.CallSteed: { int i = r.Byte(); if (i < _s.Stud.All.Count) Tell(g, _s.Stud.All[i].CallTo(g.Who, out problem) ? null : problem); break; }
                case Deed.Treat: { int i = r.Byte(); bool fed = r.Bool(); if (i < _s.Stud.All.Count && g.Who.Alive && Vec2.Distance(g.Who.Position, _s.Stud.All[i].Position) < 6f) _s.Stud.All[i].Soothe(g.Who, fed); break; }
                case Deed.Hitch:
                {
                    int horse = r.Byte();
                    var cart = _s.Carts.Get((int)r.UInt());
                    var at = r.Place();
                    float yaw = r.Angle();
                    if (horse >= _s.Stud.All.Count || _s.Stud.All[horse].Rider != g.Who) break;
                    var h = _s.Stud.All[horse];
                    if (cart == null)
                    {
                        // Распряг: телега остаётся там, где её видел гость.
                        var own = _s.Carts.Of(h);
                        _s.Carts.Unhitch(h);
                        if (own != null && Vec2.Distance(own.Position, at) < 12f) { own.Position = at; own.Yaw = yaw; own.Elevation = _s.Grid.Elevation(at); }
                    }
                    else _s.Carts.Hitch(h, cart);
                    break;
                }
                case Deed.MakeCart:
                {
                    int kind = r.Byte();
                    var yard = FindBuilding((int)r.UInt());
                    if (CartDef.Exists(kind) && !_s.Carts.MakeFor(CartDef.Get((CartKind)kind), yard, _s.UpgradeResources(false), out problem)) Tell(g, problem);
                    break;
                }
                case Deed.ScrapCart: { var cart = _s.Carts.Get((int)r.UInt()); if (cart != null && !_s.Carts.Scrap(cart, out problem)) Tell(g, problem); break; }
                case Deed.Board: { var v = _s.Folk.Get((int)r.UInt()); var cart = _s.Carts.Get((int)r.UInt()); if (v != null && cart != null && !_s.Carts.Board(v, cart, out problem)) Tell(g, problem); break; }
                case Deed.Alight: { var cart = _s.Carts.Get((int)r.UInt()); if (cart != null && !_s.Carts.Alight(cart, out problem)) Tell(g, problem); break; }
                case Deed.Trade:
                {
                    var caravan = _s.Realms.Find((int)r.UInt());
                    var venue = new Venue(_s.Realms.Get(r.Byte()), caravan);
                    var item = (ItemId)(int)r.UInt();
                    bool buy = r.Bool();
                    int price = Num.Clamp(r.Int(), 0, 5000);
                    if (!Items.IsKnown(item)) break;
                    var goods = new ItemStack(item, Kotd.Core.Trade.Lot(item));
                    bool done = _s.Realms.TradeFor(venue, item, buy, price);
                    if (!done) Tell(g, "Сделка не вышла: товар уже забрали");
                    if (buy) { if (done) Goods(g, goods); else Goods(g, new ItemStack(ItemId.Gold, price)); }
                    else if (!done) Goods(g, goods);
                    else { int left = _s.Bank(price, "Продано: " + Items.Name(item).ToLowerInvariant()); if (left > 0) Goods(g, new ItemStack(ItemId.Gold, left)); }
                    break;
                }
                case Deed.Hire:
                {
                    var realm = _s.Realms.Get(r.Byte());
                    if (realm != null && _s.Realms.HireFor(realm)) { _s.Audit("Переселенец"); break; }
                    Goods(g, new ItemStack(ItemId.Gold, Realms.HirePrice));
                    Tell(g, "Сейчас никто не поехал");
                    break;
                }
                case Deed.Stock:
                {
                    int id = (int)r.UInt();
                    var b = FindBuilding(id);
                    var cart = b == null ? _s.Carts.Get(id) : null;
                    var store = b?.Storage ?? cart?.Cargo;
                    var item = (ItemId)(int)r.UInt();
                    int delta = r.Int();
                    if (!Items.IsKnown(item)) break;
                    if (delta > 0)
                    {
                        int left = cart != null ? cart.Load(item, delta) : store != null ? store.Add(item, delta) : delta;
                        if (left > 0) Give(g, new ItemStack(item, left));
                        break;
                    }
                    int have = store != null ? Math.Min(-delta, store.Count(item)) : 0;
                    if (have > 0) store.Remove(item, have);
                    if (have < -delta) Owe(g, item, -delta - have);
                    break;
                }
                default: throw new FormatException("Неизвестное дело");
            }
        }
    }
}
