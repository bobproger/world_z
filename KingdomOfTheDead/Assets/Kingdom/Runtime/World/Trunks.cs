using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Стволы на пути стрелы. Настоящие коллайдеры стоят только у самого героя, а стреляют на десятки метров:
    /// дальние деревья проверяются счётом, иначе стрела летела бы сквозь лес.
    /// </summary>
    public sealed class Trunks
    {
        readonly GameMap _map;
        readonly GameSession _s;
        readonly List<VhmpRecord> _wide = new List<VhmpRecord>(), _close = new List<VhmpRecord>();
        Vec2 _center = new Vec2(-99999f, 0f);
        float _reach, _age = -9f;

        public Trunks(GameMap map, GameSession session) { _map = map; _s = session; }

        /// <summary>Лес вокруг стрелка: список живёт, пока он не отошёл.</summary>
        public void Around(Vec2 at, float reach)
        {
            if (Vec2.SqrDistance(at, _center) < 2.25f && reach <= _reach && Time.time - _age < 2f) return;
            _center = at; _reach = reach; _age = Time.time;
            _wide.Clear();
            _map.Nearby(at, reach + 2f, _wide, null);
        }

        /// <summary>Первый ствол из леса вокруг стрелка на отрезке.</summary>
        public bool Hit(Vector3 from, Vector3 to, out Vector3 at) => First(_wide, from, to, out at);

        /// <summary>Доля пути до первого ствола между любыми двумя точками; 1 — чисто.</summary>
        public float Free(Vec2 a, float h1, Vec2 b, float h2)
        {
            _close.Clear();
            _map.Nearby(new Vec2((a.X + b.X) * 0.5f, (a.Z + b.Z) * 0.5f), Vec2.Distance(a, b) * 0.5f + 1.5f, _close, null);
            Vector3 from = a.ToWorld(h1), to = b.ToWorld(h2);
            return First(_close, from, to, out var at) ? Vector3.Distance(from, at) / Vector3.Distance(from, to) : 1f;
        }

        /// <summary>Есть ли ствол у самой точки: стрела туда долетела и должна во что-то воткнуться.</summary>
        public bool Near(Vector3 from, Vector3 to, out Vector3 at)
        {
            _close.Clear();
            _map.Nearby(new Vec2((from.x + to.x) * 0.5f, (from.z + to.z) * 0.5f), 3f, _close, null);
            return First(_close, from, to, out at);
        }

        bool First(List<VhmpRecord> trees, Vector3 from, Vector3 to, out Vector3 at)
        {
            at = to;
            float dx = to.x - from.x, dz = to.z - from.z, a = dx * dx + dz * dz, best = 1f;
            if (a < 1e-4f) return false;
            bool found = false;
            foreach (var t in trees)
            {
                float r = _map.SpeciesOf(t).Trunk * t.Scale, fx = from.x - t.Position.X, fz = from.z - t.Position.Z;
                float b = fx * dx + fz * dz, c = fx * fx + fz * fz - r * r;
                // Стрелок уже внутри ствола или ствол позади.
                if (c <= 0f || b >= 0f) continue;
                float d = b * b - a * c;
                if (d <= 0f) continue;
                float k = (-b - Mathf.Sqrt(d)) / a;
                if (k < 0f || k >= best) continue;
                var state = _s.Harvest.StateOf(t.Id);
                if (state == HarvestState.Removed) continue;
                float y = from.y + (to.y - from.y) * k, top = state == HarvestState.Intact ? 6f : _map.SpeciesOf(t).Cut * t.Scale;
                if (y < t.Elevation - 0.3f || y > t.Elevation + top) continue;
                best = k;
                found = true;
            }
            if (found) at = Vector3.Lerp(from, to, best);
            return found;
        }
    }
}
