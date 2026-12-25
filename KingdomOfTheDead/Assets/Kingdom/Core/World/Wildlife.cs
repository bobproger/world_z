using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа в сохранениях и сообщениях: не менять.</summary>
    public enum BeastKind { Deer = 1, Boar = 2, Hare = 3, Hen = 4, Bear = 5 }
    public enum BeastState { Idle = 0, Graze = 1, Walk = 2, Flee = 3, Alert = 4, Charge = 5, Attack = 6, Dead = 7 }

    public sealed class BeastDef
    {
        public BeastKind Kind;
        public string Name;
        public float Health, Radius, Walk, Run;
        /// <summary>Сколько метров проходит за один круг шага и бега: по ним подгоняются движения. Числа печатает build_animals.py.</summary>
        public float WalkStride, RunStride;
        /// <summary>Середина туловища над землёй: сюда летит стрела.</summary>
        public float Aim;
        /// <summary>Сколько кусков сырого мяса остаётся.</summary>
        public int Meat;
        /// <summary>Сколько ткани выйдет из шкуры или пера.</summary>
        public int Cloth;
        /// <summary>Замечает спокойно идущего героя с такого расстояния, м. Крадущегося — вдвое ближе, бегущего — дальше.</summary>
        public float Notice;
        public float Damage, Reach, AttackTime, Contact;
        public float Turn = 240f;

        public static readonly BeastDef[] All =
        {
            new BeastDef { Kind = BeastKind.Deer, Name = "Олень", Health = 60f, Radius = 0.45f, Walk = 1.3f, Run = 8.2f, WalkStride = 1.06f, RunStride = 3.41f, Aim = 1.0f, Meat = 9, Cloth = 5, Notice = 9f, Damage = 9f, Reach = 1.25f, AttackTime = 0.95f, Contact = 0.45f },
            new BeastDef { Kind = BeastKind.Boar, Name = "Кабан", Health = 95f, Radius = 0.45f, Walk = 1.05f, Run = 6.4f, WalkStride = 0.78f, RunStride = 1.95f, Aim = 0.6f, Meat = 7, Cloth = 3, Notice = 6.5f, Damage = 17f, Reach = 1.15f, AttackTime = 0.9f, Contact = 0.4f, Turn = 170f },
            new BeastDef { Kind = BeastKind.Hare, Name = "Заяц", Health = 1f, Radius = 0.2f, Walk = 0.85f, Run = 5f, WalkStride = 0.42f, RunStride = 1.5f, Aim = 0.24f, Meat = 2, Cloth = 1, Notice = 0f },
            new BeastDef { Kind = BeastKind.Hen, Name = "Курица", Health = 8f, Radius = 0.2f, Walk = 0.45f, Run = 2.6f, WalkStride = 0.26f, RunStride = 0.66f, Aim = 0.32f, Meat = 1, Cloth = 1, Notice = 2.4f, Turn = 420f },
            // Медведь живёт только в горах новых земель: к нему идут за шкурой с хорошим оружием.
            new BeastDef { Kind = BeastKind.Bear, Name = "Медведь", Health = 210f, Radius = 0.6f, Walk = 0.95f, Run = 6.6f, WalkStride = 1.15f, RunStride = 3.3f, Aim = 0.8f, Meat = 14, Cloth = 8, Notice = 8f, Damage = 27f, Reach = 1.5f, AttackTime = 1.2f, Contact = 0.55f, Turn = 160f }
        };

        public static BeastDef Get(BeastKind kind) => All[(int)kind - 1];
        public bool Fights => Damage > 0f;
        /// <summary>Кабан и медведь не убегают, а нападают сами.</summary>
        public bool Fierce => Kind == BeastKind.Boar || Kind == BeastKind.Bear;
    }

    /// <summary>Один зверь. Пока рядом нет героев, он не живёт, а только помнит, где его дом и цел ли он.</summary>
    public sealed class Beast
    {
        /// <summary>С этого числа в прицеле лука начинаются звери: номера врагов меньше.</summary>
        public const int AimBase = 1 << 20;
        public readonly int Id;
        public readonly BeastDef Def;
        public Vec2 Home { get; internal set; }
        public Vec2 Position;
        public float Elevation, Yaw, Speed, Health;
        public BeastState State { get; internal set; }
        public float StateTime { get; internal set; }
        /// <summary>В какой день убит.</summary>
        public int DeathDay { get; internal set; }
        /// <summary>Рядом есть кто-то из героев: зверь живёт и виден.</summary>
        public bool Present { get; internal set; }
        public bool Alive => Health > 0f;
        public int AimId => AimBase + Id;
        /// <summary>Поза, присланная хозяином мира.</summary>
        public Snap Shown;

        internal Rng Dice;
        internal Vec2 Goal, Gathered;
        /// <summary>Сколько секунд до прихода нового зверя на смену убитому.</summary>
        internal float Back;
        internal float Next, Rest, Scan, Heading, Struck, Left;
        internal bool Hit, Angry, Tossed;
        internal readonly List<Obstacle> Near = new List<Obstacle>();

        internal Beast(int id, BeastDef def, Vec2 home, ulong dice) { Id = id; Def = def; Home = Position = home; Health = def.Health; Dice = new Rng(dice); Gathered = new Vec2(1e6f, 1e6f); }

        internal void Turn(BeastState state) { State = state; StateTime = 0f; Hit = false; }
    }

    /// <summary>
    /// Звери острова. Кто где живёт, решает зерно партии; ходят, пугаются и нападают они только рядом с героями, поэтому острову
    /// в пять квадратных километров это почти ничего не стоит. Места и пути считает ядро: в игре, в проверках и у друга всё одинаково.
    /// </summary>
    public sealed class Wildlife
    {
        /// <summary>Ближе этого зверь оживает, дальше Sleep засыпает, м.</summary>
        public const float Wake = 72f, Sleep = 84f;
        /// <summary>Через сколько секунд после добычи в лес приходит другой зверь — не туда же и не на глазах. На следующий день он есть в любом случае.</summary>
        public const float Return = 210f;
        /// <summary>Ближе этого друг к другу звери не живут: в лесу встречаешь одного, а не стаю.</summary>
        public const float Apart = 46f;
        const float BodyLife = 45f, HomeRange = 9f, HeartPeace = 26f;

        readonly GameSession _s;
        readonly Dictionary<int, (int day, float health)> _saved = new Dictionary<int, (int, float)>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>();
        readonly Dictionary<object, (Vec2 at, float speed)> _pace = new Dictionary<object, (Vec2, float)>();
        MapData _map;
        float _wait;

        public readonly List<Beast> Beasts = new List<Beast>();
        /// <summary>Ранен или убит: место, откуда ударили, нужно для брызг.</summary>
        public event Action<Beast, HitReport, Vec2> Wounded;
        /// <summary>Зверь насторожился, кинулся или побежал: для голоса.</summary>
        public event Action<Beast> Startled;

        public Wildlife(GameSession s) { _s = s; }

        // ---------------------------------------------------------------- расселение

        internal void Enter(MapData map)
        {
            _map = map;
            if (Beasts.Count > 0) return;
            var rng = Rng.For(_s.Seed, "beasts", 1);
            // Вокруг мест, куда герой придёт наверняка, есть по одному зверю, дальше — как повезёт.
            var camps = map.Camps;
            Settle(map.Start.Position, ref rng, 0, 0, 1, 1);
            // Новые земли заселяются последними: на старом острове звери остаются прежними.
            static bool East(Vec2 p) => p.X > 1280f;
            foreach (var c in camps)
            {
                if (East(c.Position)) continue;
                bool first = c.Position.Equals(camps[0].Position);
                Settle(c.Position, ref rng, 1, first || rng.Chance(0.5f) ? 1 : 0, first ? 0 : 1, !first && rng.Chance(0.4f) ? 1 : 0);
            }
            Settle(map.VillageCenter, ref rng, 0, 0, 0, 2);
            foreach (var p in map.ExplorationSites) if (!East(p.Position)) Settle(p.Position, ref rng, rng.Chance(0.4f) ? 1 : 0, rng.Chance(0.25f) ? 1 : 0, rng.Chance(0.3f) ? 1 : 0, 0);
            for (int i = 0; i < map.WaterAccess.Count; i += 6) if (!East(map.WaterAccess[i].Position)) Settle(map.WaterAccess[i].Position, ref rng, rng.Chance(0.4f) ? 1 : 0, rng.Chance(0.2f) ? 1 : 0, rng.Chance(0.3f) ? 1 : 0, 0);
            foreach (var list in new[] { map.Camps, map.ExplorationSites, map.WaterAccess })
                for (int i = 0; i < list.Count; i += list == map.WaterAccess ? 4 : 1)
                    if (East(list[i].Position)) Settle(list[i].Position, ref rng, list == map.Camps || rng.Chance(0.5f) ? 1 : 0, rng.Chance(0.3f) ? 1 : 0, list == map.Camps || rng.Chance(0.35f) ? 1 : 0, 0);
            foreach (var p in map.ExplorationSites) if (East(p.Position) && rng.Chance(0.6f)) Place(BeastKind.Bear, 1, p.Position, 60f, 130f, ref rng);
            foreach (var kv in _saved) if (Get(kv.Key) is Beast b) Apply(b, kv.Value.day, kv.Value.health);
            _saved.Clear();
        }

        void Settle(Vec2 centre, ref Rng rng, int deer, int boars, int hares, int hens)
        {
            Place(BeastKind.Deer, deer, centre, 38f, 95f, ref rng);
            Place(BeastKind.Boar, boars, centre, 58f, 120f, ref rng);
            Place(BeastKind.Hare, hares, centre, 18f, 70f, ref rng);
            Place(BeastKind.Hen, hens, centre, 12f, 60f, ref rng);
        }

        void Place(BeastKind kind, int count, Vec2 centre, float from, float to, ref Rng rng)
        {
            for (int n = 0; n < count; n++)
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    var p = centre + Vec2.FromYaw(rng.Range(0f, 360f)) * rng.Range(from, to);
                    ulong dice = rng.NextULong();
                    if (!Dwelling(kind, p) || !Alone(null, p)) continue;
                    var b = new Beast(Beasts.Count + 1, BeastDef.Get(kind), p, dice) { Elevation = _map.Grid.Elevation(p) };
                    b.Yaw = b.Heading = b.Dice.Range(0f, 360f);
                    Beasts.Add(b);
                    break;
                }
        }

        /// <summary>Нет ли поблизости чужого дома.</summary>
        bool Alone(Beast self, Vec2 p)
        {
            foreach (var b in Beasts) if (b != self && Vec2.SqrDistance(b.Home, p) < Apart * Apart) return false;
            return true;
        }

        bool Dwelling(BeastKind kind, Vec2 p)
        {
            if (!PlanningGrid.InBounds(p) || _map.Grid.SlopeDegrees(p) > 17f || _map.IsWater(p) || _map.WaterDepth(p) > 0f) return false;
            foreach (var h in _map.Village) if (h.Footprint.Distance(p) < 1.4f) return false;
            if (kind == BeastKind.Hen) return true;
            if (_map.InVillage(p)) return false;
            // Кабан посреди будущего поселения никому не нужен.
            float far = kind == BeastKind.Bear ? 60f : kind == BeastKind.Boar ? 50f : kind == BeastKind.Deer ? 24f : 10f;
            foreach (var c in _map.Camps) if (Vec2.Distance(c.Position, p) < far) return false;
            return kind != BeastKind.Boar || Vec2.Distance(_map.Start.Position, p) > 45f;
        }

        public Beast Get(int id) => id >= 1 && id <= Beasts.Count ? Beasts[id - 1] : null;

        // ---------------------------------------------------------------- сохранение

        internal IEnumerable<(int id, int day, float health)> Changes()
        {
            foreach (var b in Beasts) if (b.Health < b.Def.Health - 0.5f) yield return (b.Id, b.DeathDay, b.Health);
            foreach (var kv in _saved) yield return (kv.Key, kv.Value.day, kv.Value.health);
        }

        internal void Restore(int id, int day, float health) { if (Get(id) is Beast b) Apply(b, day, health); else _saved[id] = (day, health); }

        static void Apply(Beast b, int day, float health)
        {
            b.Health = Num.Clamp(health, 0f, b.Def.Health);
            b.DeathDay = day;
            // Мясо убитого лежит отдельной кучей, а тела после загрузки уже нет.
            if (!b.Alive) { b.Turn(BeastState.Dead); b.Left = 0f; b.Back = Return; b.Present = false; }
        }

        // ---------------------------------------------------------------- время

        internal void Tick(float dt)
        {
            if (_map == null) return;
            Notice(dt);
            if (Beasts.Count == 0 || !_s.Config.Wildlife) return;
            _wait -= dt;
            if (_wait <= 0f) { _wait = 0.5f; Rouse(); }
            foreach (var b in Beasts) if (b.Present) Live(b, dt);
        }

        /// <summary>Кому пора проснуться, заснуть или прийти на место убитого.</summary>
        void Rouse()
        {
            foreach (var b in Beasts)
            {
                float d = Away(b.Position);
                if (b.Alive)
                {
                    bool on = d < (b.Present ? Sleep : Wake);
                    if (on == b.Present) continue;
                    b.Present = on;
                    // Уснул далеко от дома — вернётся домой, пока никто не видит.
                    if (!on) { b.Position = b.Home; b.Elevation = _map.Elevation(b.Home); b.Angry = false; b.Speed = 0f; if (b.Def.Health > 20f) b.Health = b.Def.Health; b.Turn(BeastState.Idle); }
                    else { Resettle(b); b.Elevation = _map.Elevation(b.Position); b.Next = b.Dice.Range(0.5f, 4f); b.Gathered = new Vec2(1e6f, 1e6f); }
                    continue;
                }
                b.Back -= 0.5f;
                if (b.Present || b.Back > 0f && _s.Cycle.Day <= b.DeathDay || _s.Cycle.Phase != DayPhase.Day || !Elsewhere(b)) continue;
                b.Health = b.Def.Health;
                b.Position = b.Home;
                b.Tossed = b.Angry = false;
                b.Turn(BeastState.Idle);
            }
        }

        /// <summary>Новый зверь селится поодаль от того места, где убили прежнего, и приходит незаметно.</summary>
        bool Elsewhere(Beast b)
        {
            for (int i = 0; i < 12; i++)
            {
                var p = b.Home + Vec2.FromYaw(b.Dice.Range(0f, 360f)) * b.Dice.Range(b.Def.Kind == BeastKind.Hen ? 0f : 30f, 95f);
                if (Away(p) < Sleep || !Dwelling(b.Def.Kind, p) || !Alone(b, p)) continue;
                if (_s.Heart != null && b.Def.Kind != BeastKind.Hen && Vec2.Distance(p, _s.Heart.Position) < HeartPeace) continue;
                b.Home = p;
                b.Elevation = _map.Elevation(p);
                return true;
            }
            return false;
        }

        /// <summary>До ближайшего героя. Павший тоже считается: он вот-вот вернётся, а зверю незачем исчезать на глазах.</summary>
        float Away(Vec2 p)
        {
            float best = Vec2.Distance(p, _s.Hero.Position);
            foreach (var f in _s.Friends) if (f.Here) best = MathF.Min(best, Vec2.Distance(p, f.Position));
            return best;
        }

        /// <summary>Поселение выросло там, где жил зверь: он уходит на край. Куры остаются.</summary>
        void Resettle(Beast b)
        {
            if (b.Def.Kind == BeastKind.Hen || _s.Heart == null) return;
            float peace = b.Def.Fierce ? HeartPeace * 1.8f : HeartPeace;
            if (Vec2.Distance(b.Home, _s.Heart.Position) > peace) return;
            for (int i = 0; i < 24; i++)
            {
                var p = _s.Heart.Position + Vec2.FromYaw((b.Home - _s.Heart.Position).Yaw + i * 47f) * (peace + 6f + i);
                if (!Dwelling(b.Def.Kind, p)) continue;
                b.Home = b.Position = p;
                return;
            }
        }

        /// <summary>Как быстро движется каждый герой: бегущего слышно издалека, крадущегося почти нет.</summary>
        void Notice(float dt)
        {
            Track(this, _s.Hero.Position, dt);
            foreach (var f in _s.Friends) if (f.Here) Track(f, f.Position, dt);
        }

        void Track(object who, Vec2 at, float dt)
        {
            float speed = _pace.TryGetValue(who, out var was) ? Num.Lerp(was.speed, MathF.Min(12f, Vec2.Distance(was.at, at) / dt), 1f - MathF.Exp(-6f * dt)) : 0f;
            _pace[who] = (at, speed);
        }

        /// <summary>0,5 — идёт шагом или стоит, 1 — трусцой, 1,55 — бежит.</summary>
        internal float Loudness(Companion who)
        {
            float v = _pace.TryGetValue(who ?? (object)this, out var p) ? p.speed : 0f;
            return v < 2.4f ? 0.5f : v < 5.4f ? 1f : 1.55f;
        }

        // ---------------------------------------------------------------- поведение

        void Live(Beast b, float dt)
        {
            b.StateTime += dt;
            b.Rest -= dt;
            if (!b.Alive) { Rot(b, dt); return; }
            bool hero = _s.NearestHero(b.Position, out var foe, out var who);
            float d = hero ? Vec2.Distance(b.Position, foe) : 1e6f;
            var def = b.Def;
            switch (b.State)
            {
                case BeastState.Attack: Strike(b, foe, d, who, dt); return;
                case BeastState.Alert:
                    Slow(b, dt);
                    Face(b, (foe - b.Position).Yaw, dt);
                    if (d > def.Notice * 1.5f && !b.Angry) { Calm(b, 2f); return; }
                    if (b.StateTime > (b.Angry ? 0.45f : 1.1f)) { b.Turn(BeastState.Charge); Startled?.Invoke(b); }
                    return;
                case BeastState.Charge:
                    if (!hero || b.StateTime > 6f || Vec2.Distance(b.Position, b.Home) > 34f || d > 18f) { b.Angry = false; Calm(b, 4f); return; }
                    if (d < def.Reach + HeroState.Radius && MathF.Abs(Angles.Delta(b.Yaw, (foe - b.Position).Yaw)) < 50f) { b.Turn(BeastState.Attack); return; }
                    if (!Go(b, (foe - b.Position).Yaw, def.Run, dt)) { b.Angry = false; Calm(b, 4f); }
                    return;
                case BeastState.Flee: Run(b, foe, d, dt); return;
            }

            // Мертвецов пугается любой, кроме кабана.
            float dead = 1e6f;
            var rotten = foe;
            if (_s.Enemies.Count > 0 && !def.Fierce)
                foreach (var e in _s.Enemies) { float q = e.Alive && e.Brain.State != ZombieState.Asleep ? Vec2.Distance(e.Position, b.Position) : 1e6f; if (q < dead) { dead = q; rotten = e.Position; } }
            if (dead < 5f) { Scare(b, rotten); return; }

            if (def.Notice > 0f && b.Rest <= 0f && d < def.Notice * Loudness(who))
            {
                if (def.Fierce)
                {
                    // Верхом мимо кабана можно проехать, а пешего он к себе не подпускает.
                    if (d < def.Notice) { b.Turn(BeastState.Alert); Startled?.Invoke(b); return; }
                }
                else if (def.Fights && d < 2.3f && !b.Tossed) { b.Tossed = true; b.Turn(BeastState.Attack); return; }
                else { Scare(b, foe); return; }
            }
            Peace(b, dt);
        }

        void Scare(Beast b, Vec2 from)
        {
            bool fresh = b.State != BeastState.Flee;
            b.Turn(BeastState.Flee);
            b.Heading = (b.Position - from).Yaw + b.Dice.Range(-25f, 25f);
            b.Next = b.Def.Kind == BeastKind.Hen ? b.Dice.Range(1.1f, 1.9f) : b.Def.Kind == BeastKind.Hare ? 0.9f : b.Dice.Range(2.8f, 4.4f);
            b.Scan = 0.6f;
            if (fresh) Startled?.Invoke(b);
        }

        void Run(Beast b, Vec2 foe, float d, float dt)
        {
            b.Scan -= dt;
            if (b.Scan <= 0f)
            {
                b.Scan = 0.6f;
                // Далеко от дома не уносится: забирает дугой обратно.
                float away = (b.Position - foe).Yaw, home = (b.Home - b.Position).Yaw;
                float pull = Num.Clamp01((Vec2.Distance(b.Position, b.Home) - 25f) / 35f);
                b.Heading = away + Num.Clamp(Angles.Delta(away, home), -80f, 80f) * pull;
            }
            bool free = Go(b, b.Heading, b.Def.Run, dt);
            if (free && b.StateTime < b.Next) return;
            // Курица тут же успокаивается и второй раз сразу не бежит, олень остаётся настороже.
            b.Tossed = false;
            Calm(b, b.Def.Kind == BeastKind.Hen ? 4.5f : free ? 0.8f : 0f);
            if (!free && b.Def.Kind == BeastKind.Deer && d < 3f && b.Def.Fights) { b.Tossed = true; b.Turn(BeastState.Attack); }
        }

        void Calm(Beast b, float rest) { b.Turn(BeastState.Idle); b.Rest = rest; b.Next = b.Dice.Range(2f, 5f); }

        void Peace(Beast b, float dt)
        {
            switch (b.State)
            {
                case BeastState.Walk:
                    if (Vec2.Distance(b.Position, b.Goal) < 0.5f || b.StateTime > 14f || !Go(b, (b.Goal - b.Position).Yaw, b.Def.Walk, dt)) { b.Turn(BeastState.Idle); b.Next = b.Dice.Range(1f, 4f); }
                    return;
                case BeastState.Graze:
                    Slow(b, dt);
                    if (b.StateTime > b.Next) { b.Turn(BeastState.Idle); b.Next = b.Dice.Range(1.5f, 5f); }
                    return;
                default:
                    Slow(b, dt);
                    if (b.StateTime < b.Next) return;
                    if (b.Dice.Chance(0.55f)) { b.Turn(BeastState.Graze); b.Next = GrazeTime(b.Def.Kind); return; }
                    b.Goal = b.Home + Vec2.FromYaw(b.Dice.Range(0f, 360f)) * b.Dice.Range(1f, b.Def.Kind == BeastKind.Hare ? 4f : HomeRange);
                    b.Turn(BeastState.Walk);
                    return;
            }
        }

        /// <summary>Столько длится движение «щиплет траву» у каждого.</summary>
        public static float GrazeTime(BeastKind kind) => kind == BeastKind.Deer ? 5f : kind == BeastKind.Boar ? 5.667f : kind == BeastKind.Bear ? 3.267f : kind == BeastKind.Hare ? 3.4f : 3f;

        void Strike(Beast b, Vec2 foe, float d, Companion who, float dt)
        {
            // С разбега скользит вперёд, но не внутрь человека: останавливается на длину лапы.
            if (d > b.Def.Reach * 0.75f + HeroState.Radius) Slow(b, dt); else b.Speed = 0f;
            if (b.StateTime < b.Def.Contact) Face(b, (foe - b.Position).Yaw, dt);
            if (!b.Hit && b.StateTime >= b.Def.Contact)
            {
                b.Hit = true;
                _s.Gore(b, who);
            }
            if (b.StateTime < b.Def.AttackTime) return;
            if (b.Def.Fierce && b.Health > b.Def.Health * 0.25f && d < b.Def.Notice * 1.4f) { b.Angry = true; b.Turn(BeastState.Alert); return; }
            Scare(b, foe);
        }

        /// <summary>Тело лежит, пока не забрали мясо, но не дольше BodyLife.</summary>
        void Rot(Beast b, float dt)
        {
            b.Speed = 0f;
            if ((b.Left -= dt) > 0f) { if (b.Left > 2f && b.StateTime > 2f && !MeatNear(b)) b.Left = 2f; return; }
            b.Present = false;
        }

        bool MeatNear(Beast b)
        {
            foreach (var p in _s.Piles) if (Vec2.SqrDistance(p.Position, b.Position) < 9f) foreach (var s in p.Items) if (s.Item == ItemId.RawMeat) return true;
            return false;
        }

        // ---------------------------------------------------------------- движение

        static readonly float[] Ways = { 0f, 28f, -28f, 56f, -56f, 90f, -90f, 130f, -130f };

        /// <summary>Шаг в сторону yaw с обходом стволов, камней, стен и воды. false — идти некуда.</summary>
        bool Go(Beast b, float yaw, float pace, float dt)
        {
            if (Vec2.Distance(b.Position, b.Gathered) > 6f) { b.Gathered = b.Position; Trail.Gather(_map, b.Position, 6f + 9f, _trees, b.Near); }
            float look = 0.7f + pace * 0.38f, best = float.NaN;
            foreach (float way in Ways)
            {
                var dir = Vec2.FromYaw(yaw + way);
                // Смотрит и под нос: иначе упрётся в ствол, который ближе половины взгляда.
                if (!Clear(b, b.Position + dir * look) || !Clear(b, b.Position + dir * (look * 0.5f)) || !Clear(b, b.Position + dir * (look * 0.25f)) || !Clear(b, b.Position + dir * 0.3f)) continue;
                best = yaw + way;
                break;
            }
            if (float.IsNaN(best)) { Slow(b, dt); return false; }
            Face(b, best, dt);
            // Пока тело не довернулось, зверь почти не идёт: иначе бежал бы боком.
            float swing = MathF.Abs(Angles.Delta(b.Yaw, best));
            b.Speed = Num.MoveTowards(b.Speed, pace * Num.Lerp(1f, 0.3f, (swing - 20f) / 70f), (pace > 3f ? 16f : 4f) * dt);
            var next = b.Position + Vec2.FromYaw(b.Yaw) * (b.Speed * dt);
            if (!Clear(b, next)) { b.Speed = 0f; if (Clear(b, b.Position)) return true; }
            b.Position = next;
            b.Elevation = _map.Elevation(next);
            return true;
        }

        void Slow(Beast b, float dt)
        {
            if (b.Speed <= 0f) return;
            b.Speed = MathF.Max(0f, b.Speed - 14f * dt);
            var next = b.Position + Vec2.FromYaw(b.Yaw) * (b.Speed * dt);
            if (!Clear(b, next)) { b.Speed = 0f; return; }
            b.Position = next;
            b.Elevation = _map.Elevation(next);
        }

        static void Face(Beast b, float yaw, float dt) => b.Yaw = Num.Repeat(Angles.MoveTowards(b.Yaw, yaw, b.Def.Turn * dt), 360f);

        bool Clear(Beast b, Vec2 p)
        {
            if (!Trail.Passable(_map, p)) return false;
            float r = b.Def.Radius * 0.7f;
            foreach (var o in b.Near) if (Vec2.SqrDistance(o.Position, p) < (o.Radius + r) * (o.Radius + r)) return false;
            foreach (var h in _s.Buildings) if (h.IsAlive && h.Def.Blocks && !(h.Def.Type == BuildingType.Gate && h.DoorOpen) && Vec2.SqrDistance(h.Position, p) < 90f && h.Footprint.Distance(p) < r) return false;
            return true;
        }

        // ---------------------------------------------------------------- удары

        /// <summary>Удар или стрела дошли до зверя. Мясо остаётся один раз — той же кучей на земле, что и любые вещи.</summary>
        public HitReport Strike(Beast b, float damage, Vec2 from)
        {
            if (b == null || !b.Alive || !b.Present) return default;
            float dealt = MathF.Min(b.Health, damage);
            HitReport r;
            if (_s.Owner != null)
            {
                _s.Owner.Hunted(b, damage, from);
                b.Struck = 0.8f;
                b.Health = MathF.Max(0.05f, b.Health - dealt);
                r = new HitReport(true, dealt, dealt >= damage - 0.01f && b.Health <= 0.06f, true);
                Wounded?.Invoke(b, r, from);
                return r;
            }
            b.Health -= dealt;
            if (b.Health <= 0.01f)
            {
                b.Health = 0f;
                b.DeathDay = _s.Cycle.Day;
                b.Left = BodyLife;
                b.Back = Return;
                b.Turn(BeastState.Dead);
                // С разбега туша уезжает вперёд: добыча ждёт там, где она ляжет, а не где её догнали.
                Vec2 lies = b.Position;
                float ground = b.Elevation;
                for (float go = 0.6f; go <= MathF.Min(b.Speed, 5.5f) * 0.42f; go += 0.4f)
                {
                    var next = b.Position + Vec2.FromYaw(b.Yaw) * go;
                    if (!Clear(b, next)) break;
                    lies = next;
                    ground = _map.Elevation(next);
                }
                _s.Drop(new ItemStack(ItemId.RawMeat, b.Def.Meat), lies, ground);
                _s.Drop(new ItemStack(ItemId.Cloth, b.Def.Cloth), lies, ground);
                r = new HitReport(true, dealt, true, false);
            }
            else
            {
                r = new HitReport(true, dealt, false, true);
                if (b.Def.Fierce && b.Health > b.Def.Health * 0.25f) { b.Angry = true; if (b.State != BeastState.Attack) { b.Turn(BeastState.Alert); Startled?.Invoke(b); } }
                else Scare(b, from);
            }
            Wounded?.Invoke(b, r, from);
            return r;
        }

        // ---------------------------------------------------------------- общая игра

        /// <summary>У гостя звери не думают: показывают присланное хозяином.</summary>
        internal void Mirror(Beast b, in Snap s, float dt)
        {
            b.Shown = s;
            b.Present = true;
            b.Position = s.Position;
            b.Elevation = s.Elevation;
            b.Yaw = s.Yaw;
            b.Speed = s.Speed;
            b.StateTime = s.Time;
            var state = (BeastState)Num.Clamp(s.Act, 0, 7);
            if (state != b.State) { b.State = state; if (state == BeastState.Flee || state == BeastState.Alert) Startled?.Invoke(b); }
            b.Struck -= dt;
            float health = state == BeastState.Dead ? 0f : MathF.Max(0.05f, s.Extra);
            if (health < b.Health - 0.5f && b.Struck <= 0f) { float lost = b.Health - health; b.Health = health; Wounded?.Invoke(b, new HitReport(true, lost, state == BeastState.Dead, true), b.Position + Vec2.FromYaw(b.Yaw)); }
            else if (b.Struck <= 0f || state == BeastState.Dead) b.Health = health;
        }

        internal void Lose(Beast b) { b.Present = false; }

        /// <summary>У гостя зверь с этим номером того же вида, что у хозяина.</summary>
        internal void Admit(int id, BeastKind kind)
        {
            if (id < 1 || id > 1000) return;
            while (Beasts.Count < id) Beasts.Add(new Beast(Beasts.Count + 1, BeastDef.Get(kind), new Vec2(0f, 0f), 1));
            if (Beasts[id - 1].Def.Kind != kind) Beasts[id - 1] = new Beast(id, BeastDef.Get(kind), Beasts[id - 1].Home, 1);
        }

        internal static Snap Pose(Beast b) => new Snap { Position = b.Position, Elevation = b.Elevation, Yaw = b.Yaw, Speed = b.Speed, Act = (int)b.State, Time = b.StateTime, Extra = b.Health };
    }
}
