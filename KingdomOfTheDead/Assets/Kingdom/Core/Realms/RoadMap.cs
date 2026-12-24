using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Дороги острова одной сетью: по ним караваны ходят между городами и к поселению героя.</summary>
    public sealed class RoadMap
    {
        /// <summary>Концы двух дорог ближе этого — перекрёсток, м.</summary>
        const float Joint = 26f;
        readonly List<Vec2> _at = new List<Vec2>();
        readonly List<List<int>> _next = new List<List<int>>();

        public RoadMap(IEnumerable<Vec2[]> roads)
        {
            var ends = new List<int>();
            foreach (var road in roads)
            {
                for (int i = 0; i < road.Length; i++)
                {
                    _at.Add(road[i]);
                    _next.Add(new List<int>());
                    int n = _at.Count - 1;
                    if (i > 0) Join(n - 1, n);
                    if (i == 0 || i == road.Length - 1) ends.Add(n);
                }
            }
            // Дорога часто начинается посреди другой: конец цепляется к её ближайшей точке.
            foreach (int e in ends)
            {
                int start = e, last = e;
                while (start > 0 && _next[start].Contains(start - 1)) start--;
                while (last < _at.Count - 1 && _next[last].Contains(last + 1)) last++;
                int best = -1;
                float near = Joint * Joint;
                for (int i = 0; i < _at.Count; i++)
                {
                    if (i >= start && i <= last) continue;
                    float d = Vec2.SqrDistance(_at[i], _at[e]);
                    if (d < near) { near = d; best = i; }
                }
                if (best >= 0) Join(best, e);
            }
        }

        void Join(int a, int b) { if (_next[a].Contains(b)) return; _next[a].Add(b); _next[b].Add(a); }

        public bool Empty => _at.Count == 0;

        public Vec2 Nearest(Vec2 p, out float distance)
        {
            int i = Near(p);
            distance = i < 0 ? float.MaxValue : Vec2.Distance(_at[i], p);
            return i < 0 ? p : _at[i];
        }

        int Near(Vec2 p)
        {
            int best = -1;
            float near = float.MaxValue;
            for (int i = 0; i < _at.Count; i++) { float d = Vec2.SqrDistance(_at[i], p); if (d < near) { near = d; best = i; } }
            return best;
        }

        /// <summary>Кратчайший путь по дорогам от ближайшей к from точки до ближайшей к to. null — дороги не связаны.</summary>
        public List<Vec2> Route(Vec2 from, Vec2 to)
        {
            int a = Near(from), b = Near(to);
            if (a < 0) return null;
            int n = _at.Count;
            var cost = new float[n];
            var prev = new int[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++) { cost[i] = float.MaxValue; prev[i] = -1; }
            cost[a] = 0f;
            while (true)
            {
                int c = -1;
                for (int i = 0; i < n; i++) if (!done[i] && cost[i] < float.MaxValue && (c < 0 || cost[i] < cost[c])) c = i;
                if (c < 0) return null;
                if (c == b) break;
                done[c] = true;
                foreach (int j in _next[c])
                {
                    float d = cost[c] + Vec2.Distance(_at[c], _at[j]);
                    if (d < cost[j]) { cost[j] = d; prev[j] = c; }
                }
            }
            var path = new List<Vec2>();
            for (int i = b; i >= 0; i = prev[i]) path.Add(_at[i]);
            path.Reverse();
            return path;
        }
    }

    /// <summary>Дорога каравана: по улице города до ворот, потом по дорогам и с дороги к цели.</summary>
    public sealed class Haul
    {
        readonly MapData _map;
        readonly IReadOnlyList<Building> _buildings;
        readonly Vec2 _goal;
        readonly List<Vec2> _road = new List<Vec2>();
        readonly bool _paved;
        Trail _trail;
        int _next;
        public bool Arrived { get; private set; }
        /// <summary>С дороги к цели не проехать.</summary>
        public bool Stuck { get; private set; }

        public Haul(MapData map, IReadOnlyList<Building> buildings, Vec2 from, Vec2 to)
        {
            _map = map; _buildings = buildings; _goal = to;
            Town a = map.TownAt(from), b = map.TownAt(to);
            // Цель ближе дороги: крюк не нужен.
            if (a == b && Vec2.Distance(from, to) < 60f) { _paved = a != null; if (_paved) _road.Add(to); return; }
            if (a != null) for (int i = a.Street.Length - 1; i >= 0; i--) if (Vec2.Distance(a.Street[i], a.Gate) < Vec2.Distance(from, a.Gate) - 1f) _road.Add(a.Street[i]);
            var way = map.Lanes.Route(a?.Gate ?? from, b?.Gate ?? to);
            if (way != null) _road.AddRange(way);
            if (b != null) { foreach (var p in b.Street) _road.Add(p); _road.Add(to); }
            _paved = b != null;
        }

        /// <summary>Проехать distance метров. Возвращает новое место.</summary>
        public Vec2 Go(Vec2 at, float distance)
        {
            if (Arrived || Stuck) return at;
            while (_next < _road.Count && distance > 1e-4f)
            {
                float d = Vec2.Distance(at, _road[_next]);
                if (d <= distance) { at = _road[_next++]; distance -= d; continue; }
                return at + (_road[_next] - at) * (distance / d);
            }
            if (_next < _road.Count) return at;
            if (_paved || Vec2.Distance(at, _goal) < 1f) { Arrived = true; return at; }
            if (_trail == null) { _trail = new Trail(_map, _buildings, 0.75f, false); _trail.Go(at, _goal); }
            if (!_trail.Poll()) { Stuck = _trail.Failed; return at; }
            at = _trail.Walk(at, distance);
            Stuck = _trail.Failed;
            Arrived = !Stuck && (_trail.Arrived || Vec2.Distance(at, _goal) < 1f);
            return at;
        }
    }
}
