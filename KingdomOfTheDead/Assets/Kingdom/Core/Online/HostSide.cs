using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Виды сообщений игры. Первые три байта разговора: кому (только от хозяина), вид, дальше содержимое.</summary>
    static class Msg
    {
        public const int Hello = 1, Welcome = 2, Refuse = 3, World = 4, Frame = 5, News = 6, Pose = 7, Deeds = 8, Own = 9, Voice = 10;
    }
    enum News { Worked = 1, Shot = 2, Battered = 3, Blow = 4, Say = 5, Give = 6, Owe = 7, Unseat = 8 }
    enum Deed { Struck = 1, Worked = 2, Build = 3, Mark = 4, Cancel = 5, Repaired = 6, Demolish = 7, Door = 8, Toggled = 9, Looted = 10, Pile = 11, Dropped = 12, Call = 13, Assign = 14, Mounted = 15, CallSteed = 16, Stock = 17, Upgrade = 18, Study = 19, Move = 20 }

    public static class Online
    {
        /// <summary>Растёт, когда меняются сообщения: игроки с разными версиями друг друга не поймут.</summary>
        public const int Version = 6; // Move buildings, shared research. Relay protocol is unchanged.
        public const string ContentRevision = "vey-20261223-research"; // Increment whenever shared model/map assets change.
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
                _s.Worked -= OnWorked; _s.TowerShot -= OnShot; _s.Battered -= OnBattered; _s.BlowAtFriend -= OnBlow; _s.Told -= OnTold;
                _s.Friends.Clear();
            }
            _s = s;
            _epoch = _epoch == 0 ? (uint)(DateTime.UtcNow.Ticks & 0x3FFFFFFF) | 1u : _epoch + 1;
            _sections.Reset();
            _enemySent.Clear(); _folkSent.Clear(); _nextFull = 0f;
            if (s == null) return;
            s.Worked += OnWorked; s.TowerShot += OnShot; s.Battered += OnBattered; s.BlowAtFriend += OnBlow; s.Told += OnTold;
            foreach (var g in _guests.Values) { g.Who.Track.Clear(); g.Who.Shown = default; g.Horse.Clear(); g.News.Clear(); s.Friends.Add(g.Who); Welcome(g); }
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
                var steed = _s.Steed;
                if (steed.Rider != g.Who || !g.Horse.Any) continue;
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
                _enemySent.Clear(); _folkSent.Clear();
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
                if (v.Stage == VillagerStage.Hidden || !ShouldSend(_folkSent, v.Def.Id, v.Shown, full, out var old, out bool absolute)) continue;
                sent++;
                _actorRows.UInt((uint)v.Def.Id); PoseDelta.Write(_actorRows, old, v.Shown, absolute);
            }
            _w.UInt((uint)sent); _w.Append(_actorRows);
            var steed = _s.Steed;
            int rider = steed.Ridden ? 1 : steed.Rider != null ? steed.Rider.Number + 1 : 0;
            _w.Byte(rider);
            var horse = steed.Shown;
            horse.Position = steed.Position; horse.Elevation = steed.Elevation; horse.Yaw = steed.Yaw;
            horse.Write(_w);
            _link.Send(_w.ToArray());
        }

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
        void OnShot(Building tower, Enemy e) => Post(News.Shot, w => { w.UInt((uint)tower.Id); w.UInt((uint)e.Id); });
        void OnBattered(Enemy e, Building b) => Post(News.Battered, w => { w.UInt((uint)e.Id); w.UInt((uint)b.Id); });
        void OnTold(string text) => Post(News.Say, w => w.Text(text));
        void OnBlow(Enemy e, Companion who, int attack)
        {
            if (!_guests.TryGetValue(who.Number, out var g)) return;
            g.News.Byte((int)News.Blow);
            g.News.UInt((uint)e.Id);
            g.News.Byte(attack);
        }

        static void Tell(Guest g, string text) { if (text == null) return; g.News.Byte((int)News.Say); g.News.Text(text); }
        static void Give(Guest g, ItemStack s) { if (s.IsEmpty) return; g.News.Byte((int)News.Give); g.News.Stack(s); }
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
                    g.Who.Track.Push(pose);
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
            var g = new Guest { Who = new Companion(n, name, device) };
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
                _s.Friends.Remove(g.Who);
                if (_s.Steed.Rider == g.Who) _s.Steed.Return();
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
                case Deed.Study: { string id=r.Text(); if(g.Who.Alive && g.Who.Here && !_s.StudyFor(id,g.Who.Position,g.Who.Elevation,out problem))Tell(g,problem);break; }
                case Deed.Struck:
                {
                    var e = FindEnemy((int)r.UInt());
                    float damage = Num.Clamp(r.Cm(), 0f, 200f);
                    var from = r.Place();
                    if (e != null && e.Alive) _s.OnWoundSeen(e, _s.StrikeEnemy(e, damage, from), from);
                    break;
                }
                case Deed.Worked:
                {
                    ulong key = r.UInt();
                    var at = r.Place();
                    bool rock = r.Bool();
                    float damage = Num.Clamp(r.Cm(), 0f, 100f);
                    var from = r.Place();
                    if (!Find(_map, key, at, rock, _trees, _rocks, out var record, out float size)) break;
                    if (_s.WorkSeenAt(record, rock, size, damage, from).Hit) OnWorked(record, rock, damage, from);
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
                case Deed.Assign: { var v = _s.Folk.Get((int)r.UInt()); var job = (Job)Num.Clamp(r.Byte(), 0, 6); if (v != null) _s.Folk.Assign(v, job); break; }
                case Deed.Mounted:
                    if (r.Bool()) { g.Horse.Clear(); if (!_s.Steed.Lend(g.Who)) g.News.Byte((int)News.Unseat); }
                    else if (_s.Steed.Rider == g.Who) _s.Steed.Return();
                    break;
                case Deed.CallSteed: Tell(g, _s.Steed.CallTo(g.Who, out problem) ? null : problem); break;
                case Deed.Stock:
                {
                    var b = FindBuilding((int)r.UInt());
                    var item = (ItemId)(int)r.UInt();
                    int delta = r.Int();
                    if (!Items.IsKnown(item)) break;
                    if (delta > 0)
                    {
                        int left = b?.Storage != null ? b.Storage.Add(item, delta) : delta;
                        if (left > 0) Give(g, new ItemStack(item, left));
                        break;
                    }
                    int have = b?.Storage != null ? Math.Min(-delta, b.Storage.Count(item)) : 0;
                    if (have > 0) b.Storage.Remove(item, have);
                    if (have < -delta) Owe(g, item, -delta - have);
                    break;
                }
                default: throw new FormatException("Неизвестное дело");
            }
        }
    }
}
