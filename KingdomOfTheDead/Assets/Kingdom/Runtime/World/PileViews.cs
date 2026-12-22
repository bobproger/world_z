using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Вещи на земле: мешок там, где лежит кучка из состояния партии.</summary>
    public sealed class PileViews
    {
        readonly Dictionary<int, GameObject> _views = new Dictionary<int, GameObject>();
        readonly ModelEntry _sack;
        readonly Transform _root;
        readonly GameMap _map;

        public PileViews(FieldRenderer field, GameMap map, GameSession session, Transform parent)
        {
            _sack = field.Entry("Sack_01");
            _map = map;
            _root = parent.Child("Вещи на земле").transform;
            foreach (var p in session.Piles) Add(p);
            session.PileAdded += Add;
            session.PileRemoved += p => { if (_views.TryGetValue(p.Id, out var g)) { Object.Destroy(g); _views.Remove(p.Id); } };
        }

        void Add(Pile p)
        {
            if (_sack == null || _views.ContainsKey(p.Id)) return;
            var t = _root.Child("Мешок " + p.Id).transform;
            t.SetPositionAndRotation(p.Position.ToWorld(_map.Elevation(p.Position)), Quaternion.Euler(0f, p.Id * 77f, 0f));
            t.localScale = Vector3.one * 0.7f;
            foreach (var part in _sack.Parts) t.MeshChild(part.Role, part.Lods[0], part.Material, 0).transform.localPosition = part.Pivot;
            _views[p.Id] = t.gameObject;
        }
    }
}
