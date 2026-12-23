using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete, PathPartial, PathInvalid }
    public enum NavMeshBuildSourceShape { Mesh, Terrain, Box, Sphere, Capsule, ModifierBox }
    public enum ObstacleAvoidanceType { NoObstacleAvoidance, LowQualityObstacleAvoidance, MedQualityObstacleAvoidance, GoodQualityObstacleAvoidance, HighQualityObstacleAvoidance }

    public struct NavMeshBuildSettings
    {
        public int agentTypeID { get; internal set; }
        public float agentRadius { get; set; }
        public float agentHeight { get; set; }
        public float agentSlope { get; set; }
        public float agentClimb { get; set; }
        public float minRegionArea { get; set; }
        public bool overrideVoxelSize { get; set; }
        public float voxelSize { get; set; }
        public bool overrideTileSize { get; set; }
        public int tileSize { get; set; }
    }
    public struct NavMeshBuildSource
    {
        public NavMeshBuildSourceShape shape { get; set; }
        public Object sourceObject { get; set; }
        public Matrix4x4 transform { get; set; }
        public Vector3 size { get; set; }
        public int area { get; set; }
    }
    public struct NavMeshQueryFilter { public int agentTypeID { get; set; } public int areaMask { get; set; } }
    public struct NavMeshHit { public Vector3 position { get; internal set; } public float distance { get; internal set; } public bool hit { get; internal set; } }
    public sealed class NavMeshPath { public NavMeshPathStatus status { get; internal set; } = NavMeshPathStatus.PathInvalid; }
    public enum OffMeshLinkType { LinkTypeManual, LinkTypeDropDown, LinkTypeJumpAcross }
    public struct OffMeshLinkData { public bool valid { get; internal set; } public bool activated { get; internal set; } public OffMeshLinkType linkType { get; internal set; } public Vector3 startPos { get; internal set; } public Vector3 endPos { get; internal set; } }
    public struct NavMeshLinkData
    {
        public Vector3 startPosition { get; set; }
        public Vector3 endPosition { get; set; }
        public float costModifier { get; set; }
        public bool bidirectional { get; set; }
        public float width { get; set; }
        public int area { get; set; }
        public int agentTypeID { get; set; }
    }
    public struct NavMeshLinkInstance { internal int Id; }

    public struct NavMeshDataInstance { internal NavMeshData Data; public void Remove() { if (Data is not null) NavMesh.Live.Remove(Data); } }

    public sealed class NavMeshData : Object
    {
        internal readonly int Agent;
        internal Grid Grid, Pending;
        internal float Radius, PendingRadius;
        internal AsyncOperation Job;
        public NavMeshData(int agentTypeID) { Agent = agentTypeID; }
    }

    /// <summary>Проходимость по клеткам вместо многоугольников Unity: для проверки решений зомби этого достаточно.</summary>
    sealed class Grid
    {
        public const float Cell = 0.4f;
        static readonly Dictionary<long, float[]> Heights = new Dictionary<long, float[]>();
        public readonly int X0, Z0, W, H;
        public readonly float[] Y;
        public readonly bool[] Free;
        /// <summary>Область клетки: 0 — обычная, остальные доступны только тем, у кого она есть в маске.</summary>
        public readonly byte[] Area;
        public readonly float Climb;
        readonly Dictionary<int, int[]> _zones = new Dictionary<int, int[]>();
        /// <summary>Перелазы: из клетки — куда, по какой цене и по какой ссылке.</summary>
        public readonly Dictionary<int, List<(int to, float cost, int area, NavMeshLinkData link)>> Jumps = new Dictionary<int, List<(int, float, int, NavMeshLinkData)>>();

        /// <summary>Как Detour: конец ссылки цепляется за сетку не дальше радиуса агента, иначе ссылка не работает.</summary>
        public void Relink(int agent, float radius)
        {
            Jumps.Clear();
            _zones.Clear();
            foreach (var l in NavMesh.Links.Values)
            {
                if (l.agentTypeID != agent) continue;
                int a = Nearest(l.startPosition, radius, -1), b = Nearest(l.endPosition, radius, -1);
                if (a < 0 || b < 0 || a == b) continue;
                float cost = MathF.Max(0f, l.costModifier) * (l.endPosition - l.startPosition).magnitude;
                void Add(int i, int j, NavMeshLinkData d) { if (!Jumps.TryGetValue(i, out var list)) Jumps[i] = list = new List<(int, float, int, NavMeshLinkData)>(); list.Add((j, cost, l.area, d)); }
                Add(a, b, l);
                if (l.bidirectional) { var back = l; back.startPosition = l.endPosition; back.endPosition = l.startPosition; Add(b, a, back); }
            }
        }
        /// <summary>По этой ссылке можно тем, у кого в маске есть её область.</summary>
        IEnumerable<(int to, float cost, NavMeshLinkData link)> Over(int i, int mask)
        {
            if (!Jumps.TryGetValue(i, out var list)) yield break;
            foreach (var (to, cost, area, link) in list) if ((mask & 1 << area) != 0 && Open(to, mask)) yield return (to, cost, link);
        }

        public Vector3 At(int i) => new Vector3((X0 + i % W + 0.5f) * Cell, Y[i], (Z0 + i / W + 0.5f) * Cell);
        public int Index(Vector3 p) { int x = Mathf.FloorToInt(p.x / Cell) - X0, z = Mathf.FloorToInt(p.z / Cell) - Z0; return x < 0 || z < 0 || x >= W || z >= H ? -1 : z * W + x; }

        /// <summary>Рельеф между сборками не меняется, поэтому его высоты считаются один раз.</summary>
        static float Land(int x, int z, List<Mesh> land)
        {
            const int size = 32;
            int cx = x >> 5, cz = z >> 5;
            long key = (long)cx << 32 | (uint)cz;
            if (!Heights.TryGetValue(key, out var block))
            {
                Heights[key] = block = new float[size * size];
                Array.Fill(block, float.NaN);
            }
            int at = (z & 31) * size + (x & 31);
            if (!float.IsNaN(block[at])) return block[at];
            var o = new Vector3((x + 0.5f) * Cell, 500f, (z + 0.5f) * Cell);
            float best = float.NegativeInfinity;
            foreach (var m in land)
                if (o.x >= m.bounds.min.x && o.x <= m.bounds.max.x && o.z >= m.bounds.min.z && o.z <= m.bounds.max.z && m.Shape.Ray(o, Vector3.down, 1000f, out float t, out _)) best = MathF.Max(best, 500f - t);
            return block[at] = best;
        }

        public Grid(NavMeshBuildSettings s, List<NavMeshBuildSource> sources, Bounds area)
        {
            X0 = Mathf.CeilToInt(area.min.x / Cell); Z0 = Mathf.CeilToInt(area.min.z / Cell);
            W = Mathf.FloorToInt(area.max.x / Cell) - X0; H = Mathf.FloorToInt(area.max.z / Cell) - Z0;
            Y = new float[W * H]; Free = new bool[W * H]; Area = new byte[W * H];
            Climb = s.agentClimb;
            var land = new List<Mesh>();
            foreach (var q in sources)
            {
                if (q.shape == NavMeshBuildSourceShape.Mesh && q.sourceObject == null) throw new ArgumentException("NavMeshBuildSource без сетки");
                if (q.shape == NavMeshBuildSourceShape.Mesh && !((Mesh)q.sourceObject).isReadable) Debug.LogWarning($"RuntimeNavMeshBuilder: Source mesh {q.sourceObject.name} does not allow read access");
                if (q.shape == NavMeshBuildSourceShape.Mesh && q.transform.m03 == 0f && q.transform.m23 == 0f && q.transform.m00 == 1f) land.Add((Mesh)q.sourceObject);
            }
            for (int i = 0; i < Y.Length; i++) { Y[i] = Land(X0 + i % W, Z0 + i / W, land); Free[i] = !float.IsInfinity(Y[i]); }

            void Over(Bounds b, float grow, Action<int, Vector3> visit)
            {
                int x1 = Mathf.Max(0, Mathf.FloorToInt((b.min.x - grow) / Cell) - X0), x2 = Mathf.Min(W - 1, Mathf.CeilToInt((b.max.x + grow) / Cell) - X0);
                int z1 = Mathf.Max(0, Mathf.FloorToInt((b.min.z - grow) / Cell) - Z0), z2 = Mathf.Min(H - 1, Mathf.CeilToInt((b.max.z + grow) / Cell) - Z0);
                for (int z = z1; z <= z2; z++) for (int x = x1; x <= x2; x++) { int i = z * W + x; visit(i, At(i)); }
            }

            // Сначала опоры: полы домов и фундаменты, потом преграды.
            foreach (var q in sources)
            {
                if (q.shape == NavMeshBuildSourceShape.Mesh && !land.Contains((Mesh)q.sourceObject))
                {
                    var m = (Mesh)q.sourceObject;
                    var back = q.transform.inverse;
                    var down = back.MultiplyVector(Vector3.down);
                    Over(Physics.Transform(q.transform, m.bounds), 0f, (i, p) => { if (m.Shape.Ray(back.MultiplyPoint3x4(p + Vector3.up * 1.2f), down, 1.3f, out float t, out _)) Y[i] = MathF.Max(Y[i], p.y + 1.2f - t); });
                }
                if (q.shape == NavMeshBuildSourceShape.Box && q.area == 0)
                    Over(Physics.Transform(q.transform, new Bounds(Vector3.zero, q.size)), 0f, (i, p) => { if (Flat(q, p) <= 0f) Y[i] = MathF.Max(Y[i], q.transform.m13 + q.size.y * 0.5f); });
            }
            foreach (var q in sources)
            {
                if (q.shape == NavMeshBuildSourceShape.Mesh && !land.Contains((Mesh)q.sourceObject))
                {
                    var m = (Mesh)q.sourceObject;
                    var back = q.transform.inverse;
                    float k = 1f / new Vector3(q.transform.m00, q.transform.m10, q.transform.m20).magnitude;
                    Over(Physics.Transform(q.transform, m.bounds), s.agentRadius, (i, p) =>
                    {
                        for (float y = s.agentClimb + s.agentRadius; Free[i] && y < s.agentHeight; y += s.agentRadius) if (m.Shape.Closest(back.MultiplyPoint3x4(new Vector3(p.x, Y[i] + y, p.z)), s.agentRadius * k, out _)) Free[i] = false;
                    });
                }
                if (q.area == 0 || q.shape != NavMeshBuildSourceShape.Box && q.shape != NavMeshBuildSourceShape.ModifierBox) continue;
                float grow = q.shape == NavMeshBuildSourceShape.Box ? s.agentRadius : 0f;
                Over(Physics.Transform(q.transform, new Bounds(Vector3.zero, q.size)), grow, (i, p) =>
                {
                    if (Flat(q, p) >= grow || q.transform.m13 + q.size.y * 0.5f < p.y + 0.02f || q.transform.m13 - q.size.y * 0.5f > p.y + s.agentHeight) return;
                    // Как в Unity: из областей побеждает старшая, а «непроходимо» — всегда.
                    if (q.shape == NavMeshBuildSourceShape.ModifierBox && q.area != 1) Area[i] = Math.Max(Area[i], (byte)q.area);
                    else Free[i] = false;
                });
            }
        }

        public bool Open(int i, int mask) => Free[i] && (mask & 1 << Area[i]) != 0;

        /// <summary>Связные куски сетки для тех, кому открыты эти области.</summary>
        public int[] Zones(int mask)
        {
            if (_zones.TryGetValue(mask, out var zones)) return zones;
            _zones[mask] = zones = new int[Free.Length];
            int zone = 0;
            var queue = new Queue<int>();
            for (int i = 0; i < Free.Length; i++)
            {
                if (!Open(i, mask) || zones[i] != 0) continue;
                zones[i] = ++zone;
                queue.Enqueue(i);
                while (queue.Count > 0)
                {
                    int c = queue.Dequeue();
                    foreach (int n in Around(c, mask)) if (zones[n] == 0) { zones[n] = zone; queue.Enqueue(n); }
                    foreach (var o in Over(c, mask)) if (zones[o.to] == 0) { zones[o.to] = zone; queue.Enqueue(o.to); }
                }
            }
            return zones;
        }

        /// <summary>Расстояние в плане от точки до прямоугольника источника.</summary>
        static float Flat(in NavMeshBuildSource q, Vector3 p)
        {
            var o = q.transform.inverse.MultiplyPoint3x4(p);
            var d = new Vector2(MathF.Abs(o.x) - q.size.x * 0.5f, MathF.Abs(o.z) - q.size.z * 0.5f);
            return d.x <= 0f && d.y <= 0f ? MathF.Max(d.x, d.y) : new Vector2(MathF.Max(0f, d.x), MathF.Max(0f, d.y)).magnitude;
        }

        public bool Linked(int a, int b, int mask) => Open(b, mask) && MathF.Abs(Y[a] - Y[b]) <= MathF.Max(Climb, Cell * 1.3f);
        public IEnumerable<int> Around(int i, int mask)
        {
            int x = i % W, z = i / W;
            bool l = x > 0 && Linked(i, i - 1, mask), r = x < W - 1 && Linked(i, i + 1, mask), d = z > 0 && Linked(i, i - W, mask), u = z < H - 1 && Linked(i, i + W, mask);
            if (l) yield return i - 1;
            if (r) yield return i + 1;
            if (d) yield return i - W;
            if (u) yield return i + W;
            if (l && d && Linked(i, i - W - 1, mask)) yield return i - W - 1;
            if (r && d && Linked(i, i - W + 1, mask)) yield return i - W + 1;
            if (l && u && Linked(i, i + W - 1, mask)) yield return i + W - 1;
            if (r && u && Linked(i, i + W + 1, mask)) yield return i + W + 1;
        }

        public int Nearest(Vector3 p, float range, int mask)
        {
            int best = -1, k = Mathf.CeilToInt(range / Cell), cx = Mathf.FloorToInt(p.x / Cell) - X0, cz = Mathf.FloorToInt(p.z / Cell) - Z0;
            float distance = range;
            for (int z = Mathf.Max(0, cz - k); z <= Mathf.Min(H - 1, cz + k); z++)
                for (int x = Mathf.Max(0, cx - k); x <= Mathf.Min(W - 1, cx + k); x++)
                {
                    int i = z * W + x;
                    if (!Open(i, mask)) continue;
                    var at = At(i);
                    var d = p - at;
                    // Внутри клетки точка остаётся на месте: у настоящей сетки нет шага.
                    d.x = MathF.Max(0f, MathF.Abs(d.x) - Cell * 0.5f); d.z = MathF.Max(0f, MathF.Abs(d.z) - Cell * 0.5f);
                    if (d.magnitude <= distance) { distance = d.magnitude; best = i; }
                }
            return best;
        }

        public Vector3 Inside(int i, Vector3 p)
        {
            var c = At(i);
            return new Vector3(Mathf.Clamp(p.x, c.x - Cell * 0.49f, c.x + Cell * 0.49f), Y[i], Mathf.Clamp(p.z, c.z - Cell * 0.49f, c.z + Cell * 0.49f));
        }

        public bool Straight(Vector3 a, Vector3 b, int mask)
        {
            float d = (b - a).magnitude;
            int n = Mathf.CeilToInt(d / (Cell * 0.45f)), last = Index(a);
            for (int k = 1; k <= n; k++) { int i = Index(Vector3.Lerp(a, b, k / (float)n)); if (i == last) continue; if (i < 0 || last < 0 || !Linked(last, i, mask)) return false; last = i; }
            return true;
        }

        /// <summary>Поворот пути. Link — до него добираются не по сетке, а по ссылке.</summary>
        public readonly struct Turn { public readonly Vector3 At; public readonly NavMeshLinkData? Link; public Turn(Vector3 at, NavMeshLinkData? link = null) { At = at; Link = link; } }

        public List<Turn> Path(Vector3 from, Vector3 to, int mask)
        {
            int start = Nearest(from, 2f, mask), goal = Nearest(to, 6f, mask);
            var result = new List<Turn>();
            if (start < 0 || goal < 0) return result;
            var cost = new Dictionary<int, float> { [start] = 0f };
            var back = new Dictionary<int, int>();
            var over = new Dictionary<int, NavMeshLinkData>();
            var open = new PriorityQueue<int, float>();
            var end = At(goal);
            float Left(int i) { var d = At(i) - end; return new Vector2(d.x, d.z).magnitude; }
            open.Enqueue(start, Left(start));
            int best = start;
            float left = Left(start);
            while (open.TryDequeue(out int i, out _))
            {
                float l = Left(i);
                if (l < left) { left = l; best = i; }
                if (i == goal) break;
                foreach (int n in Around(i, mask))
                {
                    float c = cost[i] + (At(n) - At(i)).magnitude;
                    if (cost.TryGetValue(n, out float old) && old <= c + 1e-4f) continue;
                    cost[n] = c; back[n] = i; over.Remove(n);
                    open.Enqueue(n, c + Left(n));
                }
                foreach (var o in Over(i, mask))
                {
                    float c = cost[i] + o.cost;
                    if (cost.TryGetValue(o.to, out float old) && old <= c + 1e-4f) continue;
                    cost[o.to] = c; back[o.to] = i; over[o.to] = o.link;
                    open.Enqueue(o.to, c + Left(o.to));
                }
            }
            var cells = new List<Turn>();
            for (int i = best; i != start; i = back[i]) cells.Add(over.TryGetValue(i, out var link) ? new Turn(link.endPosition, link) : new Turn(At(i)));
            cells.Reverse();
            if (best == goal && cells.Count > 0 && cells[cells.Count - 1].Link == null) cells[cells.Count - 1] = new Turn(Inside(goal, to));
            var at = from;
            for (int i = 0; i < cells.Count;)
            {
                int j = i;
                if (cells[i].Link is NavMeshLinkData l) { result.Add(new Turn(l.startPosition)); result.Add(cells[i]); at = l.endPosition; i++; continue; }
                while (j + 1 < cells.Count && cells[j + 1].Link == null && Straight(at, cells[j + 1].At, mask)) j++;
                result.Add(cells[j]);
                at = cells[j].At;
                i = j + 1;
            }
            return result;
        }
    }

    public static class NavMesh
    {
        public const int AllAreas = -1;
        internal static readonly List<NavMeshData> Live = new List<NavMeshData>();
        internal static readonly List<NavMeshAgent> Agents = new List<NavMeshAgent>();
        internal static int Builds;
        internal static readonly Dictionary<int, NavMeshLinkData> Links = new Dictionary<int, NavMeshLinkData>();
        static int _link;
        static bool _relink;
        public static NavMeshLinkInstance AddLink(NavMeshLinkData link) { Links[++_link] = link; _relink = true; return new NavMeshLinkInstance { Id = _link }; }
        public static void RemoveLink(NavMeshLinkInstance handle) { if (Links.Remove(handle.Id)) _relink = true; }
        static readonly HashSet<int> Types = new HashSet<int> { 0 };
        static int _next = 1000;

        internal static Grid Of(int agent) { foreach (var d in Live) if (d.Agent == agent && d.Grid != null) return d.Grid; return null; }

        public static NavMeshBuildSettings CreateSettings() { Types.Add(++_next); return new NavMeshBuildSettings { agentTypeID = _next, agentRadius = 0.5f, agentHeight = 2f, agentSlope = 45f, agentClimb = 0.4f }; }
        public static void RemoveSettings(int id) => Types.Remove(id);
        public static NavMeshDataInstance AddNavMeshData(NavMeshData data) { data.Alive(); Live.Add(data); return new NavMeshDataInstance { Data = data }; }

        public static bool SamplePosition(Vector3 p, out NavMeshHit hit, float maxDistance, NavMeshQueryFilter filter)
        {
            hit = default;
            var g = Of(filter.agentTypeID);
            int i = g?.Nearest(p, maxDistance, filter.areaMask) ?? -1;
            if (i < 0) return false;
            var at = g.Inside(i, p);
            hit = new NavMeshHit { position = at, distance = (at - p).magnitude, hit = true };
            return true;
        }

        public static bool CalculatePath(Vector3 a, Vector3 b, NavMeshQueryFilter filter, NavMeshPath path)
        {
            path.status = NavMeshPathStatus.PathInvalid;
            var g = Of(filter.agentTypeID);
            if (g == null) return false;
            int i = g.Nearest(a, 2f, filter.areaMask), j = g.Nearest(b, 2f, filter.areaMask);
            var zones = g.Zones(filter.areaMask);
            if (i < 0 || j < 0) return false;
            path.status = zones[i] == zones[j] ? NavMeshPathStatus.PathComplete : NavMeshPathStatus.PathPartial;
            return true;
        }

        internal static void Step(float dt)
        {
            foreach (var d in Live) if (d.Pending != null && d.Job.isDone) { d.Grid = d.Pending; d.Pending = null; d.Radius = d.PendingRadius; d.Grid.Relink(d.Agent, d.Radius); foreach (var a in Agents) if (a.agentTypeID == d.Agent) a.Stale(); }
            if (_relink) { _relink = false; foreach (var d in Live) if (d.Grid != null) { d.Grid.Relink(d.Agent, d.Radius); foreach (var a in Agents) if (a.agentTypeID == d.Agent) a.Stale(); } }
            if (dt <= 0f) return;
            foreach (var a in Agents.ToArray()) if (a.isActiveAndEnabled) a.Step(dt);
        }
    }

    public static class NavMeshBuilder
    {
        /// <summary>На телефоне сборка занимает около секунды; результат появляется не сразу.</summary>
        public static AsyncOperation UpdateNavMeshDataAsync(NavMeshData data, NavMeshBuildSettings settings, List<NavMeshBuildSource> sources, Bounds localBounds)
        {
            data.Alive();
            NavMesh.Builds++;
            data.Pending = new Grid(settings, sources, localBounds);
            data.PendingRadius = settings.agentRadius;
            return data.Job = new AsyncOperation { Ready = Engine.Frame + 25 };
        }
        public static void Cancel(NavMeshData data) { data.Alive(); data.Pending = null; }
    }

    [DisallowMultipleComponent]
    public sealed class NavMeshAgent : Behaviour
    {
        public int agentTypeID { get; set; }
        public float speed { get; set; } = 3.5f;
        public float acceleration { get; set; } = 8f;
        public float angularSpeed { get; set; } = 120f;
        public float radius { get; set; } = 0.5f;
        public float height { get; set; } = 2f;
        public bool updateRotation { get; set; } = true;
        public bool autoBraking { get; set; } = true;
        public ObstacleAvoidanceType obstacleAvoidanceType { get; set; }
        public int avoidancePriority { get; set; } = 50;
        public int areaMask { get; set; } = NavMesh.AllAreas;
        bool _placed, _stopped, _stale;
        Vector3 _velocity, _goal;
        bool _has;
        List<Grid.Turn> _path = new List<Grid.Turn>();
        public bool autoTraverseOffMeshLink { get; set; } = true;
        public bool isOnOffMeshLink { get; private set; }
        public OffMeshLinkData currentOffMeshLinkData { get; private set; }
        public void CompleteOffMeshLink() { isOnOffMeshLink = false; if (_path.Count > 0) _path.RemoveAt(0); }

        internal override void Attached() { NavMesh.Agents.Add(this); if (Owner.activeInHierarchy && enabled) Switched(true); }
        internal override void Gone() => NavMesh.Agents.Remove(this);
        internal override void Switched(bool on)
        {
            _placed = false; _has = _stopped = isOnOffMeshLink = false; _velocity = Vector3.zero; _path.Clear();
            if (!on) return;
            var g = NavMesh.Of(agentTypeID);
            int i = g?.Nearest(Owner.transform.position, radius * 2f, areaMask) ?? -1;
            if (i < 0) { Debug.LogWarning("Failed to create agent because it is not close enough to the NavMesh"); return; }
            _placed = true;
            Owner.transform.position = g.Inside(i, Owner.transform.position);
        }

        bool Ready(string call)
        {
            if (isActiveAndEnabled && _placed) return true;
            Debug.LogError($"\"{call}\" can only be called on an active agent that has been placed on a NavMesh.");
            return false;
        }

        public bool isOnNavMesh => isActiveAndEnabled && _placed && NavMesh.Of(agentTypeID) != null;
        public bool isStopped { get => _stopped; set { if (Ready(value ? "Stop" : "Resume")) _stopped = value; } }
        public Vector3 velocity { get => _velocity; set => _velocity = value; }
        public bool SetDestination(Vector3 p) { if (!Ready("SetDestination")) return false; _goal = p; _has = _stale = true; return true; }
        internal void Stale() => _stale = true;

        internal void Step(float dt)
        {
            var g = NavMesh.Of(agentTypeID);
            if (g == null) { _placed = false; return; }
            if (!_placed) return;
            var p = Owner.transform.position;
            int at = g.Nearest(p, 1.2f, areaMask);
            if (at < 0) { _placed = false; return; }
            if (isOnOffMeshLink) return;
            if (_stale && _has) { _path = g.Path(p, _goal, areaMask); _stale = false; }
            var want = Vector3.zero;
            while (_path.Count > 0)
            {
                if (_path[0].Link is NavMeshLinkData link)
                {
                    if (autoTraverseOffMeshLink) throw new NotSupportedException("Подмена не водит агента по ссылкам сама");
                    isOnOffMeshLink = true;
                    currentOffMeshLinkData = new OffMeshLinkData { valid = true, activated = true, startPos = link.startPosition, endPos = link.endPosition };
                    _velocity = Vector3.zero;
                    return;
                }
                var d = _path[0].At - p;
                d.y = 0f;
                if (d.magnitude > (_path.Count > 1 ? 0.3f : 0.08f)) { want = d.normalized * speed; break; }
                _path.RemoveAt(0);
            }
            if (_stopped) want = Vector3.zero;
            _velocity = Vector3.MoveTowards(new Vector3(_velocity.x, 0f, _velocity.z), want, acceleration * dt);
            var next = p + _velocity * dt;
            foreach (var o in NavMesh.Agents)
            {
                if (o == this || !o.isActiveAndEnabled) continue;
                var d = next - o.Owner.transform.position;
                d.y = 0f;
                float gap = radius + o.radius - d.magnitude;
                if (gap > 0f) next += (d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.right) * gap * 0.5f;
            }
            int i = g.Index(next);
            if (i >= 0 && g.Linked(at, i, areaMask)) { next.y = g.Y[i]; Owner.transform.position = next; }
            else { int near = g.Nearest(next, 0.8f, areaMask); if (near >= 0 && g.Zones(areaMask)[near] == g.Zones(areaMask)[at]) Owner.transform.position = g.Inside(near, next); _stale = true; }
        }
    }
}
