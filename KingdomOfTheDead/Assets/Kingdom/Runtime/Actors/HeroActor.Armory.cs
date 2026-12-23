using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    public sealed partial class HeroActor
    {
        ItemId _armed;
        float _held;
        float _rangedReadyAt;
        public bool Aiming => _mode == Mode.Aim;
        bool UsingBallista => _s.HeroStation?.Def.Type == BuildingType.Ballista;
        ItemId CurrentRanged => UsingBallista ? ItemId.Crossbow : _s.Hero.Tool;
        float RequiredCharge => UsingBallista ? SiegeRules.ChargeSeconds : ArmoryRules.Charge(_armed);
        public float AimCharge => Aiming ? Mathf.Clamp01(_held / RequiredCharge) : 0f;

        bool StartAim(float yaw, float pitch)
        {
            var h = _s.Hero;
            if (_s.Ammo(CurrentRanged) <= 0 || _time < _rangedReadyAt) return false;
            h.Yaw = yaw;
            _armed = CurrentRanged;
            _held = 0f;
            _velocity = _push = default;
            _shownSpeed = 0f;
            _mode = Mode.Aim;
            _s.UseArmory(ArmoryAction.Begin, _armed, 0, yaw, pitch);
            PlayArmory("Charge", 0f);
            return true;
        }

        void Aim(float dt, Controls c, float yaw, float pitch)
        {
            var h = _s.Hero;
            if (c.AttackCancelled || c.Block || c.Jump || (_s.HeroStation == null && !Grounded) || CurrentRanged != _armed || _held > 14.8f)
            { CancelArmory(); return; }

            h.Yaw = yaw;
            _velocity = _push = default;
            if (c.AttackReleased)
            {
                if (AimCharge < 1f) { CancelArmory(); return; }
                _s.UseArmory(ArmoryAction.Release, _armed, AimTarget(yaw, pitch), yaw, pitch);
                _rangedReadyAt = _time + (UsingBallista ? SiegeRules.RecoverSeconds : Mathf.Max(ArmoryRules.Recovery(_armed), ArmoryRules.ReleaseSeconds(_armed)));
                _mode = Mode.RangedRelease;
                _length = 0f;
                PlayArmory("Release", 1f);
                return;
            }

            if (!c.AttackHeld) { CancelArmory(); return; }
            float start = _held;
            _held += dt;
            float charge = RequiredCharge;
            if (start < charge && _held >= charge) PlayArmory("Aim", 0f);
            if (_held < charge)
            {
                var clip = _look.ArmoryClip(_armed, "Charge", UsingBallista);
                if (clip != null) _player.Time = _held / charge * clip.length;
            }
        }

        int AimTarget(float yaw, float pitch)
        {
            var h = _s.Hero;
            var origin = UsingBallista ? _s.HeroStation.Position + Vec2.FromYaw(yaw) * 1.75f : h.Position;
            float elevation = UsingBallista ? _s.HeroStation.Elevation + .64f : h.Elevation;
            float best = float.MaxValue;
            int id = 0;
            foreach (var e in _s.Enemies)
            {
                if (!GameSession.AimsAt(origin, elevation, yaw, pitch, _armed, e, UsingBallista) ||
                    Physics.Linecast(origin.ToWorld(elevation + 1.2f), e.Position.ToWorld(e.Elevation + .95f), Layers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                var offset = e.Position - origin;
                float vertical = Mathf.Atan2(e.Elevation - elevation - .25f, offset.Length) * Mathf.Rad2Deg;
                float score = Mathf.Abs(Angles.Delta(yaw, offset.Yaw)) + Mathf.Abs(pitch - vertical) + offset.Length * .08f;
                if (score >= best) continue;
                best = score;
                id = e.Id;
            }
            foreach (var d in _s.Sky.Dragons)
            {
                if (!GameSession.AimsAt(origin, elevation, yaw, pitch, _armed, d, UsingBallista) ||
                    Physics.Linecast(origin.ToWorld(elevation + 1.2f), d.Position.ToWorld(d.Elevation), Layers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                var offset = d.Position - origin;
                float vertical = Mathf.Atan2(d.Elevation - elevation - 1.2f, offset.Length) * Mathf.Rad2Deg;
                float score = Mathf.Abs(Angles.Delta(yaw, offset.Yaw)) + Mathf.Abs(pitch - vertical) * 0.6f + offset.Length * .05f;
                if (score >= best) continue;
                best = score;
                id = d.AimId;
            }
            foreach (var b in _s.Wild.Beasts)
            {
                if (!GameSession.AimsAt(origin, elevation, yaw, pitch, _armed, b, UsingBallista) ||
                    Physics.Linecast(origin.ToWorld(elevation + 1.2f), b.Position.ToWorld(b.Elevation + b.Def.Aim), Layers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                var offset = b.Position - origin;
                float vertical = Mathf.Atan2(b.Elevation - elevation - .6f, offset.Length) * Mathf.Rad2Deg;
                // Мертвец важнее оленя: при равном прицеле стрела уходит во врага.
                float score = 6f + Mathf.Abs(Angles.Delta(yaw, offset.Yaw)) + Mathf.Abs(pitch - vertical) + offset.Length * .08f;
                if (score >= best) continue;
                best = score;
                id = b.AimId;
            }
            return id;
        }

        void RangedRelease(float dt, Controls c)
        {
            _length += dt;
            if (_length >= ArmoryRules.ReleaseSeconds(_armed) || c.AttackCancelled || CurrentRanged != _armed)
            { _armed = ItemId.None; _buffer = 0f; EndAction(.12f); }
        }

        void PlayArmory(string phase, float speed)
        {
            var clip = _look.ArmoryClip(_armed, phase, UsingBallista);
            if (clip != null) _player.Play(clip, .08f, UsingBallista && phase == "Release" ? clip.length / ArmoryRules.ReleaseSeconds(_armed) : speed);
            else _player.Stop(.1f);
        }

        public void CancelArmory()
        {
            if (Aiming) _s.UseArmory(ArmoryAction.Cancel, _armed, 0, 0f, 0f);
            else if (_mode != Mode.RangedRelease) return;
            _armed = ItemId.None;
            _buffer = 0f;
            EndAction(.12f);
        }
    }
}
