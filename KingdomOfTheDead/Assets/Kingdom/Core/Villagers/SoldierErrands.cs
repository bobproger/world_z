using System;

namespace Kotd.Core
{
    /// <summary>Занятие в лагере: меч о чучело, стрелы в щит. Обучение идёт, только пока ученик у снаряда.</summary>
    public sealed class Drill : Errand
    {
        readonly Building _camp;
        readonly Vec2 _at, _face;
        public Drill(GameSession s, Villager v, Building camp, int post) : base(s, v) { _camp = camp; CampRules.Post(camp, v.Trade, post, out _at, out _face); }

        public override bool Valid => V.Training && V.Camp == _camp && _camp.IsAlive;
        public override Vec2 Spot => _at;
        public override float Close => 0.12f;
        public override float Near => 0.7f;
        public override Vec2 Face => _face;
        public override VillagerAct Act => V.Trade == Job.Archer ? VillagerAct.Shoot : VillagerAct.Strike;
        public override float Beat => V.Trade == Job.Archer ? Volley.Pace : 1.3f;
        public override string Going => "Идёт в лагерь";
        public override string Doing => $"Учится: {Jobs.Name(V.Trade).ToLowerInvariant()}, {V.Drill * 100f:0}%";

        public override bool Strike()
        {
            if (V.Trade == Job.Archer) S.ShowArrow(V.Position, V.Elevation + Volley.Shoulder, _face, _camp.Elevation + 1.15f);
            V.Drill = MathF.Min(1f, V.Drill + Beat / (CampRules.DrillSeconds * S.Config.Haste / Levels.Pace(Math.Max(1, V.Camp.Level - 4))));
            if (V.Drill < 1f) return false;
            Folk.Graduate(V);
            return true;
        }
    }

    /// <summary>Стоит в строю у лагеря.</summary>
    public sealed class Parade : Errand
    {
        readonly Building _camp;
        readonly int _rank;
        public Parade(GameSession s, Villager v, Building camp, int rank) : base(s, v) { _camp = camp; _rank = rank; }
        public override bool Valid => _camp.IsAlive && V.Camp == _camp;
        public override Vec2 Spot => CampRules.Muster(_camp, _rank);
        public override float Close => 0.25f;
        public override float Near => 1.6f;
        public override Vec2 Face => V.Position + Vec2.FromYaw(_camp.Yaw) * 3f;
        public override float Beat => 2f;
        public override bool Strike() => true;
        public override string Going => "Идёт в строй";
        public override string Doing => "Ждёт приказа в лагере";
    }

    /// <summary>Идёт за героем: каждый держит своё место в строю позади него.</summary>
    public sealed class Escort : Errand
    {
        readonly int _rank;
        public Escort(GameSession s, Villager v, int rank) : base(s, v) { _rank = rank; }
        public override Vec2 Spot
        {
            get
            {
                var back = Vec2.FromYaw(S.Hero.Yaw + 180f);
                var side = new Vec2(back.Z, -back.X);
                return S.Hero.Position + back * (2.2f + _rank / 4 * 1.3f) + side * ((_rank % 4 - 1.5f) * 1.25f);
            }
        }
        public override float Close => 1.1f;
        public override float Near => 2.6f;
        public override Vec2 Face => S.Hero.Position + Vec2.FromYaw(S.Hero.Yaw) * 6f;
        public override float Beat => 0.7f;
        public override bool Run => Vec2.Distance(V.Position, S.Hero.Position) > 4.5f;
        public override bool Strike() => true;
        public override string Going => "Идёт за героем";
        public override string Doing => "Рядом с героем";
    }

