using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Ведёт жителя без движка: выходит из укрытия, идёт в поселение, выбирает поручения по работе, ночью прячется или бьётся.
    /// Как у зомби: мозг отдаёт намерение, тело ищет дорогу и возвращает новое место.
    /// </summary>
    public sealed partial class VillagerBrain
    {
        /// <summary>Недоступную цель не трогает столько секунд: за это время игрок мог открыть проход.</summary>
        const float Grudge = 40f;
        readonly Villager _v;
        readonly Dictionary<object, float> _refused = new Dictionary<object, float>();
        readonly List<object> _forgiven = new List<object>();
        /// <summary>Прямые отрезки через дверь: из укрытия или в хижину и обратно.</summary>
        readonly List<Vec2> _walk = new List<Vec2>();
        Errand _errand;
        float _beat, _wait, _look;
        bool _placed, _working, _struck, _done, _dark;
        string _excuse, _status = "Прячется";
        bool _slept;

        public VillagerBrain(Villager v) { _v = v; }
        /// <summary>Сколько лишних секунд нужно на дорогу домой: из дальнего леса уходят раньше остальных.</summary>
        static float Home(GameSession s, Villager v) => s.Heart == null || !v.Settled ? 0f : MathF.Max(0f, Vec2.Distance(v.Position, s.Heart.Position) - Settlement.PileRadius) / Villager.WalkPace;

        public Errand Errand => _errand;
        /// <summary>Сколько раз выбирал, куда пойти без дела: каждый раз место новое.</summary>
        public int Rounds;
        /// <summary>Почему сейчас нет дела по его работе. null — есть.</summary>
        public string Reason { get; internal set; }
        public string Status
        {
            get => _said ?? (Reason != null && _errand != null ? $"{Reason}, а пока {char.ToLowerInvariant(_status[0])}{_status.Substring(1)}" : _status);
            private set => _status = value;
        }
        /// <summary>Что делает руками прямо сейчас. None — идёт или стоит.</summary>
        public VillagerAct Doing => _working && _errand != null ? _errand.Act : VillagerAct.None;
        /// <summary>Сколько секунд не сходил с места.</summary>
        public float Still { get; private set; }
        Vec2 _mark;
        /// <summary>Идёт по прямой сквозь дверь.</summary>
        public bool InDoorway => _walk.Count > 0 || _said != null && _v.Shown.Has(Snap.Doorway);
        string _said;
        /// <summary>Копия чужого жителя: чем он занят, говорит хозяин мира.</summary>
        internal void Mirror(string status) => _said = status;

        public bool Refuses(object target) => target != null && _refused.ContainsKey(target);
        /// <summary>Причина, по которой дела нет: её видит игрок в списке жителей.</summary>
        public Errand Excuse(string text) { _excuse = text; return null; }
        internal string TakeExcuse() { string text = _excuse; _excuse = null; return text; }
        /// <summary>Берётся за это дело сейчас же: его попросили отойти или позвали поговорить.</summary>
        internal void Take(Errand errand)
        {
            _errand = errand;
            _beat = _wait = 0f;
            _placed = _working = _struck = _done = false;
        }
        /// <summary>Новая работа или новая фаза суток: начатое бросает, груз остаётся в руках.</summary>
        public void Reconsider()
        {
            Take(null);
            Reason = null;
            _refused.Clear();
            if (_v.Settled && !_v.Wounded && _v.Inside == null) Status = "Берётся за дело";
        }

        /// <summary>Позвали: из укрытия через дверь наружу.</summary>
        internal void Leave(Hideout h) { _walk.Clear(); _walk.AddRange(h.Path); }

        /// <summary>После загрузки: если стоял в доме, продолжает путь к двери с ближайшей точки.</summary>
        internal void Resume(Hideout h)
        {
            int nearest = 0;
            for (int i = 1; i < h.Path.Length; i++) if (Vec2.SqrDistance(h.Path[i], _v.Position) < Vec2.SqrDistance(h.Path[nearest], _v.Position)) nearest = i;
            _walk.Clear();
            if (nearest < h.Path.Length - 1 && Vec2.Distance(h.Path[nearest], _v.Position) < 3f) for (int i = nearest; i < h.Path.Length; i++) _walk.Add(h.Path[i]);
        }

        /// <summary>Вошёл в хижину: с этого шага мертвецам он недоступен, а сам проходит от порога к своему месту.</summary>
        internal void Enter(Building hut, GameSession s)
        {
            _v.Inside = hut;
            _craft = null;
            _v.Bunk = HutRoom.Bed(hut, _v, s);
            _v.Rest = _v.Bunk != null ? _v.Bunk.Position : HutRoom.Spot(hut, _v, s);
            _walk.Clear();
            _walk.Add(hut.Door);
            _walk.Add(HutRoom.Place(hut, new Vec2(0f, 0.9f)));
            _walk.Add(_v.Rest);
        }

        /// <summary>Вошёл обставить дом: встаёт у места новой вещи и мастерит её.</summary>
        internal void Settle(Building hut, BuildingDef def, Vec2 at, float yaw)
        {
            _v.Inside = hut;
            _v.Bunk = null;
            _craft = def; _craftAt = at; _craftYaw = yaw;
            _blows = 0;
            _beat = 0f;
            _struck = false;
            _v.Rest = Errand.Edge(new Obb(at, def.Width, def.Depth, yaw), HutRoom.Place(hut, new Vec2(0f, 0.6f)), 0.42f);
            _walk.Clear();
            _walk.Add(hut.Door);
            _walk.Add(HutRoom.Place(hut, new Vec2(0f, 0.9f)));
            _walk.Add(_v.Rest);
        }
        BuildingDef _craft;
        Vec2 _craftAt;
        float _craftYaw;
        int _blows;

        VillagerIntent Craft(float dt, GameSession s)
        {
            const int Blows = 9;
            const float Pace = 1.1f;
            var intent = default(VillagerIntent);
            Status = "Мастерит: " + _craft.Name.ToLowerInvariant();
            _beat += dt;
            intent.Turn = true;
            intent.FaceYaw = (_craftAt - _v.Position).Yaw;
            intent.Act = VillagerAct.Hammer;
            intent.Beat = MathF.Min(1f, _beat / Pace);
            intent.BeatTime = Pace;
            if (!_struck && _beat >= Pace * 0.5f) { _struck = true; intent.Contact = true; _blows++; }
            if (_beat < Pace) return intent;
            _beat = 0f;
            _struck = false;
            if (_blows < Blows) return intent;
            var made = s.Furnish(_v.Inside, _craft, _craftAt, _craftYaw);
            if (made != null) s.Tell($"{_v.Name}: в доме новая вещь — {made.Def.Name.ToLowerInvariant()}");
            _craft = null;
            return intent;
        }

        void StepOut(GameSession s)
        {
            var hut = _v.Inside;
            if (_slept && hut.IsAlive) _v.Rested = _v.Bunk != null ? HutRoom.Comfort(hut, s.Buildings) : 0;
            _slept = false;
            _v.Inside = _v.Bunk = null;
            _walk.Clear();
            if (!hut.IsAlive) return;
            _walk.Add(HutRoom.Place(hut, new Vec2(0f, 0.9f)));
            _walk.Add(hut.Door);
            _walk.Add(hut.Door + Vec2.FromYaw(hut.Yaw) * 1f);
        }

        public VillagerIntent Tick(float dt, GameSession s, in VillagerSenses senses)
        {
            var intent = default(VillagerIntent);
            if (_v.Stage == VillagerStage.Hidden) { Status = "Прячется"; return intent; }
            if (_v.Stage == VillagerStage.Riding) { Status = "Едет в повозке"; intent.Act = VillagerAct.Sit; return intent; }
            if (_v.Stage == VillagerStage.Gone) { Status = "Живёт в другом королевстве"; return intent; }
            if (_v.Wounded)
            {
                Status = "Ранен, встанет утром";
                _errand = null;
                intent.Act = VillagerAct.Down;
                return intent;
            }
            Forgive(dt);
            if (Vec2.SqrDistance(_mark, _v.Position) > 0.25f) { _mark = _v.Position; Still = 0f; } else Still += dt;
            if (_v.Inside != null && !_v.Inside.IsAlive) { _v.Inside = _v.Bunk = null; _craft = null; _walk.Clear(); }
            if (_v.Bunk != null && !_v.Bunk.IsAlive) _v.Bunk = null;

            if (_v.Perch != null) return Post(dt, s);
            if (_walk.Count > 0)
            {
                if (Vec2.Distance(_v.Position, _walk[0]) < 0.12f) _walk.RemoveAt(0);
                if (_walk.Count > 0)
                {
                    Status = _v.Inside != null ? "Входит в хижину" : _v.Settled ? "Выходит" : "Идёт в поселение";
                    intent.Move = intent.Straight = true;
                    intent.Destination = _walk[0];
                    intent.Near = 0.05f;
                    return intent;
                }
            }

            if (_v.Stage == VillagerStage.Travelling) return Travel(dt, s, senses);

            bool night = s.Cycle.IsNight || s.Cycle.Phase == DayPhase.Dawn && s.Cycle.PhaseTime < 1f || s.Cycle.Evening(Settlement.HideBefore + Home(s, _v));
            if (_v.Inside != null)
            {
                if (_craft != null && !night && !s.Folk.Threatened(_v)) return Craft(dt, s);
                if (night && _craft != null) { Enter(_v.Inside, s); _walk.RemoveAt(0); return intent; }
                if (night)
                {
                    // После загрузки снова узнаёт кровать, в которой лежал.
                    if (!_slept && _v.Bunk == null)
                        foreach (var b in s.Buildings) if (b.Host == _v.Inside && b.Def.Type == BuildingType.Bed && Vec2.Distance(b.Position, _v.Position) < 0.45f) _v.Bunk = b;
                    _slept = true;
                    Status = _v.Bunk != null ? "Спит в кровати" : "Спит в хижине";
                    if (_v.Bunk != null) { intent.Act = VillagerAct.Sleep; intent.Turn = true; intent.FaceYaw = _v.Bunk.Yaw; }
                    return intent;
                }
                StepOut(s);
                return intent;
            }
            return Work(dt, s, senses, night);
        }

        /// <summary>Беженец, который столько секунд не приближается к поселению, заходит с другой стороны.</summary>
        const float Lost = 14f;
        float _nearest = float.MaxValue, _lost;

        VillagerIntent Travel(float dt, GameSession s, in VillagerSenses senses)
        {
            var intent = default(VillagerIntent);
            if (_v.Def.Stranger && s.Heart != null)
            {
                float far = Vec2.Distance(_v.Position, s.Heart.Position);
                if (far < _nearest - 1f) { _nearest = far; _lost = 0f; }
                else if ((_lost += dt) > Lost) { _lost = 0f; _nearest = float.MaxValue; s.Folk.Reroute(_v); }
            }
            if (s.Heart == null) { Status = "Ждёт: сердца больше нет"; return intent; }
            if (Vec2.Distance(_v.Position, s.Heart.Position) < Settlement.ArriveDistance) { s.Folk.Arrive(_v); return intent; }
            Status = senses.Blocked ? "Нет прохода к сердцу" : $"Идёт в поселение, {Vec2.Distance(_v.Position, s.Heart.Position):0} м";
            intent.Move = intent.Run = true;
            intent.Destination = s.Heart.Position;
            intent.Near = Settlement.ArriveDistance - 1f;
            intent.Slack = Settlement.ArriveDistance - 0.5f;
            return intent;
        }

        VillagerIntent Work(float dt, GameSession s, in VillagerSenses senses, bool night)
        {
            var intent = default(VillagerIntent);
            // Стемнело: мирный бросает начатое сразу, а груз донесёт. Стражник каждый раз и так выбирает заново.
            if (night && !_dark && !_v.Fighter && !(_errand is Deliver || _errand is TakeShelter)) { _errand = null; _wait = 0f; }
            _dark = night;
            // Мертвец рядом: мирный бросает всё и бежит.
            if (!_v.Fighter && !(_errand is Flee || _errand is TakeShelter || _errand is Fight) && s.Folk.Threatened(_v)) { _errand = null; _wait = 0f; }
            // Боец смотрит по сторонам и на ходу: появился враг или освободилась башня — бросает обход.
            if (_v.Fighter && _errand != null && !_working && (_look -= dt) <= 0f)
            {
                _look = 0.6f;
                if (s.Folk.Alarmed(_v)) { _errand = null; _wait = 0f; }
            }
            // Дорога кончилась дальше, чем достаёт рука: для дела это то же, что закрытый проход.
            bool stuck = senses.Arrived && _errand != null && Vec2.Distance(_v.Position, _errand.Spot) > _errand.Near;
            if (_errand != null && !_working && (senses.Blocked || stuck))
            {
                if (_errand.Target != null) _refused[_errand.Target] = Grudge;
                _excuse = "Туда не пройти";
                _errand = null;
                _wait = 0.6f;
            }
            // Пока помогал, появилось дело по его работе: железо нашлось, ферму построили.
            if (Reason != null && !_working && (_look -= dt) <= 0f)
            {
                _look = 1.5f;
                if (s.Folk.Wanted(_v)) { _errand = null; _wait = 0f; }
            }
            if (_errand != null && !_errand.Valid) _errand = null;
            if (_errand == null)
            {
                _working = false;
                _wait -= dt;
                if (_wait <= 0f)
                {
                    _excuse = Reason = null;
                    _errand = s.Folk.Choose(_v, night);
                    _beat = 0f;
                    _placed = _struck = _done = false;
                    if (_errand == null) _wait = 1.5f;
                }
                if (_errand == null) { Status = _excuse ?? "Отдыхает"; return intent; }
            }

            var spot = _errand.Spot;
            float far = Vec2.Distance(_v.Position, spot);
            // Подходит вплотную. Встав на место, не переступает между ударами, а начатый замах доводит до конца, даже если цель отошла.
            bool there = far <= (_placed ? _errand.Near : _errand.Close + 0.05f) || senses.Arrived && far <= _errand.Near;
            if (!_working && !there)
            {
                _placed = false;
                Status = _errand.Going;
                intent.Move = true;
                intent.Run = _errand.Run;
                intent.Destination = spot;
                intent.Near = _errand.Close;
                intent.Slack = _errand.Near;
                return intent;
            }

            _placed = _working = true;
            float beat = _errand.Beat * (_v.Hungry ? 2f : 1f) * (_errand is Fight || _errand.Idle ? 1f : 1f - 0.05f * _v.Rested);
            _beat += dt;
            Status = _errand.Doing;
            var face = _errand.Face - _v.Position;
            intent.Turn = face.SqrLength > 0.01f;
            intent.FaceYaw = face.Yaw;
            intent.Act = _errand.Act;
            intent.Beat = MathF.Min(1f, _beat / beat);
            intent.BeatTime = beat;
            if (!_struck && _beat >= beat * 0.5f)
            {
                _struck = true;
                intent.Contact = _errand.Act != VillagerAct.None;
                _done = _errand.Strike();
            }
            if (_beat < beat) return intent;
            _beat = 0f;
            _struck = _working = false;
            if (_done) { _errand = null; _done = false; _wait = 0f; }
            return intent;
        }

        void Forgive(float dt)
        {
            if (_refused.Count == 0) return;
            _forgiven.Clear();
            foreach (var key in _refused.Keys) _forgiven.Add(key);
            foreach (var key in _forgiven) if ((_refused[key] -= dt) <= 0f) _refused.Remove(key);
        }
    }
}
