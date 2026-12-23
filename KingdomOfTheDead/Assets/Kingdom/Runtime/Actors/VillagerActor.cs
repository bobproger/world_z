using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Kotd.Game
{
    /// <summary>
    /// Житель на сцене. Решения принимает мозг из ядра, а здесь тело идёт и работает: у сердца — по NavMesh, дальше — по тропе,
    /// в дверях — по прямой. Время рабочих клипов задаёт ядро, поэтому топор на экране и в правилах бьёт в один миг.
    /// </summary>
    public sealed class VillagerActor
    {
        public const float Height = 1.75f;
        /// <summary>Предметы из общего файла: в руках, на руке и перед грудью.</summary>
        public static readonly string[] Gear = { "Tool_Axe", "Tool_Hammer", "Tool_Hoe", "Tool_Blade", "Tool_Shield", "Tool_Bucket", "Load_Wood", "Load_Food", "Load_Water" };
        public static string BodyName(VillagerDef def) => $"Villager_{def.Id:00}";

        /// <summary>Где в клипах героя меч доходит до цели, с.</summary>
        static readonly float[] Cuts = { 0.2585f, 0.5585f };

        public readonly Villager Villager;
        public readonly Transform Transform;
        readonly CharacterBody _body;
        readonly ClipPlayer _player;
        readonly NavMeshAgent _agent;
        readonly GameMap _map;
        readonly Journey _way;
        readonly Transform _left, _right;
        readonly Dictionary<string, Renderer> _gear = new Dictionary<string, Renderer>();
        /// <summary>Поворот предмета относительно тела в позе покоя: ровно и лицом вперёд.</summary>
        readonly Dictionary<string, Quaternion> _level = new Dictionary<string, Quaternion>();
        readonly AnimationClip _chop, _hammer, _dig, _draw, _take, _put, _carry, _fall, _sit, _hit;
        readonly AnimationClip[] _cuts;
        readonly float[] _gait = new float[4];

        VillagerAct _act;
        AnimationClip _pose;
        float _beat, _speed, _phase, _plan, _stuck, _direct, _lift, _hitTime, _poseTime;
        int _revision = -1, _cut;
        bool _blocked, _arrived, _shown = true;
        Vec2 _goalFor;
        Vector3 _goal, _set, _mark;

        /// <summary>Идёт, а не стоит: перед ним открывают створку.</summary>
        public bool Moving { get; private set; }
        /// <summary>Собирается идти: если при этом стоит на месте, значит, застрял.</summary>
        public bool Wants { get; private set; }
        /// <summary>Что делает руками и насколько далеко зашло движение, 0…1.</summary>
        public VillagerAct Act => _act;
        public float Beat => _beat;
        public Vector3 Chest => Transform.position + Vector3.up * 1.1f;
        public float Speed => _speed;

        public VillagerActor(CharacterEntry entry, Villager v, GameMap map, GameSession session, Transform parent)
        {
            Villager = v;
            _map = map;
            _way = new Journey(map, session.Buildings);
            var g = parent.Child(v.Name);
            g.layer = Layers.Creatures;
            Transform = g.transform;
            // Как у зомби: агент на включённом объекте сразу искал бы сетку под собой.
            g.SetActive(false);
            _agent = g.AddComponent<NavMeshAgent>();
            _agent.enabled = false;
            _agent.radius = Villager.Radius;
            _agent.height = Height;
            _agent.updateRotation = false;
            _agent.acceleration = 12f;
            _agent.angularSpeed = 0f;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            _agent.avoidancePriority = 40 + v.Def.Id;
            g.SetActive(true);

            _body = new CharacterBody(entry, Transform);
            string mine = BodyName(v.Def);
            for (int i = _body.Renderers.Count - 1; i >= 0; i--)
            {
                var r = _body.Renderers[i];
                if (r.name == mine) continue;
                if (System.Array.IndexOf(Gear, r.name) >= 0)
                {
                    _gear[r.name] = r;
                    _level[r.name] = Quaternion.Inverse(Transform.rotation) * r.transform.rotation;
                    r.enabled = false;
                    continue;
                }
                // Остальные одиннадцать тел этому человеку не нужны.
                r.enabled = false;
                _body.Renderers.RemoveAt(i);
                Object.Destroy(r.gameObject);
            }
            _left = _body.Bone("Left_Hand");
            _right = _body.Bone("Right_Hand");
            _chop = entry.Clip("Chop"); _hammer = entry.Clip("Hammer"); _dig = entry.Clip("Dig"); _draw = entry.Clip("Draw");
            _take = entry.Clip("Take"); _put = entry.Clip("Put"); _carry = entry.Clip("Carry"); _fall = entry.Clip("Fall"); _sit = entry.Clip("Sit");
            _hit = entry.Clip("Shield_Hit_Front");
            _cuts = new[] { entry.Clip("Attack_01"), entry.Clip("Attack_02") };
            _player = new ClipPlayer(_body.Animator, new[] { entry.Clip("Idle_relaxed"), entry.Clip("Walk"), entry.Clip("Jog"), entry.Clip("Sprint") },
                new[] { _chop, _hammer, _dig, _draw, _take, _put, _fall, _sit, _hit, _cuts[0], _cuts[1] }, new[] { _carry }, ClipPlayer.UpperBody(_body.Animator.transform, _body.Bone("Spine")));

            Transform.SetPositionAndRotation(v.Position.ToWorld(Floor()), Quaternion.Euler(0f, v.Yaw, 0f));
            _mark = Transform.position;
            _phase = v.Def.Id * 0.29f % 1f;
            _poseTime = v.Def.Id * 0.7f;
        }

        /// <summary>Высота из сохранения может быть от прежней версии карты: под землю тело не ставится.</summary>
        float Floor()
        {
            var v = Villager;
            float ground = _map.Elevation(v.Position);
            return v.Elevation > ground - 0.1f && v.Elevation < ground + 4f ? v.Elevation : ground;
        }

        /// <summary>Сам объект удаляется вместе с партией.</summary>
        public void Dispose() => _player.Dispose();
        public void Remove() { Dispose(); Object.Destroy(Transform.gameObject); }

        // ---------------------------------------------------------------- шаг

        public VillagerIntent Tick(float dt, GameSession s, NavWorld nav)
        {
            var v = Villager;
            _body.Tick(dt);
            var intent = default(VillagerIntent);
            if (v.Stage != VillagerStage.Hidden)
            {
                intent = v.Brain.Tick(dt, s, new VillagerSenses { Blocked = _blocked, Arrived = _arrived });
                _blocked = _arrived = false;
                var before = Transform.position.ToMap();
                if (intent.Move) Go(dt, s, nav, intent);
                else Stand(dt, nav);
                Ground(dt);
                var now = Transform.position.ToMap();
                Watch(dt, intent.Move && !intent.Straight);
                v.Position = now;
                v.Elevation = Transform.position.y + _lift;

                float moved = Vec2.Distance(before, now) / dt;
                Wants = intent.Move;
                Moving = intent.Move && moved > 0.15f;
                _speed = Mathf.MoveTowards(_speed, Moving ? Mathf.Min(moved, Villager.RunPace) : 0f, 9f * dt);
                if (Moving) v.Yaw = Angles.MoveTowards(v.Yaw, (now - before).Yaw, 420f * dt);
                else if (intent.Turn) v.Yaw = Angles.MoveTowards(v.Yaw, intent.FaceYaw, 360f * dt);
                v.Yaw = Mathf.Repeat(v.Yaw, 360f);
                Transform.rotation = Quaternion.Euler(0f, v.Yaw, 0f);
            }
            if (!_shown) return intent;
            Animate(dt, intent);
            Hold(intent);
            return intent;
        }

        void Go(float dt, GameSession s, NavWorld nav, in VillagerIntent intent)
        {
            float pace = intent.Run ? Villager.RunPace : Villager.WalkPace;
            var self = Transform.position.ToMap();
            if (intent.Straight)
            {
                _agent.enabled = false;
                var to = intent.Destination - self;
                float step = pace * dt;
                Put(to.Length <= step ? intent.Destination : self + to * (step / to.Length));
                return;
            }
            if (s.Heart == null) { Stand(dt, nav); return; }
            if (!_way.Choose(self, intent.Destination, s.Heart.Position)) { _blocked = _way.Trail.Failed; Stand(dt, nav); return; }
            if (_way.ByTrail)
            {
                _agent.enabled = false;
                Put(_way.Trail.Walk(self, pace * dt));
                _arrived = _way.Arrived;
                return;
            }
            ByMesh(dt, s, nav, intent, pace);
        }

        void ByMesh(float dt, GameSession s, NavWorld nav, in VillagerIntent intent, float pace)
        {
            bool last = Vec2.Distance(_way.Target, intent.Destination) < 0.1f;
            Mount(nav);
            if (!_agent.enabled)
            {
                Footing.Step(_map, s, Transform, _way.Target, pace * dt, Villager.Radius, true, 0.05f);
                _arrived = last && Close(_way.Target.ToWorld(0f), intent.Slack);
                return;
            }
            _plan -= dt;
            if (_plan <= 0f || _revision != nav.Revision || Vec2.Distance(_goalFor, _way.Target) > 0.3f)
            {
                _plan = 1.4f;
                _revision = nav.Revision;
                _goalFor = _way.Target;
                var goal = _way.Target.ToWorld(Mathf.Max(_map.Elevation(_way.Target), last && s.Heart != null && Vec2.Distance(_way.Target, s.Heart.Position) < 4f ? s.Heart.Elevation : float.MinValue));
                if (!nav.TryReach(Transform.position, goal, last ? Mathf.Max(0.3f, intent.Slack) : 2f, out _goal)) { _blocked = true; Stand(dt, nav); return; }
            }
            if ((_goal - _set).sqrMagnitude > 0.01f) { _set = _goal; _agent.SetDestination(_goal); }
            _agent.isStopped = false;
            _agent.speed = pace;
            _arrived = last && Close(_goal, intent.Slack);
        }

        /// <summary>Дошёл: стоит на месте или уже полсекунды не может подойти ближе, а дело отсюда достаёт.</summary>
        bool Close(Vector3 goal, float slack)
        {
            var rest = goal - Transform.position;
            float far = rest.x * rest.x + rest.z * rest.z;
            return far < 0.02f || _stuck > 0.5f && far < slack * slack;
        }

        void Stand(float dt, NavWorld nav)
        {
            if (!_agent.enabled || !_agent.isOnNavMesh) return;
            _agent.isStopped = true;
            _agent.velocity = Vector3.MoveTowards(_agent.velocity, Vector3.zero, 14f * dt);
        }

        /// <summary>Встаёт на NavMesh, когда он готов под ногами.</summary>
        void Mount(NavWorld nav)
        {
            if (_agent.enabled && !_agent.isOnNavMesh) _agent.enabled = false;
            if (_direct > 0f) { _agent.enabled = false; return; }
            if (_agent.enabled || !nav.PeopleReady || !nav.Sample(Transform.position + Vector3.up * _lift, 0.7f, out var at)) return;
            Transform.position = at;
            _agent.agentTypeID = nav.PeopleType;
            _agent.enabled = true;
            _agent.velocity = Vector3.zero;
            _set = Vector3.one * 99999f;
            _plan = 0f;
        }

        void Put(Vec2 p) => Transform.position = new Vector3(p.X, Transform.position.y, p.Z);

        /// <summary>Ступни на настоящей поверхности: полу дома, крыльце, фундаменте, земле.</summary>
        void Ground(float dt)
        {
            var at = Transform.position;
            bool found = Footing.Under(at, 1f, 1.2f, out float y);
            if (_agent.enabled)
            {
                _lift = Mathf.Lerp(_lift, found ? Mathf.Clamp(y - at.y, -0.4f, 0.4f) : 0f, 1f - Mathf.Exp(-12f * dt));
                _body.Pivot.localPosition = Vector3.up * _lift;
                return;
            }
            if (!found) y = _map.Elevation(at.ToMap());
            at.y = Mathf.Lerp(at.y + _lift, y, 1f - Mathf.Exp(-14f * dt));
            _lift = 0f;
            Transform.position = at;
            _body.Pivot.localPosition = Vector3.zero;
        }

        /// <summary>Должен идти, но стоит: сперва несколько секунд обходит напрямую, а если не вышло, говорит мозгу, что прохода нет.</summary>
        void Watch(float dt, bool wants)
        {
            _direct = Mathf.Max(0f, _direct - dt);
            if (!wants || _arrived || (Transform.position - _mark).sqrMagnitude > 0.2f) { _mark = Transform.position; _stuck = 0f; return; }
            _stuck += dt;
            if (_stuck > 3f && _stuck - dt <= 3f) _direct = 2f;
            if (_stuck < 7f) return;
            _stuck = 0f;
            _blocked = true;
        }

        // ---------------------------------------------------------------- движения

        AnimationClip ClipOf(VillagerAct act)
        {
            switch (act)
            {
                case VillagerAct.Chop: return _chop;
                case VillagerAct.Hammer: return _hammer;
                case VillagerAct.Dig: return _dig;
                case VillagerAct.Draw: return _draw;
                case VillagerAct.Take: return _take;
                case VillagerAct.Put: return _put;
                default: return null;
            }
        }

        public void Flinch() { _body.Flash(); if (Villager.Job == Job.Guard && !Villager.Wounded) _hitTime = 0.45f; }

        void Animate(float dt, in VillagerIntent intent)
        {
            var v = Villager;
            _hitTime -= dt;
            var work = ClipOf(intent.Act);
            if (intent.Act == VillagerAct.Down)
            {
                // Падает один раз, дальше сидит до утра.
                bool down = _pose == _fall && _player.Time > _fall.length - 0.05f || _pose == _sit;
                Pose(down ? _sit : _fall, down ? 0.35f : 0.12f, dt);
            }
            else if (v.Stage == VillagerStage.Hidden || v.Inside != null && !Moving && !intent.Move) Pose(_sit, 0.5f, dt);
            else if (intent.Act == VillagerAct.Strike)
            {
                if (_act != VillagerAct.Strike || intent.Beat < _beat) { _cut = 1 - _cut; _player.Play(_cuts[_cut], 0.12f, 0f); _pose = null; }
                _player.Time = Cuts[_cut] + (intent.Beat - 0.5f) * intent.BeatTime;
            }
            else if (_hitTime > 0f)
            {
                if (_pose != _hit) { _pose = _hit; _player.Play(_hit, 0.06f, 1.4f); }
            }
            else if (work != null)
            {
                if (_act != intent.Act || _pose != null) _player.Play(work, 0.18f, 0f);
                _pose = null;
                _player.Time = intent.Beat * work.length;
            }
            else if (_player.Playing) { _player.Stop(0.22f); _pose = null; }
            _act = intent.Act;
            _beat = intent.Beat;

            bool arms = !v.Carried.IsEmpty && v.Carried.Item != ItemId.Water && !_player.Playing;
            if (arms) _player.PlayUpper(_carry, 0.2f, 0f, 0.5f); else _player.StopUpper(0.2f);

            HeroMotion.Blend(_speed, _gait, out float cycles);
            _phase = Mathf.Repeat(_phase + cycles * dt, 1f);
            _player.Move(0, _gait[0], Time.time * 0.3f + v.Def.Id * 0.17f);
            for (int i = 1; i < 4; i++) _player.Move(i, _gait[i], _phase);
            _player.Tick(dt);
        }

        /// <summary>Поза, которая держится, пока не сменится: клип крутится по кругу.</summary>
        void Pose(AnimationClip clip, float fade, float dt)
        {
            if (_pose != clip) { _pose = clip; _player.Play(clip, fade, clip == _fall ? 1f : 0f); }
            if (clip == _fall) return;
            _poseTime = Mathf.Repeat(_poseTime + dt, clip.length);
            _player.Time = _poseTime;
        }

        // ---------------------------------------------------------------- предметы

        void Hold(in VillagerIntent intent)
        {
            var v = Villager;
            bool idle = v.Settled && v.Inside == null && !v.Wounded, dig = intent.Act == VillagerAct.Dig;
            // Урожай лежит у грядки, пока фермер копает, а не у него в руках.
            bool load = !v.Carried.IsEmpty && !v.Wounded && !dig;
            var item = load ? v.Carried.Item : ItemId.None;
            Wear("Load_Wood", load && item != ItemId.Water && item != ItemId.Food);
            Wear("Load_Food", item == ItemId.Food);
            Wear("Load_Water", item == ItemId.Water);
            bool free = idle && !load && intent.Act != VillagerAct.Take;
            Wear("Tool_Axe", free && v.Job == Job.Woodcutter);
            Wear("Tool_Hammer", free && v.Job == Job.Builder);
            Wear("Tool_Hoe", free && v.Job == Job.Farmer);
            Wear("Tool_Bucket", free && v.Job == Job.WaterCarrier);
            Wear("Tool_Blade", free && v.Job == Job.Guard);
            Wear("Tool_Shield", free && v.Job == Job.Guard);
        }

        void Wear(string name, bool on) { var r = _gear[name]; bool show = on && _shown; if (r.enabled != show) r.enabled = show; }

        /// <summary>После анимации: ноша лежит между ладонями и не наклоняется вместе с грудью, ведро висит отвесно.</summary>
        public void Show()
        {
            if (!_shown) return;
            foreach (var kv in _gear)
            {
                if (!kv.Value.enabled) continue;
                var t = kv.Value.transform;
                if (kv.Key == "Load_Wood" || kv.Key == "Load_Food")
                    t.SetPositionAndRotation((_left.position + _right.position) * 0.5f + Transform.forward * 0.03f + Vector3.up * 0.048f, Transform.rotation * _level[kv.Key]);
                else if (kv.Key == "Load_Water" || kv.Key == "Tool_Bucket") t.rotation = Transform.rotation * _level[kv.Key];
            }
        }

        /// <summary>Вдали тело не рисуется и не считает анимацию, но ходить и работать продолжает.</summary>
        public void Detail(float distance, LodProfile profile)
        {
            bool on = distance < profile.BuildingFar * 0.6f;
            if (on != _shown)
            {
                _shown = on;
                foreach (var r in _body.Renderers) if (!_gear.ContainsKey(r.name)) r.enabled = on; else if (!on) r.enabled = false;
                _player.Run(on);
            }
            var shadows = distance < profile.ShadowDistance ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var r in _body.Renderers) if (r.shadowCastingMode != shadows) r.shadowCastingMode = shadows;
        }
    }
}
