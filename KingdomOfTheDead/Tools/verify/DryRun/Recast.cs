using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Kotd.DryRun
{
    /// <summary>
    /// Небольшой участок NavMesh по правилам Recast, на котором стоит Unity: столбики вокселей, склон, высота ступени,
    /// просвет над головой и отступ от стен целым числом клеток. Отвечает на один вопрос: дойдёт ли зомби из точки А в точку Б.
    /// </summary>
    sealed class Recast
    {
        struct Span { public int Low, High; public bool Walk; }
        readonly float _cs, _ch, _x0, _z0, _y0;
        readonly int _n, _climb, _height, _radius;
        readonly List<Span>[] _spans;
        readonly float _limit;
        /// <summary>Закрытые ворота: сетка внутри них есть, но зомби по ней не ходят (NavWorld.ZombieAreas).</summary>
        readonly List<(Matrix4x4 Into, Vector3 Half)> _shut = new List<(Matrix4x4, Vector3)>();
        const int Gateway = 3;

        public Recast(NavMeshBuildSettings s, List<NavMeshBuildSource> sources, Vector3 middle, float half)
        {
            _cs = s.voxelSize; _ch = _cs * 0.5f;
            _n = Mathf.CeilToInt(half * 2f / _cs);
            _x0 = middle.x - half; _z0 = middle.z - half; _y0 = middle.y - 8f;
            _climb = Mathf.FloorToInt(s.agentClimb / _ch);
            _height = Mathf.CeilToInt(s.agentHeight / _ch);
            _radius = Mathf.CeilToInt(s.agentRadius / _cs);
            _limit = Mathf.Cos(s.agentSlope * Mathf.Deg2Rad);
            _spans = new List<Span>[_n * _n];
            foreach (var q in sources)
            {
                if (q.shape == NavMeshBuildSourceShape.Mesh)
                {
                    var m = (Mesh)q.sourceObject;
                    var v = m.vertices; var t = m.triangles;
                    var box = Physics.Transform(q.transform, m.bounds);
                    if (box.min.x > _x0 + half * 2f || box.max.x < _x0 || box.min.z > _z0 + half * 2f || box.max.z < _z0) continue;
                    for (int i = 0; i < t.Length; i += 3) Raster(q.transform.MultiplyPoint3x4(v[t[i]]), q.transform.MultiplyPoint3x4(v[t[i + 1]]), q.transform.MultiplyPoint3x4(v[t[i + 2]]), q.area);
                }
                else if (q.shape == NavMeshBuildSourceShape.Box)
                {
                    var h = q.size * 0.5f;
                    Vector3 P(int k) => q.transform.MultiplyPoint3x4(new Vector3((k & 1) != 0 ? h.x : -h.x, (k & 2) != 0 ? h.y : -h.y, (k & 4) != 0 ? h.z : -h.z));
                    foreach (var f in new[] { new[] { 0, 4, 6, 2 }, new[] { 1, 3, 7, 5 }, new[] { 0, 1, 5, 4 }, new[] { 2, 6, 7, 3 }, new[] { 0, 2, 3, 1 }, new[] { 4, 5, 7, 6 } })
                    { Raster(P(f[0]), P(f[1]), P(f[2]), q.area); Raster(P(f[0]), P(f[2]), P(f[3]), q.area); }
                }
                else if (q.shape == NavMeshBuildSourceShape.ModifierBox && q.area == Gateway) _shut.Add((q.transform.inverse, q.size * 0.5f));
            }
        }

        void Raster(Vector3 a, Vector3 b, Vector3 c, int area)
        {
            var normal = Vector3.Cross(b - a, c - a).normalized;
            bool walk = normal.y > _limit && area == 0;
            int x1 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - _x0) / _cs)), x2 = Mathf.Min(_n - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - _x0) / _cs));
            int z1 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - _z0) / _cs)), z2 = Mathf.Min(_n - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - _z0) / _cs));
            if (x1 > x2 || z1 > z2) return;
            var poly = new List<Vector3>(8); var next = new List<Vector3>(8);
            for (int z = z1; z <= z2; z++)
                for (int x = x1; x <= x2; x++)
                {
                    poly.Clear(); poly.Add(a); poly.Add(b); poly.Add(c);
                    float left = _x0 + x * _cs, low = _z0 + z * _cs;
                    Clip(p => p.x - left); Clip(p => left + _cs - p.x); Clip(p => p.z - low); Clip(p => low + _cs - p.z);
                    if (poly.Count < 3) continue;
                    float min = float.MaxValue, max = float.MinValue;
                    foreach (var p in poly) { min = MathF.Min(min, p.y); max = MathF.Max(max, p.y); }
                    int lo = Mathf.FloorToInt((min - _y0) / _ch), hi = Mathf.Max(lo + 1, Mathf.CeilToInt((max - _y0) / _ch));
                    Add(z * _n + x, lo, hi, walk);
                }

            void Clip(Func<Vector3, float> side)
            {
                next.Clear();
                for (int i = 0; i < poly.Count; i++)
                {
                    Vector3 p = poly[i], q = poly[(i + 1) % poly.Count];
                    float d = side(p), e = side(q);
                    if (d >= 0f) next.Add(p);
                    if (d >= 0f != e >= 0f) next.Add(Vector3.Lerp(p, q, d / (d - e)));
                }
                (poly, next) = (next, poly);
            }
        }

        void Add(int cell, int low, int high, bool walk)
        {
            var list = _spans[cell] ??= new List<Span>();
            var s = new Span { Low = low, High = high, Walk = walk };
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                if (o.Low > s.High || o.High < s.Low) continue;
                // Слияние: признак проходимости верхнего пролёта, при почти равных верхах — любой из двух.
                bool w = Mathf.Abs(o.High - s.High) <= _climb ? o.Walk || s.Walk : o.High > s.High ? o.Walk : s.Walk;
                s = new Span { Low = Mathf.Min(o.Low, s.Low), High = Mathf.Max(o.High, s.High), Walk = w };
                list.RemoveAt(i);
                i = -1;
            }
            list.Add(s);
            list.Sort((p, q) => p.Low.CompareTo(q.Low));
        }

        /// <summary>Пролёты в одной клетке: низ–верх в метрах, звёздочка у проходимых.</summary>
        public string Column(Vector3 p)
        {
            int x = Mathf.FloorToInt((p.x - _x0) / _cs), z = Mathf.FloorToInt((p.z - _z0) / _cs);
            var l = _spans[z * _n + x];
            return l == null ? "пусто" : string.Join("  ", l.ConvertAll(s => $"{_y0 + s.Low * _ch - p.y:0.00}…{_y0 + s.High * _ch - p.y:0.00}{(s.Walk ? "*" : "")}"));
        }

        /// <summary>true, если из одной точки можно дойти до другой. map — вид сверху для разбора.</summary>
        public bool Connected(Vector3 from, Vector3 to, out string map)
        {
            // Поверхности: верх проходимого пролёта с просветом над ним.
            var floor = new List<(int Y, bool Walk, int Top)>[_n * _n];
            for (int i = 0; i < floor.Length; i++)
            {
                floor[i] = new List<(int, bool, int)>();
                var l = _spans[i];
                if (l == null) continue;
                for (int k = 0; k < l.Count; k++)
                {
                    int top = k + 1 < l.Count ? l[k + 1].Low : int.MaxValue / 2;
                    bool walk = l[k].Walk;
                    // Низкая непроходимая кромка на проходимом полу остаётся проходимой (rcFilterLowHangingWalkableObstacles).
                    if (!walk && k > 0 && l[k - 1].Walk && l[k].High - l[k - 1].High <= _climb) walk = true;
                    floor[i].Add((l[k].High, walk && top - l[k].High >= _height, top));
                }
            }
            int Link(int cell, int k, int other)
            {
                var a = floor[cell][k];
                for (int j = 0; j < floor[other].Count; j++)
                {
                    var b = floor[other][j];
                    if (b.Walk && Math.Abs(a.Y - b.Y) <= _climb && Math.Min(a.Top, b.Top) - Math.Max(a.Y, b.Y) >= _height) return j;
                }
                return -1;
            }
            // Отступ от стен: расстояние в клетках до ближайшего края, как rcErodeWalkableArea.
            var edge = new Dictionary<(int, int), int>();
            var queue = new Queue<(int, int)>();
            for (int i = 0; i < floor.Length; i++)
                for (int k = 0; k < floor[i].Count; k++)
                {
                    if (!floor[i][k].Walk) continue;
                    int x = i % _n, z = i / _n;
                    bool open = x == 0 || z == 0 || x == _n - 1 || z == _n - 1 || Link(i, k, i - 1) >= 0 && Link(i, k, i + 1) >= 0 && Link(i, k, i - _n) >= 0 && Link(i, k, i + _n) >= 0;
                    if (!open) { edge[(i, k)] = 0; queue.Enqueue((i, k)); }
                }
            var dist = new Dictionary<(int, int), float>();
            foreach (var e in edge) dist[e.Key] = 0f;
            var heap = new PriorityQueue<(int, int), float>();
            foreach (var e in edge) heap.Enqueue(e.Key, 0f);
            while (heap.TryDequeue(out var at, out float d))
            {
                if (d > dist[at] || d >= _radius) continue;
                foreach (int step in new[] { -1, 1, -_n, _n })
                {
                    int o = at.Item1 + step;
                    if (o < 0 || o >= floor.Length || step == -1 && at.Item1 % _n == 0 || step == 1 && o % _n == 0) continue;
                    int j = Link(at.Item1, at.Item2, o);
                    if (j < 0) continue;
                    if (!dist.TryGetValue((o, j), out float old) || d + 1f < old) { dist[(o, j)] = d + 1f; heap.Enqueue((o, j), d + 1f); }
                }
            }
            bool Shut(int i, int k)
            {
                var p = new Vector3(_x0 + (i % _n + 0.5f) * _cs, _y0 + floor[i][k].Y * _ch, _z0 + (i / _n + 0.5f) * _cs);
                foreach (var (into, half) in _shut) { var q = into.MultiplyPoint3x4(p); if (Mathf.Abs(q.x) <= half.x && Mathf.Abs(q.y) <= half.y && Mathf.Abs(q.z) <= half.z) return true; }
                return false;
            }
            bool Good(int i, int k) => floor[i][k].Walk && (!dist.TryGetValue((i, k), out float d) || d >= _radius) && !Shut(i, k);
            (int, int) Find(Vector3 p)
            {
                (int, int) best = (-1, -1); float far = 1.2f;
                for (int i = 0; i < floor.Length; i++) for (int k = 0; k < floor[i].Count; k++)
                    if (Good(i, k)) { var c = new Vector3(_x0 + (i % _n + 0.5f) * _cs, _y0 + floor[i][k].Y * _ch, _z0 + (i / _n + 0.5f) * _cs); float d = Vector3.Distance(c, p); if (d < far) { far = d; best = (i, k); } }
                return best;
            }
            var start = Find(from); var goal = Find(to);
            var seen = new HashSet<(int, int)>();
            if (start.Item1 >= 0) { seen.Add(start); queue.Clear(); queue.Enqueue(start); }
            else queue.Clear();
            while (queue.Count > 0)
            {
                var (i, k) = queue.Dequeue();
                foreach (int step in new[] { -1, 1, -_n, _n })
                {
                    int o = i + step;
                    if (o < 0 || o >= floor.Length || step == -1 && i % _n == 0 || step == 1 && o % _n == 0) continue;
                    int j = Link(i, k, o);
                    if (j >= 0 && Good(o, j) && seen.Add((o, j))) queue.Enqueue((o, j));
                }
            }
            var text = new System.Text.StringBuilder();
            for (int z = _n - 1; z >= 0; z--)
            {
                for (int x = 0; x < _n; x++)
                {
                    int i = z * _n + x; char c = ' ';
                    for (int k = 0; k < floor[i].Count; k++) { if (seen.Contains((i, k))) { c = i == start.Item1 ? 'A' : i == goal.Item1 ? 'Б' : '·'; break; } if (Good(i, k)) c = 'o'; else if (floor[i][k].Walk && c == ' ') c = '-'; }
                    text.Append(c);
                }
                text.Append('\n');
            }
            map = text.ToString();
            return start.Item1 >= 0 && goal.Item1 >= 0 && seen.Contains(goal);
        }
    }
}
