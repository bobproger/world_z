using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Local cosmetic display of an already-confirmed action. Never creates water, currency, loot,
    /// commands, or messages. Render transforms are cached once when Towns raises the FBX model.</summary>
    sealed class CityWellMotion
    {
        public readonly string StableId;
        readonly Vec2 _approach;
        readonly Transform _root, _bucket, _rope, _winch;
        readonly Renderer _bucketView, _ropeView, _winchView;
        readonly Vector3 _bucketRest, _ropeRest;
        readonly Quaternion _winchRest;
        readonly bool _hasRig;
        WellDrawCycle _cycle;
        int _lod = -2;

        public CityWellMotion(string stableId, Vec2 approach, ModelView view)
        {
            StableId = stableId; _approach = approach; _root = view.Root;
            _bucketView = view.Renderer("Bucket"); _ropeView = view.Renderer("LiftRope"); _winchView = view.Renderer("Winch");
            if (_root == null || _bucketView == null || _ropeView == null || _winchView == null) return;
            _bucket = _bucketView.transform; _rope = _ropeView.transform; _winch = _winchView.transform;
            _bucketRest = _bucket.localPosition; _ropeRest = _rope.localScale; _winchRest = _winch.localRotation;
            _hasRig = true;
        }

        bool Visible => _hasRig && _lod == 0 && _root != null && _root.gameObject.activeInHierarchy &&
            _bucket != null && _rope != null && _winch != null &&
            _bucketView != null && _ropeView != null && _winchView != null &&
            _bucketView.enabled && _ropeView.enabled && _winchView.enabled;

        public bool Start(Vec2? actor)
        {
            // Host action has already been validated by caller. This guard only prevents a stray
            // visual on a hidden model, menu, invalid/destroyed rig or actor who's moved away.
            if (!_cycle.Start(Visible && WellDrawCycle.WithinApproach(actor, _approach))) return false;
            Pose(0f, 1f, 0f);
            return true;
        }

        public void Lod(int lod)
        {
            if (_lod == lod) return;
            Cancel();
            _lod = lod;
        }

        public void Tick(float dt, Vec2? actor)
        {
            if (!_cycle.Running) return;
            _cycle.Step(dt, Visible && WellDrawCycle.WithinApproach(actor, _approach));
            Pose(_cycle.Drop, _cycle.RopeScale, _cycle.WinchDegrees);
        }

        public void Cancel()
        {
            if (!_cycle.Running) return;
            _cycle.Cancel();
            Pose(0f, 1f, 0f);
        }

        void Pose(float drop, float stretch, float degrees)
        {
            // MeshBaker maps author (x,y,z) -> game (x,z,y), tested against all three actual FBX LODs.
            // Scale rope about its top pivot; bucket and its rope end travel down game-local +Y's inverse.
            if (_bucket != null) _bucket.localPosition = _bucketRest - Vector3.up * drop;
            if (_rope != null) _rope.localScale = new Vector3(_ropeRest.x, _ropeRest.y * stretch, _ropeRest.z);
            if (_winch != null) _winch.localRotation = _winchRest * Quaternion.AngleAxis(degrees, Vector3.right);
        }
    }
}
