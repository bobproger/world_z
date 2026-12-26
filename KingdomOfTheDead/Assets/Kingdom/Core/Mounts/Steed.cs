using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Чем конь занят без всадника. Числа в сохранениях: не менять.</summary>
    public enum SteedErrand { Graze = 0, Come = 1, Home = 2, Stall = 3, Flee = 4, Tame = 5 }

    /// <summary>Чего хочет конь без всадника. Дорогу ищет тело, как у жителей.</summary>
    public struct SteedIntent
    {
        public bool Move;
        /// <summary>По прямой: в стойло и из него, где общей навигации нет.</summary>
        public bool Straight;
        /// <summary>Пятится: идёт крупом вперёд.</summary>
        public bool Back;
        public Vec2 Destination;
        /// <summary>Скорость, м/с, и расстояние до цели, которое ещё годится, если ближе не подпускают.</summary>
        public float Pace, Slack;
        public bool Turn;
        public float FaceYaw;
        /// <summary>Щиплет траву.</summary>
        public bool Eat;
    }

    /// <summary>Стойло в конюшне: где стоит конь, где он разворачивается перед входом и куда смотрит.</summary>
    public readonly struct Stall
    {
        public readonly Vec2 Place, Front;
        public readonly float Yaw;
        public Stall(Building stable)
        {
            var foot = stable.Footprint;
            // Половина с кормушкой у задней стены. Конь стоит мордой наружу: его видно с фасада, и выезжает он вперёд.
            Place = foot.Center + foot.Right * 1.25f + foot.Forward * 0.25f;
            Front = Place + foot.Forward * 2.9f;
            Yaw = stable.Yaw;
        }
    }

    /// <summary>
    /// Верховой конь: где он, чей, что делает без всадника. Дикая лошадь — тоже он, пока её не приручили. Под седлом его ведёт игрок, а здесь остаются правила: кто на нём, кого он сбивает.
    /// Мертвецы его не трогают и убить его нельзя: потерять единственного коня в партии на двенадцать ночей было бы слишком дорого.
    /// </summary>
    public sealed class Steed
    {
        /// <summary>Открытое место у корыта за кузницей Старого Брода: до ближайшей ели семь метров, ветки коня не закрывают.</summary>
        public static readonly Vec2 Pasture = new Vec2(-209.48f, -78.13f);
        const float PastureYaw = 120f;
        /// <summary>Без конюшни конь слышит зов только отсюда, м.</summary>
        public const float Hearing = 60f;
        public const float Radius = 0.42f, MountReach = 2.1f;
        /// <summary>Быстрее этого конь сбивает грудью.</summary>
        public const float ChargeSpeed = 4f;
        const float ComeClose = 2.6f;

        readonly GameSession _s;
        readonly Dictionary<int, float> _struck = new Dictionary<int, float>();
        readonly List<Enemy> _hit = new List<Enemy>();
        Rng _rng;
        Vec2 _anchor, _goal;
        float _wait, _refused, _eat;
        int _step;
        bool _strolling;

        public Vec2 Position;
        public float Elevation, Yaw, Speed;
        /// <summary>Номер в табуне: 0 — конь из деревни, дальше дикие. По нему же масть.</summary>
        public readonly int Index;
        public int Coat => Index % 6;
        public bool Owned { get; private set; }
        /// <summary>Ещё ничья и к седлу не привыкла: сперва её приручают.</summary>
        public bool Wild => Index > 0 && !Owned;
        public string Name => Index == 0 ? "Конь" : Stud.CoatName(Coat) + " конь";
        /// <summary>Доверие дикой лошади, от 0 до 1.</summary>
        public float Trust { get; private set; }
        /// <summary>Жуёт или нюхает руку: сейчас ей не до следующего угощения.</summary>
        public bool Busy => Errand == SteedErrand.Tame || Errand == SteedErrand.Flee;
        /// <summary>Луг, вокруг которого она ходит, и видел ли её кто-нибудь вблизи.</summary>
        public Vec2 Meadow { get; private set; }
        public bool Seen;
        public bool Ridden { get; private set; }
        public SteedErrand Errand { get; private set; }

        /// <summary>Друг, который сейчас в седле.</summary>
        public Companion Rider;
        /// <summary>Поза, присланная с телефона, который ведёт коня. У хозяина её пишет тело.</summary>
        public Snap Shown;
        /// <summary>Коня ведёт другой телефон: здесь он только показывается.</summary>
        public bool Remote => !Ridden && (Rider != null || _s.Owner != null || Wild);
        /// <summary>Кто звал: друг или, если null, герой этого телефона.</summary>
        Companion _caller;
        Vec2 Master => _caller != null ? _caller.Position : _s.Hero.Position;

        /// <summary>Сбил мертвеца грудью: для вспышки и тряски.</summary>
        public event Action<Enemy, HitReport> Trampled;

        public Steed(GameSession s, int index)
        {
            _s = s;
            Index = index;
            _rng = Rng.For(s.Seed, "steed", index);
            Position = _anchor = Pasture;
            Yaw = PastureYaw;
            if (s.Grid != null) Elevation = s.Grid.Elevation(Position);
            _wait = 12f;
        }

        public Building Stable => _s.Stud.StableOf(this);

        /// <summary>Одной строкой: чем занят. Показывается на карте.</summary>
        public string Status
        {
            get
            {
                if (Ridden || Rider != null) return "Под седлом";
                switch (Errand)
                {
                    case SteedErrand.Come: return "Идёт на зов";
                    case SteedErrand.Home: return "Идёт в конюшню";
                    case SteedErrand.Stall: return "В конюшне";
                    default: return Owned ? "Пасётся" : "Ничей";
                }
            }
        }

        // ---------------------------------------------------------------- хозяин

        public bool Mount()
        {
            if (Ridden || Rider != null || !_s.Hero.Alive || Wild || _s.Steed.Ridden) return false;
            if (!Owned) { Owned = true; _s.Say("Конь теперь твой"); }
            _s.Stud.Choose(this);
            Ridden = true;
            Speed = 0f;
            _s.Hero.Tool = ItemId.None;
            _s.Hero.Blocking = false;
            Graze();
            _s.Owner?.Mounted(this, true);
            return true;
        }

        /// <summary>Слез сам или упал из седла. Конь остаётся, где стоит.</summary>
        public void Dismount()
        {
            Ridden = false;
            Speed = 0f;
            Graze();
            _s.Owner?.Mounted(this, false);
        }

        /// <summary>Друг сел в седло. false — оно занято.</summary>
        internal bool Lend(Companion rider)
        {
            if (Ridden || Rider != null || Wild) return false;
            Rider = rider;
            Owned = true;
            Speed = 0f;
            Graze();
            return true;
        }

        /// <summary>Друг слез или вышел из игры: конь стоит там, где он его оставил.</summary>
        internal void Return()
        {
            if (Rider == null) return;
            Rider = null;
            Speed = 0f;
            Graze();
        }

        internal void Mirror(bool owned, SteedErrand errand) { Owned = owned; if (!Ridden) Errand = errand; }

        /// <summary>Друг позвал коня к себе.</summary>
        internal bool CallTo(Companion who, out string problem)
        {
            _caller = who;
            return Answer(out problem);
        }

        public bool Call(out string problem) { _caller = null; return Answer(out problem); }

        bool Answer(out string problem)
        {
            problem = null;
            if (Rider != null) { problem = "На коне сейчас друг"; return false; }
            if (!Owned || Ridden) { problem = "Коня пока нет"; return false; }
            float far = Vec2.Distance(Position, Master);
            if (!_s.Stud.AnyStable && far > Hearing) { problem = $"Конь не слышит: до него {far:0} м. Из конюшни он придёт отовсюду"; return false; }
            if (_s.Owner != null) { _s.Owner.CallSteed(this); return true; }
            Errand = SteedErrand.Come;
            _goal = Master;
            _wait = 2f;
            _strolling = false;
            _s.Say("Конь услышал тебя");
            return true;
        }

        /// <summary>Конюшня готова: свой конь идёт в неё сразу, чужого сначала надо найти.</summary>
        internal void OnStableBuilt() { if (Owned && !Ridden && Errand == SteedErrand.Graze) GoHome(); }

        void Graze()
        {
            Errand = SteedErrand.Graze;
            _anchor = Position;
            _strolling = false;
            _wait = _rng.Range(12f, 26f);
            _eat = _rng.Range(4f, 9f);
        }

        void GoHome() { Errand = SteedErrand.Home; _step = 0; _strolling = false; }

        // ---------------------------------------------------------------- без всадника

        /// <summary>blocked — до места из прошлого намерения не дойти, arrived — дорога кончилась, ближе не подойти.</summary>
        public SteedIntent Tick(float dt, bool blocked, bool arrived)
        {
            var intent = default(SteedIntent);
            if (Ridden || Rider != null) return intent;
            _refused -= dt;
            _wait -= dt;
            // В оглоблях стоит, где поставили: иначе уволок бы телегу за травой.
            if (Errand != SteedErrand.Come && _s.Carts.Of(this) != null) { if (Errand != SteedErrand.Graze) Graze(); return Stand(dt, intent); }
            var stable = Stable;
            if (stable == null && (Errand == SteedErrand.Home || Errand == SteedErrand.Stall)) Graze();
            // Вывести коня из стойла можно только прямо: конюшня для навигации сплошная.
            if (stable != null && (Errand == SteedErrand.Come || Errand == SteedErrand.Graze || Errand == SteedErrand.Home && _step == 0) && stable.Footprint.Grow(0.35f).Contains(Position))
            {
                var stall = new Stall(stable);
                if (Errand == SteedErrand.Graze || Errand == SteedErrand.Home && Vec2.Distance(Position, stall.Place) < 0.3f) { Errand = SteedErrand.Stall; return Stand(dt, intent); }
                return Go(dt, intent, stall.Front, SteedMotion.Walk, 0.1f, true);
            }
            switch (Errand)
            {
                case SteedErrand.Come: return Come(dt, intent, blocked, arrived);
                case SteedErrand.Home: return Home(dt, intent, new Stall(stable), blocked, arrived);
                case SteedErrand.Stall:
                    intent.Turn = true;
                    intent.FaceYaw = stable.Yaw;
                    return Stand(dt, intent);
                default: return Pasturing(dt, intent, stable, blocked, arrived);
            }
        }

        SteedIntent Stand(float dt, SteedIntent intent) { Speed = SteedMotion.Toward(Speed, 0f, dt); return intent; }

        /// <summary>Разгон и торможение считаются здесь, поэтому в игре и в проверках конь бежит одинаково.</summary>
        SteedIntent Go(float dt, SteedIntent intent, Vec2 to, float pace, float slack, bool straight = false)
        {
            pace = MathF.Min(pace, _s.Carts.Pace(this));
            float left = MathF.Max(0f, Vec2.Distance(Position, to) - slack * 0.5f);
            Speed = SteedMotion.Toward(Speed, MathF.Min(pace, MathF.Max(0.6f, MathF.Sqrt(2f * SteedMotion.Braking * 0.45f * left))), dt);
            intent.Move = true;
            intent.Straight = straight;
            intent.Destination = to;
            intent.Pace = MathF.Max(0.4f, Speed);
            intent.Slack = slack;
            return intent;
        }

        SteedIntent Come(float dt, SteedIntent intent, bool blocked, bool arrived)
        {
            var hero = Master;
            float far = Vec2.Distance(Position, hero);
            if (far < ComeClose || (_caller != null ? !_caller.Alive : !_s.Hero.Alive)) { Graze(); return Stand(dt, intent); }
            if (blocked) { _s.Say("Конь не может к тебе пройти"); Graze(); return Stand(dt, intent); }
            // Хозяин ходит, а дорога считается не каждый шаг: точка обновляется, когда он ушёл далеко или когда конь до неё добежал.
            float moved = Vec2.Distance(_goal, hero);
            if (moved > 9f && _wait <= 0f || (arrived || Vec2.Distance(Position, _goal) < ComeClose) && moved > 1f) { _goal = hero; _wait = 2f; }
            else if (arrived && moved <= 1f) { Graze(); return Stand(dt, intent); }
            return Go(dt, intent, _goal, far > 16f ? 8.2f : far > 7f ? SteedMotion.Canter * 0.85f : SteedMotion.Walk, ComeClose * 0.9f);
        }

        SteedIntent Home(float dt, SteedIntent intent, Stall stall, bool blocked, bool arrived)
        {
            float far = Vec2.Distance(Position, stall.Front);
            if (_step == 0)
            {
                if (blocked) { _refused = 45f; Graze(); return Stand(dt, intent); }
                if (far < 0.4f || arrived && far < 1f) _step = 1;
                else return Go(dt, intent, stall.Front, far > 9f ? SteedMotion.Canter : SteedMotion.Walk, 0.3f);
            }
            // Перед конюшней разворачивается мордой наружу и заходит задом.
            intent.Turn = true;
            intent.FaceYaw = stall.Yaw;
            if (_step == 1)
            {
                if (Speed > 0.05f || MathF.Abs(Angles.Delta(Yaw, stall.Yaw)) > 4f) return Stand(dt, intent);
                _step = 2;
            }
            if (Vec2.Distance(Position, stall.Place) < 0.08f) { Errand = SteedErrand.Stall; return Stand(dt, intent); }
            intent.Back = true;
            return Go(dt, intent, stall.Place, 0.9f, 0f, true);
        }

        SteedIntent Pasturing(float dt, SteedIntent intent, Building stable, bool blocked, bool arrived)
        {
            var c = _s.Cycle;
            float hero = _s.NearestHero(Position, out var near, out _) ? Vec2.Distance(Position, near) : 99f;
            bool evening = c.Phase != DayPhase.Day || c.Evening(70f);
            // Вечером уходит домой сам, если хозяин его оставил: или далеко, или уже дома.
            if (Owned && stable != null && evening && _refused <= 0f && (hero > 25f || _s.Heart != null && Vec2.Distance(_s.Hero.Position, _s.Heart.Position) < 30f)) { GoHome(); return Stand(dt, intent); }
            if (_strolling)
            {
                if (blocked || arrived || Vec2.Distance(Position, _goal) < 0.4f || hero < 3f) { _strolling = false; _wait = _rng.Range(14f, 30f); _eat = _rng.Range(5f, 11f); }
                else return Go(dt, intent, _goal, SteedMotion.Walk * 0.7f, 0.5f);
            }
            _eat -= dt;
            intent.Eat = _eat > 0f && hero > 4f;
            if (_wait <= 0f)
            {
                _wait = _rng.Range(10f, 20f);
                // Рядом с хозяином стоит смирно: на идущего коня не сесть.
                if (hero > 7f && c.Phase == DayPhase.Day) { _goal = _anchor + Vec2.FromYaw(_rng.Range(0f, 360f)) * _rng.Range(1.5f, 4.5f); _strolling = true; }
                else _eat = _rng.Range(4f, 9f);
            }
            return Stand(dt, intent);
        }

        // ---------------------------------------------------------------- под седлом

        /// <summary>Куда его привёл всадник. Герой в седле всегда там же, где конь.</summary>
        public void Carry(Vec2 position, float elevation)
        {
            Position = position;
            Elevation = elevation;
            if (!Ridden) return;
            _s.Hero.Position = position;
            _s.Hero.Elevation = elevation;
            _s.Hero.Yaw = Yaw;
        }

        /// <summary>Мертвец перед грудью скачущего коня: удар по скорости, каждого не чаще раза в секунду. Крупный останавливает коня.</summary>
        internal void Charge(float dt)
        {
            if (_struck.Count > 0)
            {
                var ids = new List<int>(_struck.Keys);
                foreach (int id in ids) if ((_struck[id] -= dt) <= 0f) _struck.Remove(id);
            }
            if (!Ridden || Speed < ChargeSpeed) return;
            var forward = Vec2.FromYaw(Yaw);
            var right = Vec2.FromYaw(Yaw + 90f);
            _hit.Clear();
            foreach (var e in _s.Enemies)
            {
                if (!e.Alive || _struck.ContainsKey(e.Id) || MathF.Abs(e.Elevation - Elevation) > 1.6f) continue;
                var d = e.Position - Position;
                float along = Vec2.Dot(d, forward);
                if (along > -0.2f && along < SteedMotion.Nose + e.Def.Radius && MathF.Abs(Vec2.Dot(d, right)) < SteedMotion.HalfWidth + e.Def.Radius) _hit.Add(e);
            }
            foreach (var e in _hit)
            {
                _struck[e.Id] = 1f;
                var r = _s.StrikeEnemy(e, 6f + Speed * 2.4f, Position, _s.Hero);
                Speed *= Heavy(e.Def) ? 0.25f : 0.86f;
                Trampled?.Invoke(e, r);
            }
        }

        /// <summary>
        /// Быстрее этого сейчас не пойти: мертвец перед мордой держит коня, пока тот не разогнался. Только что сбитый уже не держит,
        /// поэтому сквозь толпу пробиваются с разбега.
        /// </summary>
        public float Held()
        {
            float limit = MathF.Min(SteedMotion.Gallop, _s.Carts.Pace(this));
            if (Speed >= ChargeSpeed) return limit;
            var forward = Vec2.FromYaw(Yaw);
            var right = Vec2.FromYaw(Yaw + 90f);
            foreach (var e in _s.Enemies)
            {
                if (!e.Alive || _struck.ContainsKey(e.Id) || MathF.Abs(e.Elevation - Elevation) > 1.6f) continue;
                var d = e.Position - Position;
                float along = Vec2.Dot(d, forward);
                if (along < 0.2f || along > SteedMotion.Nose + e.Def.Radius + 0.3f || MathF.Abs(Vec2.Dot(d, right)) > SteedMotion.HalfWidth + e.Def.Radius * 0.7f) continue;
                limit = MathF.Min(limit, Heavy(e.Def) ? 0.3f : 1.2f);
            }
            return limit;
        }

        /// <summary>Этих конь с ног не сбивает: упирается сам.</summary>
        public static bool Heavy(ZombieDef def) => def.Radius > 0.45f;

        internal void Restore(Vec2 position, float elevation, float yaw, bool owned, bool ridden, SteedErrand errand)
        {
            Position = _anchor = _goal = position;
            Elevation = elevation;
            Yaw = yaw;
            Owned = owned;
            Ridden = ridden && owned;
            Speed = 0f;
            Errand = Ridden || errand > SteedErrand.Stall ? SteedErrand.Graze : errand;
            _step = 0;
            if (Index > 0) { _placed = true; if (!Owned) Meadow = position; }
        }

        // ---------------------------------------------------------------- дикая

        static readonly float[] Ways = { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 120f, -120f, 170f };
        /// <summary>Идущего шагом подпускает, от бегущего уносится. Медленнее этого герой идёт тихо.</summary>
        public const float Quiet = 0.75f;
        const float Range = 22f;
        readonly List<Obstacle> _near = new List<Obstacle>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>();
        Vec2 _gathered = new Vec2(1e6f, 1e6f);
        bool _placed;
        float _state, _heading, _look, _next;

        /// <summary>Поставить на её луг. Загруженная из сохранения остаётся, где была.</summary>
        internal void Settle(Vec2 home, float elevation, float yaw)
        {
            if (_placed) return;
            _placed = true;
            Meadow = Position = _anchor = _goal = home;
            Elevation = elevation;
            Yaw = yaw;
            Show();
        }

        void Show() => Shown = new Snap { Position = Position, Elevation = Elevation, Yaw = Yaw, Speed = Speed, Part = Speed >= 0.1f ? 0 : _startle > 0f ? (_rear ? Rears : Spooks) : Errand == SteedErrand.Tame ? (_eat > 0f ? Sniffs : Calms) : _eat > 0f ? 1 : 0 };
        /// <summary>Что она показывает телом: тянется к руке, стоит под ладонью, шарахается, встаёт на дыбы.</summary>
        public const int Sniffs = 2, Calms = 3, Spooks = 4, Rears = 5;
        float _startle;
        bool _rear;

        void Turn(SteedErrand errand, float next) { Errand = errand; _state = 0f; _next = next; _strolling = false; }

        /// <summary>Бежит прочь от того, что её напугало.</summary>
        void Shy(Vec2 from, float time, float lost, bool rear = false)
        {
            if (Errand != SteedErrand.Flee) Trust = MathF.Max(0f, Trust - lost);
            if (Errand != SteedErrand.Flee) { _rear = rear; _startle = Speed > 1.2f ? 0f : rear ? 1.1f : 0.35f; }
            Turn(SteedErrand.Flee, time + _startle);
            _eat = 0f;
            _heading = (Position - from).Yaw + _rng.Range(-20f, 20f);
            _look = 0.5f;
        }

        internal void Soothe(Companion who, bool fed)
        {
            if (!Wild || Busy) return;
            var hand = who != null ? who.Position : _s.Hero.Position;
            if (!fed && _rng.Chance(0.35f)) { Shy(hand, 1.6f, 0f, true); return; }
            Trust += fed ? 0.34f : 0.13f;
            if (Trust < 1f) { Turn(SteedErrand.Tame, fed ? 3.2f : 1.6f); _eat = fed ? 3f : 0f; return; }
            Trust = 1f;
            Owned = true;
            _eat = 4f;
            Graze();
            if (who == null) _s.Stud.Choose(this);
            _s.Tell(Name + " теперь твой");
        }

        /// <summary>Дикой лошадью правит ядро целиком: тело только показывает, где она и как бежит.</summary>
        internal void Roam(float dt, MapData map)
        {
            bool any = _s.NearestHero(Position, out var man, out var who);
            float d = any ? Vec2.Distance(Position, man) : 1e6f;
            if (d > Stud.Wake) { if (Speed != 0f) { Speed = 0f; Show(); } return; }
            if (d < 45f) Seen = true;
            _state += dt;
            _wait -= dt;
            _eat -= dt;
            float noise = _s.Wild.Loudness(who), scare = noise <= Quiet ? 0f : noise > 1.2f ? 15f : 7.5f * (1f - Trust * 0.5f);
            var dead = NearDead(9f);
            if (dead != null) Shy(dead.Position, 3.5f, 0f);
            else if (Errand != SteedErrand.Flee && d < scare) { Shy(man, _rng.Range(2.6f, 4f), 0.12f); Startled?.Invoke(this); }
            switch (Errand)
            {
                case SteedErrand.Flee:
                    if (_startle > 0f) { _startle -= dt; Slow(map, dt); break; }
                    _look -= dt;
                    if (_look <= 0f)
                    {
                        _look = 0.5f;
                        // Далеко от своего луга не уносится: забирает дугой обратно.
                        var from = dead != null ? dead.Position : man;
                        float away = (Position - from).Yaw, pull = Num.Clamp01((Vec2.Distance(Position, Meadow) - 45f) / 50f);
                        _heading = away + Num.Clamp(Angles.Delta(away, (Meadow - Position).Yaw), -85f, 85f) * pull;
                    }
                    if (!Move(map, _heading, 9.2f, dt) || _state > _next) Turn(SteedErrand.Graze, 0f);
                    break;
                case SteedErrand.Tame:
                    Slow(map, dt);
                    Face((man - Position).Yaw, 60f, dt);
                    if (_state > _next) Turn(SteedErrand.Graze, 0f);
                    break;
                default:
                    if (d < 7f) { Slow(map, dt); _strolling = false; if (_eat <= 0f && MathF.Abs(Angles.Delta(Yaw, (man - Position).Yaw)) > 35f) Face((man - Position).Yaw, 70f, dt); break; }
                    if (_strolling)
                    {
                        float left = Vec2.Distance(Position, _goal);
                        if (left < 1f || _state > 26f || !Move(map, (_goal - Position).Yaw, left > 16f ? SteedMotion.Canter * 0.8f : SteedMotion.Walk, dt)) { _strolling = false; _wait = _rng.Range(5f, 14f); _eat = _rng.Range(4f, 9f); }
                        break;
                    }
                    Slow(map, dt);
                    if (_wait > 0f) break;
                    // Иногда переходит на соседний луг, чаще бродит на своём.
                    bool far = _rng.Chance(0.3f);
                    _goal = (far ? Position : Meadow) + Vec2.FromYaw(_rng.Range(0f, 360f)) * (far ? _rng.Range(20f, 42f) : _rng.Range(3f, Range));
                    if (Vec2.Distance(_goal, Meadow) > 60f || !Trail.Passable(map, _goal)) { _wait = 0.5f; break; }
                    _strolling = true;
                    _state = 0f;
                    _eat = 0f;
                    break;
            }
            Show();
        }

        /// <summary>Лошадь сорвалась с места: ржёт и бьёт копытом.</summary>
        public event Action<Steed> Startled;
        internal void MirrorWild(float trust) => Trust = trust;
        internal void RestoreWild(float trust, Vec2 home, bool seen) { Trust = Num.Clamp01(trust); Meadow = home; Seen = seen; Show(); }

        Enemy NearDead(float range)
        {
            Enemy best = null;
            foreach (var e in _s.Enemies)
                if (e.Alive && e.Brain.State != ZombieState.Asleep && Vec2.SqrDistance(e.Position, Position) < range * range) { best = e; range = Vec2.Distance(e.Position, Position); }
            return best;
        }

        void Face(float yaw, float turn, float dt) => Yaw = Num.Repeat(Angles.MoveTowards(Yaw, yaw, turn * dt), 360f);

        bool Move(MapData map, float yaw, float pace, float dt)
        {
            if (Vec2.Distance(Position, _gathered) > 6f) { _gathered = Position; Trail.Gather(map, Position, 16f, _trees, _near); }
            float look = 1.2f + pace * 0.4f, best = float.NaN;
            foreach (float way in Ways)
            {
                var dir = Vec2.FromYaw(yaw + way);
                if (!Clear(map, Position + dir * look) || !Clear(map, Position + dir * (look * 0.5f))) continue;
                best = yaw + way;
                break;
            }
            if (float.IsNaN(best)) { Slow(map, dt); return false; }
            Face(best, SteedMotion.TurnAt(Speed) * 1.4f, dt);
            float swing = MathF.Abs(Angles.Delta(Yaw, best));
            Speed = SteedMotion.Toward(Speed, pace * Num.Lerp(1f, 0.3f, (swing - 20f) / 70f), dt * (pace > 6f ? 1.8f : 1f));
            var next = Position + Vec2.FromYaw(Yaw) * (Speed * dt);
            if (!Clear(map, next)) { Speed = 0f; if (Clear(map, Position)) return true; }
            Position = next;
            Elevation = map.Elevation(next);
            return true;
        }

        void Slow(MapData map, float dt)
        {
            if (Speed <= 0f) return;
            Speed = SteedMotion.Toward(Speed, 0f, dt);
            var next = Position + Vec2.FromYaw(Yaw) * (Speed * dt);
            if (!Clear(map, next)) { Speed = 0f; return; }
            Position = next;
            Elevation = map.Elevation(next);
        }

        bool Clear(MapData map, Vec2 p)
        {
            if (!Trail.Passable(map, p)) return false;
            foreach (var o in _near) if (Vec2.SqrDistance(o.Position, p) < (o.Radius + 0.45f) * (o.Radius + 0.45f)) return false;
            foreach (var h in _s.Buildings) if (h.IsAlive && h.Def.Blocks && Vec2.SqrDistance(h.Position, p) < 90f && h.Footprint.Distance(p) < 0.5f) return false;
            return true;
        }
    }

    /// <summary>Удары с седла: клинок достаёт только вбок, вправо или влево, и бьёт сильнее на скаку.</summary>
    public static class SaddleStrike
    {
        public const float Length = 1.0f, Contact = 0.5f, Rate = 1.2f, Reach = 2.0f, Stamina = 11f, ChainFrom = 0.68f;
        /// <summary>Сектор удара смещён вбок: прямо перед мордой и за крупом клинок не достаёт.</summary>
        const float Lean = 72f, HalfArc = 82f;

        public static float Damage(float speed) => 30f + Num.Clamp(speed, 0f, SteedMotion.Gallop) * 2.6f;

        public static bool Reaches(Vec2 at, float yaw, bool right, Vec2 target, float radius) => GameSession.CanStrike(at, yaw + (right ? Lean : -Lean), target, radius, Reach, HalfArc);
    }
}
