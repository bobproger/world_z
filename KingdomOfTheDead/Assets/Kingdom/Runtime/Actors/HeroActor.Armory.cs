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
        public float AimCharge => Aiming ? Mathf.Clamp01(_held / ArmoryRules.Charge(_armed)) : 0f;

        bool StartAim(float yaw, float pitch)
        {
            var h = _s.Hero;
            if (_s.Ammo(h.Tool) <= 0 || _time < _rangedReadyAt) return false;
            h.Yaw = yaw;
            _armed = h.Tool;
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
            if (c.AttackCancelled || c.Block || c.Jump || !Grounded || h.Tool != _armed || _held > 14.8f)
            { CancelArmory(); return; }

            h.Yaw = yaw;
            _velocity = _push = default;
            if (c.AttackReleased)
            {
                if (AimCharge < 1f) { CancelArmory(); return; }
                _s.UseArmory(ArmoryAction.Release, _armed, AimTarget(yaw, pitch), yaw, pitch);
                _rangedReadyAt = _time + Mathf.Max(ArmoryRules.Recovery(_armed), ArmoryRules.ReleaseSeconds(_armed));
                _mode = Mode.RangedRelease;
                _length = 0f;
                PlayArmory("Release", 1f);
                return;
            }

            if (!c.AttackHeld) { CancelArmory(); return; }
            float start = _held;
            _held += dt;
            float charge = ArmoryRules.Charge(_armed);
            if (start < charge && _held >= charge) PlayArmory("Aim", 0f);
            if (_held < charge)
            {
                var clip = _look.ArmoryClip(_armed, "Charge");
                if (clip != null) _player.Time = _held / charge * clip.length;
            }
        }

        int AimTarget(float yaw, float pitch)
        {
            var h = _s.Hero;
            float best = float.MaxValue;
            int id = 0;
            foreach (var e in _s.Enemies)
            {
                if (!GameSession.AimsAt(h.Position, h.Elevation, yaw, pitch, _armed, e) || !Sees(e.Position, e.Elevation + .6f)) continue;
                var offset = e.Position - h.Position;
                float vertical = Mathf.Atan2(e.Elevation - h.Elevation - .25f, offset.Length) * Mathf.Rad2Deg;
                float score = Mathf.Abs(Angles.Delta(yaw, offset.Yaw)) + Mathf.Abs(pitch - vertical) + offset.Length * .08f;
                if (score >= best) continue;
                best = score;
                id = e.Id;
            }
            return id;
        }

        void RangedRelease(float dt, Controls c)
        {
            _length += dt;
            if (_length >= ArmoryRules.ReleaseSeconds(_armed) || c.AttackCancelled || _s.Hero.Tool != _armed)
            { _armed = ItemId.None; _buffer = 0f; EndAction(.12f); }
        }

        void PlayArmory(string phase, float speed)
        {
            var clip = _look.ArmoryClip(_armed, phase);
            if (clip != null) _player.Play(clip, .08f, speed);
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
