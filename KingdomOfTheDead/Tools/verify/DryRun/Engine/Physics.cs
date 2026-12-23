using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }
    [Flags] public enum CollisionFlags { None = 0, Sides = 1, Above = 2, Below = 4 }

    public struct RaycastHit
    {
        public Vector3 point { get; internal set; }
        public Vector3 normal { get; internal set; }
        public float distance { get; internal set; }
        public Collider collider { get; internal set; }
    }

    /// <summary>Дерево треугольников одной сетки: луч и ближайшая точка.</summary>
    sealed class Tree
    {
        struct Node { public Vector3 Min, Max; public int Left, Start, Count; }
        readonly Vector3[] _a, _b, _c;
        readonly List<Node> _nodes = new List<Node>();

        public Tree(Vector3[] v, int[] t)
        {
            int n = t.Length / 3;
            var order = new int[n];
            var mid = new Vector3[n];
            for (int i = 0; i < n; i++) { order[i] = i; mid[i] = (v[t[i * 3]] + v[t[i * 3 + 1]] + v[t[i * 3 + 2]]) / 3f; }
            _nodes.Add(default);
            Build(0, 0, n);
            _a = new Vector3[n]; _b = new Vector3[n]; _c = new Vector3[n];
            for (int i = 0; i < n; i++) { int k = order[i] * 3; _a[i] = v[t[k]]; _b[i] = v[t[k + 1]]; _c[i] = v[t[k + 2]]; }

            void Build(int at, int start, int count)
            {
                var min = Vector3.one * float.MaxValue; var max = Vector3.one * float.MinValue;
                for (int i = start; i < start + count; i++) for (int k = 0; k < 3; k++) { var p = v[t[order[i] * 3 + k]]; min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
                var node = new Node { Min = min, Max = max, Start = start, Count = count };
                if (count > 6)
                {
                    var size = max - min;
                    int axis = size.x > size.y && size.x > size.z ? 0 : size.y > size.z ? 1 : 2, half = count / 2;
                    Array.Sort(order, start, count, Comparer<int>.Create((p, q) => mid[p][axis].CompareTo(mid[q][axis])));
                    node.Count = 0;
                    node.Left = _nodes.Count;
                    _nodes.Add(default);
                    _nodes.Add(default);
                    Build(node.Left, start, half);
                    Build(node.Left + 1, start + half, count - half);
                }
                _nodes[at] = node;
            }
        }

        static bool Slab(in Node n, Vector3 o, Vector3 inv, float max)
        {
            float a = (n.Min.x - o.x) * inv.x, b = (n.Max.x - o.x) * inv.x, lo = MathF.Min(a, b), hi = MathF.Max(a, b);
            a = (n.Min.y - o.y) * inv.y; b = (n.Max.y - o.y) * inv.y; lo = MathF.Max(lo, MathF.Min(a, b)); hi = MathF.Min(hi, MathF.Max(a, b));
            a = (n.Min.z - o.z) * inv.z; b = (n.Max.z - o.z) * inv.z; lo = MathF.Max(lo, MathF.Min(a, b)); hi = MathF.Min(hi, MathF.Max(a, b));
            return hi >= MathF.Max(0f, lo) && lo <= max;
        }

        /// <summary>Луч попадает только в лицевую сторону: Physics.queriesHitBackfaces в проекте выключен.</summary>
        public bool Ray(Vector3 o, Vector3 d, float max, out float t, out Vector3 normal)
        {
            t = max; normal = default;
            bool any = false;
            var inv = new Vector3(1f / (d.x == 0f ? 1e-12f : d.x), 1f / (d.y == 0f ? 1e-12f : d.y), 1f / (d.z == 0f ? 1e-12f : d.z));
            Span<int> stack = stackalloc int[64];
            int top = 0;
            stack[top++] = 0;
            while (top > 0)
            {
                var n = _nodes[stack[--top]];
                if (!Slab(n, o, inv, t)) continue;
                if (n.Count == 0) { stack[top++] = n.Left; stack[top++] = n.Left + 1; continue; }
                for (int i = n.Start; i < n.Start + n.Count; i++)
                {
                    Vector3 e1 = _b[i] - _a[i], e2 = _c[i] - _a[i], face = Vector3.Cross(e1, e2);
                    if (Vector3.Dot(face, d) >= 0f) continue;
                    var p = Vector3.Cross(d, e2);
                    float det = Vector3.Dot(e1, p);
                    if (MathF.Abs(det) < 1e-14f) continue;
                    det = 1f / det;
                    var s = o - _a[i];
                    float u = Vector3.Dot(s, p) * det;
                    if (u < 0f || u > 1f) continue;
                    var q = Vector3.Cross(s, e1);
                    float v = Vector3.Dot(d, q) * det;
                    if (v < 0f || u + v > 1f) continue;
                    float k = Vector3.Dot(e2, q) * det;
                    if (k < 0f || k >= t) continue;
                    t = k; normal = face; any = true;
                }
            }
            return any;
        }

        public bool Closest(Vector3 p, float max, out Vector3 best)
        {
            best = default;
            float limit = max * max;
            bool any = false;
            Span<int> stack = stackalloc int[64];
            int top = 0;
            stack[top++] = 0;
            while (top > 0)
            {
                var n = _nodes[stack[--top]];
                if (Vector3.Max(Vector3.zero, Vector3.Max(n.Min - p, p - n.Max)).sqrMagnitude > limit) continue;
                if (n.Count == 0) { stack[top++] = n.Left; stack[top++] = n.Left + 1; continue; }
                for (int i = n.Start; i < n.Start + n.Count; i++)
                {
                    var q = OnTriangle(p, _a[i], _b[i], _c[i]);
                    float d = (q - p).sqrMagnitude;
                    if (d > limit) continue;
                    limit = d; best = q; any = true;
                }
            }
            return any;
        }

        static Vector3 OnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
            float k = 1f / (va + vb + vc);
            return a + ab * (vb * k) + ac * (vc * k);
        }
    }

    // ---------------------------------------------------------------- коллайдеры

    public abstract class Collider : Component
    {
        bool _enabled = true, _live;
        public bool isTrigger { get; set; }
        public bool enabled { get { Alive(); return _enabled; } set { Alive(); if (_enabled == value) return; _enabled = value; Refresh(); } }
        internal Matrix4x4 To, From;
        internal Quaternion Turn;
        internal Vector3 Stretch;
        internal Bounds Box;
        internal bool On => _live && _enabled && Ready;
        internal virtual bool Ready => true;
        internal int Mask => 1 << Owner.layer;
        internal override void Attached() { Physics.All.Add(this); if (Owner.activeInHierarchy) Switched(true); }
        internal override void Switched(bool on) { _live = on; Refresh(); }
        internal override void Gone() => Physics.All.Remove(this);

        /// <summary>Физика помнит место коллайдера с последней синхронизации, как в Unity при autoSyncTransforms = false.</summary>
        internal void Refresh()
        {
            if (Dead || !_live || !_enabled || !Ready) return;
            var t = Owner.transform;
            To = t.localToWorldMatrix;
            From = To.inverse;
            Turn = t.rotation;
            Stretch = t.lossyScale;
            Shape();
        }
        internal abstract void Shape();
        /// <summary>Расстояние до поверхности, внутри тела отрицательное. Дальше max — бесконечность.</summary>
        internal abstract float Near(Vector3 p, float max, out Vector3 normal);
        internal abstract bool Ray(Vector3 o, Vector3 d, float max, out float t, out Vector3 normal);

        internal bool Sweep(Vector3 o, float r, Vector3 d, float max, out float t, out Vector3 normal)
        {
            t = 0f; normal = default;
            var reach = new Bounds(o, Vector3.zero);
            reach.Encapsulate(o + d * max);
            reach.extents += Vector3.one * (r + 0.01f);
            if (!Box.Intersects(reach)) return false;
            // Тела, в которых шар стоял с самого начала, Unity не сообщает.
            if (Near(o, r, out _) < r) return false;
            for (int i = 0; i < 200 && t <= max; i++)
            {
                float gap = Near(o + d * t, r + max - t + 0.01f, out normal) - r;
                if (float.IsInfinity(gap)) return false;
                if (gap < 0.003f) return true;
                t += gap;
            }
            return false;
        }
    }

    public sealed class MeshCollider : Collider
    {
        Mesh _mesh;
        public bool convex { get; set; }
        public Mesh sharedMesh
        {
            get => _mesh;
            set
            {
                Alive();
                _mesh = value;
                if (value != null && !value.isReadable) Debug.LogError($"Failed to extract collision mesh data: сетка {value.name} недоступна для чтения");
                Refresh();
            }
        }
        internal override bool Ready => _mesh != null && _mesh.triangles.Length > 0;
        internal override void Shape() => Box = Physics.Transform(To, _mesh.bounds);
        internal override float Near(Vector3 p, float max, out Vector3 normal)
        {
            normal = Vector3.up;
            float k = MathF.Min(Stretch.x, MathF.Min(Stretch.y, Stretch.z));
            if (!_mesh.Shape.Closest(From.MultiplyPoint3x4(p), max / MathF.Max(1e-4f, k), out var q)) return float.PositiveInfinity;
            var d = p - To.MultiplyPoint3x4(q);
            float m = d.magnitude;
            if (m > max) return float.PositiveInfinity;
            if (m > 1e-5f) normal = d / m;
            return m;
        }
        internal override bool Ray(Vector3 o, Vector3 d, float max, out float t, out Vector3 normal)
        {
            if (!_mesh.Shape.Ray(From.MultiplyPoint3x4(o), From.MultiplyVector(d), max, out t, out normal)) return false;
            // Нормаль переносится обратной транспонированной матрицей.
            normal = new Vector3(From.m00 * normal.x + From.m10 * normal.y + From.m20 * normal.z, From.m01 * normal.x + From.m11 * normal.y + From.m21 * normal.z, From.m02 * normal.x + From.m12 * normal.y + From.m22 * normal.z).normalized;
            return true;
        }
    }

    public sealed class BoxCollider : Collider
    {
        Vector3 _center, _size = Vector3.one, _at, _half;
        public Vector3 center { get => _center; set { Alive(); _center = value; Refresh(); } }
        public Vector3 size { get => _size; set { Alive(); if (value.x < 0f || value.y < 0f || value.z < 0f) Debug.LogWarning($"BoxCollider does not support negative size: {Owner.name}"); _size = value; Refresh(); } }
        internal override void Shape()
        {
            _at = To.MultiplyPoint3x4(_center);
            _half = Vector3.Scale(_size, Stretch) * 0.5f;
            _half = new Vector3(MathF.Abs(_half.x), MathF.Abs(_half.y), MathF.Abs(_half.z));
            Box = Physics.Transform(To, new Bounds(_center, _size));
        }
        internal override float Near(Vector3 p, float max, out Vector3 normal)
        {
            var q = Quaternion.Inverse(Turn) * (p - _at);
            var d = new Vector3(MathF.Abs(q.x), MathF.Abs(q.y), MathF.Abs(q.z)) - _half;
            var sign = new Vector3(q.x < 0f ? -1f : 1f, q.y < 0f ? -1f : 1f, q.z < 0f ? -1f : 1f);
            var o = Vector3.Max(d, Vector3.zero);
            float m = o.magnitude;
            if (m > 0f) { normal = Turn * Vector3.Scale(o / m, sign); return m > max ? float.PositiveInfinity : m; }
            int axis = d.x > d.y && d.x > d.z ? 0 : d.y > d.z ? 1 : 2;
            var n = Vector3.zero;
            n[axis] = sign[axis];
            normal = Turn * n;
            return d[axis];
        }
        internal override bool Ray(Vector3 o, Vector3 d, float max, out float t, out Vector3 normal)
        {
            var back = Quaternion.Inverse(Turn);
            Vector3 p = back * (o - _at), v = back * d;
            float lo = float.NegativeInfinity, hi = float.PositiveInfinity;
            int axis = 0;
            t = 0f; normal = default;
            for (int i = 0; i < 3; i++)
            {
                if (MathF.Abs(v[i]) < 1e-9f) { if (MathF.Abs(p[i]) > _half[i]) return false; continue; }
                float a = (-_half[i] - p[i]) / v[i], b = (_half[i] - p[i]) / v[i];
                if (a > b) (a, b) = (b, a);
                if (a > lo) { lo = a; axis = i; }
                hi = MathF.Min(hi, b);
            }
            if (lo > hi || lo < 0f || lo > max) return false;
            t = lo;
            var n = Vector3.zero;
            n[axis] = v[axis] < 0f ? 1f : -1f;
            normal = Turn * n;
            return true;
        }
    }

    public class CapsuleCollider : Collider
    {
        Vector3 _center;
        float _radius = 0.5f, _height = 2f;
        int _direction = 1;
        internal Vector3 A, B;
        /// <summary>Вдоль какой оси лежит капсула: 0 — X, 1 — Y, 2 — Z.</summary>
        public int direction { get => _direction; set { Alive(); _direction = value; Refresh(); } }
        internal float R;
        public Vector3 center { get => _center; set { Alive(); _center = value; Refresh(); } }
        public float radius { get => _radius; set { Alive(); _radius = value; Refresh(); } }
        public float height { get => _height; set { Alive(); _height = value; Refresh(); } }
        internal override void Shape()
        {
            R = _radius * MathF.Max(MathF.Abs(Stretch.x), MathF.Abs(Stretch.z));
            float half = MathF.Max(0f, _height * MathF.Abs(Stretch.y) * 0.5f - R);
            var c = To.MultiplyPoint3x4(_center);
            var up = Turn * (_direction == 0 ? Vector3.right : _direction == 1 ? Vector3.up : Vector3.forward);
            A = c - up * half; B = c + up * half;
            Box = new Bounds(c, Vector3.zero);
            Box.Encapsulate(A); Box.Encapsulate(B);
            Box.extents += Vector3.one * R;
        }
        internal override float Near(Vector3 p, float max, out Vector3 normal)
        {
            var ab = B - A;
            float k = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - A, ab) / ab.sqrMagnitude) : 0f;
            var d = p - (A + ab * k);
            float m = d.magnitude;
            normal = m > 1e-5f ? d / m : Vector3.right;
            return m - R > max ? float.PositiveInfinity : m - R;
        }
        internal override bool Ray(Vector3 o, Vector3 d, float max, out float t, out Vector3 normal)
        {
            t = 0f;
            if (Near(o, float.MaxValue, out normal) <= 0f) return false;
            for (int i = 0; i < 100 && t <= max; i++) { float gap = Near(o + d * t, float.MaxValue, out normal); if (gap < 0.001f) return true; t += gap; }
            return false;
        }
    }

    /// <summary>Капсула с горкой: скользит вдоль стен, поднимается на ступени, не лезет на крутые склоны.</summary>
    public sealed class CharacterController : CapsuleCollider
    {
        public float slopeLimit { get; set; } = 45f;
        public float stepOffset { get; set; } = 0.3f;
        public float skinWidth { get; set; } = 0.08f;
        public float minMoveDistance { get; set; } = 0.001f;
        public bool isGrounded { get; private set; }
        public Vector3 velocity { get; private set; }
        readonly List<Collider> _near = new List<Collider>();
        /// <summary>Во что упёрлись в последнем шаге: для разбора застреваний.</summary>
        internal string Blocker = "";

        public CollisionFlags Move(Vector3 motion)
        {
            Alive();
            if (!On) { Debug.LogError("CharacterController.Move called on inactive controller"); return CollisionFlags.None; }
            if (!motion.Finite) throw new ArgumentException("CharacterController.Move: не число");
            var t = Owner.transform;
            Vector3 p = t.position, start = p;
            _near.Clear();
            Blocker = "";
            var area = new Bounds(p + center, new Vector3(radius * 2f + 1f, height + 2f, radius * 2f + 1f) + new Vector3(MathF.Abs(motion.x), MathF.Abs(motion.y), MathF.Abs(motion.z)) * 2f);
            foreach (var c in Physics.All) if (c != this && c.On && !c.isTrigger && c.Owner != Owner && !Physics.Ignored(Owner.layer, c.Owner.layer) && c.Box.Intersects(area)) _near.Add(c);
            var flat = new Vector3(motion.x, 0f, motion.z);
            int steps = Mathf.Max(1, Mathf.CeilToInt(MathF.Max(flat.magnitude, MathF.Abs(motion.y)) / (radius * 0.5f)));
            var flags = CollisionFlags.None;
            isGrounded = false;
            float limit = MathF.Cos(slopeLimit * Mathf.Deg2Rad);
            for (int i = 0; i < steps; i++)
            {
                if (flat.sqrMagnitude > 0f)
                {
                    var q = PushOut(p + flat / steps, ref flags);
                    for (int slide = 0; slide < 4 && Floor(q, p.y + stepOffset, p.y, out float y, out var n); slide++)
                    {
                        if (n.y >= limit || y - p.y < 0.03f || Ledge(q, y, n, p.y, limit)) { q.y = MathF.Max(q.y, y); break; }
                        flags |= CollisionFlags.Sides;
                        if (Blocker.Length < 160) Blocker += $" склон {n.y:0.00} выше на {y - p.y:0.00}";
                        // Нижний шар лёг на крутой край: отодвигается ровно настолько, чтобы сойти с него, и скользит вдоль. По крутому склону так не взобраться.
                        var side = new Vector3(n.x, 0f, n.z);
                        if (slide == 3) { q = p; break; }
                        q = PushOut(q + side.normalized * ((radius - 0.02f) * (1f - side.magnitude) + 0.003f), ref flags);
                    }
                    if (Lintel(q, out string over)) { flags |= CollisionFlags.Sides | CollisionFlags.Above; q = p; if (Blocker.Length < 160) Blocker += " притолока " + over; }
                    p = q;
                }
                float down = p.y + motion.y / steps;
                if (motion.y <= 0f && Floor(p, p.y + 0.1f, down, out float floor, out _)) { p.y = floor; isGrounded = true; flags |= CollisionFlags.Below; }
                else p.y = down;
                p = PushOut(p, ref flags);
            }
            t.position = p;
            velocity = Time.deltaTime > 0f ? (p - start) / Time.deltaTime : Vector3.zero;
            Refresh();
            return flags;
        }

        /// <summary>Выталкивает из стен всё, что выше ступени.</summary>
        Vector3 PushOut(Vector3 p, ref CollisionFlags flags)
        {
            // Низ капсулы поднят вместе с центром: в прыжке ступня выше точки объекта.
            float low = center.y - height * 0.5f - skinWidth + stepOffset + skinWidth + radius, high = center.y + height * 0.5f - radius;
            for (int pass = 0; pass < 6; pass++)
            {
                bool moved = false;
                for (float y = low; ; y = MathF.Min(high, y + radius * 0.7f))
                {
                    var c = p + new Vector3(center.x, y, center.z);
                    foreach (var o in _near)
                    {
                        float d = o.Near(c, radius + 0.002f, out var n);
                        if (d >= radius) continue;
                        var flat = new Vector3(n.x, 0f, n.z);
                        if (flat.sqrMagnitude < 0.04f) continue;
                        p += flat.normalized * MathF.Min(radius - d + 0.001f, radius);
                        c = p + new Vector3(center.x, y, center.z);
                        moved = true;
                        flags |= CollisionFlags.Sides;
                        if (Blocker.Length < 160) Blocker += $" {o.Owner.Label} на высоте {y:0.0}";
                    }
                    if (y >= high) break;
                }
                if (!moved) break;
            }
            return p;
        }

        /// <summary>Макушка с зазором skinWidth не проходит под низкой балкой: Unity останавливает капсулу на этом зазоре.</summary>
        bool Lintel(Vector3 p, out string name)
        {
            var c = p + new Vector3(center.x, center.y + height * 0.5f - radius, center.z);
            foreach (var o in _near)
            {
                float d = o.Near(c, radius + skinWidth, out var n);
                if (d < radius + skinWidth - 0.004f && n.y < -0.6f) { name = o.Owner.Label; return true; }
            }
            name = null;
            return false;
        }

        /// <summary>
        /// Шар упёрся в кромку. Как и PhysX, ступень узнаётся по самой площадке над кромкой, а не по наклону касания:
        /// ровная площадка не выше stepOffset пропускает, крутой склон — нет.
        /// </summary>
        bool Ledge(Vector3 p, float y, Vector3 n, float foot, float limit)
        {
            float r = radius - 0.02f;
            var flat = new Vector3(n.x, 0f, n.z);
            if (flat.sqrMagnitude < 1e-6f) return false;
            var c = new Vector3(p.x + center.x, y + r, p.z + center.z) - n * r - flat.normalized * 0.03f;
            c.y = foot + stepOffset + 0.05f;
            foreach (var o in _near) if (o.Ray(c, Vector3.down, stepOffset + 0.05f, out float t, out var top) && top.y >= limit && t >= 0.05f) return true;
            return false;
        }

        /// <summary>Высота, на которой нижний шар капсулы ложится на опору между from и to. Шар чуть уже капсулы, чтобы не цеплять стены, вдоль которых идёт.</summary>
        bool Floor(Vector3 p, float from, float to, out float y, out Vector3 normal)
        {
            float r = radius - 0.02f, foot = center.y - height * 0.5f - skinWidth + r, max = from - to; // капсула парит на высоте зазора
            y = to; normal = Vector3.up;
            bool any = false;
            var o = new Vector3(p.x + center.x, from + foot, p.z + center.z);
            foreach (var c in _near)
            {
                if (!c.Sweep(o, r, Vector3.down, max, out float t, out var n) || t > max) continue;
                if (any && from - t <= y) continue;
                y = from - t; normal = n; any = true;
            }
            return any;
        }
    }

    public static class Physics
    {
        internal static readonly List<Collider> All = new List<Collider>();
        internal static int Queries;

        internal static Bounds Transform(Matrix4x4 m, Bounds b)
        {
            var c = m.MultiplyPoint3x4(b.center);
            var e = b.extents;
            return new Bounds(c, new Vector3(
                MathF.Abs(m.m00) * e.x + MathF.Abs(m.m01) * e.y + MathF.Abs(m.m02) * e.z,
                MathF.Abs(m.m10) * e.x + MathF.Abs(m.m11) * e.y + MathF.Abs(m.m12) * e.z,
                MathF.Abs(m.m20) * e.x + MathF.Abs(m.m21) * e.y + MathF.Abs(m.m22) * e.z) * 2f);
        }

        public static void SyncTransforms() { foreach (var c in All) c.Refresh(); }

        static readonly HashSet<int> Apart = new HashSet<int>();
        static int Pair(int a, int b) => a < b ? a * 32 + b : b * 32 + a;
        internal static bool Ignored(int a, int b) => Apart.Contains(Pair(a, b));
        public static void IgnoreLayerCollision(int layer1, int layer2, bool ignore = true) { if (ignore) Apart.Add(Pair(layer1, layer2)); else Apart.Remove(Pair(layer1, layer2)); }

        static bool Cast(Vector3 o, Vector3 d, float r, float max, int mask, out RaycastHit hit)
        {
            Queries++;
            hit = default;
            d = d.normalized;
            if (d == Vector3.zero) return false;
            float best = max;
            bool any = false;
            var reach = new Bounds(o, Vector3.zero);
            reach.Encapsulate(o + d * MathF.Min(max, 5000f));
            reach.extents += Vector3.one * (r + 0.01f);
            foreach (var c in All)
            {
                if (!c.On || (c.Mask & mask) == 0 || c.isTrigger || !c.Box.Intersects(reach)) continue;
                bool ok = r > 0f ? c.Sweep(o, r, d, best, out float t, out var n) : c.Ray(o, d, best, out t, out n);
                if (!ok || t > best) continue;
                best = t; any = true;
                hit = new RaycastHit { distance = t, normal = n, point = r > 0f ? o + d * t - n * r : o + d * t, collider = c };
            }
            return any;
        }

        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hit, float maxDistance, int layerMask, QueryTriggerInteraction q) => Cast(origin, direction, 0f, maxDistance, layerMask, out hit);
        public static bool Raycast(Ray ray, out RaycastHit hit, float maxDistance, int layerMask, QueryTriggerInteraction q) => Cast(ray.origin, ray.direction, 0f, maxDistance, layerMask, out hit);
        public static bool SphereCast(Vector3 origin, float radius, Vector3 direction, out RaycastHit hit, float maxDistance, int layerMask, QueryTriggerInteraction q) => Cast(origin, direction, radius, maxDistance, layerMask, out hit);
        public static bool Linecast(Vector3 a, Vector3 b, int layerMask, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal) => Cast(a, b - a, 0f, (b - a).magnitude, layerMask, out _);
        public static bool CheckSphere(Vector3 p, float radius, int layerMask, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal)
        {
            Queries++;
            var area = new Bounds(p, Vector3.one * radius * 2f);
            foreach (var c in All) if (c.On && (c.Mask & layerMask) != 0 && c.Box.Intersects(area) && c.Near(p, radius, out _) < radius) return true;
            return false;
        }

        /// <summary>Капсула — ряд шаров, поставленных чаще их радиуса.</summary>
        public static bool CheckCapsule(Vector3 start, Vector3 end, float radius, int layerMask, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt((end - start).magnitude / (radius * 0.4f)));
            for (int i = 0; i <= n; i++) if (CheckSphere(Vector3.Lerp(start, end, (float)i / n), radius, layerMask, q)) return true;
            return false;
        }
    }
}
