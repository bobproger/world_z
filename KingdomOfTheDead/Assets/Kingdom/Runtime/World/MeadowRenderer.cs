using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Живой луг вокруг камеры: лоскуты 2 м со своим местом, поворотом и высотой. Лоскут считается один раз, пока он рядом,
    /// рисуются только видимые, пачкой: пять видов — пять вызовов. Тени не отбрасывает, на слабом телефоне короче и реже.
    /// </summary>
    public sealed class MeadowRenderer
    {
        const int Side = 40;
        readonly GroundCover _cover;
        readonly GameMap _map;
        readonly Mesh[] _meshes;
        readonly Material _material;
        readonly MeadowPatch[] _patches = new MeadowPatch[Side * Side];
        readonly bool[] _ready = new bool[Side * Side];
        readonly Matrix4x4[][] _items;
        readonly int[] _counts;
        readonly Plane[] _planes = new Plane[6];
        /// <summary>Вытоптанное и вымощенное: 0 — луг, 1 — голо.</summary>
        public readonly List<Func<Vec2, float>> Worn = new List<Func<Vec2, float>>();
        readonly Func<Vec2, float> _busy;
        GameSession _session;
        int _buildings = -1;
        float _age = 1f;
        Vector3 _lastPos;
        Quaternion _lastRotation;
        public int Triangles { get; private set; }

        public MeadowRenderer(GameContent content, GameMap map)
        {
            _busy = Busy; _map = map; _meshes = content.MeadowPatches; _material = content.Meadow;
            _cover = new GroundCover(content.GroundCover, content.GroundRoads);
            _items = new Matrix4x4[_meshes?.Length ?? 0][]; _counts = new int[_items.Length];
            for (int i = 0; i < _items.Length; i++) _items[i] = new Matrix4x4[640];
        }

        static float Range(LodProfile p) => p == LodProfile.Low ? 17f : p == LodProfile.Medium ? 25f : p == LodProfile.High ? 34f : 38f;

        public GroundCover Cover => _cover;

        public float Busy(Vec2 p)
        {
            float worn = 0f;
            foreach (var place in Worn) worn = Mathf.Max(worn, place(p));
            worn = Mathf.Max(worn, 1f - Num.SmoothStep(0.9f, 2.6f, _map.HouseGap(p, 3f)));
            if (_session != null)
                foreach (var b in _session.Buildings)
                {
                    if (!b.IsAlive || Vec2.SqrDistance(b.Position, p) > 300f) continue;
                    worn = Mathf.Max(worn, 1f - Num.SmoothStep(1.1f, 2.4f, b.Footprint.Distance(p)));
                }
            return worn;
        }

        /// <summary>Меняется, когда что-то построили или снесли.</summary>
        public int Version { get; private set; }

        public void Bind(GameSession session) { _session = session; _buildings = -1; }
        public void Refresh() => _buildings = -1;

        /// <summary>Что построили или снесли — вокруг трава перечитывается.</summary>
        int Mark()
        {
            if (_session == null) return 0;
            int mark = 17;
            foreach (var b in _session.Buildings) if (b.IsAlive) mark = unchecked(mark * 31 + b.Position.GetHashCode());
            return mark;
        }

        public void Render(Camera camera, LodProfile profile, float dt, float detail)
        {
            if (!_cover.Known || _material == null || _items.Length < 5) return;
            _age += dt;
            var eye = camera.transform.position; var look = camera.transform.rotation;
            if (_age >= 0.1f || (eye - _lastPos).sqrMagnitude > 0.09f || Quaternion.Angle(look, _lastRotation) > 1f) Gather(camera, eye, look, Range(profile) * detail, profile);
            var bounds = new Bounds(eye, Vector3.one * 100f);
            for (int k = 0; k < _items.Length; k++)
            {
                if (_counts[k] == 0) continue;
                var rp = new RenderParams(_material) { worldBounds = bounds, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, shadowCastingMode = ShadowCastingMode.Off };
                Graphics.RenderMeshInstanced(rp, _meshes[k], 0, _items[k], _counts[k]);
            }
        }

        void Gather(Camera camera, Vector3 eye, Quaternion look, float range, LodProfile profile)
        {
            if (_age >= 0.1f) { int mark = Mark(); if (mark != _buildings) { _buildings = mark; Version++; Array.Clear(_ready, 0, _ready.Length); } }
            _age = 0f; _lastPos = eye; _lastRotation = look;
            GeometryUtility.CalculateFrustumPlanes(camera, _planes);
            Array.Clear(_counts, 0, _counts.Length);
            Triangles = 0;
            // Снег ложится выше травы: зимой из него торчат одни верхушки.
            float snow = 1f - 0.75f * Mathf.Clamp01(Shader.GetGlobalVector(Season).x);
            int cx = Mathf.FloorToInt(eye.x / MeadowPatch.Size), cz = Mathf.FloorToInt(eye.z / MeadowPatch.Size), reach = Mathf.Min(Side / 2 - 1, Mathf.CeilToInt(range / MeadowPatch.Size));
            for (int z = cz - reach; z <= cz + reach; z++)
                for (int x = cx - reach; x <= cx + reach; x++)
                {
                    float px = (x + 0.5f) * MeadowPatch.Size - eye.x, pz = (z + 0.5f) * MeadowPatch.Size - eye.z, d = px * px + pz * pz;
                    if (d > range * range) continue;
                    int at = ((z % Side + Side) % Side) * Side + (x % Side + Side) % Side;
                    if (!_ready[at] || _patches[at].Column != x || _patches[at].Row != z) { _patches[at] = MeadowPatch.At(x, z, _cover, _map.Grid, _busy); _ready[at] = true; }
                    ref var m = ref _patches[at];
                    if (m.Kind < 0) continue;
                    d = Mathf.Sqrt(d);
                    // К краю лоскуты редеют и ниже: граница луга не видна.
                    float grow = Mathf.Clamp01((range * (1f - 0.45f * m.Chance) - d) / (range * 0.16f)) * snow;
                    if (grow < 0.05f || m.Low && (profile == LodProfile.Low || d > range * 0.75f) || profile == LodProfile.Low && m.Kind > 2 && m.Chance > 0.6f) continue;
                    if (!Seen(m)) continue;
                    int k = m.Kind;
                    if (_counts[k] == _items[k].Length) continue;
                    _items[k][_counts[k]++] = new Matrix4x4
                    {
                        m00 = m.Cos, m02 = m.Sin, m03 = m.X, m20 = -m.Sin, m22 = m.Cos, m23 = m.Z,
                        m10 = m.SlopeX * m.Cos - m.SlopeZ * m.Sin, m11 = m.Height * grow, m12 = m.SlopeX * m.Sin + m.SlopeZ * m.Cos, m13 = m.Y, m33 = 1f
                    };
                    Triangles += (int)_meshes[k].GetIndexCount(0) / 3;
                }
        }

        static readonly int Season = Shader.PropertyToID("_KotdSeason");

        bool Seen(in MeadowPatch m)
        {
            for (int i = 0; i < 4; i++) if (_planes[i].normal.x * m.X + _planes[i].normal.y * (m.Y + 0.2f) + _planes[i].normal.z * m.Z + _planes[i].distance < -1.9f) return false;
            return true;
        }
    }
}
