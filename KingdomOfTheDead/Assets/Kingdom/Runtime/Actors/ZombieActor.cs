using Kotd.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Kotd.Game
{
    /// <summary>
    /// Зомби на сцене: путь даёт NavMesh, решения — мозг из ядра, движения — его собственные семь клипов.
    /// Клипы идут на месте, поэтому по земле тело двигает только NavMeshAgent.
    /// </summary>
    public sealed class ZombieActor
    {
        const float CorpseTime = 5f, SinkTime = 1.6f;
        public readonly ZombieDef Def;
        public Enemy Enemy { get; private set; }
        /// <summary>Замахнулся или падает: имя звука.</summary>
        public System.Action<ZombieActor, string> Cry;
        public readonly Transform Transform;
        readonly CharacterBody _body;
        readonly ClipPlayer _player;
        readonly NavMeshAgent _agent;
        readonly CapsuleCollider _collider;
        readonly AnimationClip _walk, _run, _hit, _death;
        readonly AnimationClip[] _attacks;
        readonly GameMap _map;

        ZombieState _shown;
        Soles _soles;
        /// <summary>Накопленная доля следующего языка пламени на горящем теле.</summary>
        internal float Blaze;
        /// <summary>Нога мертвеца встала на землю.</summary>
        public System.Action<ZombieActor, Vector3> Stepped;
        float _shownTime, _phase, _speed, _plan, _dead, _stuck, _direct, _lift;
        bool _around;
        bool _complete = true, _wasHeart;
        int _revision;
        Building _barrier, _nest;
        Villager _prey;
        Vector3 _goal, _set, _mark;

        public ZombieActor(CharacterEntry entry, ZombieDef def, GameMap map, Transform parent)
        {
            Def = def;
            _map = map;
            var g = parent.Child(def.Name);
            g.layer = Layers.Creatures;
            Transform = g.transform;
            // Агент, добавленный на включённый объект, сразу ищет сетку под собой и пишет предупреждение, поэтому объект на миг выключен.
            g.SetActive(false);
            _agent = g.AddComponent<NavMeshAgent>();
            _agent.enabled = false;
            _agent.radius = def.Radius;
            _agent.height = def.Height;
            _agent.updateRotation = false;
            _agent.acceleration = 9f;
            _agent.angularSpeed = 0f;
            _agent.autoBraking = false;
            _agent.areaMask = NavWorld.Areas(def);
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            g.SetActive(true);

            _body = new CharacterBody(entry, Transform);
            _walk = entry.Clip("Walk");
            _run = entry.Clip("Run");
            _hit = entry.Clip("Hit_01");
            _death = entry.Clip("Death");
            _attacks = new[] { entry.Clip(def.Attacks[0].Clip), entry.Clip(def.Attacks[1].Clip) };
            _player = new ClipPlayer(_body.Animator, new[] { entry.Clip("Idle"), _walk, _run }, new[] { _attacks[0], _attacks[1], _hit, _death });

            _collider = g.AddComponent<CapsuleCollider>();
            _collider.radius = def.Radius;
            _collider.height = def.Height;
            _collider.center = Vector3.up * def.Height * 0.5f;
        }

        public void Bind(Enemy e)
        {
            Enemy = e;
            Transform.gameObject.SetActive(true);
            Transform.SetPositionAndRotation(e.Position.ToWorld(_map.Elevation(e.Position)), Quaternion.Euler(0f, e.Yaw, 0f));
            _body.Pivot.localPosition = Vector3.zero;
            _collider.enabled = e.Brain.State != ZombieState.Asleep;
            _agent.enabled = false;
            _shown = ZombieState.Approach;
            _low = _collider.enabled ? 0f : 1f;
            _shownTime = _speed = _dead = _stuck = _direct = _lift = 0f;
            _mark = Transform.position;
            _phase = e.Id * 0.37f % 1f;
            _plan = 0f;
            _complete = true;
            _barrier = null;
            _prey = null;
            _nest = null;
            _revision = -1;
            _falling?.Restore();
            _player.Run(true);
            _player.Stop(0.01f);
        }

        public void Release() { Enemy = null; _agent.enabled = false; _player.Run(false); Transform.gameObject.SetActive(false); }
        /// <summary>Сам объект удаляется вместе с партией.</summary>
        public void Dispose() => _player.Dispose();
        public Vector3 Chest => Transform.position + Vector3.up * Def.Height * Mathf.Lerp(0.62f, 0.12f, _low);
        /// <summary>Где легло туловище.</summary>
        public Vector3 Trunk => _falling != null && _falling.Active ? _falling.Middle : Transform.position + Vector3.up * 0.3f;
        public Vector3 Head => Transform.position + Vector3.up * Mathf.Lerp(Def.Height + 0.25f, 0.75f, _low);
        /// <summary>1 — лежит, 0 — стоит.</summary>
        float _low;
        /// <summary>Убит лёжа: падать ему уже некуда.</summary>
        bool _lay;
        public void Flash() => _body.Flash();
        Falling _falling;
        Vector3 _blow;
        float _blowAt = -9f;
        /// <summary>Откуда и как сильно ударили: если удар последний, тело полетит туда.</summary>
        public void Shove(Vec2 way, in HitReport r)
        {
            _blow = way.ToWorld(0.15f) * (Mathf.Clamp(1.3f + 2.4f * r.Dealt / Mathf.Max(40f, Def.Health), 1.5f, 3.4f) / Mathf.Clamp(Def.Radius / 0.36f, 0.8f, 1.8f));
            _blowAt = Time.time;
        }

        /// <summary>true — тело доиграло смерть и его можно убрать.</summary>
        public bool Tick(float dt, GameSession s, NavWorld nav, out ZombieIntent intent)
        {
            intent = default;
            _body.Tick(dt);
            if (!Enemy.Alive) return Die(dt);

            if (s.Owner != null) { Follow(dt); return false; }
            var brain = Enemy.Brain;
            Enemy.Position = Transform.position.ToMap();
            Enemy.Elevation = Transform.position.y;
            if (brain.State == ZombieState.Asleep || brain.State == ZombieState.Rise) { Lying(dt, s); return false; }
            Place(nav);
            bool alive = s.Hunt(Enemy, out var hero);
            Plan(dt, s, nav, hero);
            intent = brain.Tick(dt, new ZombieSenses
            {
                Self = Enemy.Position, Hero = hero, Yaw = Enemy.Yaw, HeroAlive = alive, Heart = s.Aim(Enemy), Prey = s.PreyFor(Enemy), Bed = Enemy.Lair != null ? Enemy.Bed : (Vec2?)null, PathComplete = _complete, Barrier = _barrier,
                Post = Enemy.Post, Around = Enemy.Around, Grudge = Enemy.Grudge
            });
            Move(dt, s, nav, intent);
            Enemy.Speed = _speed;
            Animate(dt);
            return false;
        }

        /// <summary>Лежит или встаёт: никуда не идёт и ни во что не упирается.</summary>
        void Lying(float dt, GameSession s)
        {
            _agent.enabled = false;
            Enemy.Brain.Tick(dt, new ZombieSenses { Self = Enemy.Position, Heart = s.Aim(Enemy) });
            Enemy.Speed = _speed = 0f;
            Lift(dt);
            Animate(dt);
        }

        /// <summary>В мире друга мертвеца ведёт его телефон: здесь он идёт по присланным позам.</summary>
        void Follow(float dt)
        {
            Transform.SetPositionAndRotation(Enemy.Position.ToWorld(Enemy.Elevation), Quaternion.Euler(0f, Enemy.Yaw, 0f));
            _speed = Enemy.Speed;
            Lift(dt);
            Animate(dt);
        }

        /// <summary>Встаёт на NavMesh, как только он готов под ногами: агент вне сетки только сыпал бы ошибками.</summary>
        void Place(NavWorld nav)
        {
            if (_agent.enabled && !_agent.isOnNavMesh) _agent.enabled = false;
            if (_direct > 0f) { _agent.enabled = false; return; }
            if (_agent.enabled || !nav.IsReady(Def) || !nav.Sample(Def, Transform.position, 0.7f, out var at)) return;
            Transform.position = at;
            _agent.agentTypeID = nav.AgentType(Def);
            _agent.enabled = true;
            _set = Vector3.one * 99999f;
        }

        void Plan(float dt, GameSession s, NavWorld nav, Vec2 hero)
        {
            bool lost = Enemy.Lair != null && Enemy.Brain.Desired == TargetKind.None;
            var desired = Enemy.Brain.Desired == TargetKind.None ? s.Aim(Enemy) != null ? TargetKind.Heart : TargetKind.Hero : Enemy.Brain.Desired;
            bool heart = desired == TargetKind.Heart && s.Aim(Enemy) != null;
            // Потерял всех из виду: бредёт туда, где лежал.
            if (lost) hero = Enemy.Bed;
            var prey = desired == TargetKind.Villager ? Enemy.Brain.Prey : null;
            var nest = desired == TargetKind.Building ? Enemy.Brain.Nest : null;
            // Цель — постройка: сердце или башня, с которой в него стреляли.
            var solid = heart ? s.Heart : nest;
            _plan -= dt;
            if (_plan > 0f && heart == _wasHeart && prey == _prey && nest == _nest && _revision == nav.Revision && _around == Enemy.Around && (_barrier == null || _barrier.BlocksPath)) return;
            _wasHeart = heart;
            _prey = prey;
            _nest = nest;
            _revision = nav.Revision;
            _around = Enemy.Around;
            _plan = solid != null ? 1.6f : 0.35f;
            var self = Enemy.Position;
            var target = solid != null ? solid.Footprint.Closest(self) : prey != null ? prey.Position : hero;
            // Цель у сердца — точка у его края с нашей стороны, а не центр внутри модели.
            var outward = (self - target).Normalized;
            var goal = solid != null ? (target + outward * (Def.Radius + 0.12f)).ToWorld(solid.Elevation) : target.ToWorld(prey != null ? prey.Elevation : Enemy.Quarry != null ? Enemy.Quarry.Elevation : s.Hero.Elevation);
            if (!_agent.enabled)
            {
                _complete = true;
                _barrier = null;
                _goal = goal;
                return;
            }
            _complete = nav.TryReach(Def, Transform.position, goal, 1.1f + Def.Radius, out _goal) && !Walled(s, _goal.ToMap(), target, nest);
            var middle = solid != null ? solid.Position : target;
            // Проход есть, но далеко в обход: вместе с соседями быстрее проломить стену перед собой.
            if (_complete) _barrier = prey == null ? WeakSpot.Shortcut(Enemy, middle, nav.WayLength(), s, _barrier) : null;
            else _barrier = (solid != null || prey != null ? null : s.ShelterDoor(_map.Village, Enemy.Quarry)) ?? WeakSpot.Pick(Enemy, middle, s, _barrier);
            if (_barrier != null) _complete = false;
            if (_complete && solid == null && prey == null && Enemy.Post.HasValue)
            {
                // Своё место в кольце вокруг героя; если там стена или вода, идёт прямо к герою.
                var post = Enemy.Post.Value;
                if (nav.Sample(Def, post.ToWorld(goal.y), 0.8f, out var spot) && !Walled(s, spot.ToMap(), target)) _goal = spot;
            }
            if (_barrier == null) return;
            var edge = _barrier.Footprint.Closest(self);
            var near = edge + (self - edge).Normalized * (Def.Radius + 0.12f);
            nav.Sample(Def, near.ToWorld(_barrier.Elevation), 2.5f, out _goal);
        }

        /// <summary>Между концом пути и целью стоит стена: до цели рукой подать, но удар через преграду не проходит.</summary>
        static bool Walled(GameSession s, Vec2 from, Vec2 to, Building except = null)
        {
            foreach (var b in s.Buildings)
                if (b != except && b.BlocksPath && b.Def.Type != BuildingType.Heart && b.Footprint.Raycast(from, to, out _)) return true;
            return false;
        }

        /// <summary>
        /// Хочет идти, но стоит на месте: несколько секунд идёт напрямую, обходя всё твёрдое. Без этого один застрявший мертвец
        /// не дал бы ночи закончиться. Телепортов нет.
        /// </summary>
        void WatchStuck(float dt, bool wantsToMove)
        {
            _direct = Mathf.Max(0f, _direct - dt);
            if (!wantsToMove || (Transform.position - _mark).sqrMagnitude > 0.2f) { _mark = Transform.position; _stuck = 0f; return; }
            _stuck += dt;
            if (_stuck < 5f) return;
            _stuck = 0f;
            _direct = 2.5f;
            _plan = 0f;
        }

        void Move(float dt, GameSession s, NavWorld nav, in ZombieIntent intent)
        {
            float pace = (intent.Run ? Def.RunPace : Def.WalkPace) * s.Climate.Pace;
            if (_agent.enabled)
            {
                _agent.isStopped = !intent.Move;
                if (intent.Move)
                {
                    _agent.speed = pace;
                    if ((_goal - _set).sqrMagnitude > 0.06f) { _set = _goal; _agent.SetDestination(_goal); }
                }
                else _agent.velocity = Vector3.MoveTowards(_agent.velocity, Vector3.zero, 14f * dt);
                var v = _agent.velocity;
                _speed = new Vector2(v.x, v.z).magnitude;
            }
            else _speed = intent.Move && Footing.Step(_map, s, Transform, _goal.ToMap(), pace * dt, Def.Radius, false) ? pace : 0f;
            WatchStuck(dt, intent.Move);

            float yaw = Enemy.Yaw;
            // В пути смотрит, куда идёт; рядом с целью — на саму цель.
            var course = _agent.enabled ? _agent.velocity : Vector3.zero;
            bool travelling = intent.Move && _speed > 0.25f && course.sqrMagnitude > 0.05f && Vector2.Distance(new Vector2(_goal.x, _goal.z), new Vector2(Transform.position.x, Transform.position.z)) > 2.2f;
            if (travelling) yaw = Angles.MoveTowards(yaw, course.ToMap().Yaw, 220f * dt);
            else if (intent.Turn) yaw = Angles.MoveTowards(yaw, intent.FaceYaw, 260f * dt);
            Enemy.Yaw = Mathf.Repeat(yaw, 360f);
            Transform.rotation = Quaternion.Euler(0f, Enemy.Yaw, 0f);
            Lift(dt);
        }

        bool _casts = true;
        /// <summary>Тень только вблизи камеры: у толпы вдали её не видно, а рисовать пришлось бы всех ещё раз.</summary>
        internal void Shade(Vector3 eye, float reach)
        {
            float far = (Transform.position - eye).sqrMagnitude, edge = _casts ? reach + 1.5f : reach;
            bool casts = far < edge * edge;
            if (casts == _casts) return;
            _casts = casts;
            foreach (var r in _body.Renderers) r.shadowCastingMode = casts ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Lift(float dt)
        {
            // NavMesh приблизительный: ступни ставятся на настоящую поверхность под ними.
            float lift = Footing.Under(Transform.position, 1f, 1f, out float ground) ? Mathf.Clamp(ground - Transform.position.y, -0.4f, 0.4f) : 0f;
            _lift = Mathf.Lerp(_lift, lift, 1f - Mathf.Exp(-12f * dt));
            _body.Pivot.localPosition = Vector3.up * _lift;
        }

        void Animate(float dt)
        {
            var brain = Enemy.Brain;
            bool entered = brain.State != _shown || brain.StateTime < _shownTime;
            // Огр опускает кулаки: земля вздрагивает в тот же миг, когда в правилах прошёл удар.
            if (Def.Quake > 0f && !entered && brain.State == ZombieState.Attack && brain.AttackIndex >= 0)
            {
                float hits = Def.Attacks[brain.AttackIndex].Contact;
                if (_shownTime < hits && brain.StateTime >= hits) Cry?.Invoke(this, "Slam");
            }
            var was = _shown;
            _shown = brain.State;
            _shownTime = brain.StateTime;
            if (entered)
            {
                if (brain.State == ZombieState.Attack) { _player.Play(_attacks[brain.AttackIndex], 0.12f); Cry?.Invoke(this, "Zombie_Attack"); }
                else if (brain.State == ZombieState.Hit) _player.Play(_hit, 0.06f);
                else if (brain.State == ZombieState.Asleep) _player.Play(_death, brain.StateTime > 1f ? 0.001f : 0.25f, 0f);
                else if (brain.State == ZombieState.Rise) { _player.Play(_death, 0.001f, 0f, _death.length); _collider.enabled = true; Cry?.Invoke(this, "Rise"); }
                else _player.Stop(was == ZombieState.Rise ? 0.35f : 0.18f);
                if (brain.State == ZombieState.Asleep) _collider.enabled = false;
            }
            // Время клипа — это время состояния: контакт в правилах и на экране один и тот же.
            // Встаёт тем же клипом, каким падал, только задом наперёд: сперва медленно, потом рывком.
            if (_player.Playing) _player.Time = brain.State == ZombieState.Rise ? _death.length * (1f - Mathf.SmoothStep(0f, 1f, brain.StateTime / Def.RiseLength)) : brain.StateTime;
            _low = _player.Playing && (brain.State == ZombieState.Rise || brain.State == ZombieState.Asleep) ? Mathf.Clamp01(_player.Time / (_death.length * 0.7f)) : Mathf.MoveTowards(_low, 0f, dt * 4f);

            float walk = Def.WalkSpeed, run = Def.RunSpeed;
            float k = Mathf.InverseLerp(Def.WalkPace, Def.RunPace, _speed), move = Mathf.Clamp01(_speed / (Def.WalkPace * 0.7f));
            float stride = Mathf.Lerp(walk * _walk.length, run * _run.length, k);
            _phase = Mathf.Repeat(_phase + _speed * dt / Mathf.Max(0.1f, stride), 1f);
            _player.Move(0, 1f - move, Time.time * 0.4f + Enemy.Id * 0.21f);
            _player.Move(1, move * (1f - k), _phase);
            _player.Move(2, move * k, _phase);
            if ((_soles ??= new Soles(_body)).Tick(dt, _phase, _speed, out var foot)) Stepped?.Invoke(this, foot);
            _player.Tick(dt);
        }

        bool Die(float dt)
        {
            if (_dead == 0f)
            {
                _agent.enabled = false;
                _collider.enabled = false;
                // Лежащий и недовставший не вскакивает, чтобы упасть: доигрывает с той же позы.
                _dead = _low > 0f && _player.Playing ? Mathf.Max(0.001f, _player.Time) : 0f;
                _lay = _dead > 0f;
                _player.Play(_death, _lay ? 0.001f : 0.08f, 1f, _dead);
                Cry?.Invoke(this, "Zombie_Death");
            }
            float was = _dead;
            _dead += dt;
            if (!_lay && Falling.Near(Transform.position))
            {
                // Рывок от удара — клипом, а дальше тело падает само: туда, куда его ударили, и на то, что под ним.
                _falling ??= Falling.Human(_body, Transform, _map, Mathf.Clamp(Def.Radius / 0.36f, 0.9f, 1.9f));
                if (_falling != null && !_falling.Active && was < 0.6f)
                {
                    _falling.Watch(dt);
                    if (_dead > 0.15f)
                    {
                        bool struck = Time.time - _blowAt < 0.6f;
                        _falling.Drop(Transform.forward * _speed, struck ? _blow : Transform.forward * 0.6f, Transform.position + Vector3.up * Def.Height * 0.74f, Enemy.Id);
                    }
                }
            }
            if (_falling != null && _falling.Active)
            {
                _falling.Tick(dt);
                if (_falling.Thud) Cry?.Invoke(this, "Body_Fall");
                float down = _dead - _death.length - CorpseTime;
                if (down > 0f) _body.Pivot.localPosition = Vector3.up * (_lift - down * 0.45f);
                return down > SinkTime;
            }
            // Тело легло на землю.
            float lands = _death.length * 0.7f;
            if (was < lands && _dead >= lands) Cry?.Invoke(this, "Body_Fall");
            _player.Tick(dt);
            float sink = _dead - _death.length - CorpseTime;
            if (sink > 0f) _body.Pivot.localPosition = Vector3.up * (_lift - sink * 0.45f);
            return sink > SinkTime;
        }
    }
}
