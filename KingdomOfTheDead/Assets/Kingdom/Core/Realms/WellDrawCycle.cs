using System;

namespace Kotd.Core
{
    /// <summary>Only a deterministic visual lowering/return cycle, not an interaction or grant.
    /// Authored CityLiving well: rope rest is 0.66m, bucket travel 0.48m, winch radius 0.13m.
    /// No allocations, Unity dependency, wall-clock timestamps, or state persisted into saves.</summary>
    public struct WellDrawCycle
    {
        public const float MaxDrop = .48f, RopeLength = .66f, WinchRadius = .13f;
        public const float LowerSeconds = .9f, HoldSeconds = .2f, RaiseSeconds = .9f;
        public const float Duration = LowerSeconds + HoldSeconds + RaiseSeconds;
        public const float ApproachRange = 3f;

        float _elapsed;
        public bool Running { get; private set; }
        public float Drop => Running ? At(_elapsed) : 0f;
        public float RopeScale => 1f + Drop / RopeLength;
        public float WinchDegrees => Drop / WinchRadius * Angles.Rad2Deg;

        public bool Start(bool allowed)
        {
            if (!allowed || Running) return false;
            _elapsed = 0f; Running = true;
            return true;
        }

        public void Cancel() { Running = false; _elapsed = 0f; }

        public void Step(float dt, bool allowed)
        {
            if (!Running) return;
            if (!allowed || float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
            { Cancel(); return; }
            _elapsed += dt;
            if (_elapsed >= Duration) Cancel();
        }

        public static bool WithinApproach(Vec2? actor, Vec2 approach) =>
            actor.HasValue && Vec2.SqrDistance(actor.Value, approach) <= ApproachRange * ApproachRange;

        /// <summary>Continuous descent, brief hold and return. Rest at both ends.</summary>
        public static float At(float t)
        {
            if (float.IsNaN(t) || float.IsInfinity(t) || t <= 0f || t >= Duration) return 0f;
            if (t < LowerSeconds) return MaxDrop * Ease(t / LowerSeconds);
            if (t <= LowerSeconds + HoldSeconds) return MaxDrop;
            return MaxDrop * Ease((Duration - t) / RaiseSeconds);
        }

        static float Ease(float t) { t = Num.Clamp01(t); return t * t * (3f - 2f * t); }
    }
}
