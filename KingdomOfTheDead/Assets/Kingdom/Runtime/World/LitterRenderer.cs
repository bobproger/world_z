using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Лесная подстилка с предметами: брёвна во мху, трухлявые пни, грибы, сухие ветки. Место каждого считается один раз из клетки карты,
    /// рисуются пачками по видам: не больше пяти вызовов. Столкновений нет, всё ниже колена.
    /// </summary>
    public sealed class LitterRenderer
    {
        const int Side = 24, Most = 200;
        readonly MeadowRenderer _meadow;
        readonly GameMap _map;
        readonly Mesh[] _meshes;
        readonly Material[] _paint;
        readonly int[] _column = new int[Side * Side], _row = new int[Side * Side], _seen = new int[Side * Side];
        readonly sbyte[] _kind = new sbyte[Side * Side];
        readonly Matrix4x4[] _place = new Matrix4x4[Side * Side];
        readonly Matrix4x4[][] _items = new Matrix4x4[ForestLitter.Kinds][];
        readonly int[] _counts = new int[ForestLitter.Kinds];
        Vector3 _last = Vector3.one * 1e6f;
        int _version = -1;
        float _reach;

        public LitterRenderer(GameContent content, GameMap map, MeadowRenderer meadow)
        {
            _meadow = meadow; _map = map; _meshes = content.Litter; _paint = content.LitterPaint;
            for (int i = 0; i < _items.Length; i++) _items[i] = new Matrix4x4[Most];
            for (int i = 0; i < _seen.Length; i++) _seen[i] = -1;
        }

        public int Count { get { int n = 0; foreach (int c in _counts) n += c; return n; } }

        public void Render(Camera camera, LodProfile profile, float lush)
        {
            if (!_meadow.Cover.Known || _meshes == null || _meshes.Length < ForestLitter.Kinds || _paint == null) return;
            var eye = camera.transform.position;
            float reach = (profile == LodProfile.Low ? 20f : profile == LodProfile.Medium ? 32f : profile == LodProfile.High ? 46f : 58f) * lush;
            if ((eye - _last).sqrMagnitude > 1f || _version != _meadow.Version || Mathf.Abs(reach - _reach) > 1f) Gather(eye, reach);
            var bounds = new Bounds(eye, Vector3.one * 110f);
            for (int k = 0; k < _items.Length; k++)
            {
                if (_counts[k] == 0) continue;
                var rp = new RenderParams(_paint[k]) { worldBounds = bounds, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, shadowCastingMode = ShadowCastingMode.Off, layer = Layers.Static };
                Graphics.RenderMeshInstanced(rp, _meshes[k], 0, _items[k], _counts[k]);
            }
        }

        void Gather(Vector3 eye, float reach)
        {
            _last = eye; _reach = reach; _version = _meadow.Version;
            System.Array.Clear(_counts, 0, _counts.Length);
            int cx = Mathf.FloorToInt(eye.x / ForestLitter.Size), cz = Mathf.FloorToInt(eye.z / ForestLitter.Size), n = Mathf.Min(Side / 2 - 1, Mathf.CeilToInt(reach / ForestLitter.Size));
            for (int z = cz - n; z <= cz + n; z++)
                for (int x = cx - n; x <= cx + n; x++)
                {
                    int at = ((z % Side + Side) % Side) * Side + (x % Side + Side) % Side;
                    if (_seen[at] != _version || _column[at] != x || _row[at] != z) Look(at, x, z);
                    int k = _kind[at];
                    if (k < 0 || _counts[k] == Most) continue;
                    float dx = _place[at].m03 - eye.x, dz = _place[at].m23 - eye.z, far = k == 2 || k == 4 ? reach * 0.6f : reach;
                    if (dx * dx + dz * dz > far * far) continue;
                    _items[k][_counts[k]++] = _place[at];
                }
        }

        void Look(int at, int x, int z)
        {
            _seen[at] = _version; _column[at] = x; _row[at] = z;
            var m = ForestLitter.At(x, z, _meadow.Cover, _map.Grid, _meadow.Busy);
            _kind[at] = m.Kind;
            if (m.Kind < 0) return;
            float y = _map.Elevation(m.Place);
            var up = new Vector3(_map.Elevation(m.Place - new Vec2(1f, 0f)) - _map.Elevation(m.Place + new Vec2(1f, 0f)), 2f, _map.Elevation(m.Place - new Vec2(0f, 1f)) - _map.Elevation(m.Place + new Vec2(0f, 1f))).normalized;
            _place[at] = Matrix4x4.TRS(m.Place.ToWorld(y), Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, m.Yaw, 0f), Vector3.one * m.Scale);
        }
    }
}
