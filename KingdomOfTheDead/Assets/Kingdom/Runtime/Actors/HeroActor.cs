using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Герой на сцене. Здоровье, силы и урон считает партия, здесь — движение с коллизиями, клипы и выбор цели.
    /// Клипы идут на месте: перемещает героя только CharacterController. Всё, что касается коня, — в HeroActor.Saddle.cs,
    /// рубка и камень — в HeroActor.Work.cs.
    /// </summary>
    public sealed partial class HeroActor
    {
        enum Mode { Move, Attack, Work, Jump, Use, Flinch, Saddle, Dead, Aim, RangedRelease }

        /// <summary>Дерево, пень или камень под удар.</summary>
        struct HarvestTarget { public bool Exists, Rock, Stump; public VhmpRecord Record; public Vec2 Position; public float Radius; }

        public readonly Transform Transform;
        readonly GameMap _map;
        readonly GameSession _s;
        readonly CharacterController _controller;
        readonly CharacterBody _visual;
        readonly ClipPlayer _player;
        readonly HeroAttackRun _run = new HeroAttackRun();
        readonly float[] _gait = new float[4];
        readonly HeroLook _look;
        readonly float _rideLength;
        readonly AnimationClip _hop, _leapLeft, _leapRight, _pick, _use, _guard;
        readonly AnimationClip[] _attacks, _shield;
        readonly List<Enemy> _enemies = new List<Enemy>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>(), _rocks = new List<VhmpRecord>();

        Mode _mode = Mode.Move;
        Enemy _target;
        Beast _game;
        HeroMotion.JumpClip _jump;
        Vec2 _velocity, _push;
        float _vy, _time, _phase, _shownSpeed, _buffer, _sinceAttack = 9f, _magnet, _contact, _airTime, _depth, _flinchImmune, _length, _useAt, _fall;
        bool _launched, _landed, _tired, _leap, _offLeft;
        Action _useAction;

        /// <summary>Удар по врагу дошёл: точка, направление, отчёт.</summary>
        public event Action<Enemy, HitReport> Hit;
        public event Action Tired;
        Soles _soles;
        bool _afloat;
        /// <summary>Герой там, где вода держит по грудь.</summary>
        public bool Afloat => _afloat;
        /// <summary>Нога героя встала на землю: где и на какой скорости.</summary>
        public event Action<Vector3, float> Stepped;
        public event Action<string> Sound;
        public bool Footsteps => Grounded && _mode == Mode.Move && !_s.Steed.Ridden && _s.Hero.Alive;

        public HeroActor(GameContent content, GameMap map, GameSession session, Horses horses, Wounds wounds, Transform parent)
        {
            _map = map;
            _s = session;
            _horses = horses;
            _wounds = wounds;
            var entry = content.Hero;
            var g = parent.Child("Герой");
            g.layer = Layers.Creatures;
            Transform = g.transform;
            _controller = g.AddComponent<CharacterController>();
            _controller.radius = HeroState.Radius;
            // Ниже роста: проёмы домов в свету 1,84 м, а Unity держит ещё зазор skinWidth со всех сторон.
            _controller.height = 1.6f;
            _controller.center = new Vector3(0f, 0.84f, 0f);
            _controller.slopeLimit = 46f;
            _controller.stepOffset = 0.42f;
            _controller.skinWidth = 0.04f;
            _controller.minMoveDistance = 0f;

            _visual = new CharacterBody(entry, Transform);
            _look = new HeroLook(content, _visual);
            _look.Trail(content.Mist);
            _hop = entry.Clip("Jump_Up");
            _leapLeft = entry.Clip("Leap_Left");
            _leapRight = entry.Clip("Leap_Right");
            _strokes = new AnimationClip[WorkStroke.All.Length];
            for (int i = 0; i < _strokes.Length; i++) _strokes[i] = entry.Clip(WorkStroke.All[i].Clip);
            _pick = entry.Clip("Action_pick_up_from_a_table");
            _use = entry.Clip("Action_interact");
            _shield = new[] { entry.Clip("Shield_Hit_Front"), entry.Clip("Shield_Hit_Left"), entry.Clip("Shield_Hit_Right"), entry.Clip("Shield_Hit_Back") };
            _guard = _shield[0];
            _attacks = new AnimationClip[HeroAttack.All.Length];
            for (int i = 0; i < _attacks.Length; i++) _attacks[i] = entry.Clip(HeroAttack.All[i].Clip);
            _mountLeft = entry.Clip("Mount_Left"); _mountRight = entry.Clip("Mount_Right");
            _slashLeft = entry.Clip("Ride_Slash_Left"); _slashRight = entry.Clip("Ride_Slash_Right");
            _palm = _visual.Bone("Left_MiddleProximal");
            _spine = _visual.Bone("Spine");
            _rideLength = entry.Clip("Ride").length;
            _player = _look.Player;
            Place();
            _s.HeroStationChanged += BeginStationTransition;
        }

        /// <summary>Сам объект удаляется вместе с партией.</summary>
        public void Dispose() { _s.HeroStationChanged -= BeginStationTransition; _player.Dispose(); }

        public Vector3 Position => Transform.position;
        public Vector3 Chest => Transform.position + Vector3.up * (1.15f + 0.75f * Mounted);
        public bool Busy => _mode != Mode.Move && !Riding;
        public bool Attacking => _mode == Mode.Attack || _mode == Mode.Work || Aiming || _mode == Mode.RangedRelease;
        public float Speed => _shownSpeed;
        public bool InFight { get; private set; }

        /// <summary>Ставит героя туда, где он по состоянию партии: новая игра, загрузка, возвращение к жизни.</summary>
        public void Place()
        {
            _fallen?.Restore();
            CancelArmory();
            var h = _s.Hero;
            for (int i = RideStand; i <= RideGallop; i++) _player.Move(i, 0f, 0f);
            if (_s.HeroStation != null)
            {
                var anchor = _s.Anchor(_s.HeroStation);
                if (anchor.Valid)
                {
                    _animationStation = _s.HeroStation;
                    _s.ApplyStation(_s.HeroStation, anchor.Hold, anchor.Deck);
                    _mode = Mode.Move; _stationTween = 0f;
                    SetStationFeet(anchor.Hold.ToWorld(anchor.Deck)); return;
                }
                _s.EjectHeroStation();
            }
            if (_s.Steed.Ridden) { SitAtOnce(); return; }
            float ground = _map.Elevation(h.Position);
            // На площадке фундамента высота больше рельефа — верим сохранению, если оно не под землёй.
            float y = Mathf.Max(ground, h.Elevation < ground + 6f ? h.Elevation : ground) + 0.06f;
            _controller.enabled = false;
            Transform.position = h.Position.ToWorld(y);
            _controller.enabled = true;
            _visual.Pivot.localRotation = Quaternion.Euler(0f, h.Yaw, 0f);
            _visual.Pivot.localPosition = Vector3.zero;
            _mode = Mode.Move;
            _run.Cancel();
            _run.ResetCombo();
            _velocity = _push = new Vec2(0f, 0f);
            _vy = _fall = _shownSpeed = _leanNow = 0f;
            _work = default;
            _player.Stop(0.01f);
            _player.StopUpper(0.01f);
        }

        // ---------------------------------------------------------------- кадр

        public void Tick(float dt, Controls c, float cameraYaw, float cameraPitch = 0f)
        {
            _visual.Tick(dt);
            var h = _s.Hero;
            _time += dt;
            if (!h.Alive) { CancelArmory(); Fall(dt); return; }
            if (_mode == Mode.Dead) Place();
            if (TickStation(dt, c, cameraYaw, cameraPitch)) return;

            InFight = Nearest(14f) != null;
            _buffer = c.Attack ? 0.3f : _buffer - dt;
            _sinceAttack += dt;
            _flinchImmune -= dt;
            _airTime = _controller.isGrounded || _afloat ? 0f : _airTime + dt;
            if (_mode != Mode.Attack && _sinceAttack > 0.8f) _run.ResetCombo();
            if (_tired && h.Stamina > 28f) _tired = false;
            if (!c.AttackHeld) _enough = false;

            var input = Vector2.ClampMagnitude(c.Move, 1f);
            var course = Vec2.FromYaw(cameraYaw + Mathf.Atan2(input.x, input.y) * Mathf.Rad2Deg);
            h.Blocking = false;
            if (_mode == Mode.Saddle)
            {
                Saddle(dt, c, input.magnitude, course);
                if (_mode == Mode.Saddle) return;
            }
            switch (_mode)
            {
                case Mode.Move: Walk(dt, c, input.magnitude, course, cameraYaw, cameraPitch); break;
                case Mode.Aim: Aim(dt, c, input, cameraYaw, cameraPitch); break;
                case Mode.RangedRelease: RangedRelease(dt, c, input, cameraYaw, cameraPitch); break;
                case Mode.Attack: Attack(dt, c, input.magnitude, course); break;
                case Mode.Work: Work(dt, c, input.magnitude, course); break;
                case Mode.Jump: Jump(dt, input.magnitude, course); break;
                case Mode.Use: Use(dt); break;
                case Mode.Flinch: Flinch(dt, c); break;
            }
            Step(dt);
            Show(dt);
        }

        bool Grounded => _airTime < 0.12f;

        // ---------------------------------------------------------------- движение

        void Walk(float dt, Controls c, float tilt, Vec2 course, float cameraYaw, float cameraPitch)
        {
            var h = _s.Hero;
            if (Grounded && !_afloat)
            {
                // Удержание кнопки продолжает рубку само, как только сил хватает на удар.
                bool again = c.AttackHeld && !_enough && _sinceAttack > 0.35f && h.Stamina > 20f;
                if (ArmoryRules.Ranged(h.Tool))
                {
                    _buffer = 0f;
                    if (c.Attack && c.AttackHeld && !c.AttackCancelled && !c.Block && StartAim(cameraYaw, cameraPitch)) return;
                }
                else if ((_buffer > 0f || again) && StartAttack()) return;
                if (c.Jump && StartJump()) return;
            }
            bool guard = c.Block && h.Stamina > 1f && !_afloat;
            h.Blocking = guard;
            // Щит за спиной, пока в руках топор или кирка: под удар герой снова берёт его и меч.
            if (guard) h.Tool = ItemId.None;
            bool sprint = c.Sprint && tilt > 0.6f && !_tired && !guard;
            // По грудь в воде идут медленно, и на это уходят силы; без сил — ещё медленнее.
            if (_afloat && tilt > 0.12f && !h.Drain(3.5f, dt)) _tired = true;
            float want = HeroMotion.SpeedFor(tilt, sprint, guard) * Mathf.Lerp(1f, 0.55f, _depth / MapData.WadeDepth) * _s.Climate.Pace;
            if (_afloat) want = Mathf.Min(want, _tired ? 1.1f : 2.1f);
            float now = _velocity.Length;
            float speed = Mathf.MoveTowards(now, want, (want > now ? HeroMotion.Acceleration : HeroMotion.Braking) * dt);
            if (sprint && speed > HeroMotion.Run)
            {
                // Вне боя бег на длинные дистанции дешевле: остров большой.
                if (!h.Drain(HeroState.SprintPerSecond * (InFight ? 1f : 0.5f), dt)) { _tired = true; Tired?.Invoke(); }
            }
            _velocity = want > 0f ? course * speed : _velocity.Normalized * speed;

            var enemy = guard ? Nearest(8f) : null;
            float face = enemy != null ? (enemy.Position - h.Position).Yaw : guard && tilt < 0.12f ? cameraYaw : course.Yaw;
            if (tilt >= 0.12f || guard) h.Yaw = Angles.MoveTowards(h.Yaw, face, HeroMotion.TurnPerSecond * dt);
        }

        void Step(float dt)
        {
            // Сдвиг — по средней скорости за шаг: иначе высота прыжка зависела бы от частоты кадров.
            float vy = _vy;
            if (_afloat && _vy <= 0f) vy = _vy = 0f;
            else if (_controller.isGrounded && _vy <= 0f) vy = _vy = -4.5f;
            else _vy -= (_mode == Mode.Jump ? HeroMotion.JumpGravity : HeroMotion.Gravity) * dt;
            var move = Footing.Dry(_map, _s.Hero.Position, _velocity * dt + _push, MapData.SwimDepth);
            _push = new Vec2(0f, 0f);
            var before = Transform.position;
            _controller.Move(new Vector3(move.X, (vy + _vy) * 0.5f * dt, move.Z));
            var at = Transform.position;
            // Глубже груди вода поднимает: ноги идут, тело плывёт на одной высоте, берег встречает дном.
            float? held = Footing.Afloat(_map, at.ToMap(), MapData.FloatDepth);
            bool was = _afloat;
            _afloat = held.HasValue && at.y <= held.Value + (was ? 0.12f : 0.02f);
            if (_afloat)
            {
                if (!was) { _vy = 0f; Sound?.Invoke("Splash"); }
                _controller.Move(Vector3.up * Mathf.Clamp(held.Value - at.y, -1.6f * dt, 1.6f * dt));
                at = Transform.position;
            }
            // Страховка от провала под рельеф на стыке кусков.
            float ground = _map.Elevation(at.ToMap());
            if (at.y < ground - 1.5f)
            {
                _controller.enabled = false;
                Transform.position = at = new Vector3(at.x, ground + 0.1f, at.z);
                _controller.enabled = true;
                _vy = 0f;
            }
            var h = _s.Hero;
            h.Position = at.ToMap();
            h.Elevation = at.y;
            _depth = Footing.Wet(_map, h.Position, at.y);
            float real = dt > 0f ? new Vector2(at.x - before.x, at.z - before.z).magnitude / dt : 0f;
            _shownSpeed = Mathf.Lerp(_shownSpeed, Mathf.Min(real, HeroMotion.Sprint * 1.1f), 1f - Mathf.Exp(-14f * dt));
        }

        // ---------------------------------------------------------------- удар

        bool StartAttack()
        {
            var h = _s.Hero;
            _target = Nearest(3.3f);
            _game = _target == null ? Prey(2.8f) : null;
            if (_target == null && _game == null && !InFight)
            {
                var found = FindHarvest();
                if (found.Exists) return StartWork(found);
            }
            _work = default;
            int index = HeroAttack.Next(_run.Index, _shownSpeed > HeroMotion.Run + 0.5f);
            h.Tool = ItemId.None;
            var attack = HeroAttack.All[index];
            if (!h.TrySpend(attack.Stamina * (InFight ? 1f : 0.4f))) { _buffer = 0f; Tired?.Invoke(); return false; }
            _buffer = 0f;
            _run.Start(index);
            _mode = Mode.Attack;
            _velocity = new Vec2(0f, 0f);
            _contact = (attack.Windows[0].Start + attack.Windows[0].End) * 0.5f;
            _magnet = 0f;
            if (_target != null) _magnet = Mathf.Clamp(Vec2.Distance(_target.Position, h.Position) - _target.Def.Radius - attack.Windows[0].Reach * 0.8f, 0f, 1.1f);
            else if (_game != null) _magnet = Mathf.Clamp(Vec2.Distance(_game.Position, h.Position) - _game.Def.Radius - attack.Windows[0].Reach * 0.7f, 0f, 1.3f);
            _player.Play(_attacks[index], 0.1f, 0f);
            Sound?.Invoke("Sword_Swing");
            _player.StopUpper(0.1f);
            return true;
        }

        void Attack(float dt, Controls c, float tilt, Vec2 course)
        {
            var h = _s.Hero;
            _sinceAttack = 0f;
            _run.Tick(dt, out int window, out float step);
            if (_run.Time < _contact)
            {
                // До контакта корпус доворачивается к цели и подшагивает на недостающее расстояние.
                float face = _target != null && _target.Alive ? (_target.Position - h.Position).Yaw : _game != null && _game.Alive ? (_game.Position - h.Position).Yaw : tilt > 0.3f ? course.Yaw : h.Yaw;
                h.Yaw = Angles.MoveTowards(h.Yaw, face, 760f * dt);
                step += _magnet * dt / _contact;
            }
            _push = Vec2.FromYaw(h.Yaw) * step;
            if (window >= 0) Strike(HeroAttack.All[_run.Index].Windows[window]);
            if (_mode != Mode.Attack) return;
            if (_run.Active) _player.Time = _run.Time;
            if (_run.CanChain)
            {
                if ((_buffer > 0f || c.AttackHeld) && StartAttack()) return;
                if (!_run.Active || tilt > 0.35f || c.Block || c.Jump) EndAction(0.2f);
            }
        }

        void Strike(StrikeWindow w)
        {
            var h = _s.Hero;
            _enemies.Clear();
            _enemies.AddRange(_s.Enemies);
            foreach (var e in _enemies)
            {
                if (!e.Alive || Mathf.Abs(e.Elevation - h.Elevation) > 1.8f) continue;
                if (!GameSession.CanStrike(h.Position, h.Yaw, e.Position, e.Def.Radius, w.Reach + 0.12f) || !Sees(e.Position, e.Elevation + 0.6f)) continue;
                Hit?.Invoke(e, _s.HeroStrike(e, w.Damage, h.Position));
            }
            StrikeGame(w.Damage, b => GameSession.CanStrike(h.Position, h.Yaw, b.Position, b.Def.Radius, w.Reach + 0.12f), h.Position, h.Elevation);
        }

        /// <summary>Тем же взмахом достаётся и зверю.</summary>
        void StrikeGame(float damage, Predicate<Beast> reaches, Vec2 from, float elevation)
        {
            foreach (var b in _s.Wild.Beasts)
                if (b.Present && b.Alive && Mathf.Abs(b.Elevation - elevation) < 1.8f && reaches(b) && Sees(b.Position, b.Elevation + 0.3f)) _s.HeroStrike(b, damage, from);
        }

        /// <summary>Зверь перед лицом: к нему взмах доворачивается, как к врагу.</summary>
        Beast Prey(float range)
        {
            var h = _s.Hero;
            Beast best = null;
            foreach (var b in _s.Wild.Beasts)
            {
                if (!b.Present || !b.Alive) continue;
                float d = Vec2.Distance(b.Position, h.Position) - b.Def.Radius;
                if (d > range || Mathf.Abs(Angles.Delta(h.Yaw, (b.Position - h.Position).Yaw)) > 75f) continue;
                range = d;
                best = b;
            }
            return best;
        }

        Enemy Nearest(float range)
        {
            var h = _s.Hero;
            Enemy best = null;
            float bestScore = float.MaxValue;
            foreach (var e in _s.Enemies)
            {
                if (!e.Alive) continue;
                float d = Vec2.Distance(e.Position, h.Position) - e.Def.Radius;
                if (d > range) continue;
                // Стоящий перед лицом важнее стоящего за спиной на том же расстоянии.
                float score = d + Mathf.Abs(Angles.Delta(h.Yaw, (e.Position - h.Position).Yaw)) / 90f;
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        /// <summary>Нет ли стены между героем и точкой.</summary>
        public bool Sees(Vec2 p, float y) => !Physics.Linecast(Chest, p.ToWorld(y + 0.35f), Layers.SolidMask, QueryTriggerInteraction.Ignore);

        // ---------------------------------------------------------------- прыжок, действие, удар по герою

        bool StartJump()
        {
            if (!_s.Hero.TrySpend(HeroState.JumpCost)) { Tired?.Invoke(); return false; }
            _mode = Mode.Jump;
            _length = 0f;
            _launched = _landed = false;
            // С места — обеими ногами, с разбега — той, что сейчас на земле.
            _leap = _shownSpeed > HeroMotion.LeapFrom;
            _offLeft = _phase < 0.5f;
            _jump = _leap ? HeroMotion.Leap : HeroMotion.Hop;
            _player.Play(!_leap ? _hop : _offLeft ? _leapLeft : _leapRight, _leap ? 0.06f : 0.08f, 0f);
            _player.StopUpper(0.1f);
            return true;
        }

        void Jump(float dt, float tilt, Vec2 course)
        {
            _length += dt;
            if (!_launched && _length >= _jump.Launch) { _launched = true; _vy = HeroMotion.JumpSpeed; Sound?.Invoke("Jump"); }
            // В воздухе разгон слабый: сохраняется набранная скорость. С места за полёт набирается шаг, не больше.
            float keep = Mathf.Max(_velocity.Length, HeroMotion.LeapFrom);
            var want = tilt > 0.12f ? course * keep : _velocity * 0.98f;
            float grip = (_launched && !_landed ? 5f : 14f) * dt;
            var d = want - _velocity;
            _velocity = d.Length <= grip ? want : _velocity + d.Normalized * grip;
            if (tilt > 0.12f) _s.Hero.Yaw = Angles.MoveTowards(_s.Hero.Yaw, course.Yaw, 300f * dt);
            if (_launched && !_landed && _length > _jump.Launch + 0.12f && _controller.isGrounded) { _landed = true; _length = Mathf.Max(_length, _jump.Land); Sound?.Invoke("Land"); }
            // Спрыгнул с высоты: поза полёта держится до настоящего приземления.
            if (_launched && !_landed) _length = Mathf.Min(_length, _jump.Land - 0.05f);
            if (_landed && tilt < 0.12f) _velocity = _velocity * Mathf.Exp(-9f * dt);
            _player.Time = _length;
            if (!_landed || _length < _jump.Length && (_length < _jump.Free || tilt <= 0.2f && _buffer <= 0f)) return;
            // Приземлился на одну ногу, другая уже вынесена: бег подхватывает с этого же шага.
            if (_leap) _phase = _offLeft ? HeroMotion.LeapPhase : HeroMotion.LeapPhase - 0.5f;
            EndAction(_leap ? 0.14f : 0.2f);
        }

        /// <summary>Начинает действие у предмета. Само действие срабатывает, когда рука дошла до него.</summary>
        public bool StartUse(Vec2 at, bool pickUp, Action action)
        {
            // Из седла дотягивается сразу: конь подвёз вплотную.
            if (Riding) { action(); return true; }
            if (_mode != Mode.Move || !Grounded || !_s.Hero.Alive) return false;
            _mode = Mode.Use;
            _length = 0f;
            _useAt = pickUp ? 0.36f : 0.34f;
            _useAction = action;
            _velocity = new Vec2(0f, 0f);
            if (Vec2.Distance(at, _s.Hero.Position) > 0.25f) _s.Hero.Yaw = (at - _s.Hero.Position).Yaw;
            _player.Play(pickUp ? _pick : _use, 0.1f, pickUp ? 1f : 1.7f);
            _player.StopUpper(0.1f);
            return true;
        }

        void Use(float dt)
        {
            float before = _length;
            _length += dt;
            if (before < _useAt && _length >= _useAt) { var a = _useAction; _useAction = null; a?.Invoke(); }
            if (_mode == Mode.Use && _length >= _useAt + 0.32f) EndAction(0.2f);
        }

        /// <summary>Удар врага дошёл до героя: реакция щитом с нужной стороны или пошатывание.</summary>
        public void OnStruck(HitReport r, Vec2 from)
        {
            CancelArmory();
            _blow = (_s.Hero.Position - from).Normalized.ToWorld(0.12f);
            _blowAt = Time.time;
            if (!_s.Hero.Alive) return;
            if (!r.Blocked) _visual.Flash();
            // В седле не шатается: держат стремена.
            if (_mode == Mode.Saddle || _flinchImmune > 0f && !r.Blocked) return;
            var away = (_s.Hero.Position - from).Normalized;
            _push += away * (r.Blocked ? 0.16f : 0.1f);
            if (_mode == Mode.Jump) return;
            _run.Cancel();
            _useAction = null;
            _work = default;
            _mode = Mode.Flinch;
            _length = 0f;
            _useAt = r.Blocked ? 0.3f : 0.36f;
            _flinchImmune = 1.1f;
            _velocity = new Vec2(0f, 0f);
            _player.Play(_shield[(int)r.Side], 0.05f, r.Blocked ? 1.2f : 1.7f);
        }

        void Flinch(float dt, Controls c)
        {
            _s.Hero.Blocking = c.Block && _s.Hero.Stamina > 1f;
            _length += dt;
            if (_length >= _useAt) EndAction(0.18f);
        }

        void EndAction(float fade)
        {
            _run.Cancel();
            _mode = Mode.Move;
            _player.Stop(fade);
        }

        Falling _fallen;
        Vector3 _blow;
        float _blowAt = -9f;

        /// <summary>Рывок от последнего удара, потом подкашиваются ноги, и тело падает туда, куда его толкнули.</summary>
        void Fall(float dt)
        {
            if (_mode != Mode.Dead)
            {
                _falling = false;
                if (_mode == Mode.Saddle) Thrown();
                _mode = Mode.Dead;
                _fall = 0f;
                if (_falling) _visual.Pivot.position = _thrown;
                _run.Cancel();
                _useAction = null;
                _controller.enabled = false;
                _player.Play(_shield[(int)ShieldSide.Front], 0.08f, 0.6f);
                _player.StopUpper(0.1f);
            }
            _fall += dt;
            _fallen ??= Falling.Human(_visual, Transform, _map);
            if (!_fallen.Active)
            {
                _player.Tick(dt);
                _fallen.Watch(dt);
                if (_fall < 0.12f) return;
                bool struck = Time.time - _blowAt < 1f;
                var ride = _s.Hero.Yaw;
                _fallen.Drop(_velocity.ToWorld(0f) + (_falling ? Vec2.FromYaw(ride).ToWorld(0f) * 2f : Vector3.zero), struck ? _blow * 2.3f : Vec2.FromYaw(ride).ToWorld(0f) * -0.5f, _visual.Pivot.position + Vector3.up * 1.35f, (int)(Time.time * 97f));
            }
            _fallen.Tick(dt);
            if (_fallen.Thud) Sound?.Invoke("Body_Fall");
        }
        public Vector3 Trunk => _fallen != null && _fallen.Active ? _fallen.Middle : Transform.position + Vector3.up * 0.3f;

        // ---------------------------------------------------------------- показ

        void Show(float dt)
        {
            var h = _s.Hero;
            // Со щитом герой пятится лицом к врагу: шаги идут в обратную сторону.
            bool facing = h.Blocking || _mode == Mode.Work, bow = (_mode == Mode.Aim || _mode == Mode.RangedRelease) && !UsingBallista;
            Gaits(dt, Backing || facing && _velocity.SqrLength > 0.01f && Vec2.Dot(_velocity.Normalized, Vec2.FromYaw(h.Yaw)) < -0.25f ? -1f : 1f);
            var carry = _mode == Mode.Move && Grounded && !h.Blocking && !UsingBallista && !StationTransition && ArmoryRules.Ranged(h.Tool)
                ? _look.ArmoryClip(h.Tool, "Charge") : null;
            if (h.Blocking && _mode == Mode.Move) _player.PlayUpper(_guard, 0.12f, 0f);
            else if (carry != null) _player.PlayUpper(carry, .15f, 0f);
            else if (!bow) _player.StopUpper(.16f);
            if (_mode == Mode.Move && !StationTransition)
            {
                // Шагнул с уступа: поза полёта до приземления.
                if (_airTime > 0.35f) { if (!_player.Playing) _player.Play(_hop, 0.2f, 0f, 0.76f); }
                else if (_player.Playing) _player.Stop(0.18f);
            }
            Tools();
            _visual.Pivot.localRotation = Quaternion.Euler(0f, h.Yaw + Stance(dt), 0f);
            if ((_soles ??= new Soles(_visual)).Tick(dt, _phase, Footsteps ? _shownSpeed : 0f, out var foot)) Stepped?.Invoke(foot, _shownSpeed);
            _player.Tick(dt);
        }

        /// <summary>Шаг, бег и рывок с общей фазой: ступни не скользят при смене скорости.</summary>
        void Gaits(float dt, float sign)
        {
            HeroMotion.Blend(_shownSpeed, _gait, out float cycles);
            _phase = Mathf.Repeat(_phase + cycles * sign * dt, 1f);
            _player.Move(0, _gait[0], _time / 2.5f);
            _player.Move(1, _gait[1], _phase + HeroMotion.Walk.LeftFoot);
            _player.Move(2, _gait[2], _phase + HeroMotion.Jog.LeftFoot);
            _player.Move(3, _gait[3], _phase + HeroMotion.Dash.LeftFoot);
            for (int i = RideStand; i <= RideGallop; i++) _player.Move(i, 0f, 0f);
        }

        /// <summary>Остриё огненного меча, если он в руке.</summary>
        public Vector3? Fire => _look.Burning && _look.Tip != null ? _look.Tip.position : (Vector3?)null;

        void Tools() { _look.Wear(_s.Bag); _look.Hold(_s.Hero.Tool, UsingBallista || StationTransition || _mode == Mode.Saddle, Riding); _look.Slash(_mode == Mode.Attack && Mathf.Abs(_run.Time - _contact) < 0.17f || Riding && _slash >= 0f && Mathf.Abs(_slash - SaddleStrike.Contact) < 0.17f); }

        /// <summary>Поза для телефонов друзей: место, шаг и клипы. Там тот же герой повторит её.</summary>
        public Snap Pose()
        {
            var h = _s.Hero;
            bool ride = Riding, seat = _mode == Mode.Saddle && !ride;
            // На пути в седло тело ведёт посадка, а не ноги.
            var at = seat ? _visual.Pivot.position : Transform.position;
            return new Snap
            {
                Position = at.ToMap(), Elevation = at.y, Yaw = ride ? _s.Steed.Yaw : Aiming ? h.Yaw : h.Alive ? _visual.Pivot.eulerAngles.y : h.Yaw, Speed = _shownSpeed,
                Act = h.Alive ? _player.Action : 0, Time = _player.Time, Part = _player.Upper, Extra = _player.UpperTime,
                Flags = (h.Alive ? Snap.Alive : 0) | (ride ? Snap.Riding : 0) | (h.Blocking ? Snap.Block : 0) | (_s.HeroStation?.Def.Type == BuildingType.Ballista ? Snap.Ballista : 0) | (Aiming ? Snap.Aim : 0) | (int)h.Tool << Snap.ToolShift
            };
        }
    }
}
