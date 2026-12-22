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
        public readonly Transform Transform;
        readonly CharacterBody _body;
        readonly ClipPlayer _player;
        readonly NavMeshAgent _agent;
        readonly CapsuleCollider _collider;
        readonly AnimationClip _walk, _run, _hit, _death;
        readonly AnimationClip[] _attacks;
        readonly GameMap _map;

        ZombieState _shown;
        float _shownTime, _phase, _speed, _plan, _dead, _stuck, _direct, _lift;
        bool _complete = true, _wasHeart;
        int _revision;
        Building _barrier;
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
            _collider.enabled = true;
            _agent.enabled = false;
            _shown = ZombieState.Approach;
            _shownTime = _speed = _dead = _stuck = _direct = _lift = 0f;
            _mark = Transform.position;
            _phase = e.Id * 0.37f % 1f;
            _plan = 0f;
            _complete = true;
            _barrier = null;
            _revision = -1;
            _player.Run(true);
            _player.Stop(0.01f);
        }

        public void Release() { Enemy = null; _agent.enabled = false; _player.Run(false); Transform.gameObject.SetActive(false); }
        /// <summary>Сам объект удаляется вместе с партией.</summary>
        public void Dispose() => _player.Dispose();
        public Vector3 Chest => Transform.position + Vector3.up * Def.Height * 0.62f;
        public Vector3 Head => Transform.position + Vector3.up * (Def.Height + 0.25f);
        public void Flash() => _body.Flash();

        /// <summary>true — тело доиграло смерть и его можно убрать.</summary>
        public bool Tick(float dt, GameSession s, NavWorld nav, out ZombieIntent intent)
        {
            intent = default;
            _body.Tick(dt);
            if (!Enemy.Alive) return Die(dt);

            var brain = Enemy.Brain;
            Enemy.Position = Transform.position.ToMap();
            Enemy.Elevation = Transform.position.y;
            Place(nav);
            Plan(dt, s, nav);
            intent = brain.Tick(dt, new ZombieSenses
            {
                Self = Enemy.Position, Hero = s.Hero.Position, Yaw = Enemy.Yaw, HeroAlive = s.Hero.Alive, Heart = s.Heart, PathComplete = _complete, Barrier = _barrier
            });
            Move(dt, s, nav, intent);
            Animate(dt);
            return false;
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

        void Plan(float dt, GameSession s, NavWorld nav)
        {
            var desired = Enemy.Brain.Desired == TargetKind.None ? s.Heart != null ? TargetKind.Heart : TargetKind.Hero : Enemy.Brain.Desired;
            bool heart = desired == TargetKind.Heart && s.Heart != null;
            _plan -= dt;
            if (_plan > 0f && heart == _wasHeart && _revision == nav.Revision && (_barrier == null || _barrier.IsAlive)) return;
            _wasHeart = heart;
            _revision = nav.Revision;
            _plan = heart ? 1.6f : 0.35f;
            var self = Enemy.Position;
            var target = heart ? s.Heart.Footprint.Closest(self) : s.Hero.Position;
            // Цель у сердца — точка у его края с нашей стороны, а не центр внутри модели.
            var outward = (self - target).Normalized;
            var goal = heart ? (target + outward * (Def.Radius + 0.12f)).ToWorld(s.Heart.Elevation) : target.ToWorld(s.Hero.Elevation);
            if (!_agent.enabled)
            {
                _complete = true;
                _barrier = null;
                _goal = goal;
                return;
            }
            _complete = nav.TryReach(Def, Transform.position, goal, 1.1f + Def.Radius, out _goal) && !Walled(s, _goal.ToMap(), target);
            _barrier = _complete ? null : (heart ? null : s.ShelterDoor(_map.Village)) ?? BarrierPicker.Pick(self, heart ? s.Heart.Position : target, s.Buildings);
            if (_barrier == null) return;
            var edge = _barrier.Footprint.Closest(self);
            var near = edge + (self - edge).Normalized * (Def.Radius + 0.12f);
            nav.Sample(Def, near.ToWorld(_barrier.Elevation), 2.5f, out _goal);
        }

        /// <summary>Между концом пути и целью стоит стена: до цели рукой подать, но удар через преграду не проходит.</summary>
        static bool Walled(GameSession s, Vec2 from, Vec2 to)
        {
            foreach (var b in s.Buildings)
                if (b.BlocksPath && b.Def.Type != BuildingType.Heart && b.Footprint.Raycast(from, to, out _)) return true;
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
            float pace = intent.Run ? Def.RunPace : Def.WalkPace;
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
            else _speed = intent.Move ? Walk(dt, s, pace) : 0f;
            WatchStuck(dt, intent.Move);

            float yaw = Enemy.Yaw;
            // В пути смотрит, куда идёт; рядом с целью — на саму цель.
            var course = _agent.enabled ? _agent.velocity : Vector3.zero;
            bool travelling = intent.Move && _speed > 0.25f && course.sqrMagnitude > 0.05f && Vector2.Distance(new Vector2(_goal.x, _goal.z), new Vector2(Transform.position.x, Transform.position.z)) > 2.2f;
            if (travelling) yaw = Angles.MoveTowards(yaw, course.ToMap().Yaw, 220f * dt);
            else if (intent.Turn) yaw = Angles.MoveTowards(yaw, intent.FaceYaw, 260f * dt);
            Enemy.Yaw = Mathf.Repeat(yaw, 360f);
            Transform.rotation = Quaternion.Euler(0f, Enemy.Yaw, 0f);
            // NavMesh приблизительный: ступни ставятся на настоящую поверхность под ними.
            float lift = Physics.Raycast(Transform.position + Vector3.up, Vector3.down, out var ground, 2f, Layers.SolidMask, QueryTriggerInteraction.Ignore) ? Mathf.Clamp(ground.point.y - Transform.position.y, -0.4f, 0.4f) : 0f;
            _lift = Mathf.Lerp(_lift, lift, 1f - Mathf.Exp(-12f * dt));
            _body.Pivot.localPosition = Vector3.up * _lift;
        }

        /// <summary>Пока сетки под ногами нет: идёт напрямую по рельефу, но никогда не входит в постройки, стволы и глубокую воду.</summary>
        float Walk(float dt, GameSession s, float pace)
        {
            var self = Transform.position.ToMap();
            var to = _goal.ToMap() - self;
            if (to.Length < 0.3f) return 0f;
            foreach (float side in new[] { 0f, 35f, -35f, 80f, -80f })
            {
                var next = self + Vec2.FromYaw(to.Yaw + side) * (pace * dt);
                if (!Free(s, next)) continue;
                Transform.position = next.ToWorld(_map.Elevation(next));
                return pace;
            }
            return 0f;
        }

        bool Free(GameSession s, Vec2 p)
        {
            if (!PlanningGrid.InBounds(p) || _map.WaterDepth(p) > MapData.WadeDepth) return false;
            foreach (var b in s.Buildings) if (b.BlocksPath && b.Footprint.Distance(p) < Def.Radius) return false;
            return !Physics.CheckSphere(p.ToWorld(_map.Elevation(p) + 1f), Def.Radius, 1 << Layers.Static | 1 << Layers.Nature, QueryTriggerInteraction.Ignore);
        }

        void Animate(float dt)
        {
            var brain = Enemy.Brain;
            bool entered = brain.State != _shown || brain.StateTime < _shownTime;
            _shown = brain.State;
            _shownTime = brain.StateTime;
            if (entered)
            {
                if (brain.State == ZombieState.Attack) _player.Play(_attacks[brain.AttackIndex], 0.12f);
                else if (brain.State == ZombieState.Hit) _player.Play(_hit, 0.06f);
                else _player.Stop(0.18f);
            }
            // Время клипа — это время состояния: контакт в правилах и на экране один и тот же.
            if (_player.Playing) _player.Time = brain.StateTime;

            float walk = Def.WalkSpeed, run = Def.RunSpeed;
            float k = Mathf.InverseLerp(Def.WalkPace, Def.RunPace, _speed), move = Mathf.Clamp01(_speed / (Def.WalkPace * 0.7f));
            float stride = Mathf.Lerp(walk * _walk.length, run * _run.length, k);
            _phase = Mathf.Repeat(_phase + _speed * dt / Mathf.Max(0.1f, stride), 1f);
            _player.Move(0, 1f - move, Time.time * 0.4f + Enemy.Id * 0.21f);
            _player.Move(1, move * (1f - k), _phase);
            _player.Move(2, move * k, _phase);
            _player.Tick(dt);
        }

        bool Die(float dt)
        {
            if (_dead == 0f)
            {
                _agent.enabled = false;
                _collider.enabled = false;
                _player.Play(_death, 0.1f);
            }
            _dead += dt;
            _player.Tick(dt);
            float sink = _dead - _death.length - CorpseTime;
            if (sink > 0f) _body.Pivot.localPosition = Vector3.up * (_lift - sink * 0.45f);
            return sink > SinkTime;
        }
    }
}
