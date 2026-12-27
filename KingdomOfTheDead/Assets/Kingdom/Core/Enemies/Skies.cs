using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа идут по сети: не менять.</summary>
    public enum DragonState { Circle = 1, Dive = 2, Breathe = 3, Climb = 4, Leave = 5, Fall = 6, Down = 7, Fury = 8 }

    /// <summary>Дракон. На землю он не садится никогда: только падает, если его сбили.</summary>
    public sealed class Dragon
    {
        /// <summary>Номера для прицела идут после мертвецов и зверей.</summary>
        public const int AimBase = 1 << 21;
        /// <summary>Здоровье против одного героя. Против поселения к нему прибавляется доля за каждого, кто будет стрелять.</summary>
        public const float MaxHealth = 2600f, Radius = 1.7f;
        /// <summary>Клип огня: пасть раскрыта и пламя идёт между этими мгновениями, с.</summary>
        public const float BreathLength = 3f, FireFrom = 0.8f, FireTo = 2.2f;
        /// <summary>Пламя бьёт вниз и вперёд: так далеко от груди оно достаёт до земли, м.</summary>
        public const float Throw = 9f, FireRadius = 2.4f;

        public readonly int Id;
        public Vec2 Position;
        /// <summary>Высота груди.</summary>
        public float Elevation, Yaw, Speed, Rise, Health, StateTime;
        public DragonState State { get; internal set; } = DragonState.Circle;
        /// <summary>Куда метит.</summary>
        public Vec2 Mark;
        internal object Prey;
        internal float Wait, Sore, Tick;
        internal bool Lined;
        /// <summary>Сколько заходов он доведёт до огня, как бы его ни били, и сколько ещё сделает подряд, не уходя на круг.</summary>
        internal int Steady, Passes;

        /// <summary>Номера древнего дракона и его тени: по ним его узнают и в сохранении, и на телефоне друга.</summary>
        public const int GreatFrom = 1000, OmenFrom = 2000;
        public const float GreatHealth = 4000f;
        /// <summary>Древний дракон двенадцатого дня: заметно крепче обычного, а огонь его жжёт и дома, и латы.</summary>
        public bool Great => Id >= GreatFrom;
        /// <summary>Тень накануне: пролетает высоко, не нападает, и достать её нельзя.</summary>
        public bool Omen => Id >= OmenFrom;
        /// <summary>Полное здоровье: задаётся при прилёте и приходит к другу по сети.</summary>
        public float Most { get; internal set; }
        /// <summary>Насколько он разъярён: с каждой потерянной частью здоровья злее. Древний звереет дважды, обычный — один раз.</summary>
        public int Anger => Num.Clamp((int)((1f - Health / Most) * (Great ? 3f : 2f) + 1e-4f), 0, Great ? 2 : 1);
        /// <summary>Какая доля удара проходит: чешуя держит стрелы, но когда он жжёт, глотка открыта.</summary>
        public float Hide => State == DragonState.Breathe ? 1.5f : State == DragonState.Fury ? 0.35f : Great ? 0.65f : 0.85f;
        /// <summary>Насколько широко льётся пламя, м.</summary>
        public float Wide => Great ? 3.3f : FireRadius;
        /// <summary>Урон за один удар пламени: герою, жителю, постройке.</summary>
        public float Sear => Great ? 21f : 12f;
        public float Burn => Great ? 18f : 11f;
        public float Raze => Great ? 34f : 15f;
        /// <summary>Во сколько раз он больше обычного на экране.</summary>
        public float Size => Great ? 1.45f : 1f;

        public Dragon(int id, float most = 0f) { Id = id; Health = Most = most > 0f ? most : Great ? GreatHealth : MaxHealth; }
        public int AimId => AimBase + Id;
        public bool Alive => Health > 0f;
        public bool Burns => State == DragonState.Breathe && StateTime >= FireFrom && StateTime <= FireTo;
        /// <summary>Где пламя сейчас бьёт в землю.</summary>
        public Vec2 Hearth => Position + Vec2.FromYaw(Yaw) * Throw;
        internal void Enter(DragonState s) { State = s; StateTime = 0f; Tick = 0f; }
        internal void Mirror(DragonState s, float time) { State = s; StateTime = time; }
    }

    /// <summary>
    /// На двенадцатый день прилетает древний дракон: о нём знают за три дня, и к нему надо готовиться. Не сбил — он вернётся через три
    /// ночи, и так пока не упадёт. Другие драконы — редкие гости: бывают только после двенадцатого дня, с каждой ночью вероятнее, а после прилёта несколько ночей
    /// отдыхают. Прилетает один, зато стоит целого нападения. Кружит над поселением, заходит на цель, поливает огнём и снова уходит
    /// вверх. Достают его лук, арбалет, баллиста и башни. Когда мертвецы кончились, он ещё кружит и улетает, поэтому ночь без лука
    /// не длится вечно. Сбитый оставляет сердце.
    /// </summary>
    public sealed class Skies
    {
        /// <summary>С этого дня дракон может прилететь; между прилётами не меньше стольких ночей.</summary>
        public const int FromDay = 13, RestDays = 4;
        /// <summary>День древнего дракона; за столько дней о нём узнают; через столько ночей он возвращается, если его не сбили.</summary>
        public const int GreatDay = 12, GreatNotice = 3, GreatAgain = 3;
        const float Ring = 29f, High = 15f, Low = 8f, Cruise = 9.5f, Turn = 62f, FirstAfter = 30f, NextAfter = 18f, Patience = 170f, Sortie = 340f, GreatSortie = 420f;
        /// <summary>Такая доля здоровья за один заход — и он бросает атаку. Но следующие заходы доводит до конца.</summary>
        const float Flinch = 0.11f;
        /// <summary>Разъярённый, уходит из-под стрел на столько секунд и возвращается сразу в атаку.</summary>
        const float FuryTime = 7f;
        /// <summary>Древний кружит дальше баллист и башен: достать его можно на заходе или самому из лука.</summary>
        const float GreatRing = 33f;
        const float Beat = 0.25f;

        readonly GameSession _s;
        public readonly List<Dragon> Dragons = new List<Dragon>();
        public int Due { get; private set; }
        float _next, _alone, _flown, _singe;
        int _id = 1;
        Rng _rng;

        /// <summary>Заходит на цель: рёв и хлопанье крыльев.</summary>
        public event Action<Dragon> Swooped;
        public event Action<Dragon> Came;
        public event Action<Dragon, HitReport, Vec2> Wounded;
        /// <summary>Ранен и разъярён: ревёт и уходит вверх, чтобы ударить снова.</summary>
        public event Action<Dragon> Enraged;
        /// <summary>Сбит и ударился о землю.</summary>
        public event Action<Dragon> Crashed;
        /// <summary>Пламя достало героя этого телефона.</summary>
        public event Action<Dragon, HitReport> Singed;

        public Skies(GameSession s) { _s = s; _rng = Rng.For(s.Seed, "skies"); }

        /// <summary>В какой день прилетал в последний раз. 0 — ещё не прилетал.</summary>
        public int LastDay { get; private set; }

        /// <summary>Вероятность прилёта этой ночью: растёт понемногу и не бывает больше трети.</summary>
        public static float Chance(int day, int last) => day < FromDay || last > 0 && day - last < RestDays ? 0f : MathF.Min(0.33f, 0.05f + 0.025f * (day - FromDay));

        bool _summoned;
        /// <summary>Этой ночью прилетит обязательно: для проверок.</summary>
        public void Summon() => _summoned = true;
        /// <summary>То же для древнего: он прилетит в ночь этого дня.</summary>
        public void SummonGreat() { GreatDue = _s.Cycle.Day; GreatSlain = false; }

        /// <summary>В ночь какого дня прилетит древний дракон, если его ещё не сбили.</summary>
        public int GreatDue { get; private set; } = GreatDay;
        public bool GreatSlain { get; private set; }
        /// <summary>Сколько раз он уже прилетал.</summary>
        public int GreatVisits { get; private set; }
        public bool GreatTonight => !GreatSlain && _s.Cycle.Day >= GreatDue;
        bool _great;
        int _omened;

        /// <summary>Чем поселение встретит дракона.</summary>
        void Guns(out int ballistas, out int archers)
        {
            ballistas = archers = 0;
            foreach (var b in _s.Buildings) if (b.IsAlive && b.Def.Type == BuildingType.Ballista) ballistas++;
            foreach (var v in _s.Folk.People) if (v.Settled && v.Job == Job.Archer) archers++;
        }

        /// <summary>За каждую единицу урона в секунду, которую по нему выдаст поселение, он прилетает на столько крепче.</summary>
        const float GreatHeft = 160f, Heft = 100f;

        /// <summary>
        /// Сколько урона в секунду поселение в самом деле положит в дракона: каждый лучник, которому хватает места на башне, и каждая
        /// баллиста, с учётом уровней. Башня достаёт его чуть больше трети времени, высокая — половину, баллиста — пятую часть.
        /// Предела нет: десять башен или тридцать — жизни у него на всех хватит.
        /// </summary>
        public float Firepower()
        {
            Guns(out _, out int archers);
            float sum = 0f;
            var towers = new List<Building>();
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive) continue;
                if (b.Def.Type == BuildingType.Ballista) sum += 0.22f * SiegeRules.OwnDamage * SiegeRules.Power(b.Level) / SiegeRules.OwnEvery;
                else if (b.Def.Type == BuildingType.Tower && Vec2.Distance(b.Position, Centre) <= Settlement.SeatRange) towers.Add(b);
            }
            // Лучники расходятся по одному на башню, потом занимают вторые и третьи места. Сильные башни считаются первыми.
            towers.Sort((a, b) => b.Level.CompareTo(a.Level));
            for (int seat = 0; seat < 4 && archers > 0; seat++)
                foreach (var b in towers)
                    if (archers > 0 && seat < CampRules.Seats(b)) { archers--; sum += (0.38f + 0.045f * (Levels.Rank(b.Level) - 1f)) * VillagerBrain.Might(b.Level); }
            return sum;
        }

        /// <summary>Столько стрел или болтов, баллист и лучников хватает, чтобы сбить древнего.</summary>
        public const int ReadyArrows = 60, ReadyBolts = 40, ReadyGuns = 3, ReadyArchers = 4;

        /// <summary>Чего не хватает для боя с древним драконом, по порядку важности. null — всё готово.</summary>
        public string Lack()
        {
            Guns(out int ballistas, out int archers);
            bool roof = false;
            foreach (var b in _s.Buildings) roof |= b.IsAlive && b.Def.Type == BuildingType.Hut;
            var bag = _s.Bag;
            if (bag.Count(ItemId.Bow) + bag.Count(ItemId.Crossbow) == 0) return "сделай лук";
            if (bag.Count(ItemId.Bow) > 0 && bag.Count(ItemId.Arrow) < ReadyArrows && (bag.Count(ItemId.Crossbow) == 0 || bag.Count(ItemId.Bolt) < ReadyBolts)) return $"запаси {ReadyArrows} стрел";
            if (ballistas < ReadyGuns) return ballistas == 0 ? "поставь три баллисты" : ballistas == 1 ? "поставь ещё две баллисты" : "поставь ещё баллисту";
            if (!roof) return "построй хижину: под крышей огонь не достаёт";
            if (archers < ReadyArchers) return "обучи четырёх лучников";
            return Gear.Armor(bag, out _) == ItemId.None ? "надень доспех" : null;
        }

        /// <summary>Подсказка в дни перед ним: сколько осталось и чего не хватает.</summary>
        public string Advice
        {
            get
            {
                if (GreatSlain || _s.Cycle.Phase != DayPhase.Day) return null;
                int left = GreatDue - _s.Cycle.Day;
                if (left > GreatNotice) return null;
                string lack = Lack(), when = left <= 0 ? "Этой ночью дракон" : left == 1 ? "Дракон завтра ночью" : $"Дракон через {left} дня";
                return lack != null ? when + ": " + lack : left <= 0 && _s.Cycle.IsDusk ? when + ": лучников на башни" : when + ": ты готов";
            }
        }

        /// <summary>Утро: за три дня люди видят его над горами, потом считают дни.</summary>
        internal void Morning(int day)
        {
            if (GreatSlain) return;
            int left = GreatDue - day;
            if (left == GreatNotice) _s.Tell(GreatVisits == 0 ? "Над горами видели древнего дракона. Через три дня он прилетит жечь" : "Дракон зализывает раны. Через три дня вернётся");
            else if (left == 1) _s.Tell("Дракон прилетит завтра ночью");
            else if (left <= 0) _s.Tell("Этой ночью прилетит дракон");
        }

        /// <summary>Накануне он днём проходит высоко над поселением: видно, с кем придётся биться.</summary>
        void OmenTick()
        {
            int day = _s.Cycle.Day;
            if (GreatSlain || _s.Cycle.Phase != DayPhase.Day || day != GreatDue - 1 || _omened == day || _s.Cycle.SunProgress < 0.45f || _s.Cycle.IsDusk) return;
            _omened = day;
            float yaw = _rng.Range(0f, 360f);
            var at = Centre + Vec2.FromYaw(yaw) * 120f;
            var d = new Dragon(Dragon.OmenFrom + _id++) { Position = at, Yaw = (Centre - at).Yaw, Elevation = Floor(Centre) + High + 16f, Speed = Cruise, Wait = 1e6f };
            Dragons.Add(d);
            _s.Tell("Тень дракона над поселением");
            Came?.Invoke(d);
        }

        /// <summary>Прилетит ли он этой ночью: решают зерно и день, поэтому перезагрузкой исход не изменить.</summary>
        public bool Tonight => _summoned || GreatTonight || _s.Heart != null && Rng.For(_s.Seed, "dragon", _s.Cycle.Day).Chance(Chance(_s.Cycle.Day, LastDay));

        public int Alive { get { int n = 0; foreach (var d in Dragons) if (d.Alive && !d.Omen && d.State != DragonState.Leave) n++; return n; } }
        public int Left => Due + Alive;
        /// <summary>В небе никто не угрожает: ночь может кончиться.</summary>
        public bool Quiet => Left == 0;
        public Dragon Get(int id) { foreach (var d in Dragons) if (d.Id == id) return d; return null; }

        internal void Begin(int night)
        {
            bool great = GreatTonight;
            Begin(night, Tonight ? 1 : 0);
            if (!great) return;
            _great = true;
            GreatVisits++;
            GreatDue = night + GreatAgain;
        }
        internal void Begin(int night, int count)
        {
            Due = count;
            _summoned = _great = false;
            if (Due > 0) LastDay = night;
            _rng = Rng.For(_s.Seed, "skies", night);
            _next = FirstAfter;
            _alone = _flown = 0f;
        }

        internal void Tick(float dt)
        {
            Singe(dt);
            Embers(dt);
            if (_s.Owner != null) return;
            OmenTick();
            if (Due > 0 && _s.Cycle.Phase == DayPhase.Night)
            {
                _next -= dt;
                if (_s.DeadGone) _next = MathF.Min(_next, 2f);
                if (_next <= 0f) { Due--; _next = NextAfter; Arrive(); }
            }
            if (Dragons.Count == 0) return;
            _flown += dt;
            _alone = _s.DeadGone && Due == 0 ? _alone + dt : 0f;
            // Древний и без сердца прилетит — за самим героем — и бьётся дольше.
            bool home = _s.Cycle.Phase != DayPhase.Night, tired = _s.Heart == null || _alone > Patience || _flown > Sortie;
            for (int i = Dragons.Count - 1; i >= 0; i--)
            {
                var d = Dragons[i];
                d.StateTime += dt;
                d.Sore = MathF.Max(0f, d.Sore - 0.004f * d.Most * dt);
                bool leaves = d.Omen ? d.StateTime > 38f : home || (d.Great ? _flown > GreatSortie : tired);
                if (leaves && d.Alive && d.State != DragonState.Leave && d.State != DragonState.Breathe) d.Enter(DragonState.Leave);
                Fly(d, dt);
                if (d.State == DragonState.Leave && d.StateTime > 14f || d.State == DragonState.Down && d.StateTime > 12f) Dragons.RemoveAt(i);
            }
        }

        Vec2 Centre => _s.Heart != null ? _s.Heart.Position : _s.Hero.Position;
        float Floor(Vec2 p) => MathF.Max(0f, _s.Grid.Elevation(p));

        void Arrive()
        {
            float yaw = _rng.Range(0f, 360f);
            var at = Centre + Vec2.FromYaw(yaw) * 85f;
            // Чем дальше зашла игра, тем матёрее обычный. Друг и «Тяжело» делают зверя крепче, а каждый стрелок поселения — ещё крепче.
            float own = (_great ? Dragon.GreatHealth : Dragon.MaxHealth * Num.Clamp(1f + 0.03f * (_s.Cycle.Day - FromDay), 1f, 1.6f)) * (1f + 0.5f * _s.Friends.Count);
            float most = (own + (_great ? GreatHeft : Heft) * Firepower()) * (_s.Raids.Hard ? 1.3f : 1f);
            var d = new Dragon((_great ? Dragon.GreatFrom : 0) + _id++, most) { Position = at, Yaw = (Centre - at).Yaw, Elevation = Floor(Centre) + High + 14f, Speed = Cruise, Wait = _rng.Range(8f, 12f) };
            _great = false;
            Dragons.Add(d);
            _flown = 0f;
            if (d.Great) _s.Tell("Древний дракон! Баллисты и луки к бою, от огня — под крышу");
            else if (Dragons.Count == 1) _s.Tell("В небе дракон! Бей из лука или баллисты, от огня прячься под крышу");
            Came?.Invoke(d);
        }

        // ---------------------------------------------------------------- полёт

        void Fly(Dragon d, float dt)
        {
            if (d.State == DragonState.Down) return;
            if (d.State == DragonState.Fall) { Drop(d, dt); return; }
            var centre = Centre;
            var out_ = d.Position - centre;
            float ring = d.Great ? GreatRing : Ring + d.Id % 3 * 3f, high = Floor(centre) + High + d.Id % 3 * 1.8f + (d.Omen ? 13f : 0f), yaw = d.Yaw, height = high, speed = Cruise;
            switch (d.State)
            {
                case DragonState.Circle:
                    // По касательной к кругу, а чем дальше от него — тем круче к нему.
                    yaw = Orbit(out_, ring, d.Id % 2 == 0 ? 1f : -1f);
                    d.Wait -= dt * (_s.DeadGone ? 1.6f : 1f);
                    if (d.Wait <= 0f && out_.Length < ring + 14f && Pick(d)) { d.Enter(DragonState.Dive); d.Lined = false; }
                    break;
                case DragonState.Dive:
                    if (Whereabouts(d.Prey) is Vec2 at && Vec2.Distance(at, centre) < 60f) d.Mark = at;
                    var way = d.Mark - d.Position;
                    float run = Dragon.Throw + 7f * (Dragon.FireFrom + (Dragon.FireTo - Dragon.FireFrom) * 0.5f), off = MathF.Abs(Angles.Delta(d.Yaw, way.Yaw));
                    // Слишком близко и не по курсу: отлетает подальше и заходит заново.
                    if (!d.Lined && way.Length < run + 12f && off > 12f) yaw = off > 90f ? d.Yaw : (d.Position - d.Mark).Yaw;
                    else
                    {
                        if (!d.Lined) { d.Lined = true; Swooped?.Invoke(d); }
                        yaw = way.Yaw;
                        speed = Num.Lerp(8f, 12f, Num.Clamp01((way.Length - run) / 12f));
                        height = Num.Lerp(Floor(d.Mark) + Low, high, Num.Clamp01((way.Length - run) / 22f));
                        if (way.Length <= run + 0.5f) { if (off < 14f) d.Enter(DragonState.Breathe); else d.Lined = false; }
                    }
                    if (d.StateTime > 22f) Recover(d);
                    break;
                case DragonState.Breathe:
                    speed = 7f;
                    height = MathF.Max(Floor(d.Position), Floor(d.Hearth)) + Low;
                    if (d.Burns && (d.Tick += dt) >= Beat) { d.Tick -= Beat; Scorch(d); }
                    if (d.StateTime >= Dragon.BreathLength) { d.Steady = Math.Max(0, d.Steady - 1); Recover(d); }
                    break;
                case DragonState.Fury:
                    yaw = d.StateTime < 3.5f ? out_.Yaw : Orbit(out_, ring + 8f, d.Id % 2 == 0 ? 1f : -1f);
                    height = high + 9f;
                    speed = 12f;
                    if (d.StateTime > FuryTime) Again(d);
                    break;
                case DragonState.Climb:
                    if (d.StateTime > 2.5f) yaw = Orbit(out_, ring, d.Id % 2 == 0 ? 1f : -1f);
                    if (d.StateTime > 5f)
                    {
                        // Злой не кружит между заходами: развернулся — и снова в атаку.
                        if (d.Passes > 0) { d.Passes--; Again(d); }
                        else { d.Enter(DragonState.Circle); d.Wait = d.Great ? _rng.Range(3f, 6f) : _rng.Range(5f, 9f); d.Passes = d.Anger; }
                    }
                    break;
                case DragonState.Leave:
                    yaw = out_.Yaw;
                    height = high + 22f;
                    speed = 13f;
                    break;
            }
            d.Yaw = Num.Repeat(Angles.MoveTowards(d.Yaw, yaw, Turn * dt), 360f);
            d.Speed = Num.MoveTowards(d.Speed, speed, 5f * dt);
            d.Position += Vec2.FromYaw(d.Yaw) * (d.Speed * dt);
            // Ниже этого не опустится, что бы ни было под ним.
            float least = MathF.Max(Floor(d.Position), Floor(d.Position + Vec2.FromYaw(d.Yaw) * 6f)) + Low - 1.5f;
            float want = Num.Clamp((MathF.Max(height, least) - d.Elevation) * 0.9f, -6.5f, 6.5f);
            d.Rise = Num.MoveTowards(d.Rise, want, 9f * dt);
            d.Elevation = MathF.Max(d.Elevation + d.Rise * dt, least - 1f);
        }

        static float Orbit(Vec2 away, float ring, float side)
        {
            float off = Num.Clamp((away.Length - ring) / 14f, -1f, 1f);
            return away.Yaw + side * (90f + off * 80f);
        }

        void Recover(Dragon d) { d.Enter(DragonState.Climb); d.Prey = null; }
        void Again(Dragon d) { if (Pick(d)) { d.Enter(DragonState.Dive); d.Lined = false; } else { d.Enter(DragonState.Circle); d.Wait = 1f; } }

        void Drop(Dragon d, float dt)
        {
            d.Rise = MathF.Max(d.Rise - 9.8f * dt, -22f);
            d.Speed = Num.MoveTowards(d.Speed, 2f, 3f * dt);
            d.Position += Vec2.FromYaw(d.Yaw) * (d.Speed * dt);
            d.Elevation += d.Rise * dt;
            float floor = Floor(d.Position) + 0.9f;
            if (d.Elevation > floor) return;
            d.Elevation = floor;
            d.Speed = d.Rise = 0f;
            d.Enter(DragonState.Down);
            void Leave(ItemId item, int n) => _s.Drop(new ItemStack(item, n), d.Position, floor - 0.9f);
            Leave(ItemId.DragonHeart, d.Great ? 3 : 1);
            Leave(ItemId.RawMeat, d.Great ? 20 : 14);
            Leave(ItemId.Cloth, d.Great ? 20 : 8);
            Leave(ItemId.Iron, d.Great ? 20 : 5);
            if (d.Great) { Leave(ItemId.Gold, 60); Leave(ItemId.Crystal, 6); }
            Crashed?.Invoke(d);
        }

        // ---------------------------------------------------------------- цель

        Vec2? Whereabouts(object prey) => prey switch
        {
            HeroState h when h.Alive => _s.Hero.Position,
            Companion c when c.Alive => c.Position,
            Villager v when v.Exposed => v.Position,
            _ => null
        };

        bool Pick(Dragon d)
        {
            var found = new List<(object who, Vec2 at, float weight)>();
            var centre = Centre;
            if (_s.Hero.Alive && Vec2.Distance(_s.Hero.Position, centre) < 45f && !Covered(_s.Hero.Position)) found.Add((_s.Hero, _s.Hero.Position, 3f));
            foreach (var f in _s.Friends) if (f.Alive && Vec2.Distance(f.Position, centre) < 45f && !Covered(f.Position)) found.Add((f, f.Position, 3f));
            foreach (var v in _s.Folk.People) if (v.Exposed && Vec2.Distance(v.Position, centre) < 30f && !Covered(v.Position)) found.Add((v, v.Position, 0.5f));
            int first = found.Count;
            foreach (var b in _s.Buildings) if (b.IsAlive && b.Host == null && b.Def.Blocks && Vec2.Distance(b.Position, centre) < 24f) found.Add((b, b.Position, 1f));
            // Построек много, а целей-людей мало: вместе все постройки весят как один герой с небольшим.
            for (int i = first; i < found.Count; i++) found[i] = (found[i].who, found[i].at, 4f / (found.Count - first));
            // Древний знает, что держит поселение, и метит в сердце чаще, чем в остальное.
            if (d.Great && _s.Heart != null) found.Add((_s.Heart, _s.Heart.Position, 1.2f));
            float sum = 0f;
            foreach (var f in found) sum += f.weight;
            if (sum <= 0f) { d.Wait = 3f; return false; }
            float roll = _rng.Range(0f, sum);
            foreach (var f in found)
            {
                roll -= f.weight;
                if (roll > 0f) continue;
                d.Prey = f.who; d.Mark = f.at;
                return true;
            }
            d.Prey = found[0].who; d.Mark = found[0].at;
            return true;
        }

        /// <summary>Под крышей пламя не достаёт: хижина, хранилище, конюшня, дома острова.</summary>
        public bool Covered(Vec2 p)
        {
            foreach (var b in _s.Buildings)
                if (b.IsAlive && (b.Def.Type == BuildingType.Hut || b.Def.Type == BuildingType.Storage || b.Def.Type == BuildingType.Stable) && b.Footprint.Contains(p)) return true;
            if (_s.Folk.Map != null) foreach (var h in _s.Folk.Map.Village) if (h.Footprint.Contains(p)) return true;
            return false;
        }

        // ---------------------------------------------------------------- огонь

        /// <summary>Пламя по земле: жители, мертвецы и постройки. Героев каждый телефон обжигает сам.</summary>
        void Scorch(Dragon d)
        {
            var at = d.Hearth;
            foreach (var v in _s.Folk.People) if (v.Exposed && Vec2.Distance(v.Position, at) < d.Wide && !Covered(v.Position)) _s.Folk.Wound(v, d.Burn);
            foreach (var e in _s.Enemies) if (e.Alive && Vec2.Distance(e.Position, at) < d.Wide) _s.Ignite(e);
            for (int i = _s.Buildings.Count - 1; i >= 0; i--)
            {
                if (i >= _s.Buildings.Count) continue;
                var b = _s.Buildings[i];
                if (b.IsAlive && b.Host == null && b.Def.Blocks && b.Footprint.Distance(at) < d.Wide * 0.6f) _s.DamageBuilding(b, d.Raze);
            }
        }

        void Singe(float dt)
        {
            _singe -= dt;
            if (!_s.Hero.Alive || _singe > 0f) return;
            foreach (var d in Dragons)
            {
                if (!d.Burns || Vec2.Distance(_s.HeroSpot(d.Hearth), d.Hearth) > d.Wide || Covered(_s.Hero.Position)) continue;
                _singe = Beat;
                var r = _s.Endure(d.Position, d.Sear * Gear.Flame(_s.Bag), true);
                if (r.Landed) Singed?.Invoke(d, r);
                return;
            }
        }

        /// <summary>Земля, где прошло пламя древнего, горит ещё столько секунд и жжёт того, кто на ней стоит.</summary>
        public const float EmberTime = 6f;
        const float EmberHurt = 5f, EmberBeat = 0.5f;
        readonly List<(Vec2 at, float left)> _embers = new List<(Vec2, float)>();
        float _laid, _tread;
        public int Burning => _embers.Count;
        void Embers(float dt)
        {
            for (int i = _embers.Count - 1; i >= 0; i--) { var e = _embers[i]; e.left -= dt; if (e.left <= 0f) _embers.RemoveAt(i); else _embers[i] = e; }
            _laid -= dt;
            _tread -= dt;
            if (_laid <= 0f) foreach (var d in Dragons) if (d.Great && d.Burns) { _laid = 0.3f; _embers.Add((d.Hearth, EmberTime)); }
            if (_tread > 0f || _embers.Count == 0 || !_s.Hero.Alive || Covered(_s.Hero.Position)) return;
            foreach (var (at, _) in _embers)
            {
                if (Vec2.Distance(_s.Hero.Position, at) > 1.7f) continue;
                _tread = EmberBeat;
                _s.Endure(at, EmberHurt * Gear.Flame(_s.Bag), false);
                return;
            }
        }

        // ---------------------------------------------------------------- стрелы

        /// <summary>Где дракон будет, когда долетит стрела.</summary>
        public static Vec2 Lead(Dragon d, float after) => d.Position + Vec2.FromYaw(d.Yaw) * (d.Speed * after);

        public HitReport Strike(Dragon d, float damage, Vec2 from)
        {
            if (d == null || !d.Alive || d.Omen || _s.Owner != null) return default;
            float dealt = MathF.Min(d.Health, damage * d.Hide);
            int anger = d.Anger;
            d.Health -= dealt;
            d.Sore += dealt;
            if (d.Health <= 0.01f)
            {
                d.Health = 0f;
                d.Enter(DragonState.Fall);
                _s.Slain();
                if (d.Great) GreatSlain = true;
                _s.Tell(d.Great ? "Древний дракон сбит! Забери его сердца" : "Дракон сбит! Забери его сердце");
                var last = new HitReport(true, dealt, true, true);
                Wounded?.Invoke(d, last, from);
                return last;
            }
            bool broke = d.Steady == 0 && d.Sore > d.Most * Flinch && (d.State == DragonState.Dive || d.State == DragonState.Breathe);
            if (d.Anger > anger && d.State != DragonState.Leave)
            {
                broke = true;
                d.Enter(DragonState.Fury);
                d.Prey = null;
                d.Passes = d.Steady = d.Anger + 1;
                _s.Tell(d.Anger == 1 ? "Дракон в ярости! Бей, когда он жжёт: глотка открыта" : "Дракон в ярости!");
                Enraged?.Invoke(d);
            }
            else if (broke) { d.Steady = 1 + d.Anger; Recover(d); }
            if (broke) d.Sore = 0f;
            var r = new HitReport(true, dealt, false, broke);
            Wounded?.Invoke(d, r, from);
            return r;
        }

        /// <summary>Ближайший дракон, до которого отсюда долетит стрела.</summary>
        public Dragon InRange(Vec2 from, float range)
        {
            Dragon best = null;
            foreach (var d in Dragons)
            {
                float far = Vec2.Distance(d.Position, from);
                if (!d.Alive || d.Omen || d.State == DragonState.Leave || far >= range) continue;
                range = far; best = d;
            }
            return best;
        }

        // ---------------------------------------------------------------- друг и сохранение

        internal static Snap Pose(Dragon d) => new Snap { Position = d.Position, Elevation = d.Elevation, Yaw = d.Yaw, Speed = d.Speed, Act = (int)d.State, Time = d.StateTime, Extra = d.Health };

        /// <summary>Поза, присланная хозяином мира.</summary>
        internal void Mirror(int id, in Snap s)
        {
            var d = Get(id);
            bool fresh = d == null;
            if (fresh) Dragons.Add(d = new Dragon(id) { Health = MathF.Max(0f, s.Extra) });
            var state = (DragonState)Num.Clamp(s.Act, 1, 8);
            float was = d.Health;
            bool swoops = state == DragonState.Dive && d.State != DragonState.Dive, crashes = state == DragonState.Down && d.State != DragonState.Down, rages = state == DragonState.Fury && d.State != DragonState.Fury;
            d.Rise = (s.Elevation - d.Elevation) * 8f;
            d.Position = s.Position; d.Elevation = s.Elevation; d.Yaw = s.Yaw; d.Speed = s.Speed;
            d.Health = MathF.Max(0f, s.Extra);
            d.Mirror(state, s.Time);
            if (fresh) { Came?.Invoke(d); return; }
            if (swoops) Swooped?.Invoke(d);
            if (d.Health < was - 0.5f) Wounded?.Invoke(d, new HitReport(true, was - d.Health, !d.Alive, false), d.Position);
            if (rages) Enraged?.Invoke(d);
            if (crashes) Crashed?.Invoke(d);
        }
        /// <summary>Полное здоровье, присланное хозяином: без него полоска у друга врёт.</summary>
        internal void Mirror(int id, float most) { var d = Get(id); if (d != null && most > 1f) d.Most = most; }

        internal void Lose(Predicate<Dragon> gone) => Dragons.RemoveAll(gone);

        /// <summary>Когда ждать древнего, сбит ли он, сколько раз был и летит ли прямо сейчас.</summary>
        internal (int due, bool slain, int visits, bool coming, int omened) Great => (GreatDue, GreatSlain, GreatVisits, _great, _omened);
        internal void RestoreGreat(int due, bool slain, int visits, bool coming, int omened) { GreatDue = Math.Max(1, due); GreatSlain = slain; GreatVisits = Math.Max(0, visits); _great = coming; _omened = omened; }
        /// <summary>Партия из прежней версии, где двенадцатый день уже прошёл: дракон даёт три дня на подготовку.</summary>
        internal void ConvertGreat(int day) => GreatDue = Math.Max(GreatDay, day + GreatNotice);

        internal void Save(out int due, out float next, out int id, out int last) { due = Due; next = _next; id = _id; last = LastDay; }
        internal void Restore(int due, float next, int id, int last = 0) { LastDay = Math.Max(0, last); Due = Math.Max(0, Math.Min(due, 5)); _next = next; _id = Math.Max(1, id); }
        internal void Restore(int id, Vec2 at, float elevation, float yaw, float health, float most = 0f)
        {
            var d = new Dragon(id, most) { Position = at, Elevation = elevation, Yaw = yaw, Speed = Cruise, Wait = 6f };
            d.Health = Num.Clamp(health, 1f, d.Most);
            Dragons.Add(d);
        }
    }

    public sealed partial class GameSession
    {
        public readonly Skies Sky;

        internal void Slain() => Kills++;

        /// <summary>Поджечь мертвеца: костром или дыханием дракона.</summary>
        internal void Ignite(Enemy e)
        {
            if (e.Burning <= 0f)
            {
                e.Scorched = 0f;
                if (Owner == null) e.Brain.OnHurt(20f);
                Ignited?.Invoke(e);
            }
            e.Burning = BurnTime;
        }

        /// <summary>Стрела в небо. Дракон летит, поэтому целят туда, где он будет.</summary>
        internal void Loose(Vec2 from, float height, Dragon target, float damage, object by, ItemId weapon = ItemId.Arrow, bool siege = false)
        {
            float time = ArmoryRules.Travel(Vec2.Distance(from, target.Position)) * 1.25f;
            var to = Skies.Lead(target, time);
            var shot = new ArmoryShot(weapon == ItemId.Arrow ? ItemId.Bow : weapon, from, height, to, target.Elevation + target.Rise * time, time, siege);
            _armoryShots.Add(new PendingArmory { By = by, Wyrm = target, Shot = shot, Left = time, Damage = damage, Slack = 1.4f });
            OnArmoryLaunched(shot);
        }
    }
}
