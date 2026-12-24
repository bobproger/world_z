using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Города соседних королевств на сцене. Раскладку знает ядро, здесь модели: стены каждой стороны слиты в один кусок,
    /// чтобы телефон не рисовал их по одной, замок — с настоящим залом внутри, у мельницы крутятся крылья.
    /// </summary>
    public sealed class Towns
    {
        sealed class Piece { public TownPiece Data; public ModelView View; public Vector3 Center; public bool High; }
        sealed class Side { public Mesh[] Lods; public MeshFilter Filter; public MeshRenderer Renderer; public Vector3 Center; public int Lod = -1; }
        sealed class City
        {
            public Town Town;
            public GameObject Root;
            public readonly List<Piece> Pieces = new List<Piece>();
            public readonly List<Side> Walls = new List<Side>();
            public Transform Sails;
            public readonly List<Transform> Cloths = new List<Transform>();
            public Vector3? Chimney, Forge;
            public float Smoke;
        }

        readonly List<City> _cities = new List<City>();
        /// <summary>Огни города: площадь, ворота, зал замка. Ночью у ближайшего горит свет.</summary>
        public readonly List<Vector3> Lamps = new List<Vector3>();
        float _wait;

        public static string Prefix(Town t) => t.Key == "Gold" ? "KD_Gold_" : "KD_North_";

        public Towns(GameContent content, GameMap map, Transform parent)
        {
            foreach (var town in map.Towns) _cities.Add(Raise(content, town, parent));
        }

        City Raise(GameContent content, Town town, Transform parent)
        {
            var city = new City { Town = town, Root = parent.Child("Город " + town.Key) };
            var root = city.Root.transform;
            string prefix = Prefix(town);
            ModelEntry wall = content.Realm(prefix + "Wall"), tower = content.Realm(prefix + "Tower");
            var group = new List<(ModelEntry Model, TownPiece Piece)>();
            foreach (var p in town.Pieces)
            {
                if (p.Model == "Wall" || p.Model == "Tower")
                {
                    group.Add((p.Model == "Wall" ? wall : tower, p));
                    foreach (var b in p.Solid) Box(root, b, town.Elevation, p.Model == "Wall" ? 6f : 11f);
                    if (p.Model == "Tower") { city.Walls.Add(Merge(group, town, root)); group.Clear(); }
                    continue;
                }
                var t = root.Child(p.Model).transform;
                t.SetPositionAndRotation(p.At.ToWorld(town.Elevation), Space3.Facade(p.Yaw));
                var view = new ModelView(content.Realm(prefix + p.Model), t, Layers.Static);
                if (p.Model != "Banner") view.AddMeshCollider("Body");
                // Ворота города и замка днём и ночью распахнуты внутрь.
                foreach (var (leaf, turn) in new[] { ("Gate_L", -96f), ("Gate_R", 96f), ("Door_L", -92f), ("Door_R", 92f) })
                    if (view.Renderer(leaf) is Renderer r) { r.transform.localRotation = Quaternion.Euler(0f, turn, 0f); view.AddBoxCollider(leaf); }
                if (view.Renderer("Sails") is Renderer sails) city.Sails = sails.transform;
                if (view.Renderer("Cloth") is Renderer cloth) city.Cloths.Add(cloth.transform);
                if (p.Model == "Works" && town.Key != "Gold") { city.Chimney = t.TransformPoint(new Vector3(3.19f, 7.03f, 0.02f)); city.Forge = t.TransformPoint(new Vector3(3.19f, 1.42f, -1.14f)); }
                city.Pieces.Add(new Piece { Data = p, View = view, Center = t.TransformPoint(view.Entry.Bounds.center), High = p.Model == "Keep" || p.Model == "Gatehouse" || p.Model == "Works" });
                if (p.Model == "Keep") Lamps.Add(p.At.ToWorld(town.Elevation + 2.6f));
            }
            Lamps.Add(town.Square.ToWorld(town.Elevation + 2.8f));
            Lamps.Add(town.Gate.ToWorld(town.Elevation + 2.8f));
            Lamps.Add(town.Street[1].ToWorld(town.Elevation + 2.8f));
            city.Root.SetActive(false);
            return city;
        }

        static Side Merge(List<(ModelEntry Model, TownPiece Piece)> group, Town town, Transform root)
        {
            var middle = new Vec2(0f, 0f);
            foreach (var g in group) middle += g.Piece.At * (1f / group.Count);
            var center = middle.ToWorld(town.Elevation);
            var side = new Side { Lods = new Mesh[3], Center = center + Vector3.up * 4f };
            for (int lod = 0; lod < 3; lod++)
            {
                var parts = new CombineInstance[group.Count];
                for (int i = 0; i < parts.Length; i++)
                    parts[i] = new CombineInstance { mesh = group[i].Model.Part("Body").Lod(lod), transform = Matrix4x4.TRS(group[i].Piece.At.ToWorld(town.Elevation) - center, Space3.Facade(group[i].Piece.Yaw), Vector3.one) };
                var mesh = side.Lods[lod] = new Mesh { name = "Стена " + lod };
                mesh.CombineMeshes(parts, true, true);
                mesh.UploadMeshData(true);
            }
            side.Renderer = root.MeshChild("Стена", side.Lods[2], group[0].Model.Part("Body").Material, Layers.Static);
            side.Renderer.transform.position = center;
            side.Filter = side.Renderer.GetComponent<MeshFilter>();
            return side;
        }

        static void Box(Transform root, Obb b, float ground, float height)
        {
            var g = root.Child("Преграда");
            g.layer = Layers.Static;
            g.transform.SetPositionAndRotation(b.Center.ToWorld(ground + height * 0.5f - 0.5f), Quaternion.Euler(0f, b.Yaw, 0f));
            g.AddComponent<BoxCollider>().size = new Vector3(b.HalfWidth * 2f, height + 1f, b.HalfDepth * 2f);
        }

        public void Tick(float dt, Vector3 camera, LodProfile profile, float time, Effects effects)
        {
            foreach (var c in _cities)
            {
                if (!c.Root.activeSelf) continue;
                if (c.Sails != null) c.Sails.localRotation = Quaternion.Euler(0f, 0f, time * 14f % 360f);
                for (int i = 0; i < c.Cloths.Count; i++) c.Cloths[i].localRotation = Quaternion.Euler(Mathf.Sin(time * 1.3f + i * 1.7f) * 3.5f, Mathf.Sin(time * 0.8f + i) * 5f, 0f);
                if (c.Chimney == null || (c.Chimney.Value - camera).sqrMagnitude > 90f * 90f) continue;
                c.Smoke += dt * 2.2f;
                if (c.Smoke < 1f) continue;
                c.Smoke -= 1f;
                effects.Smoke(c.Chimney.Value);
                if ((c.Forge.Value - camera).sqrMagnitude < 40f * 40f) effects.Flame(c.Forge.Value, 0.7f, 1f);
            }
            _wait -= dt;
            if (_wait > 0f) return;
            _wait = 0.25f;
            float far = profile.Land + 40f;
            foreach (var c in _cities)
            {
                float d = Vector2.Distance(new Vector2(camera.x, camera.z), new Vector2(c.Town.Center.X, c.Town.Center.Z));
                bool on = d < far + Town.Radius;
                if (c.Root.activeSelf != on) { c.Root.SetActive(on); if (on) Physics.SyncTransforms(); }
                if (!on) continue;
                foreach (var p in c.Pieces)
                {
                    float q = Vector3.Distance(p.Center, camera), size = p.High ? 14f : 5f;
                    p.View.SetLod(q > (p.High ? far : profile.BuildingFar) ? -1 : q < profile.BuildingLod + size ? 0 : q < profile.BuildingLod * 2.6f + size ? 1 : 2, q < profile.ShadowDistance + size);
                }
                foreach (var s in c.Walls)
                {
                    float q = Vector3.Distance(s.Center, camera);
                    int lod = q > far ? -1 : q < profile.BuildingLod + 12f ? 0 : q < profile.BuildingLod * 2.6f + 12f ? 1 : 2;
                    s.Renderer.shadowCastingMode = q < profile.ShadowDistance + 16f ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    if (lod == s.Lod) continue;
                    s.Lod = lod;
                    s.Renderer.enabled = lod >= 0;
                    if (lod >= 0) s.Filter.sharedMesh = s.Lods[lod];
                }
            }
        }

        public Vector3? Lamp(Vec2 p, float range)
        {
            Vector3? best = null;
            foreach (var l in Lamps) { float d = Vec2.Distance(l.ToMap(), p); if (d < range) { range = d; best = l; } }
            return best;
        }

        public void AddNavSources(List<NavMeshBuildSource> sources, Bounds area)
        {
            foreach (var c in _cities)
            {
                if (new Vector2(area.center.x - c.Town.Center.X, area.center.z - c.Town.Center.Z).magnitude > area.extents.x * 1.5f + Town.Radius) continue;
                foreach (var p in c.Town.Pieces)
                    foreach (var b in p.Solid)
                        if (area.Contains(new Vector3(b.Center.X, area.center.y, b.Center.Z)))
                            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(b.HalfWidth * 2f, 5f, b.HalfDepth * 2f), area = NavWorld.Blocked, transform = Matrix4x4.TRS(b.Center.ToWorld(c.Town.Elevation + 1.5f), Quaternion.Euler(0f, b.Yaw, 0f), Vector3.one) });
            }
        }
    }
}
