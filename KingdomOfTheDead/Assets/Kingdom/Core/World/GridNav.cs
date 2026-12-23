using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Поиск пути по сетке: для проверок без движка и для дальних переходов автопрогона. Зомби в игре ходят по NavMesh;
    /// здесь важно, что те же правила (вода, постройки, стволы) дают проходимые маршруты и что закрытая стена закрывает проход.
    /// </summary>
    public sealed class GridNav
    {
        readonly int _w, _h;
        readonly float _step, _x0, _z0;
        readonly bool[] _open;
        /// <summary>Во сколько раз дороже шаг в клетку. null — все одинаковы.</summary>
        readonly float[] _toll;
        readonly float[] _cost;
        readonly int[] _from;
        readonly int[] _stamp;
        readonly int[] _area;
        int _search;
        // Очередь с приоритетом: в .NET Standard 2.1 готовой нет.
        readonly List<(float f, int i)> _heap = new List<(float, int)>();

        /// <summary>toll — где идти можно, но дорого: 1 — как обычно.</summary>
        public GridNav(Vec2 center, float half, float step, Func<Vec2, bool> walkable, Func<Vec2, float> toll = null)
        {
            _step = step; _w = _h = (int)(half * 2f / step) + 1;
            _x0 = center.X - half; _z0 = center.Z - half;
            _open = new bool[_w * _h]; _cost = new float[_open.Length]; _from = new int[_open.Length]; _stamp = new int[_open.Length];
            for (int i = 0; i < _open.Length; i++) _open[i] = walkable(At(i));
            if (toll != null) { _toll = new float[_open.Length]; for (int i = 0; i < _open.Length; i++) if (_open[i]) _toll[i] = toll(At(i)); }
            _area = Areas();
        }

        /// <summary>Связные области: сразу видно, закрыт ли проход, без перебора всей сетки на каждый путь.</summary>
        int[] Areas()
        {
            var area = new int[_open.Length];
            var stack = new Stack<int>();
            int next = 0;
            for (int s = 0; s < area.Length; s++)
            {
                if (!_open[s] || area[s] != 0) continue;
                area[s] = ++next;
                stack.Push(s);
                while (stack.Count > 0)
                {
                    int i = stack.Pop(), x = i % _w, z = i / _w;
                    void Visit(int j) { if (_open[j] && area[j] == 0) { area[j] = next; stack.Push(j); } }
                    if (x > 0) Visit(i - 1);
                    if (x < _w - 1) Visit(i + 1);
                    if (z > 0) Visit(i - _w);
                    if (z < _h - 1) Visit(i + _w);
                }
            }
            return area;
        }

        /// <summary>Можно ли подойти к цели ближе, чем на radius.</summary>
        public bool Connected(Vec2 from, Vec2 to, float radius)
        {
            int start = NearestOpen(from, 2.5f), c = Index(to);
            if (start < 0 || c < 0) return false;
            int n = (int)(radius / _step) + 1;
            for (int dz = -n; dz <= n; dz++)
                for (int dx = -n; dx <= n; dx++)
                {
                    int x = c % _w + dx, z = c / _w + dz;
                    if (x < 0 || z < 0 || x >= _w || z >= _h || _area[z * _w + x] != _area[start]) continue;
                    if (Vec2.SqrDistance(At(z * _w + x), to) <= radius * radius) return true;
                }
            return false;
        }

        Vec2 At(int i) => new Vec2(_x0 + i % _w * _step, _z0 + i / _w * _step);
        public bool IsOpen(Vec2 p) { int i = Index(p); return i >= 0 && _open[i]; }

        int Index(Vec2 p)
        {
            int x = (int)MathF.Round((p.X - _x0) / _step), z = (int)MathF.Round((p.Z - _z0) / _step);
            return x < 0 || z < 0 || x >= _w || z >= _h ? -1 : z * _w + x;
        }

        int NearestOpen(Vec2 p, float radius)
        {
            int best = -1; float bestD = radius * radius;
            int n = (int)(radius / _step) + 1, c = Index(p);
            if (c < 0) return -1;
            for (int dz = -n; dz <= n; dz++)
                for (int dx = -n; dx <= n; dx++)
                {
                    int x = c % _w + dx, z = c / _w + dz;
                    if (x < 0 || z < 0 || x >= _w || z >= _h || !_open[z * _w + x]) continue;
                    float d = Vec2.SqrDistance(At(z * _w + x), p);
                    if (d < bestD) { bestD = d; best = z * _w + x; }
                }
            return best;
        }

        /// <summary>Путь до цели или, если она закрыта, до ближайшей к ней достижимой клетки: как у NavMesh.</summary>
        public List<Vec2> Find(Vec2 from, Vec2 to, out bool complete, float goalRadius = 1.5f)
        {
            complete = false;
            int start = NearestOpen(from, 2.5f);
            if (start < 0) return new List<Vec2>();
            _search++;
            _heap.Clear();
            _cost[start] = 0; _from[start] = -1; _stamp[start] = _search;
            Push(Vec2.Distance(At(start), to), start);
            int best = start; float bestD = float.MaxValue;
            while (_heap.Count > 0)
            {
                int i = Pop(out float f);
                var p = At(i);
                float d = Vec2.Distance(p, to);
                if (f > _cost[i] + d + 1e-3f) continue;
                if (d < bestD) { bestD = d; best = i; }
                if (d <= goalRadius) { complete = true; break; }
                int x = i % _w, z = i / _w;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, nz = z + dz;
                        if ((dx | dz) == 0 || nx < 0 || nz < 0 || nx >= _w || nz >= _h) continue;
                        int j = nz * _w + nx;
                        // Угол двух стен не срезается: по диагонали нужны обе соседние клетки.
                        if (!_open[j] || dx != 0 && dz != 0 && (!_open[z * _w + nx] || !_open[nz * _w + x])) continue;
                        float c = _cost[i] + (dx != 0 && dz != 0 ? 1.41421356f : 1f) * _step * (_toll != null ? _toll[j] : 1f);
                        if (_stamp[j] == _search && c >= _cost[j] - 1e-4f) continue;
                        _stamp[j] = _search; _cost[j] = c; _from[j] = i;
                        Push(c + Vec2.Distance(At(j), to), j);
                    }
            }
            var path = new List<Vec2>();
            for (int i = best; i >= 0; i = _from[i]) path.Add(At(i));
            path.Reverse();
            return path;
        }

        void Push(float f, int i)
        {
            _heap.Add((f, i));
            for (int c = _heap.Count - 1; c > 0;)
            {
                int p = (c - 1) / 2;
                if (_heap[p].f <= _heap[c].f) break;
                (_heap[p], _heap[c]) = (_heap[c], _heap[p]);
                c = p;
            }
        }

        int Pop(out float f)
        {
            var top = _heap[0];
            _heap[0] = _heap[_heap.Count - 1];
            _heap.RemoveAt(_heap.Count - 1);
            for (int p = 0; ;)
            {
                int l = p * 2 + 1, r = l + 1, m = p;
                if (l < _heap.Count && _heap[l].f < _heap[m].f) m = l;
                if (r < _heap.Count && _heap[r].f < _heap[m].f) m = r;
                if (m == p) break;
                (_heap[p], _heap[m]) = (_heap[m], _heap[p]);
                p = m;
            }
            f = top.f;
            return top.i;
        }
    }
}
