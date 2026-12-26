using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Герой друга: тот же рыцарь, которого ведёт другой телефон. Здесь он повторяет присланные позы и клипы.</summary>
    public sealed class FriendActor
    {
        public readonly Companion Friend;
        public readonly Transform Transform;
        readonly Horses _horses;
        SteedActor _horse => _horses.Of(Friend);
        readonly CharacterBody _body;
        readonly HeroLook _look;
        readonly CapsuleCollider _capsule;
        readonly float[] _gait = new float[4];
        readonly float _breath;
        float _phase, _fall, _sit;
        Soles _soles;
        readonly GameMap _map;
        /// <summary>Нога друга встала на землю: где и на какой скорости.</summary>
        public System.Action<Vector3, float> Stepped;

        public FriendActor(GameContent content, Companion friend, Horses horses, Transform parent, GameMap map)
        {
            _map = map;
            Friend = friend;
            _horses = horses;
            var g = parent.Child("Друг");
            g.layer = Layers.Creatures;
            Transform = g.transform;
            _capsule = g.AddComponent<CapsuleCollider>();
            _capsule.radius = HeroState.Radius;
            _capsule.height = 1.7f;
            _capsule.center = new Vector3(0f, 0.9f, 0f);
            _body = new CharacterBody(content.Hero, Transform);
            _look = new HeroLook(content, _body);
            _breath = content.Hero.Clip("Ride").length;
            _crown = _body.Bone("Head");
            g.SetActive(false);
        }

        /// <summary>Над головой: по самой кости, иначе верхом подпись ложилась бы на грудь.</summary>
        public Vector3 Head => _crown != null ? _crown.position + Vector3.up * 0.5f : _body.Pivot.position + Vector3.up * 2.1f;
        /// <summary>Какой клип играет: для проверки, что друг не скользит.</summary>
        public string Doing => Friend.Riding ? "верхом" : _look.Player.Action > 0 ? "клип " + _look.Player.Action : Friend.Shown.Speed > 0.2f ? "шаг" : "стоит";
        /// <summary>Где у друга меч и бьёт ли он сейчас: для проверки игры вдвоём.</summary>
        public string Sword => _look.Sword;
        public bool Acting => _look.Player.Action > 0 || _look.Player.Upper > 0;
        bool Seated => Friend.Riding && Friend.Alive;

        public void Tick(float dt)
        {
            if (Transform.gameObject.activeSelf != Friend.Here) Transform.gameObject.SetActive(Friend.Here);
            if (!Friend.Here) return;
            var s = Friend.Shown;
            var player = _look.Player;
            _body.Tick(dt);
            _look.Hold(s.Tool, s.Has(Snap.Ballista) || Seated || _look.IsStationAction(s.Act), Seated && s.Act == 0);
            Transform.position = s.Position.ToWorld(s.Elevation);
            bool solid = Friend.Alive && !Seated;
            if (_capsule.enabled != solid) _capsule.enabled = solid;
            _body.Pivot.localPosition = Vector3.zero;
            if (!Friend.Alive) { Fall(dt); return; }
            if (_fall > 0f) _fallen?.Restore();
            _fall = 0f;
            _body.Pivot.localRotation = Quaternion.Euler(0f, s.Yaw, 0f);

            HeroMotion.Blend(s.Speed, _gait, out float cycles);
            _phase = Mathf.Repeat(_phase + cycles * dt, 1f);
            for (int i = 0; i < 4; i++) player.Move(i, Seated ? 0f : _gait[i], i == 0 ? Time.time * 0.3f : _phase);
            if ((_soles ??= new Soles(_body)).Tick(dt, _phase, Seated || s.Act != 0 && s.Speed < 0.5f ? 0f : s.Speed, out var foot)) Stepped?.Invoke(foot, s.Speed);
            _sit = Mathf.Repeat(_sit + dt / _breath, 1f);
            player.Move(HeroLook.RideStand, Seated ? _horse.Weight(SteedGait.Stand) : 0f, _sit);
            player.Move(HeroLook.RideWalk, Seated ? _horse.Weight(SteedGait.Walk) + _horse.Weight(SteedGait.Trot) : 0f, _horse.Weight(SteedGait.Trot) > 0.5f ? _horse.Phase(SteedGait.Trot) : _horse.Phase(SteedGait.Walk));
            player.Move(HeroLook.RideGallop, Seated ? _horse.Weight(SteedGait.Gallop) : 0f, _horse.Phase(SteedGait.Gallop));

            if (s.Act == 0) { if (player.Action != 0) player.Stop(0.16f); }
            else { if (player.Action != s.Act) player.PlayAction(s.Act, 0.08f); player.Time = s.Time; }
            if (s.Part == 0) { if (player.Upper != 0) player.StopUpper(0.14f); }
            else { if (player.Upper != s.Part) player.PlayUpper(s.Part, 0.1f); player.UpperTime = s.Extra; }
            player.Tick(dt);
        }

        Falling _fallen;
        readonly Transform _crown;

        void Fall(float dt)
        {
            if (_fall <= 0f) { _look.Player.Stop(0.1f); _look.Player.StopUpper(0.1f); }
            _fall += dt;
            _fallen ??= Falling.Human(_body, Transform, _map);
            if (!_fallen.Active)
            {
                for (int i = 0; i <= HeroLook.RideGallop; i++) _look.Player.Move(i, i == 0 ? 1f : 0f, 0f);
                _look.Player.Tick(dt);
                _fallen.Watch(dt);
                if (_fall < 0.12f) return;
                _fallen.Drop(Vector3.zero, _body.Pivot.forward * -1.9f, _body.Pivot.position + Vector3.up * 1.35f, Mathf.RoundToInt(_body.Pivot.position.x * 100f));
            }
            _fallen.Tick(dt);
        }

        /// <summary>После анимации коня: всадник садится на седло.</summary>
        public void Settle(float dt)
        {
            var s = Friend.Shown;
            if (Friend.Here && !Friend.Alive) _look.Limp();
            else if (Friend.Here)
            {
                float draw = _look.Pull(s.Part, s.Extra, out bool loosed);
                _look.Arms(dt, (s.Has(Snap.Aim) || loosed) && !s.Has(Snap.Ballista), loosed, s.Act != 0, draw, s.Yaw, 0f);
            }
            if (!Friend.Here || !Seated) return;
            _horse.Seat(out var at, out var turn);
            _body.Pivot.SetPositionAndRotation(at, turn);
        }

        public void Dispose() { _look.Player.Dispose(); if (Transform != null) Object.Destroy(Transform.gameObject); }
    }
}
