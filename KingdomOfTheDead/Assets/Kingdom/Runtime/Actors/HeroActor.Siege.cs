using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    public sealed partial class HeroActor
    {
        float _stationTween, _stationDuration;
        Vector3 _stationFrom, _stationTo, _ladderFoot, _ladderTop;
        bool _climbingIn, _atLadder;
        AnimationClip _ladderClip;
        Building _animationStation;
        public bool StationTransition => _stationTween > 0f;

        void SetStationFeet(Vector3 feet)
        {
            if (_controller.enabled) _controller.enabled = false;
            Transform.position = feet;
        }

        void BeginStationTransition(Building b, StationAnchor endpoint)
        {
            CancelArmory();
            EndAction(.11f);
            _velocity = _push = default;
            _vy = _shownSpeed = 0f;
            var previous = _animationStation;
            _animationStation = b;
            _climbingIn = b != null;
            _stationFrom = Transform.position;
            _stationTo = endpoint.Hold.ToWorld(endpoint.Deck);
            var target = b ?? previous;
            _atLadder = target != null && target.Def.Type == BuildingType.Tower && target.IsAlive;
            _ladderClip = null;
            if (_atLadder)
            {
                var ladder = _s.Anchor(target);
                var outside = (ladder.Entry - target.Position).Normalized;
                _ladderFoot = (target.Position + outside * 1.76f).ToWorld(ladder.Floor);
                _ladderTop = (target.Position + outside * 1.14f).ToWorld(ladder.Deck);

                _s.Hero.Yaw = (target.Position - ladder.Entry).Yaw;
                _ladderClip = _look.StationClip(_climbingIn);
                if (_ladderClip != null) _player.Play(_ladderClip, .06f, 0f);
            }
            _stationDuration = _atLadder ? (_climbingIn ? SiegeRules.ClimbSeconds : SiegeRules.DescendSeconds) : target?.Def.Type == BuildingType.Tower ? .65f : .18f;
            _stationTween = !_s.Hero.Alive || Vector3.Distance(_stationFrom, _stationTo) <= .16f ? 0f : _stationDuration;
            SetStationFeet(_stationTween > 0f ? _stationFrom : _stationTo);
            if (_stationTween <= 0f && b == null) _controller.enabled = _s.Hero.Alive;
        }

        Vector3 StationPath(float t)
        {
            if (!_atLadder) return Vector3.Lerp(_stationFrom, _stationTo, Mathf.SmoothStep(0f, 1f, t));
            var first = _climbingIn ? _ladderFoot : _ladderTop;
            var second = _climbingIn ? _ladderTop : _ladderFoot;
            if (t < .15f) return Vector3.Lerp(_stationFrom, first, t / .15f);
            if (t < .82f) return Vector3.Lerp(first, second, (t - .15f) / .67f);
            return Vector3.Lerp(second, _stationTo, (t - .82f) / .18f);
        }

        bool TickStation(float dt, Controls c, float yaw, float pitch)
        {
            var at = _s.HeroStation;
            if (_stationTween <= 0f && at == null) return false;
            if (_stationTween > 0f)
            {
                _stationTween = Mathf.Max(0f, _stationTween - dt);
                float t = 1f - _stationTween / _stationDuration;
                SetStationFeet(StationPath(t));
                if (_ladderClip != null)
                {
                    float phase = Mathf.Clamp01((t - .15f) / .67f);
                    _player.Time = (phase >= 1f ? .999f : Mathf.Repeat(phase * 2f, 1f)) * _ladderClip.length;
                }
                if (_stationTween <= 0f)
                {
                    _ladderClip = null;
                    EndAction(.12f);
                    if (at == null) { _controller.enabled = true; _airTime = 0f; }
                }
                Show(dt);
                return true;
            }
            _velocity = _push = default;
            _airTime = 0f;
            _shownSpeed = 0f;
            yaw = SiegeRules.Aim(at, yaw);
            if (at.Def.Type == BuildingType.Ballista) _s.Hero.Yaw = yaw;
            if (_mode == Mode.Aim) Aim(dt, c, default, yaw, pitch);
            else if (_mode == Mode.RangedRelease) RangedRelease(dt, c, default, yaw, pitch);
            else if (_mode == Mode.Move && ArmoryRules.Ranged(CurrentRanged) && c.Attack && c.AttackHeld && !c.AttackCancelled && !c.Block)
                StartAim(yaw, pitch);
            else if (_mode == Mode.Flinch) Flinch(dt, c);
            Show(dt);
            return true;
        }
    }
}
