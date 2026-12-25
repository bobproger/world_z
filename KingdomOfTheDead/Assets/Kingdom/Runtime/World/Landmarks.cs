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
            foreach (var b in _bridges) Add(content.Realm(b.Model), root, Pose(b) * new Vector3(0f, -Planks(b), 0f) + Middle(b), Pose(b), 1f, b.Half, b);
            foreach (var c in map.Cliffs) Add(content.Realm(c.Model), root, c.Position.ToWorld(c.Elevation), Space3.Facade(c.Yaw), c.Scale, 8f * c.Scale);
            Physics.SyncTransforms();
        }

        void Add(ModelEntry model, Transform root, Vector3 at, Quaternion turn, float scale, float size, Deck deck = null)
        {
            var t = root.Child(model.Name).transform;
            t.SetPositionAndRotation(at, turn);
            t.localScale = Vector3.one * scale;
            var view = new ModelView(model, t, Layers.Static);
            if (deck != null && deck.Rise > 0f) Solid(deck, root); else view.AddMeshCollider("Body");
            _things.Add(new Thing { View = view, Root = t.gameObject, Center = t.TransformPoint(model.Bounds.center), Size = size });
        }

        /// <summary>Горбатый мост на ощупь — гладкие плиты и сплошные перила: за щели и тумбы кладки не зацепиться.</summary>
        static void Solid(Deck b, Transform root)
        {
            const int parts = 12;
            Vector3 At(int i) { float along = b.Half * (2f * i / parts - 1f); return (b.Center + Vec2.FromYaw(b.Yaw) * along).ToWorld(b.Height(along)); }
            for (int i = 0; i < parts; i++)
            {
                Vector3 from = At(i), to = At(i + 1);
                var t = root.Child("Настил").transform;
                t.SetPositionAndRotation((from + to) * 0.5f, Quaternion.LookRotation(to - from));
                t.gameObject.layer = Layers.Static;
                float length = Vector3.Distance(from, to) + 0.06f;
                void Box(float x, float y, float wide, float high) { var c = t.gameObject.AddComponent<BoxCollider>(); c.center = new Vector3(x, y, 0f); c.size = new Vector3(wide, high, length); }
                Box(0f, -0.2f, b.Wide * 2f + 0.7f, 0.4f);
                foreach (int side in new[] { -1, 1 }) Box(side * (b.Wide + 0.2f), -0.25f, 0.4f, 2.2f);
            }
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
            {
                if (!area.Contains(new Vector3(b.Center.X, area.center.y, b.Center.Z))) continue;
                // Горбатый настил — цепочка плит, прямой — одна.
                int parts = b.Rise > 0f ? 8 : 1;
                Vector3 At(int i) { float along = b.Half * (2f * i / parts - 1f); return (b.Center + Vec2.FromYaw(b.Yaw) * along).ToWorld(b.Height(along)); }
                for (int i = 0; i < parts; i++)
                {
                    Vector3 from = At(i), to = At(i + 1);
                    var turn = Quaternion.LookRotation(to - from);
                    sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(b.Wide * 2f, 0.3f, Vector3.Distance(from, to) + 0.1f), area = 0, transform = Matrix4x4.TRS((from + to) * 0.5f + turn * new Vector3(0f, -0.15f, 0f), turn, Vector3.one) });
                }
            }
        }
    }
}
