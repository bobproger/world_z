using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Kotd.Game
{
    /// <summary>Дома Старого Брода: в них можно войти, двери открываются и помнят своё состояние по ID дома.</summary>
    public sealed class Village
    {
        sealed class House { public SettlementBuilding Data; public ModelView View; public Vector3 Center; public bool Moving; public BoxCollider Ramp; }

        readonly List<House> _houses = new List<House>();
        float _wait;
        public bool DoorsChanged;
        /// <summary>Города соседей: ни старому Броду, ни герою не принадлежат, но стены у них такие же настоящие.</summary>
        public readonly Towns Towns;
        public readonly Landmarks Landmarks;

        public Village(GameContent content, GameMap map, Transform parent)
        {
            var root = parent.Child("Старый Брод").transform;
            Towns = new Towns(content, map, parent);
            Landmarks = new Landmarks(content, map, parent);
            foreach (var h in map.Village)
            {
                ModelEntry entry = null;
                foreach (var m in content.Houses) if (m.Name == h.Model) entry = m;
                if (entry == null) { Debug.LogError("Нет модели дома " + h.Model); continue; }
                var t = root.Child(h.Id).transform;
                t.SetPositionAndRotation(h.Position.ToWorld(h.Elevation), Space3.FromMap(h.YawDeg));
                t.localScale = Vector3.one * h.Scale;
                var view = new ModelView(entry, t, Layers.Static);
                view.AddMeshCollider("Body");
                view.AddBoxCollider("Door");
                _houses.Add(new House { Data = h, View = view, Center = t.TransformPoint(entry.Bounds.center) });
            }
            Physics.SyncTransforms();
            foreach (var h in _houses)
                if (h.View.HasDoor) h.Ramp = Doorstep.Create(root, "Скат " + h.Data.Id, map, h.Data.Door, h.Data.Outward, Doorstep.Width(h.View.Entry.Part("Door"), h.Data.Scale), Layers.Static);
        }

        public void Tick(float dt, Vector3 camera, LodProfile profile, GameSession session)
        {
            foreach (var h in _houses)
            {
                bool moving = h.View.MoveDoor(session != null && session.Opened.Contains(h.Data.Id), dt);
                if (h.Moving && !moving) DoorsChanged = true;
                h.Moving = moving;
            }
            _wait -= dt;
            if (_wait > 0f) return;
            _wait = 0.25f;
            foreach (var h in _houses)
            {
                float d = Vector3.Distance(h.Center, camera);
                h.View.SetLod(d > profile.BuildingFar ? -1 : d < profile.BuildingLod ? 0 : 1, d < profile.ShadowDistance + 8f);
            }
        }

        public void AddNavSources(List<NavMeshBuildSource> sources, Bounds area)
        {
            Towns.AddNavSources(sources, area);
            Landmarks.AddNavSources(sources, area);
            foreach (var h in _houses)
            {
                if (!area.Contains(new Vector3(h.Center.x, area.center.y, h.Center.z))) continue;
                var body = h.View.Entry.Part("Body");
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = body.Lod(1), transform = h.View.Root.localToWorldMatrix, area = 0 });
                if (h.Ramp != null) sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = h.Ramp.size, transform = h.Ramp.transform.localToWorldMatrix, area = 0 });
                if (!h.View.HasDoor) continue;
                // Пол внутри дома помечен отдельно: коню туда нельзя. Крыльцо остаётся снаружи.
                var room = h.Data.Footprint;
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.ModifierBox, size = new Vector3(room.HalfWidth * 2f - 0.3f, 6f, room.HalfDepth * 2f - 0.3f), area = NavWorld.Indoors,
                    transform = Matrix4x4.TRS(room.Center.ToWorld(h.Data.Elevation + 1.5f), Quaternion.Euler(0f, room.Yaw, 0f), Vector3.one)
                });
                if (h.View.DoorOpen > 0.5f) continue;
                var door = h.View.Entry.Part("Door");
                var leaf = h.View.Renderer("Door").transform;
                var b = door.Lods[0].bounds;
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, size = Vector3.Max(b.size, Vector3.one * 0.3f), area = NavWorld.Blocked,
                    transform = leaf.localToWorldMatrix * Matrix4x4.Translate(b.center)
                });
            }
        }
    }
}