    /// <summary>Выстрелить с земли: лук натянут к середине движения, в этот миг стрела и вылетает.</summary>
    public sealed class Volley : Errand
    {
        public const float Pace = 1.9f, Damage = 17f, Shoulder = 1.35f;
        readonly Enemy _enemy;
        readonly float _range;
        public Volley(GameSession s, Villager v, Enemy enemy, float range) : base(s, v) { _enemy = enemy; _range = range; }
        public override bool Valid => _enemy.Alive && Vec2.Distance(_enemy.Position, V.Position) <= _range + 1f;
        public override Vec2 Spot => V.Position;
        public override Vec2 Face => _enemy.Position;
        public override VillagerAct Act => VillagerAct.Shoot;
        public override float Beat => Pace;
        public override bool Strike() { S.Loose(V.Position, V.Elevation, _enemy, Damage, V); return true; }
        public override string Going => "Стреляет из лука";
        public override string Doing => "Стреляет из лука";
    }

    /// <summary>Занять свободное место на башне. Дальше его ведёт мозг: лестница, площадка, стрельба, спуск.</summary>
    public sealed class ManTower : Errand
    {
        readonly Building _tower;
        public readonly int Seat;
        public ManTower(GameSession s, Villager v, Building tower, int seat) : base(s, v) { _tower = tower; Seat = seat; }
        public override object Target => _tower;
        public override bool Valid => _tower.IsAlive && Folk.OnDuty && !Folk.SeatTaken(_tower, Seat, V);
        public override Vec2 Spot => S.Anchor(_tower).Entry;
        public override float Close => 0.25f;
        public override float Near => 0.9f;
        public override Vec2 Face => _tower.Position;
        public override float Beat => 0.4f;
        public override bool Run => true;
        public override string Going => "Бежит на башню";
        public override string Doing => "Ждёт у лестницы";
        public override bool Strike()
        {
            if (!S.Anchor(_tower).Valid || Folk.LadderBusy(_tower, V)) return false;
            V.Brain.Mount(_tower, Seat);
            return true;
        }
    }

    public sealed partial class VillagerBrain
    {
        const float TowerRange = 19f, Boredom = 4f;
        /// <summary>Урон одной стрелы с башни и сколько его лучник там выдаёт за секунду.</summary>
        public static float Hit(int level) => Volley.Damage + (level <= 3 ? 3f * (level - 1) : 6f + 2f * (level - 3));
        public static float Might(int level) => Hit(level) / WaveTable.TowerInterval(Volley.Pace, level);
        /// <summary>1 — лезет наверх, −1 — спускается, 0 — стоит на площадке.</summary>
        int _rise;
        float _rung, _calm;
        Vec2 _from;
        Enemy _mark2;
        Dragon _wyrm;
        public bool OnLadder => _v.Perch != null && _rise != 0;

        internal void Mount(Building tower, int seat)
        {
            _v.Perch = tower;
            _v.Seat = seat;
            _rise = 1;
            _from = _v.Position;
            _rung = _calm = 0f;
            _mark2 = null;
            _wyrm = null;
        }

