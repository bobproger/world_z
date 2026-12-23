using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Герой на сцене. Здоровье, силы и урон считает партия, здесь — движение с коллизиями, клипы и выбор цели.
    /// Клипы идут на месте: перемещает героя только CharacterController. Всё, что касается коня, — в HeroActor.Saddle.cs.
    /// </summary>
    public sealed partial class HeroActor
    {
        enum Mode { Move, Attack, Jump, Dodge, Use, Flinch, Saddle, Dead }

        /// <summary>Дерево, пень или камень под удар.</summary>
        struct HarvestTarget { public bool Exists, Rock; public VhmpRecord Record; public Vec2 Position; public float Radius; }

        const float Reach = 1.35f;
        public readonly Transform Transform;
        readonly GameMap _map;
        readonly GameSession _s;
        readonly CharacterController _controller;
        readonly CharacterBody _visual;
        readonly ClipPlayer _player;
        readonly HeroAttackRun _run = new HeroAttackRun();
        readonly float[] _gait = new float[4];
        readonly Renderer _sword, _axe, _pickaxe;
        readonly float _rideLength;
        readonly AnimationClip _jump, _pick, _use, _guard;
        readonly AnimationClip[] _attacks, _shield;
        readonly List<Enemy> _enemies = new List<Enemy>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>(), _rocks = new List<VhmpRecord>();

        Mode _mode = Mode.Move;
        Enemy _target;
        HarvestTarget _harvest;
        Vec2 _velocity, _push, _dash;
        float _vy, _time, _phase, _shownSpeed, _buffer, _sinceAttack = 9f, _magnet, _contact, _airTime, _depth, _flinchImmune, _length, _useAt, _fall;
        bool _launched, _landed, _tired;
        Action _useAction;

        /// <summary>Удар по врагу дошёл: точка, направление, отчёт.</summary>
        public event Action<Enemy, HitReport> Hit;
        /// <summary>Удар по дереву или камню: запись карты, камень ли это, результат.</summary>
        public event Action<VhmpRecord, bool, HarvestResult> Chopped;
        public event Action Tired;

        public HeroActor(GameContent content, GameMap map, GameSession session, SteedActor horse, Transform parent)
        {
            _map = map;
            _s = session;
            _horse = horse;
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
            _sword = _visual.Find("Hero_Sword");
            _axe = _visual.Find("Hero_Axe");
            _pickaxe = _visual.Find("Hero_Pickaxe");
            _jump = entry.Clip("Jump");
            _pick = entry.Clip("Action_pick_up_from_a_table");
            _use = entry.Clip("Action_interact");
            _shield = new[] { entry.Clip("Shield_Hit_Front"), entry.Clip("Shield_Hit_Left"), entry.Clip("Shield_Hit_Right"), entry.Clip("Shield_Hit_Back") };
            _guard = _shield[0];
            _attacks = new AnimationClip[HeroAttack.All.Length];
            for (int i = 0; i < _attacks.Length; i++) _attacks[i] = entry.Clip(HeroAttack.All[i].Clip);
            _mountLeft = entry.Clip("Mount_Left"); _mountRight = entry.Clip("Mount_Right");
            _slashLeft = entry.Clip("Ride_Slash_Left"); _slashRight = entry.Clip("Ride_Slash_Right");
            _palm = _visual.Bone("Left_MiddleProximal");
            var actions = new List<AnimationClip>(_attacks) { _jump, _pick, _use, _mountLeft, _mountRight };
            actions.AddRange(_shield);
            var spine = _visual.Bone("Spine");
            var ride = entry.Clip("Ride");
            _rideLength = ride.length;
            _player = new ClipPlayer(_visual.Animator, new[] { entry.Clip("Idle_relaxed"), entry.Clip("Walk"), entry.Clip("Jog"), entry.Clip("Sprint"), ride, entry.Clip("Ride_Walk"), entry.Clip("Ride_Gallop") },
                actions.ToArray(), new[] { _guard, _slashLeft, _slashRight }, ClipPlayer.UpperBody(_visual.Animator.transform, spine));
            Place();
        }

        /// <summary>Сам объект удаляется вместе с партией.</summary>
        public void Dispose() => _player.Dispose();

        public Vector3 Position => Transform.position;
        public Vector3 Chest => Transform.position + Vector3.up * (1.15f + 0.75f * Mounted);
        public bool Busy => _mode != Mode.Move && !Riding;
        public bool Attacking => _mode == Mode.Attack;
        public float Speed => _shownSpeed;
        public bool InFight { get; private set; }

        /// <summary>Ставит героя туда, где он по состоянию партии: новая игра, загрузка, возвращение к жизни.</summary>
        public void Place()
        {
            var h = _s.Hero;
            for (int i = RideStand; i <= RideGallop; i++) _player.Move(i, 0f, 0f);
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
            _vy = _fall = _shownSpeed = 0f;
            _player.Stop(0.01f);
            _player.StopUpper(0.01f);
        }

        // ---------------------------------------------------------------- кадр

        public void Tick(float dt, Controls c, float cameraYaw)
        {
            _visual.Tick(dt);
            var h = _s.Hero;
            _time += dt;
            if (!h.Alive) { Fall(dt); return; }
            if (_mode == Mode.Dead) Place();

            InFight = Nearest(14f) != null;
            _buffer = c.Attack ? 0.3f : _buffer - dt;
            _sinceAttack += dt;
            _flinchImmune -= dt;
            _airTime = _controller.isGrounded ? 0f : _airTime + dt;
            if (_mode != Mode.Attack && _sinceAttack > 0.8f) _run.ResetCombo();
            if (_tired && h.Stamina > 28f) _tired = false;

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
                case Mode.Move: Walk(dt, c, input.magnitude, course, cameraYaw); break;
                case Mode.Attack: Attack(dt, c, input.magnitude, course); break;
                case Mode.Jump: Jump(dt, input.magnitude, course); break;
                case Mode.Dodge: Dodge(dt); break;
                case Mode.Use: Use(dt); break;
                case Mode.Flinch: Flinch(dt, c); break;
            }
            Step(dt);
            Show(dt);
        }

        bool Grounded => _airTime < 0.12f;

        // ---------------------------------------------------------------- движение

        void Walk(float dt, Controls c, float tilt, Vec2 course, float cameraYaw)
        {
            var h = _s.Hero;
            if (Grounded)
            {
                // Удержание кнопки продолжает рубку само, как только сил хватает на удар.
                bool again = c.AttackHeld && _sinceAttack > 0.35f && h.Stamina > 20f;
                if ((_buffer > 0f || again) && StartAttack()) return;
                if (c.Dodge && StartDodge(tilt, course)) return;
                if (c.Jump && StartJump()) return;
            }
            bool guard = c.Block && h.Stamina > 1f;
            h.Blocking = guard;
            bool sprint = c.Sprint && tilt > 0.6f && !_tired && !guard;
            float want = HeroMotion.SpeedFor(tilt, sprint, guard) * Mathf.Lerp(1f, 0.55f, _depth / MapData.WadeDepth);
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
            _vy = _controller.isGrounded && _vy <= 0f ? -4.5f : _vy - HeroMotion.Gravity * dt;
            var move = Footing.Dry(_map, _s.Hero.Position, _velocity * dt + _push);
            _push = new Vec2(0f, 0f);
            var before = Transform.position;
            _controller.Move(new Vector3(move.X, _vy * dt, move.Z));
            var at = Transform.position;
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
            _harvest = _target == null && !InFight ? FindHarvest() : default;
            int index;
            if (_harvest.Exists)
            {
                // Рубка: два коротких удара по очереди, инструмент — лучший из сумки.
                index = _run.Index == 0 ? 1 : 0;
                _s.EquipFor(_harvest.Rock);
            }
            else
            {
                index = HeroAttack.Next(_run.Index, _shownSpeed > HeroMotion.Run + 0.5f);
                h.Tool = ItemId.None;
            }
            var attack = HeroAttack.All[index];
            if (!h.TrySpend(attack.Stamina * (InFight ? 1f : 0.4f))) { _buffer = 0f; Tired?.Invoke(); return false; }
            _buffer = 0f;
            _run.Start(index);
            _mode = Mode.Attack;
            _velocity = new Vec2(0f, 0f);
            _contact = (attack.Windows[0].Start + attack.Windows[0].End) * 0.5f;
            _magnet = 0f;
            if (_target != null) _magnet = Mathf.Clamp(Vec2.Distance(_target.Position, h.Position) - _target.Def.Radius - attack.Windows[0].Reach * 0.8f, 0f, 1.1f);
            else if (_harvest.Exists) _magnet = Mathf.Clamp(Vec2.Distance(_harvest.Position, h.Position) - _harvest.Radius - 0.95f, 0f, 0.7f);
            _player.Play(_attacks[index], 0.1f, 0f);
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
                float face = _target != null && _target.Alive ? (_target.Position - h.Position).Yaw : _harvest.Exists ? (_harvest.Position - h.Position).Yaw : tilt > 0.3f ? course.Yaw : h.Yaw;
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
                if (c.Dodge && StartDodge(tilt, course)) return;
                if (!_run.Active || tilt > 0.35f || c.Block || c.Jump) EndAction(0.2f);
            }
        }

        void Strike(StrikeWindow w)
        {
            var h = _s.Hero;
            bool any = false;
            _enemies.Clear();
            _enemies.AddRange(_s.Enemies);
            foreach (var e in _enemies)
            {
                if (!e.Alive || Mathf.Abs(e.Elevation - h.Elevation) > 1.8f) continue;
                if (!GameSession.CanStrike(h.Position, h.Yaw, e.Position, e.Def.Radius, w.Reach + 0.12f) || !Sees(e.Position, e.Elevation + 0.6f)) continue;
                any = true;
                Hit?.Invoke(e, _s.StrikeEnemy(e, w.Damage, h.Position));
            }
            if (any || !_harvest.Exists) return;
            var r = _harvest.Rock ? _s.HitRock(_harvest.Record.Id, _harvest.Record.Scale) : _s.HitTree(_harvest.Record.Id, _map.NameOf(_harvest.Record), _harvest.Record.Scale);
            if (r.Hit) Chopped?.Invoke(_harvest.Record, _harvest.Rock, r);
            if (r.Finished) _harvest = default;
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

        HarvestTarget FindHarvest()
        {
            var h = _s.Hero;
            var best = default(HarvestTarget);
            float bestScore = float.MaxValue;
            _trees.Clear();
            _rocks.Clear();
            _map.Nearby(h.Position, 5f, _trees, _rocks);
            void Consider(in VhmpRecord r, bool rock, float radius, float bias)
            {
                float gap = Vec2.Distance(r.Position, h.Position) - radius;
                float turn = Mathf.Abs(Angles.Delta(h.Yaw, (r.Position - h.Position).Yaw));
                if (gap > Reach + 0.55f || turn > 115f) return;
                float score = gap + turn / 100f + bias;
                if (score >= bestScore) return;
                bestScore = score;
                best = new HarvestTarget { Exists = true, Rock = rock, Record = r, Position = r.Position, Radius = radius };
            }
            foreach (var t in _trees)
            {
                var state = _s.Harvest.StateOf(t.Id);
                if (state != HarvestState.Removed) Consider(t, false, _map.SpeciesOf(t).Trunk * t.Scale, state == HarvestState.Felled ? 0.7f : 0f);
            }
            foreach (var r in _rocks)
                if (_s.Harvest.StateOf(r.Id) != HarvestState.Removed) Consider(r, true, MapData.RockRadius(_map.NameOf(r)) * r.Scale * 0.85f, 0.25f);
            return best;
        }

        /// <summary>Нет ли стены между героем и точкой.</summary>
        public bool Sees(Vec2 p, float y) => !Physics.Linecast(Chest, p.ToWorld(y + 0.35f), Layers.SolidMask, QueryTriggerInteraction.Ignore);

        // ---------------------------------------------------------------- прыжок, уклонение, действие, удар по герою

        bool StartJump()
        {
            if (!_s.Hero.TrySpend(HeroState.JumpCost)) { Tired?.Invoke(); return false; }
            _mode = Mode.Jump;
            _length = 0f;
            _launched = _landed = false;
            _player.Play(_jump, 0.08f, 0f);
            _player.StopUpper(0.1f);
            return true;
        }

        void Jump(float dt, float tilt, Vec2 course)
        {
            _length += dt;
            if (!_launched && _length >= HeroMotion.JumpLaunch) { _launched = true; _vy = HeroMotion.JumpSpeed; }
            // В приседе и воздухе разгон слабый: сохраняется набранная скорость.
            float keep = Mathf.Max(_velocity.Length, 2.4f);
            var want = tilt > 0.12f ? course * keep : _velocity * 0.98f;
            float grip = (_launched && !_landed ? 5f : 14f) * dt;
            var d = want - _velocity;
            _velocity = d.Length <= grip ? want : _velocity + d.Normalized * grip;
            if (tilt > 0.12f) _s.Hero.Yaw = Angles.MoveTowards(_s.Hero.Yaw, course.Yaw, 300f * dt);
            if (_launched && !_landed && _length > HeroMotion.JumpLaunch + 0.12f && _controller.isGrounded) { _landed = true; _length = Mathf.Max(_length, HeroMotion.JumpLand); }
            // Спрыгнул с высоты: поза полёта держится до настоящего приземления.
            if (_launched && !_landed) _length = Mathf.Min(_length, HeroMotion.JumpLand - 0.05f);
            if (_landed && tilt < 0.12f) _velocity = _velocity * Mathf.Exp(-9f * dt);
            _player.Time = _length;
            if (_landed && (_length >= HeroMotion.JumpLength || _length >= HeroMotion.JumpFree && (tilt > 0.2f || _buffer > 0f))) EndAction(0.18f);
        }

        bool StartDodge(float tilt, Vec2 course)
        {
            var h = _s.Hero;
            if (!h.TrySpend(HeroState.DodgeCost)) { Tired?.Invoke(); return false; }
            _run.Cancel();
            _mode = Mode.Dodge;
            _length = 0f;
            _dash = tilt > 0.12f ? course : Vec2.FromYaw(h.Yaw) * -1f;
            h.InvulnerableTime = Mathf.Max(h.InvulnerableTime, HeroState.DodgeInvulnerable);
            _velocity = new Vec2(0f, 0f);
            _player.Play(_jump, 0.07f, 0f, HeroMotion.JumpLaunch);
            _player.StopUpper(0.08f);
            return true;
        }

        void Dodge(float dt)
        {
            float before = HeroMotion.DodgeProgress(_length);
            _length += dt;
            _push = _dash * ((HeroMotion.DodgeProgress(_length) - before) * HeroMotion.DodgeDistance);
            // Отдельного клипа уклонения в комплекте нет: играет фаза отскока из клипа прыжка.
            _player.Time = Mathf.Lerp(HeroMotion.JumpLaunch, HeroMotion.JumpLand, _length / HeroMotion.DodgeTime);
            if (_length >= HeroMotion.DodgeTime) EndAction(0.16f);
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
            if (!_s.Hero.Alive) return;
            if (!r.Blocked) _visual.Flash();
            // В седле не шатается: держат стремена.
            if (_mode == Mode.Saddle || _flinchImmune > 0f && !r.Blocked) return;
            var away = (_s.Hero.Position - from).Normalized;
            _push += away * (r.Blocked ? 0.16f : 0.1f);
            if (_mode == Mode.Jump || _mode == Mode.Dodge) return;
            _run.Cancel();
            _useAction = null;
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

        /// <summary>Клипа смерти у героя в комплекте нет: тело падает на спину целиком, экран темнеет.</summary>
        void Fall(float dt)
        {
            if (_mode != Mode.Dead)
            {
                _falling = false;
                if (_mode == Mode.Saddle) Thrown();
                _mode = Mode.Dead;
                _fall = 0f;
                _run.Cancel();
                _useAction = null;
                _controller.enabled = false;
                _player.Play(_shield[(int)ShieldSide.Front], 0.08f, 0.6f);
                _player.StopUpper(0.1f);
            }
            _fall = Mathf.Min(1f, _fall + dt / 0.75f);
            float a = _fall * _fall * (1f + 0.12f * Mathf.Sin(_fall * Mathf.PI));
            _visual.Pivot.localRotation = Quaternion.Euler(-87f * Mathf.Min(1.02f, a), _s.Hero.Yaw, 0f);
            _visual.Pivot.localPosition = Vector3.up * 0.12f * a;
            if (_falling)
            {
                // Из седла сперва съезжает вбок, потом летит вниз.
                float k = Mathf.Min(1f, _fall * 1.25f);
                var low = Transform.position + Vector3.up * 0.12f * a;
                _visual.Pivot.position = new Vector3(Mathf.Lerp(_thrown.x, low.x, k), Mathf.Lerp(_thrown.y, low.y, k * k), Mathf.Lerp(_thrown.z, low.z, k));
            }
            _player.Tick(dt);
        }

        // ---------------------------------------------------------------- показ

        void Show(float dt)
        {
            var h = _s.Hero;
            // Со щитом герой пятится лицом к врагу: шаги идут в обратную сторону.
            Gaits(dt, h.Blocking && _velocity.SqrLength > 0.01f && Vec2.Dot(_velocity.Normalized, Vec2.FromYaw(h.Yaw)) < -0.25f ? -1f : 1f);
            if (h.Blocking && _mode == Mode.Move) _player.PlayUpper(_guard, 0.12f, 0f);
            else _player.StopUpper(0.16f);
            if (_mode == Mode.Move)
            {
                // Шагнул с уступа: поза полёта до приземления.
                if (_airTime > 0.35f) { if (!_player.Playing) _player.Play(_jump, 0.2f, 0f, 0.62f); }
                else if (_player.Playing) _player.Stop(0.18f);
            }
            Tools();
            _visual.Pivot.localRotation = Quaternion.Euler(0f, h.Yaw, 0f);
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

        void Tools()
        {
            var tool = _s.Hero.ActiveTool;
            Set(_sword, tool == Tool.Sword);
            Set(_axe, tool == Tool.Axe);
            Set(_pickaxe, tool == Tool.Pickaxe);
        }

        static void Set(Renderer r, bool on) { if (r != null && r.enabled != on) r.enabled = on; }
    }
}
