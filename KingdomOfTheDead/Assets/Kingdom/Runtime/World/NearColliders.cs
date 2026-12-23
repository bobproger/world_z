using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using EntityId = Kotd.Core.EntityId;

namespace Kotd.Game
{
    /// <summary>
    /// Коллайдеры деревьев, камней и предметов только рядом с героем. На карте 144 тысячи объектов,
    /// держать коллайдер у каждого телефон не сможет, а упереться герой может лишь в ближайшие.
    /// </summary>
    public sealed class NearColliders
    {
        const float Radius = 15f, Step = 3f;
        readonly GameMap _map;
        readonly FieldRenderer _field;
        readonly FieldStreamer _stream;
        readonly Transform _root;
        readonly List<CapsuleCollider> _capsules = new List<CapsuleCollider>();
        readonly List<BoxCollider> _boxes = new List<BoxCollider>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>(), _rocks = new List<VhmpRecord>();
        readonly Dictionary<int, List<PropPlacement>> _props = new Dictionary<int, List<PropPlacement>>();
        int _usedCapsules, _usedBoxes;
        Vec2 _center = new Vec2(-99999, 0);
        public bool Dirty = true;
        /// <summary>Что осталось от камня, который начали бить; null — он целый.</summary>
        public System.Func<EntityId, Bounds?> Shape;

        public NearColliders(GameMap map, FieldRenderer field, FieldStreamer stream, Transform parent)
        {
            _map = map; _field = field; _stream = stream;
            _root = parent.Child("Коллайдеры рядом").transform;
            foreach (var p in stream.PropTable)
            {
                if (MapData.SolidRadius(p.Model) <= 0f && !MapData.IsSolidFurniture(p.Model)) continue;
                int key = Key(p.Position);
                if (!_props.TryGetValue(key, out var list)) _props[key] = list = new List<PropPlacement>();
                list.Add(p);
            }
        }

        static int Key(Vec2 p) => (int)((p.Z + 960f) / Radius) << 12 | (int)((p.X + 1280f) / Radius);

        public void Tick(Vec2 hero, GameSession session)
        {
            if (!Dirty && Vec2.Distance(hero, _center) < Step) return;
            Dirty = false;
            _center = hero;
            _usedCapsules = _usedBoxes = 0;
            _trees.Clear();
            _rocks.Clear();
            _map.Nearby(hero, Radius, _trees, _rocks);
            foreach (var t in _trees)
            {
                var state = session.Harvest.StateOf(t.Id);
                if (state == HarvestState.Removed) continue;
                var s = _map.SpeciesOf(t);
                float r = s.Trunk * t.Scale;
                if (state == HarvestState.Intact) Trunk(t.Position.ToWorld(t.Elevation), r, 6f);
                else Box(t.Position.ToWorld(t.Elevation), Quaternion.identity, new Vector3(0f, s.Cut * t.Scale * 0.5f, 0f), new Vector3(r * 1.7f, s.Cut * t.Scale, r * 1.7f));
            }
            foreach (var r in _rocks)
                if (session.Harvest.StateOf(r.Id) != HarvestState.Removed) Model(_map.NameOf(r), r.Position, r.Elevation, r.YawDeg, r.Scale, 0.82f, Shape?.Invoke(r.Id));
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (_props.TryGetValue(Key(hero + new Vec2(dx * Radius, dz * Radius)), out var list))
                        foreach (var p in list)
                            if (Vec2.SqrDistance(hero,p.Position)<(Radius+3f)*(Radius+3f) && !FieldStreamer.IsTaken(session,p)) Model(p.Model,p.Position,p.Elevation,p.YawDeg,p.Scale,.94f);
            for (int i = _usedCapsules; i < _capsules.Count; i++) _capsules[i].enabled = false;
            for (int i = _usedBoxes; i < _boxes.Count; i++) _boxes[i].enabled = false;
        }

        void Trunk(Vector3 position, float radius, float height)
        {
            if (_usedCapsules == _capsules.Count) _capsules.Add(Create("Ствол").AddComponent<CapsuleCollider>());
            var c = _capsules[_usedCapsules++];
            c.transform.position = position;
            c.radius = radius;
            c.height = height;
            c.center = new Vector3(0f, height * 0.5f - 0.6f, 0f);
            c.enabled = true;
        }

        void Model(string model, Vec2 p, float elevation, float yaw, float scale, float shrink, Bounds? shape = null)
        {
            var entry = _field.Entry(model);
            if (entry == null) return;
            var b = shape ?? entry.Bounds;
            Box(p.ToWorld(elevation), Space3.FromMap(yaw), b.center * scale, new Vector3(b.size.x * shrink, b.size.y, b.size.z * shrink) * scale);
        }

        void Box(Vector3 position, Quaternion rotation, Vector3 center, Vector3 size)
        {
            if (_usedBoxes == _boxes.Count) _boxes.Add(Create("Предмет").AddComponent<BoxCollider>());
            var b = _boxes[_usedBoxes++];
            b.transform.SetPositionAndRotation(position, rotation);
            b.center = center;
            b.size = size;
            b.enabled = true;
        }

        GameObject Create(string name) { var g = _root.Child(name); g.layer = Layers.Nature; return g; }
    }
}