        /// <summary>
        /// Лучник на башне. Место и высоту считает ядро, как у героя: от входа к лестнице, по ней на площадку и к своему углу.
        /// Поэтому тело просто ставится туда, а у друга в общей игре видно то же самое.
        /// </summary>
        VillagerIntent Post(float dt, GameSession s)
        {
            var intent = default(VillagerIntent);
            var b = _v.Perch;
            if (!b.IsAlive || !s.Buildings.Contains(b)) { s.Folk.Descend(_v, b); return intent; }
            var a = s.Anchor(b);
            var seat = CampRules.Seat(b, _v.Seat);
            intent.Turn = true;
            if (_rise != 0)
            {
                // Три отрезка: до лестницы, по ней и от неё. По земле и по площадке идёт обычным шагом.
                bool climbs = _rise > 0;
                var outside = (a.Entry - b.Position).Normalized;
                Vec2 foot = b.Position + outside * 1.76f, top = b.Position + outside * 1.14f;
                Vec2 near = climbs ? foot : top, far = climbs ? top : foot, end = climbs ? seat : a.Entry;
                float ladder = 0.67f * (climbs ? SiegeRules.ClimbSeconds : SiegeRules.DescendSeconds);
                float first = Vec2.Distance(_from, near) / Villager.WalkPace, last = Vec2.Distance(far, end) / Villager.WalkPace;
                _rung += dt;
                Status = climbs ? "Поднимается на башню" : "Спускается с башни";
                if (_rung < first)
                {
                    _v.Position = _from + (near - _from) * (_rung / first);
                    _v.Elevation = climbs ? a.Floor : a.Deck;
                    intent.Paced = true;
                    intent.FaceYaw = (near - _from).Yaw;
                    return intent;
                }
                if (_rung < first + ladder)
                {
                    float k = (_rung - first) / ladder;
                    _v.Position = near + (far - near) * k;
                    _v.Elevation = climbs ? Num.Lerp(a.Floor, a.Deck, k) : Num.Lerp(a.Deck, a.Floor, k);
                    intent.FaceYaw = (b.Position - a.Entry).Yaw;
                    intent.Act = climbs ? VillagerAct.ClimbUp : VillagerAct.ClimbDown;
                    intent.Beat = k;
                    intent.BeatTime = ladder;
                    return intent;
                }
                float passed = MathF.Min(1f, (_rung - first - ladder) / MathF.Max(0.01f, last));
                _v.Position = far + (end - far) * passed;
                _v.Elevation = climbs ? a.Deck : a.Floor;
                intent.Paced = true;
                intent.FaceYaw = (end - far).Yaw;
                if (passed < 1f) return intent;
                if (_rise > 0) { _rise = 0; _beat = 0f; _struck = false; return intent; }
                _v.Perch = null;
                _rise = 0;
                Take(null);
                return intent;
            }
            _v.Position = seat;
            _v.Elevation = a.Deck;
            intent.FaceYaw = (seat - b.Position).Yaw;
            Status = "Стоит на башне";
            int post = s.BestNear(BuildingType.SignalPost, b.Position, 24f);
            float range = (TowerRange + 2f * Levels.Rank(b.Level) + (post > 0 ? Levels.SignalReach(post) : 0f)) * s.Climate.Sight, hit = Hit(b.Level);
            bool busy = _beat > 0f;
            if (!busy && (_calm <= 0f || _mark2 != null || _wyrm != null))
            {
                _wyrm = s.Sky.InRange(seat, range);
                _mark2 = _wyrm != null ? null : s.Folk.Aim(seat, a.Deck, range, _v);
                if (_mark2 == null && _wyrm == null) _calm = 0.5f;
            }
            if (_mark2 == null && _wyrm == null)
            {
                _calm -= dt;
                _still += dt;
                if (s.Folk.OnDuty) _still = 0f;
                // Рассвело и тихо: спускается, если внизу свободно и лестница не занята.
                if (_still > Boredom && a.Valid && !s.Folk.LadderBusy(b, _v)) { _still = 0f; _rise = -1; _rung = 0f; _from = seat; }
                return intent;
            }
            _still = 0f;
            Status = "Стреляет с башни";
            float pace = WaveTable.TowerInterval(Volley.Pace, b.Level);
            _beat += dt;
            intent.FaceYaw = ((_wyrm != null ? _wyrm.Position : _mark2.Position) - seat).Yaw;
            intent.Act = VillagerAct.Shoot;
            float gap = Vec2.Distance(seat, _wyrm != null ? _wyrm.Position : _mark2.Position), rise = (_wyrm != null ? _wyrm.Elevation : _mark2.Elevation + _mark2.Def.Height * .6f) - a.Deck - Volley.Shoulder;
            intent.Pitch = MathF.Atan2(rise, MathF.Max(1f, gap)) * 57.29578f;
            intent.Beat = MathF.Min(1f, _beat / pace);
            intent.BeatTime = pace;
            if (!_struck && _beat >= pace * 0.5f)
            {
                _struck = intent.Contact = true;
                if (_wyrm != null) { if (_wyrm.Alive) s.Loose(seat, a.Deck + Volley.Shoulder, _wyrm, hit, _v); }
                else if (_mark2.Alive) s.Loose(seat, a.Deck, _mark2, hit, _v);
            }
            if (_beat < pace) return intent;
            _beat = 0f;
            _struck = false;
            return intent;
        }
        float _still;
    }
}
