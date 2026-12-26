using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Герой и конь: подход к стремени, посадка, езда, удары с седла, высадка. Пока герой верхом, по земле его несёт конь,
    /// а тело сидит на гнезде RiderSocket и качается вместе со спиной: клипы езды сделаны относительно этого гнезда.
    /// </summary>
    public sealed partial class HeroActor
    {
        enum Seat { Approach, Mount, Ride, Dismount }

        /// <summary>
        /// Начало клипов посадки: на земле сбоку от коня, лицом к нему, на столько от его середины и на столько ниже гнезда.
        /// С Grip до Across тело переходит с земли на коня: раньше его держит земля, позже — седло.
        /// </summary>
        public const float MountSide = 0.66f, MountDrop = 1.285f, MountLength = 1.6f;
        const float Grip = 0.34f, Across = 1.16f;
        const float ApproachPace = 3.1f;
        const int RideStand = 4, RideWalk = 5, RideGallop = 6;

        readonly Horses _horses;
        SteedActor _horse => _horses.Mine;
        readonly AnimationClip _mountLeft, _mountRight, _slashLeft, _slashRight;
        readonly Transform _palm;
        readonly List<Vec2> _way = new List<Vec2>();
        Seat _seat;
        /// <summary>С какого бока: −1 — слева от коня, +1 — справа.</summary>
        int _side;
        Vector3 _stand, _thrown;
        float _face, _sit, _slash = -1f;
        bool _leaving, _slashOnRight, _falling;

        /// <summary>Почему не вышло сесть или слезть.</summary>
        public event Action<string> Refused;

        /// <summary>Сидит в седле и правит конём.</summary>
        public bool Riding => _mode == Mode.Saddle && _seat == Seat.Ride;
        /// <summary>Насколько герой уже на коне: 0 — на земле, 1 — в седле. За этим следит камера.</summary>
        public float Mounted => _mode != Mode.Saddle || _seat == Seat.Approach ? 0f : _seat == Seat.Ride ? 1f : Mathf.SmoothStep(0f, 1f, _length / MountLength);
        /// <summary>Где меч: «в руке», «на поясе» или «нет» — для проверок.</summary>
        public string Sword => _look.Sword;
        /// <summary>Ладонь, в которой повод, и насколько он уже в ней.</summary>
        public Vector3 Palm => _palm.position;
        public float Rein => _mode != Mode.Saddle || _seat == Seat.Approach ? 0f : _seat == Seat.Ride ? 1f : Mathf.InverseLerp(1.0f, 1.4f, _length);

        // ---------------------------------------------------------------- посадка

        /// <summary>Подойти к коню и сесть: с ближнего бока, а если там тесно — с другого.</summary>
        public bool StartMount()
        {
            if (_mode != Mode.Move || !Grounded || !_s.Hero.Alive) return false;
            var right = Vec2.FromYaw(_s.Steed.Yaw + 90f);
            int near = Vec2.Dot(_s.Hero.Position - _s.Steed.Position, right) >= 0f ? 1 : -1;
            _side = Spot(near, out _stand) ? near : Spot(-near, out _stand) ? -near : 0;
            if (_side == 0) { Refused?.Invoke("К коню не подойти: слишком тесно"); return false; }
            Route(_s.Hero.Position);
            _face = _s.Hero.Yaw;
            // С этого мига конь ждёт всадника и сам никуда не уходит.
            if (!_s.Steed.Mount()) return false;
            _mode = Mode.Saddle;
            _seat = Seat.Approach;
            _length = 0f;
            _leaving = false;
            _slash = -1f;
            _velocity = _push = new Vec2(0f, 0f);
            _controller.enabled = false;
            _player.StopUpper(0.1f);
            return true;
        }

        /// <summary>Место у стремени: ровная опора рядом, не в глубокой воде и не в стене.</summary>
        bool Spot(int side, out Vector3 at)
        {
            var horse = _horse.Transform.position;
            float yaw = _s.Steed.Yaw;
            var p = horse.ToMap() + Vec2.FromYaw(yaw + 90f) * (side * MountSide) + Vec2.FromYaw(yaw) * 0.06f;
            at = p.ToWorld(horse.y);
            if (!Footing.Under(at, 1.2f, 0.9f, out float y)) return false;
            at.y = y;
            return Footing.Wet(_map, p, y) <= MapData.SwimDepth
                && !Physics.CheckCapsule(at + Vector3.up * 0.5f, at + Vector3.up * 1.4f, 0.22f, Layers.BarrierMask, QueryTriggerInteraction.Ignore)
                && !Physics.Linecast(_horse.Chest, at + Vector3.up * 1.2f, Layers.BarrierMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Дорога к стремени в обход коня: вокруг морды или вокруг крупа, смотря что ближе.</summary>
        void Route(Vec2 from)
        {
            var horse = _s.Steed.Position;
            Vec2 forward = Vec2.FromYaw(_s.Steed.Yaw), right = Vec2.FromYaw(_s.Steed.Yaw + 90f);
            float across = Vec2.Dot(from - horse, right) * _side, along = Vec2.Dot(from - horse, forward), end = along > -0.2f ? 1.75f : -1.5f;
            Vec2 At(float x, float z) => horse + right * (x * _side) + forward * z;
            _way.Clear();
            if (across < 0f && Mathf.Abs(along) < 1.3f) _way.Add(At(-0.95f, end));
            if (across < 0.75f) _way.Add(At(0.95f, across < 0f ? end : Mathf.Clamp(along, -1.3f, 1.5f)));
            _way.Add(_stand.ToMap());
        }

        void Saddle(float dt, Controls c, float tilt, Vec2 course)
        {
            switch (_seat)
            {
                case Seat.Approach: _horse.Ride(dt, 0f, false, 0f, false); Approach(dt); break;
                case Seat.Mount:
                    _horse.Ride(dt, 0f, false, 0f, false);
                    _length += dt;
                    _player.Time = _length;
                    if (_length >= MountLength) Sit(0f);
                    break;
                case Seat.Ride: Ride(dt, c, tilt, course); break;
                case Seat.Dismount:
                    _horse.Ride(dt, 0f, false, 0f, false);
                    _length -= dt * 1.15f;
                    _player.Time = _length;
                    if (_length <= 0f) { StepOff(); return; }
                    break;
            }
            if (_seat != Seat.Approach) Transform.position = Vector3.Lerp(_stand, _horse.Transform.position, Mounted);
            Tools();
            ShowSaddle(dt);
        }

        void Approach(float dt)
        {
            _length += dt;
            var at = Transform.position.ToMap();
            float step = ApproachPace * dt, aim = _s.Steed.Yaw - 90f * _side;
            bool moving = false;
            while (step > 1e-4f && _way.Count > 0)
            {
                var to = _way[0] - at;
                float d = to.Length;
                if (_way.Count > 1 || d > 0.35f) { aim = to.Yaw; moving = true; }
                if (d > step) { at += to * (step / d); break; }
                at = _way[0];
                step -= d;
                _way.RemoveAt(0);
            }
            float y = Footing.Under(at.ToWorld(Transform.position.y), 1f, 1.2f, out float ground) ? ground : Transform.position.y;
            Transform.position = at.ToWorld(Mathf.Lerp(Transform.position.y, y, 1f - Mathf.Exp(-16f * dt)));
            _face = Angles.MoveTowards(_face, aim, 620f * dt);
            _shownSpeed = Mathf.MoveTowards(_shownSpeed, moving ? ApproachPace : 0f, 14f * dt);
            if (_way.Count > 0 && _length < 4f || Mathf.Abs(Angles.Delta(_face, aim)) > 6f && _length < 5f) return;
            _seat = Seat.Mount;
            _length = 0f;
            _stand = Transform.position;
            _player.Play(_side < 0 ? _mountLeft : _mountRight, 0.15f, 0f);
        }

        /// <summary>Сел. Клип посадки кончается ровно в позе езды, поэтому смена мгновенная: плавная прошла бы через позу боком к коню.</summary>
        void Sit(float phase)
        {
            _seat = Seat.Ride;
            _sit = phase;
            _leaving = false;
            _slash = -1f;
            _player.Stop(0f);
        }

        // ---------------------------------------------------------------- езда

        void Ride(float dt, Controls c, float tilt, Vec2 course)
        {
            if (c.Dismount) _leaving = true;
            // Слезает только с остановившегося коня: сперва осаживает его.
            if (_leaving && !_horse.Jumping && _s.Steed.Speed < 0.3f && _horse.Weight(SteedGait.Stand) > 0.97f && _slash < 0f && _sit * (1f - _sit) < 1e-4f && !StepDown()) _leaving = false;
            if (_seat != Seat.Ride) { _horse.Ride(dt, 0f, false, 0f, false); return; }
            _horse.Ride(dt, _leaving ? 0f : tilt, c.Sprint && tilt > 0.6f, course.Yaw, c.Jump && !_leaving);
            Slash(dt, c);
        }

        bool StepDown()
        {
            _side = Spot(-1, out _stand) ? -1 : Spot(1, out _stand) ? 1 : 0;
            if (_side == 0) { Refused?.Invoke("Здесь не слезть"); return false; }
            _seat = Seat.Dismount;
            _length = MountLength;
            _player.StopUpper(0.1f);
            _player.Play(_side < 0 ? _mountLeft : _mountRight, 0f, 0f, MountLength);
            return true;
        }

        void StepOff()
        {
            _s.Steed.Dismount();
            Leave(_stand, _s.Steed.Yaw - 90f * _side);
            _player.Stop(0.2f);
        }

        /// <summary>Герой снова стоит на своих ногах.</summary>
        void Leave(Vector3 at, float yaw)
        {
            _mode = Mode.Move;
            _controller.enabled = false;
            Transform.position = at;
            _controller.enabled = true;
            _s.Hero.Position = at.ToMap();
            _s.Hero.Elevation = at.y;
            _s.Hero.Yaw = Mathf.Repeat(yaw, 360f);
            _visual.Pivot.localPosition = Vector3.zero;
            _visual.Pivot.localRotation = Quaternion.Euler(0f, _s.Hero.Yaw, 0f);
            _velocity = _push = new Vec2(0f, 0f);
            _vy = _airTime = _shownSpeed = 0f;
            _slash = -1f;
        }

        // ---------------------------------------------------------------- удары с седла

        void Slash(float dt, Controls c)
        {
            bool again = _buffer > 0f || c.AttackHeld;
            if (_slash >= 0f)
            {
                float before = _slash;
                _slash += dt * SaddleStrike.Rate;
                if (before < SaddleStrike.Contact && _slash >= SaddleStrike.Contact) Cut();
                if (_slash < SaddleStrike.ChainFrom || _slash < SaddleStrike.Length && !(again && !_leaving)) return;
                _slash = -1f;
                if (!again || _leaving) { _player.StopUpper(0.18f); return; }
            }
            if (!again || _leaving) return;
            _buffer = 0f;
            if (!_s.Hero.TrySpend(SaddleStrike.Stamina * (InFight ? 1f : 0.4f))) { Tired?.Invoke(); _player.StopUpper(0.18f); return; }
            // Рубит в ту сторону, где ближайший враг.
            var target = Nearest(6f);
            _slashOnRight = target == null || Vec2.Dot(target.Position - _s.Steed.Position, Vec2.FromYaw(_s.Steed.Yaw + 90f)) >= 0f;
            _slash = 0f;
            _player.PlayUpper(_slashOnRight ? _slashRight : _slashLeft, 0.12f, SaddleStrike.Rate);
        }

        void Cut()
        {
            var steed = _s.Steed;
            _enemies.Clear();
            _enemies.AddRange(_s.Enemies);
            foreach (var e in _enemies)
            {
                if (!e.Alive || Mathf.Abs(e.Elevation - steed.Elevation) > 1.9f) continue;
                if (!SaddleStrike.Reaches(steed.Position, steed.Yaw, _slashOnRight, e.Position, e.Def.Radius) || !Sees(e.Position, e.Elevation + 0.6f)) continue;
                Hit?.Invoke(e, _s.HeroStrike(e, SaddleStrike.Damage(steed.Speed), steed.Position));
            }
            StrikeGame(SaddleStrike.Damage(steed.Speed), b => SaddleStrike.Reaches(steed.Position, steed.Yaw, _slashOnRight, b.Position, b.Def.Radius), steed.Position, steed.Elevation);
        }

        // ---------------------------------------------------------------- показ

        void ShowSaddle(float dt)
        {
            if (_seat == Seat.Approach || _seat == Seat.Mount && _length < Grip)
            {
                Gaits(dt, 1f);
                if (_seat == Seat.Approach) { _visual.Pivot.localPosition = Vector3.zero; _visual.Pivot.localRotation = Quaternion.Euler(0f, _face, 0f); }
                else _shownSpeed = 0f;
            }
            else
            {
                for (int i = 0; i < RideStand; i++) _player.Move(i, 0f, 0f);
                // Перед высадкой дыхание докатывается до начала: с него же начинается обратный ход посадки.
                _sit = _seat != Seat.Ride ? 0f : _leaving ? Mathf.MoveTowards(_sit, _sit < 0.5f ? 0f : 1f, 2.5f * dt) : Mathf.Repeat(_sit + dt / _rideLength, 1f);
                bool riding = _seat == Seat.Ride;
                _player.Move(RideStand, riding ? _horse.Weight(SteedGait.Stand) : 1f, _sit);
                _player.Move(RideWalk, riding ? _horse.Weight(SteedGait.Walk) + _horse.Weight(SteedGait.Trot) : 0f, _horse.Weight(SteedGait.Trot) > 0.5f ? _horse.Phase(SteedGait.Trot) : _horse.Phase(SteedGait.Walk));
                _player.Move(RideGallop, riding ? _horse.Weight(SteedGait.Gallop) : 0f, _horse.Phase(SteedGait.Gallop));
            }
            _player.Tick(dt);
        }

        /// <summary>После анимации коня: тело садится на гнездо. Во время посадки начало клипа переезжает с земли в оси седла.</summary>
        public void Settle(float dt)
        {
            Bend(dt);
            Brace(dt);
            if (_mode != Mode.Saddle || _seat == Seat.Approach) return;
            _horse.Seat(out var at, out var turn);
            if (_seat != Seat.Ride)
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Grip, Across, _length));
                var foot = at + turn * new Vector3(_side * MountSide, -MountDrop, 0f);
                at = Vector3.Lerp(_stand, foot, k);
                turn = Quaternion.Slerp(Quaternion.Euler(0f, _s.Steed.Yaw - 90f * _side, 0f), turn * Quaternion.Euler(0f, -90f * _side, 0f), k);
            }
            _visual.Pivot.SetPositionAndRotation(at, turn);
        }

        /// <summary>Загрузка в седле: ни подхода, ни посадки.</summary>
        void SitAtOnce()
        {
            _mode = Mode.Saddle;
            _controller.enabled = false;
            _stand = Transform.position = _horse.Transform.position;
            Sit(0f);
            _player.StopUpper(0f);
        }

        /// <summary>Погиб верхом: падает на землю сбоку от коня, а конь остаётся.</summary>
        void Thrown()
        {
            _falling = _seat != Seat.Approach;
            _horse.Seat(out var seat, out _);
            // Таз остаётся там, где был в седле: в стоячей позе он на 0,95 м выше ступней.
            _thrown = _falling ? seat + Vector3.down * 0.95f : Transform.position;
            int side = Spot(-1, out var ground) ? -1 : Spot(1, out ground) ? 1 : 0;
            if (side == 0) ground = _horse.Transform.position;
            if (_s.Steed.Ridden) _s.Steed.Dismount();
            Leave(_falling ? ground : Transform.position, _falling && side != 0 ? _s.Steed.Yaw - 90f * side : _face);
        }
    }
}
