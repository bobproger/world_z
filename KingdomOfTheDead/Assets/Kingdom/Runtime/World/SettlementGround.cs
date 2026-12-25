using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Земля поселения: вытоптанные дворы и тропинки плёнкой по рельефу, одна сетка и один вызов отрисовки. Плита под лагерем и огородом
    /// уходит под эту же землю, поэтому не торчит ровным краем. Пересобирается, только когда что-то построили, снесли или передвинули.
    /// </summary>
    public sealed class SettlementGround
    {
        const float Lift = 0.025f, Slab = 0.084f;
        static readonly Color Soil = new Color(0.345f, 0.262f, 0.172f);
        readonly GameMap _map;
        readonly Material _material;
        readonly MeshRenderer _skin;
        readonly MeshFilter _filter;
        readonly Dictionary<(int, int), float> _heights = new Dictionary<(int, int), float>();
        GameSession _session;
        Trodden _land;
        int _mark = -1;
        float _wait;
        /// <summary>Земля изменилась: трава вокруг перечитывается.</summary>
        public System.Action Changed;

        public SettlementGround(GameContent content, GameMap map, Transform root)
        {
            _map = map; _material = content.Yard != null ? content.Yard : content.TownEarth;
            _skin = root.MeshChild("Земля поселения", null, _material, Layers.Static);
            _skin.shadowCastingMode = ShadowCastingMode.Off;
            _filter = _skin.GetComponent<MeshFilter>();
            _skin.enabled = false;
        }

        public int Cells => _land?.Cells.Count ?? 0;
        public int Ways => _land?.Ways.Count ?? 0;
        public float Worn(Vec2 p) => _land?.At(p) ?? 0f;

        /// <summary>session null — партия окончена, в меню поляна снова нетронута.</summary>
        public void Bind(GameSession session)
        {
            _session = session; _mark = -1; _wait = 0f; _heights.Clear();
            _land = null; _skin.enabled = false;
            Changed?.Invoke();
        }

        public void Tick(float dt)
        {
            if (_session == null || _material == null || (_wait -= dt) > 0f) return;
            _wait = 0.4f;
            int mark = 17;
            foreach (var b in _session.Buildings) if (b.IsAlive) mark = unchecked(mark * 31 + b.Position.GetHashCode() + b.Yaw.GetHashCode());
            if (mark == _mark) return;
            _mark = mark;
            Lay();
        }

        void Lay()
        {
            _land = Trodden.Of(_session.Buildings, p => Mathf.PerlinNoise(p.X * 0.33f + 113f, p.Z * 0.33f + 87f) * 2f - 1f);
            var slabs = new List<Building>();
            foreach (var b in _session.Buildings) if (b.IsAlive && (b.Def.Type == BuildingType.Camp || b.Def.Type == BuildingType.Farm)) slabs.Add(b);

            var index = new Dictionary<(int, int), int>(); var faces = new List<int>();
            var points = new List<Vector3>(); var ups = new List<Vector3>(); var colors = new List<Color>(); var uvs = new List<Vector2>();
            int At(int x, int z)
            {
                if (index.TryGetValue((x, z), out int k)) return k;
                var p = new Vec2(x, z);
                if (!_heights.TryGetValue((x, z), out float y)) _heights[(x, z)] = y = _map.Elevation(p);
                float slope = _heights.TryGetValue((x + 1, z), out float e) ? e - y : 0f;
                foreach (var b in slabs) if (b.Footprint.Distance(p) < 0.75f) { y = Mathf.Max(y, b.Elevation + Slab - Lift); slope = 0f; }
                float n = Mathf.PerlinNoise(x * 0.09f + 107f, z * 0.09f + 93f) * 2f - 1f;
                var c = Soil * (0.95f + 0.16f * n); c.a = _land.Cells.TryGetValue((x, z), out float a) ? a : 0f;
                points.Add(new Vector3(x, y + Lift, z)); ups.Add(new Vector3(-slope, 1f, 0f).normalized); colors.Add(c); uvs.Add(new Vector2(x * 0.28f, z * 0.28f));
                return index[(x, z)] = points.Count - 1;
            }
            var done = new HashSet<(int, int)>();
            foreach (var cell in _land.Cells.Keys)
                for (int j = -1; j <= 0; j++)
                    for (int i = -1; i <= 0; i++)
                    {
                        int x = cell.X + i, z = cell.Z + j;
                        if (!done.Add((x, z))) continue;
                        int p = At(x, z), q = At(x + 1, z), r = At(x, z + 1), s = At(x + 1, z + 1);
                        // Диагональ идёт вдоль перепада, иначе узкая тропа рвётся на зубцы.
                        if (colors[p].a + colors[s].a >= colors[q].a + colors[r].a) { faces.Add(p); faces.Add(r); faces.Add(s); faces.Add(p); faces.Add(s); faces.Add(q); }
                        else { faces.Add(p); faces.Add(r); faces.Add(q); faces.Add(q); faces.Add(r); faces.Add(s); }
                    }
            var mesh = new Mesh { name = "Земля поселения", indexFormat = points.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(points); mesh.SetNormals(ups); mesh.SetColors(colors); mesh.SetUVs(0, uvs); mesh.SetTriangles(faces, 0);
            mesh.RecalculateBounds();
            if (_filter.sharedMesh != null) Object.Destroy(_filter.sharedMesh);
            mesh.UploadMeshData(true);
            _filter.sharedMesh = mesh;
            _skin.enabled = faces.Count > 0;
            Changed?.Invoke();
        }
    }
}
