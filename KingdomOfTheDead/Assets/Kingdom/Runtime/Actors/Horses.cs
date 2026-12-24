using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Все лошади на сцене: конь героя, кони друзей, приручённые и дикие.</summary>
    public sealed class Horses
    {
        public readonly SteedActor[] All;
        readonly GameSession _s;

        public Horses(GameContent content, GameMap map, GameSession session, Transform parent)
        {
            _s = session;
            All = new SteedActor[session.Stud.All.Count];
            for (int i = 0; i < All.Length; i++) All[i] = new SteedActor(content, map, session, session.Stud.All[i], parent);
        }

        /// <summary>Конь героя этого телефона.</summary>
        public SteedActor Mine => All[_s.Steed.Index];
        /// <summary>Конь, на котором сейчас друг.</summary>
        public SteedActor Of(Companion who) { var h = _s.Stud.Of(who); return h != null ? All[h.Index] : Mine; }

        public void Tick(float dt, NavWorld nav) { foreach (var h in All) h.Tick(dt, nav); }

        public void Show(Vector3 hand, float held) { var mine = Mine; foreach (var h in All) h.Show(hand, h == mine ? held : 0f); }

        public void Detail(Vector3 eye, LodProfile profile) { foreach (var h in All) h.Detail(Vector3.Distance(h.Transform.position, eye), profile); }

        /// <summary>Проходит ли кто-нибудь из них сейчас через эти ворота и с какой стороны.</summary>
        public int Passing(Building b) { foreach (var h in All) { int side = h.Passing(b); if (side != 0) return side; } return 0; }

        /// <summary>Ближайшая к точке: чей голос слышен.</summary>
        public SteedActor Near(Vec2 p)
        {
            SteedActor best = null;
            float far = float.MaxValue;
            foreach (var h in All) { float d = Vec2.SqrDistance(h.Steed.Position, p); if (d < far) { far = d; best = h; } }
            return best;
        }

        public void Dispose() { foreach (var h in All) h.Dispose(); }
    }
}
