using Kotd.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Kotd.Game
{
    /// <summary>
    /// Дорога того, кто идёт сам: у сердца — по NavMesh, дальше — по тропе, в дверях и в стойле — по прямой.
    /// Куда идти, решает мозг из ядра, как это выглядит — тело. Общая для жителей и коня.
    /// </summary>
    public sealed class Walker
    {
        /// <summary>Нет сердца — нет и навигации поселения: вся дорога идёт по тропе.</summary>
        static readonly Vec2 Nowhere = new Vec2(-9999f, 0f);

        readonly Transform _body;
        readonly NavMeshAgent _agent;
        readonly GameMap _map;
        readonly Journey _way;
        readonly float _radius;
        readonly int _areas;
        float _plan, _stuck, _direct;
        int _revision = -1;
        bool _blocked, _arrived;
        Vec2 _goalFor;
        Vector3 _goal, _set, _mark;

        /// <summary>Насколько настоящая поверхность выше сетки под ногами: на столько поднимают видимое тело.</summary>
        public float Lift { get; private set; }

        /// <summary>Объект обязан быть выключен: агент на включённом сразу искал бы сетку под собой и писал предупреждения.</summary>
        public Walker(GameObject body, GameMap map, GameSession session, float radius, float height, int priority, int areas)
        {
            _body = body.transform;
            _map = map;
            _radius = radius;
            _areas = areas;
            _way = new Journey(map, session.Buildings, radius);
            _agent = body.AddComponent<NavMeshAgent>();
            _agent.enabled = false;
            _agent.radius = radius;
            _agent.height = height;
            _agent.updateRotation = false;
            _agent.acceleration = 12f;
            _agent.angularSpeed = 0f;
            _agent.areaMask = areas;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            _agent.avoidancePriority = priority;
        }

        /// <summary>Тело поставили на новое место: дорога начинается заново.</summary>
        public void Place()
        {
            _agent.enabled = false;
            _way.Trail.Stop();
            _mark = _body.position;
            _blocked = _arrived = false;
            _stuck = _direct = Lift = 0f;
        }

        /// <summary>Чем кончился прошлый шаг: до цели не дойти или ближе уже не подойти. Забирается один раз.</summary>
        public void Take(out bool blocked, out bool arrived)
        {
            blocked = _blocked;
            arrived = _arrived;
            _blocked = _arrived = false;
        }

        /// <summary>Шаг к цели. slack — расстояние, которое ещё годится, если ближе не подпускают.</summary>
        public void Go(float dt, GameSession s, NavWorld nav, Vec2 destination, float slack, float pace, bool straight)
        {
            var self = _body.position.ToMap();
            if (straight)
            {
                _agent.enabled = false;
                var to = destination - self;
                float step = pace * dt;
                Put(to.Length <= step ? destination : self + to * (step / to.Length));
                return;
            }
            if (!_way.Choose(self, destination, s.Heart != null ? s.Heart.Position : Nowhere)) { _blocked = _way.Trail.Failed; Stand(dt); return; }
            if (_way.ByTrail)
            {
                _agent.enabled = false;
                Put(_way.Trail.Walk(self, pace * dt));
                _arrived = _way.Arrived;
                return;
            }
            ByMesh(dt, s, nav, destination, slack, pace);
        }

        void ByMesh(float dt, GameSession s, NavWorld nav, Vec2 destination, float slack, float pace)
        {
            bool last = Vec2.Distance(_way.Target, destination) < 0.1f;
            Mount(nav);
            if (!_agent.enabled)
            {
                Footing.Step(_map, s, _body, _way.Target, pace * dt, _radius, true, 0.05f);
                _arrived = last && Close(_way.Target.ToWorld(0f), slack);
                return;
            }
            _plan -= dt;
            if (_plan <= 0f || _revision != nav.Revision || Vec2.Distance(_goalFor, _way.Target) > 0.3f)
            {
                _plan = 1.4f;
                _revision = nav.Revision;
                _goalFor = _way.Target;
                var goal = _way.Target.ToWorld(Mathf.Max(_map.Elevation(_way.Target), last && s.Heart != null && Vec2.Distance(_way.Target, s.Heart.Position) < 4f ? s.Heart.Elevation : float.MinValue));
                if (!nav.TryReach(_areas, _body.position, goal, last ? Mathf.Max(0.3f, slack) : 2f, out _goal)) { _blocked = true; Stand(dt); return; }
            }
            if ((_goal - _set).sqrMagnitude > 0.01f) { _set = _goal; _agent.SetDestination(_goal); }
            _agent.isStopped = false;
            _agent.speed = pace;
            _arrived = last && Close(_goal, slack);
        }

        /// <summary>Дошёл: стоит на месте или уже полсекунды не может подойти ближе, а дело отсюда достаёт.</summary>
        bool Close(Vector3 goal, float slack)
        {
            var rest = goal - _body.position;
            float far = rest.x * rest.x + rest.z * rest.z;
            return far < 0.02f || _stuck > 0.5f && far < slack * slack;
        }

        public void Stand(float dt)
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
            if (_agent.enabled || !nav.PeopleReady || !nav.Sample(_areas, _body.position + Vector3.up * Lift, 0.7f, out var at)) return;
            _body.position = at;
            _agent.agentTypeID = nav.PeopleType;
            _agent.enabled = true;
            _agent.velocity = Vector3.zero;
            _set = Vector3.one * 99999f;
            _plan = 0f;
        }

        void Put(Vec2 p) => _body.position = new Vector3(p.X, _body.position.y, p.Z);

        /// <summary>Ступни на настоящей поверхности: полу дома, крыльце, фундаменте, земле.</summary>
        public void Ground(float dt)
        {
            var at = _body.position;
            bool found = Footing.Under(at, 1f, 1.2f, out float y);
            if (_agent.enabled) { Lift = Mathf.Lerp(Lift, found ? Mathf.Clamp(y - at.y, -0.4f, 0.4f) : 0f, 1f - Mathf.Exp(-12f * dt)); return; }
            if (!found) y = _map.Elevation(at.ToMap());
            at.y = Mathf.Lerp(at.y + Lift, y, 1f - Mathf.Exp(-14f * dt));
            Lift = 0f;
            _body.position = at;
        }

        /// <summary>Должен идти, но стоит: сперва несколько секунд обходит напрямую, а если не вышло, говорит мозгу, что прохода нет.</summary>
        public void Watch(float dt, bool wants)
        {
            _direct = Mathf.Max(0f, _direct - dt);
            if (!wants || _arrived || (_body.position - _mark).sqrMagnitude > 0.2f) { _mark = _body.position; _stuck = 0f; return; }
            _stuck += dt;
            if (_stuck > 3f && _stuck - dt <= 3f) _direct = 2f;
            if (_stuck < 7f) return;
            _stuck = 0f;
            _blocked = true;
        }
    }
}
