using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Kotd.Game
{
    /// <summary>Мосты через реки новых земель и скалы на горных кручах. Стоят всегда, рисуются только те, что видно.</summary>
    public sealed class Landmarks
    {
        sealed class Thing { public ModelView View; public GameObject Root; public Vector3 Center; public float Size; }

        /// <summary>На какой высоте в модели лежит настил.</summary>
        static float Planks(Deck b) => b.Half > 7f ? 3.53f : 2.35f;

        readonly List<Thing> _things = new List<Thing>();
        readonly List<Deck> _bridges;
        float _wait;

        public Landmarks(GameContent content, GameMap map, Transform parent)
        {
            var root = parent.Child("Мосты и скалы").transform;
            _bridges = map.Bridges;
            foreach (var b in _bridges) Add(content.Realm(b.Model), root, Pose(b) * new Vector3(0f, -Planks(b), 0f) + Middle(b), Pose(b), 1f, b.Half);
            foreach (var c in map.Cliffs) Add(content.Realm(c.Model), root, c.Position.ToWorld(c.Elevation), Space3.Facade(c.Yaw), c.Scale, 8f * c.Scale);
            Physics.SyncTransforms();
        }

        void Add(ModelEntry model, Transform root, Vector3 at, Quaternion turn, float scale, float size)
        {
            var t = root.Child(model.Name).transform;
            t.SetPositionAndRotation(at, turn);
            t.localScale = Vector3.one * scale;
            var view = new ModelView(model, t, Layers.Static);
            view.AddMeshCollider("Body");
            _things.Add(new Thing { View = view, Root = t.gameObject, Center = t.TransformPoint(model.Bounds.center), Size = size });
        }

        static Vector3 Middle(Deck b) => b.Center.ToWorld((b.Low + b.High) * 0.5f);
        static Quaternion Pose(Deck b) => Quaternion.LookRotation(Vec2.FromYaw(b.Yaw).ToWorld(0f) * (b.Half * 2f) + Vector3.up * (b.High - b.Low));

        public void Tick(float dt, Vector3 camera, LodProfile profile)
        {
            _wait -= dt;
            if (_wait > 0f) return;
            _wait = 0.3f;
            foreach (var t in _things)
            {
                float d = Vector3.Distance(t.Center, camera), far = t.Size > 7f ? profile.Land : profile.BuildingFar;
                bool on = d < far + 30f;
                if (t.Root.activeSelf != on) t.Root.SetActive(on);
                if (on) t.View.SetLod(d > far + t.Size ? -1 : d < profile.BuildingLod + t.Size ? 0 : d < profile.BuildingLod * 2.6f + t.Size ? 1 : 2, d < profile.ShadowDistance + t.Size);
            }
        }

        public void AddNavSources(List<NavMeshBuildSource> sources, Bounds area)
        {
            foreach (var b in _bridges)
                if (area.Contains(new Vector3(b.Center.X, area.center.y, b.Center.Z)))
                    sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(b.Wide * 2f, 0.3f, b.Half * 2f), area = 0, transform = Matrix4x4.TRS(Middle(b) + Pose(b) * new Vector3(0f, -0.15f, 0f), Pose(b), Vector3.one) });
        }
    }
}
