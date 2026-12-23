using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Намеченное для строителей: прозрачная постройка стоит на своём месте, а настоящая поднимается внутри неё с каждым ударом молотка.
    /// </summary>
    public sealed class PlanView
    {
        sealed class View { public Plan Plan; public Transform Root, Rising; public ModelView Ghost, Solid; public float Shown; }

        readonly GameContent _content;
        readonly Settlement _folk;
        readonly Transform _root;
        readonly List<View> _views = new List<View>();
        int _version = -1;
        float _wait;

        public PlanView(GameContent content, Settlement folk, Transform parent)
        {
            _content = content; _folk = folk;
            _root = parent.Child("Планы").transform;
        }

        public void Tick(float dt, Vector3 camera, LodProfile profile)
        {
            if (_version != _folk.PlansVersion) Sync();
            foreach (var v in _views)
            {
                if (v.Shown >= v.Plan.Progress) continue;
                v.Shown = Mathf.MoveTowards(v.Shown, v.Plan.Progress, dt * 0.5f);
                if (v.Solid == null)
                {
                    v.Rising = v.Root.Child("Стройка").transform;
                    v.Solid = new ModelView(_content.Building(v.Plan.Site.Def.Type), v.Rising, Layers.Ghost);
                    _wait = 0f;
                }
                v.Rising.localScale = new Vector3(1f, Mathf.Lerp(0.04f, 1f, v.Shown), 1f);
            }
            _wait -= dt;
            if (_wait > 0f) return;
            _wait = 0.3f;
            foreach (var v in _views)
            {
                float d = Vector3.Distance(v.Root.position, camera);
                int lod = d > profile.BuildingFar * 0.5f ? -1 : 1;
                v.Ghost.SetLod(lod, false);
                v.Solid?.SetLod(lod, false);
            }
        }

        void Sync()
        {
            _version = _folk.PlansVersion;
            for (int i = _views.Count - 1; i >= 0; i--)
            {
                if (_folk.Plans.Contains(_views[i].Plan)) continue;
                Object.Destroy(_views[i].Root.gameObject);
                _views.RemoveAt(i);
            }
            foreach (var p in _folk.Plans)
            {
                if (_views.Exists(v => v.Plan == p)) continue;
                var t = _root.Child("План: " + p.Site.Def.Name).transform;
                t.SetPositionAndRotation(p.Site.Position.ToWorld(p.Site.Elevation), Space3.Facade(p.Site.Yaw));
                var ghost = new ModelView(_content.Building(p.Site.Def.Type), t, Layers.Ghost);
                ghost.SetMaterial(_content.GhostPlan);
                ghost.SetLod(1, false);
                _views.Add(new View { Plan = p, Root = t, Ghost = ghost });
                _wait = 0f;
            }
        }
    }
}
