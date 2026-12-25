using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Лук и арбалет: зажал атаку — тетива натягивается, камера подходит ближе, крестик в середине экрана показывает, куда уйдёт стрела.
    /// Целясь, герой ходит в любую сторону. Отпустил раньше полного натяжения — выстрел слабее.
    /// </summary>
    public sealed partial class HeroActor
    {
        const float AimWalk = 2.7f, AimBack = 1.9f;
        ItemId _armed;
        float _held, _rangedReadyAt;
        /// <summary>Коснулся и сразу отпустил: тетива дотянется до наименьшего выстрела сама.</summary>
        bool _snap;
        /// <summary>На сколько таз повёрнут к ходу, когда ноги идут вбок.</summary>
        float _stance;

        public bool Aiming => _mode == Mode.Aim;
        /// <summary>Целится или только что выстрелил: камера остаётся у плеча.</summary>
        public bool Bowing => _mode == Mode.Aim || _mode == Mode.RangedRelease;
        /// <summary>Из чего сейчас полетит стрела.</summary>
        public ItemId Ranged => UsingBallista ? ItemId.Crossbow : ArmoryRules.Ranged(_s.Hero.Tool) ? _s.Hero.Tool : ItemId.None;
        bool UsingBallista => _s.HeroStation?.Def.Type == BuildingType.Ballista;
        public bool AtBallista => UsingBallista;
        ItemId CurrentRanged => UsingBallista ? ItemId.Crossbow : _s.Hero.Tool;
        float RequiredCharge => UsingBallista ? SiegeRules.ChargeSeconds : ArmoryRules.Charge(_armed);
        public float AimCharge => Aiming ? Mathf.Clamp01(_held / RequiredCharge) : 0f;
        /// <summary>Крестик на цели; в голове — выстрел сильнее.</summary>
        public bool OnMark { get; private set; }
        public bool OnHead { get; private set; }
        /// <summary>Камера этого кадра: из неё через середину экрана смотрит крестик.</summary>
        public System.Func<Ray> Eye;
        /// <summary>Вылетела стрела этого героя: номер цели (0 — мимо), в голову ли.</summary>
        public event System.Action<int, bool> Loosed;

        struct Sight { public int Id; public bool Head; public float Yaw, Pitch; }

        bool StartAim(float yaw, float pitch)
        {
            if (!UsingBallista && _s.Ammo(CurrentRanged) <= 0) { Refused?.Invoke(CurrentRanged == ItemId.Crossbow ? "Нет болтов" : "Нет стрел"); return false; }
            if (_time < _rangedReadyAt) return false;
            _armed = CurrentRanged;
            _held = 0f;
            _snap = false;
            _mode = Mode.Aim;
            var sight = Look(yaw, pitch);
            _s.Hero.Yaw = sight.Yaw;
            _s.UseArmory(ArmoryAction.Begin, _armed, 0, sight.Yaw, sight.Pitch);
            PlayArmory("Charge", 0f);
            _aimPitch = sight.Pitch;
            Sound?.Invoke("Bow_Draw");
            return true;
        }

        void Aim(float dt, Controls c, Vector2 stick, float yaw, float pitch)
        {
            var h = _s.Hero;
            if (c.AttackCancelled || c.Block || c.Jump || _s.HeroStation == null && _airTime > .6f || CurrentRanged != _armed || _held > ArmoryState.MaxHold - 1f)
            { CancelArmory(); return; }

            var sight = Look(yaw, pitch);
            OnMark = sight.Id != 0;
            OnHead = sight.Head;
            _aimPitch = sight.Pitch;
            h.Yaw = Angles.MoveTowards(h.Yaw, sight.Yaw, 900f * dt);
            if (_s.HeroStation == null) Stride(dt, stick, yaw);
            float start = _held;
            _held += dt;
            if (c.AttackReleased || !c.AttackHeld) _snap = true;
            if (_snap && AimCharge >= ArmoryRules.MinPull)
            {
                h.Yaw = sight.Yaw;
                _s.UseArmory(ArmoryAction.Release, _armed, sight.Id, sight.Yaw, sight.Pitch);
                Loosed?.Invoke(sight.Id, sight.Head);
                _rangedReadyAt = _time + (UsingBallista ? SiegeRules.RecoverSeconds : ArmoryRules.Recovery(_armed));
                _mode = Mode.RangedRelease;
                _length = 0f;
                OnMark = OnHead = false;
                PlayArmory("Release", 1f);
                return;
            }
            float charge = RequiredCharge;
            if (start < charge && _held >= charge) PlayArmory("Aim", 0f);
            if (_held >= charge) return;
            var clip = _look.ArmoryClip(_armed, "Charge", UsingBallista);
            if (clip == null) return;
            if (UsingBallista) _player.Time = _held / charge * clip.length;
            else _player.UpperTime = _held / charge * clip.length;
        }

        /// <summary>Ходьба с натянутым луком: лицом к крестику, в любую сторону, неспешно.</summary>
        void Stride(float dt, Vector2 stick, float yaw)
        {
            float tilt = stick.magnitude;
            var course = Vec2.FromYaw(yaw + Mathf.Atan2(stick.x, stick.y) * Mathf.Rad2Deg);
            float want = tilt < .12f ? 0f : Mathf.Lerp(.9f, stick.y < -.5f * tilt ? AimBack : AimWalk, tilt) * Mathf.Lerp(1f, .55f, _depth / MapData.WadeDepth);
            var to = course * want - _velocity;
            float grip = (want > 0f ? HeroMotion.Acceleration : HeroMotion.Braking) * dt;
            _velocity = to.Length <= grip ? course * want : _velocity + to.Normalized * grip;
        }

        /// <summary>Дальний лес: стволы, у которых нет коллайдеров, стрелу тоже останавливают.</summary>
        public Trunks Trunks;

        /// <summary>
        /// Что под крестиком. Луч идёт из камеры, а стрела — от плеча героя, поэтому сперва находится точка в мире,
        /// и уже к ней считается поворот. Чуть мимо тела прощается: на телефоне палец закрывает цель.
        /// </summary>
        Sight Look(float yaw, float pitch)
        {
            var h = _s.Hero;
            bool siege = UsingBallista;
            var station = _s.HeroStation;
            var ray = Eye != null ? Eye() : new Ray(h.Position.ToWorld(h.Elevation + 1.5f), Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward);
            var origin = siege ? station.Position + Vec2.FromYaw(yaw) * 1.75f : h.Position;
            float floor = siege ? station.Elevation + .64f : h.Elevation;
            var from = origin.ToWorld(floor + 1.2f);
            // Всё, что ближе героя, луч пропускает: камера смотрит из-за его плеча.
            float skip = Mathf.Max(0f, Vector3.Dot(from - ray.origin, ray.direction)) + .3f;
            float range = siege ? SiegeRules.Range : ArmoryRules.Range(_armed);
            float far = Physics.Raycast(ray.origin + ray.direction * skip, ray.direction, out var wall, range + 25f, Layers.SolidMask, QueryTriggerInteraction.Ignore) ? wall.distance + skip : range + skip;
            Trunks?.Around(h.Position, range + 25f);
            if (Trunks != null && Trunks.Hit(ray.origin + ray.direction * skip, ray.origin + ray.direction * far, out var bark)) far = Vector3.Distance(ray.origin, bark);

            float best = float.MaxValue;
            int id = 0;
            bool head = false;
            var mark = ray.origin + ray.direction * far;

            void Consider(int number, Vec2 at, float bottom, float top, float radius, float reach, float ease, float worth, bool person)
            {
                float gap = Vec2.Distance(at, origin);
                if (gap > reach + radius || gap < .3f) return;
                var foot = at.ToWorld(bottom);
                // Ближайшая к телу точка луча по горизонтали.
                var flat = new Vector3(ray.direction.x, 0f, ray.direction.z);
                float slope = flat.sqrMagnitude;
                float t = slope < .02f ? skip : Vector3.Dot(foot - ray.origin, flat) / slope;
                if (t < skip * .6f || t > far + radius + .6f) return;
                var p = ray.origin + ray.direction * t;
                float side = Mathf.Max(0f, new Vector2(p.x - foot.x, p.z - foot.z).magnitude - radius);
                float over = Mathf.Max(0f, Mathf.Max(bottom - p.y, p.y - top));
                float miss = Mathf.Sqrt(side * side + over * over);
                if (miss > ArmoryRules.Assist(gap) + ease) return;
                float score = miss * 4f + gap * .05f + worth;
                if (score >= best) return;
                var hit = new Vector3(foot.x, Mathf.Clamp(p.y, bottom + .15f, top), foot.z);
                if (Physics.Linecast(from, hit, Layers.SolidMask, QueryTriggerInteraction.Ignore) || Trunks != null && Trunks.Hit(from, hit, out _)) return;
                best = score;
                id = number;
                head = person && over <= .02f && side <= .02f && p.y > bottom + (top - bottom) * .82f;
                mark = hit;
            }

            foreach (var e in _s.Enemies) if (e.Alive) Consider(e.Id, e.Position, e.Elevation, e.Elevation + e.Def.Height * 1.02f, e.Def.Radius, range, 0f, 0f, true);
            foreach (var d in _s.Sky.Dragons) if (d.Alive && d.State != DragonState.Leave) Consider(d.AimId, d.Position, d.Elevation - Dragon.Radius, d.Elevation + Dragon.Radius, Dragon.Radius, range + 14f, 1.4f, -.5f, false);
            // Мертвец важнее оленя: при равном прицеле стрела уходит во врага.
            foreach (var b in _s.Wild.Beasts) if (b.Present && b.Alive) Consider(b.AimId, b.Position, b.Elevation, b.Elevation + b.Def.Aim * 1.6f, b.Def.Radius, range, 0f, .8f, false);

            var way = mark - from;
            float across = new Vector2(way.x, way.z).magnitude;
            // Крестик упёрся в землю под ногами: направление берётся от камеры, иначе героя закрутит.
            if (id == 0 && across < 2.5f) return new Sight { Yaw = siege ? SiegeRules.Aim(station, yaw) : yaw, Pitch = pitch };
            float turn = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            return new Sight { Id = id, Head = head, Yaw = siege ? SiegeRules.Aim(station, turn) : turn, Pitch = Mathf.Atan2(way.y, across) * Mathf.Rad2Deg };
        }

        void RangedRelease(float dt, Controls c, Vector2 stick, float yaw, float pitch)
        {
            _length += dt;
            if (_s.HeroStation == null) Stride(dt, stick, yaw);
            // Кнопку не отпускал или зажал снова — следующая стрела ложится на тетиву сразу.
            bool ready = _time >= _rangedReadyAt && _length >= ArmoryRules.ReleaseSeconds(_armed) * .7f;
            if (ready && c.AttackHeld && !c.AttackCancelled && !c.Block && CurrentRanged == _armed && StartAim(yaw, pitch)) return;
            if (_length < ArmoryRules.ReleaseSeconds(_armed) && !c.AttackCancelled && CurrentRanged == _armed) return;
            _armed = ItemId.None;
            _buffer = 0f;
            EndAction(.12f);
        }

        /// <summary>С земли лук натягивает верхняя половина тела, ноги в это время идут. За баллистой работает всё тело.</summary>
        void PlayArmory(string phase, float speed)
        {
            var clip = _look.ArmoryClip(_armed, phase, UsingBallista);
            if (clip == null) { if (UsingBallista) _player.Stop(.1f); return; }
            if (UsingBallista) _player.Play(clip, .08f, phase == "Release" ? clip.length / ArmoryRules.ReleaseSeconds(_armed) : speed);
            else { _player.Stop(.1f); _player.PlayUpper(clip, .1f, speed); }
        }

        public void CancelArmory()
        {
            if (Aiming) _s.UseArmory(ArmoryAction.Cancel, _armed, 0, 0f, 0f);
            else if (_mode != Mode.RangedRelease) return;
            _armed = ItemId.None;
            _buffer = 0f;
            OnMark = OnHead = false;
            EndAction(.12f);
        }

        // ---------------------------------------------------------------- поза

        /// <summary>Ноги идут туда, куда ведёт джойстик, а корпус смотрит в крестик: таз поворачивается к ходу, спина — обратно к цели.</summary>
        float Stance(float dt)
        {
            float want = 0f;
            if ((_mode == Mode.Aim || _mode == Mode.RangedRelease) && _velocity.Length > .25f)
            {
                want = Angles.Delta(_s.Hero.Yaw, _velocity.Yaw);
                if (Mathf.Abs(want) > 100f) want = Angles.Delta(180f, want);
                want = Mathf.Clamp(want, -58f, 58f);
            }
            return _stance = Mathf.MoveTowards(_stance, want, 330f * dt);
        }

        /// <summary>Идёт ли герой спиной вперёд, целясь.</summary>
        bool Backing => (_mode == Mode.Aim || _mode == Mode.RangedRelease) && _velocity.Length > .25f && Mathf.Abs(Angles.Delta(_s.Hero.Yaw, _velocity.Yaw)) > 100f;

        /// <summary>После анимации оружие ложится в руки, а корпус доворачивается к крестику.</summary>
        void Brace(float dt)
        {
            if (_mode == Mode.Dead) { _look.Limp(); return; }
            bool bowing = Bowing && !UsingBallista;
            _look.Arms(dt, bowing, _mode == Mode.RangedRelease, _player.Playing, AimCharge, _s.Hero.Yaw, _aimPitch);
        }
        /// <summary>Откуда вылетает стрела; null — в руках не лук и не арбалет.</summary>
        public Vector3? Muzzle => UsingBallista ? null : _look.Muzzle;
        float _aimPitch;
    }
}
