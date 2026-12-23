using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>Модель дома или постройки на сцене: детализация по расстоянию, створка на шарнире, коллайдеры.</summary>
    public sealed class ModelView
    {
        sealed class Piece { public ModelPart Part; public MeshFilter Filter; public MeshRenderer Renderer; }

        public readonly ModelEntry Entry;
        public readonly Transform Root;
        readonly List<Piece> _pieces = new List<Piece>();
        readonly Transform _hinge;
        readonly ModelPart _door;
        float _open;
        /// <summary>У ворот створка ходит в обе стороны: сколько градусов назад, в сторону от фасада.</summary>
        readonly float _backward;
        bool _back;
        int _lod = -2;
        bool _shadows = true;

        public ModelView(ModelEntry entry, Transform root, int layer)
        {
            Entry = entry;
            Root = root;
            foreach (var part in entry.Parts)
            {
                var r = root.MeshChild(part.Role, part.Lods[0], part.Material, layer);
                r.transform.localPosition = part.Pivot;
                _pieces.Add(new Piece { Part = part, Filter = r.GetComponent<MeshFilter>(), Renderer = r });
                if (part.Role != "Door") continue;
                _hinge = r.transform;
                _door = part;
                _hinge.localRotation = Quaternion.Euler(0f, part.Shut, 0f);
                if (part.Shut == 0f) _backward = part.Lods[0].bounds.center.x >= 0f ? -Mathf.Abs(part.Open) : Mathf.Abs(part.Open);
            }
            SetLod(0, true);
        }

        public bool HasDoor => _door != null;
        /// <summary>0 — закрыта, 1 — открыта.</summary>
        public float DoorOpen => _open;

        public Renderer Renderer(string role)
        {
            foreach (var p in _pieces) if (p.Part.Role == role) return p.Renderer;
            return null;
        }

        /// <summary>lod −1 скрывает модель; тени дальше их дальности не считаются.</summary>
        public void SetLod(int lod, bool shadows)
        {
            if (lod == _lod && shadows == _shadows) return;
            _lod = lod;
            _shadows = shadows;
            foreach (var p in _pieces)
            {
                p.Renderer.enabled = lod >= 0;
                p.Renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (lod >= 0) p.Filter.sharedMesh = p.Part.Lod(lod);
            }
        }

        public void SetMaterial(Material material) { foreach (var p in _pieces) p.Renderer.sharedMaterial = material; }

        /// <summary>Двигает створку к нужному положению. back — ворота открываются от фасада, а не к нему. true — створка ещё в пути.</summary>
        public bool MoveDoor(bool open, float dt, bool back = false)
        {
            float target = open ? 1f : 0f;
            if (_door == null || _open == target) return false;
            if (_open <= 0f) _back = back;
            float wide = _backward == 0f ? _door.Open : _back ? _backward : -_backward;
            _open = Mathf.MoveTowards(_open, target, dt / 0.55f);
            _hinge.localRotation = Quaternion.Euler(0f, Mathf.Lerp(_door.Shut, wide, Mathf.SmoothStep(0f, 1f, _open)), 0f);
            return _open != target;
        }

        /// <summary>Точные стены по модели: внутрь дома можно войти, сквозь стену — нет.</summary>
        public void AddMeshCollider(string role)
        {
            foreach (var p in _pieces)
                if (p.Part.Role == role) p.Renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = p.Part.Lods[0];
        }

        /// <summary>Коробка по габаритам части; у створки она поворачивается вместе с ней.</summary>
        public void AddBoxCollider(string role)
        {
            foreach (var p in _pieces)
            {
                if (p.Part.Role != role) continue;
                var box = p.Renderer.gameObject.AddComponent<BoxCollider>();
                var b = p.Part.Lods[0].bounds;
                box.center = b.center;
                box.size = Vector3.Max(b.size, Vector3.one * 0.08f);
            }
        }
    }
}
