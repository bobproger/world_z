using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Kotd.Game
{
    /// <summary>
    /// Конь на сцене. Без всадника им правит мозг из ядра, а дорогу находит Walker. Под седлом его ведёт CharacterController:
    /// конь сам огибает стволы, осаживает перед стеной, наклоняется по склону и берёт низкие преграды в прыжке.
    /// </summary>
    public sealed class SteedActor
    {
        public const float Height = 1.79f * SteedMotion.Size;
        /// <summary>Деталь сбруи и кость, на которой она едет. Точки Rein — пустые, по ним тянется повод.</summary>
        public static readonly (string Piece, string Bone)[] Straps =
        {
            ("Tack_Saddle", "Torso2"), ("Tack_Bridle", "Head"), ("Tack_Bit_L", "Head"), ("Tack_Bit_R", "Head"),
            ("Rein_Bit_L", "Head"), ("Rein_Bit_R", "Head"), ("Rein_Neck_L", "Neck2"), ("Rein_Neck_R", "Neck2"), ("Rein_Rest", "Torso2")
        };

        /// <summary>Щуп перед мордой. Ограду в 0,95 м он ещё задевает, порог и кочку — уже нет.</summary>
        const float ProbeHeight = 1.15f, ProbeRadius = 0.28f;
        /// <summary>Ниже этого щупа преграда посильна для прыжка: его нижний край на высоте 1,05 м.</summary>
        const float OverHeight = 1.25f, OverRadius = 0.2f;
        /// <summary>Капсула под седлом выше дверных проёмов: в дома верхом не въехать.</summary>
        const float Radius = 0.42f, Tall = 2.0f, Middle = 1.05f;

        public readonly Steed Steed;
        public readonly Transform Transform;
        readonly GameMap _map;
        readonly GameSession _s;
        readonly Walker _walker;
        readonly CharacterController _controller;
        readonly CapsuleCollider _capsule;
        readonly CharacterBody _body;
        readonly ClipPlayer _player;
        readonly Transform _socket;
        readonly Quaternion _level;
        readonly Reins _reins;
        /// <summary>Седло и уздечка: у дикой лошади их нет.</summary>
        readonly List<Renderer> _tack;
        bool _bare;
        readonly AnimationClip _eat, _rest, _low, _jump, _stop, _spook, _rear, _sniff, _calm, _shake;
        /// <summary>Хомут и постромки: видны, пока лошадь в телеге.</summary>
        readonly List<Renderer> _harness;
        bool _towing;
        readonly float _breath;
        /// <summary>Стоит, шаг, галоп, рысь — как в SteedGait; дальше тянет телегу шагом и переступает на месте влево и вправо.</summary>
        const int Pull = 4, Left = 5, Right = 6, Canter = 7, Moves = 8;
        readonly float[] _weight = { 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f }, _phase = new float[Moves];
        float _turning, _faced;
        readonly List<Obstacle> _near = new List<Obstacle>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>();

        bool _brake;
        SteedGait _gait;
        AnimationClip _act;
        float _speed, _vy, _air, _wet, _pitch, _lift, _scan, _slide, _swing, _leap = -1f, _ask, _fidget = 5f, _hoof;
        int _beat = -1;
        bool _afloat;
        bool _saddled, _flying, _shown = true;
        /// <summary>Где конь был в прошлом кадре: NavMeshAgent двигает его между кадрами игры.</summary>
        Vec2 _was;

        /// <summary>Копыто ударило о землю на галопе: место для пыли.</summary>
        public event Action<Vector3> Hoof;
        /// <summary>Копыто встало на землю; true — на скаку.</summary>
        public event Action<Vector3, bool> Stepped;
        /// <summary>Почему конь не послушался.</summary>
        public event Action<string> Refused;

        /// <summary>Та же лошадь другой масти.</summary>
        public static CharacterEntry Coat(GameContent content, int coat)
        {
            var e = content.Horse;
            if (e.ApprovedArt != null && e.ApprovedArt.Horse)
            {
                return new CharacterEntry { Name = e.Name, Model = e.Model, Scale = e.Scale, Yaw = e.Yaw, Clips = e.Clips,
                    MeshNames = e.MeshNames, MeshMaterials = e.MeshMaterials, Far = e.Far, ApprovedArt = e.ApprovedArt,
                    ArtLook = ApprovedActorPolicy.HorseLook(coat) };
            }
            if (coat <= 0 || content.HorseCoats == null || coat > content.HorseCoats.Length || content.HorseCoats[coat - 1] == null) return e;
            var skins = new Material[e.MeshMaterials.Length];
            for (int i = 0; i < skins.Length; i++) skins[i] = (e.MeshNames[i].Contains("Hair") ? content.HorseManes : content.HorseCoats)[coat - 1];
            return new CharacterEntry { Name = e.Name, Model = e.Model, Scale = e.Scale, Yaw = e.Yaw, Clips = e.Clips, MeshNames = e.MeshNames, MeshMaterials = skins, Far = e.Far };
        }

        public SteedActor(GameContent content, GameMap map, GameSession session, Steed steed, Transform parent)
        {
            _map = map;
            _s = session;
            Steed = steed;
            var g = parent.Child(steed.Name);
            Transform = g.transform;
            g.SetActive(false);
            _walker = new Walker(g, map, session, Steed.Radius, Height, 30, NavWorld.SteedAreas);
            // Сам по себе — преграда для пешего героя, вдоль тела.
            _capsule = g.AddComponent<CapsuleCollider>();
            _capsule.direction = 2;
            _capsule.radius = 0.3f;
            _capsule.height = 1.9f;
            _capsule.center = new Vector3(0f, 1.05f, 0.05f);
            // Под седлом — обычная капсула, как у героя.
            _controller = g.AddComponent<CharacterController>();
            _controller.enabled = false;
            _controller.slopeLimit = 46f;
            _controller.stepOffset = 0.42f;
            _controller.skinWidth = 0.04f;
            _controller.minMoveDistance = 0f;
            _controller.height = Tall;
            Shape(0f);
            Physics.IgnoreLayerCollision(Layers.Rider, Layers.Creatures, true);
            g.layer = Layers.Creatures;
            g.SetActive(true);

            var entry = Coat(content, steed.Coat);
            int bare = 0;
            _body = new CharacterBody(entry, Transform);
            _socket = _body.Bone("RiderSocket");
            _level = Quaternion.Inverse(Transform.rotation) * _socket.rotation;
            bare = _body.Renderers.Count;
            _reins = Harness(content.Tack);
            _tack = _body.Renderers.GetRange(bare, _body.Renderers.Count - bare);
            _eat = entry.Clip("Eating");
            _rest = entry.Clip("Idle_2");
            _low = entry.Clip("Idle_Headlow");
            _jump = entry.Clip("Gallop_Jump");
            _stop = entry.Clip("Stop"); _spook = entry.Clip("Spook"); _rear = entry.Clip("Rear"); _sniff = entry.Clip("Tame_Sniff"); _calm = entry.Clip("Tame_Calm"); _shake = entry.Clip("Shake");
            _harness = _body.Graft(content.Harness.Model, _ => content.Harness.MeshMaterials[0]);
            foreach (var r in _harness) r.enabled = false;
            var idle = entry.Clip("Idle");
            _breath = idle.length;
            _player = new ClipPlayer(_body.Animator, new[] { idle, entry.Clip("Walk"), entry.Clip("Gallop"), entry.Clip("Trot"), entry.Clip("Pull_Walk"), entry.Clip("Turn_Left"), entry.Clip("Turn_Right"), entry.Clip("Canter") },
                new[] { _eat, _rest, _low, _jump, _stop, _spook, _rear, _sniff, _calm, _shake });
            Place();
        }

        /// <summary>Сбруя сделана в осях модели и надевается в позе покоя: она совпадает с привязкой костей. Дальше каждая деталь ездит со своей костью.</summary>
        Reins Harness(CharacterEntry tack)
        {
            var gear = Object.Instantiate(tack.Model, _body.Pivot).transform;
            gear.localPosition = Vector3.zero;
            gear.localRotation = Quaternion.Euler(0f, tack.Yaw, 0f) * tack.Model.transform.localRotation;
            gear.localScale = tack.Model.transform.localScale * tack.Scale;
            var pieces = new Dictionary<string, Transform>();
            foreach (var t in gear.GetComponentsInChildren<Transform>(true)) pieces[t.name] = t;
            Material leather = null;
            foreach (var (piece, bone) in Straps)
            {
                var t = pieces[piece];
                t.SetParent(_body.Bone(bone), true);
                var r = t.GetComponent<Renderer>();
                if (r == null) continue;
                r.gameObject.layer = Layers.Creatures;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                r.sharedMaterial = leather = tack.MeshMaterials[Array.IndexOf(tack.MeshNames, r.name)];
                _body.Renderers.Add(r);
            }
            Object.Destroy(gear.gameObject);
            return new Reins(Transform, leather, pieces["Rein_Bit_L"], pieces["Rein_Bit_R"], pieces["Rein_Neck_L"], pieces["Rein_Neck_R"], pieces["Rein_Rest"]);
        }

        /// <summary>Сам объект удаляется вместе с партией.</summary>
        public void Dispose() => _player.Dispose();

        public Vector3 Chest => Transform.position + Vector3.up * 1.2f;
        /// <summary>Скорость на экране, м/с. Когда пятится, меньше нуля.</summary>
        public float Speed => _speed;
        public bool Jumping => _leap >= 0f;
        public bool Flying => _flying;
        /// <summary>Сколько воды вокруг ног, м.</summary>
        public float Wet => _wet;
        /// <summary>Вес и фаза хода: всадник качается вместе с конём.</summary>
        public float Weight(SteedGait gait) => _weight[(int)gait] + (gait == SteedGait.Walk ? _weight[Pull] : gait == SteedGait.Stand ? _weight[Left] + _weight[Right] : 0f);
        public float Phase(SteedGait gait) => _phase[(int)gait];

        /// <summary>Место всадника: точка гнезда и поворот вместе со спиной.</summary>
        public void Seat(out Vector3 position, out Quaternion rotation) { position = _socket.position; rotation = _socket.rotation * Quaternion.Inverse(_level); }

        /// <summary>Ставит туда, где он по состоянию партии.</summary>
        internal void Place()
        {
            float ground = _map.Elevation(Steed.Position);
            float y = Steed.Elevation > ground - 0.1f && Steed.Elevation < ground + 4f ? Steed.Elevation : ground;
            Transform.SetPositionAndRotation(Steed.Position.ToWorld(y), Quaternion.Euler(0f, Steed.Yaw, 0f));
            _walker.Place();
            Saddle(Steed.Ridden);
        }

        /// <summary>Идёт ли он сейчас через эти ворота и с какой стороны: створку для него открывают и закрывают следом.</summary>
        public int Passing(Building b) => !_saddled && b.Def.Type == BuildingType.Gate && Mathf.Abs(_speed) > 0.15f && b.Footprint.Distance(Steed.Position) < 2f ? b.SideOf(Steed.Position) : 0;

        void Saddle(bool on)
        {
            _saddled = on;
            _was = Transform.position.ToMap();
            _walker.Place();
            _capsule.enabled = !on;
            Transform.gameObject.layer = on ? Layers.Rider : Layers.Creatures;
            _controller.enabled = on;
            _vy = _air = _ask = _slide = _swing = 0f;
            _leap = -1f;
            _flying = false;
            _fidget = 6f;
            Shape(0f);
            Calm(0.2f);
        }

        // ---------------------------------------------------------------- без всадника

        public void Tick(float dt, NavWorld nav)
        {
            _body.Tick(dt);
            if (Steed.Ridden != _saddled) Saddle(Steed.Ridden);
            if (_saddled) return;
            if (Steed.Remote) { Follow(dt); return; }
            if (_led) { _led = false; _was = Transform.position.ToMap(); _walker.Place(); _player.Stop(0.2f); _leap = -1f; }
            _walker.Take(out bool blocked, out bool arrived);
            var intent = Steed.Tick(dt, blocked, arrived);
            // Тело тяжёлое: пока оно не повернулось к новому курсу, конь почти не идёт.
            if (intent.Move) _walker.Go(dt, _s, nav, intent.Destination, intent.Slack, intent.Pace * Mathf.Lerp(1f, 0.25f, (_swing - 15f) / 60f), intent.Straight);
            else _walker.Stand(dt);
            _walker.Ground(dt);
            _walker.Watch(dt, intent.Move && !intent.Straight);
            var now = Transform.position.ToMap();
            float moved = Vec2.Distance(_was, now) / dt;
            _swing = 0f;
            if (intent.Turn) Steed.Yaw = Angles.MoveTowards(Steed.Yaw, intent.FaceYaw, 90f * dt);
            else if (intent.Move && moved > 0.08f)
            {
                float course = (now - _was).Yaw;
                _swing = Mathf.Abs(Angles.Delta(Steed.Yaw, course));
                Steed.Yaw = Angles.MoveTowards(Steed.Yaw, course, SteedMotion.TurnAt(moved) * dt);
            }
            Steed.Yaw = Mathf.Repeat(Steed.Yaw, 360f);
            Transform.rotation = Quaternion.Euler(0f, Steed.Yaw, 0f);
            _was = now;
            Steed.Carry(now, Transform.position.y + _walker.Lift);
            _speed = Mathf.Lerp(_speed, moved * (intent.Back ? -1f : 1f), 1f - Mathf.Exp(-10f * dt));
            _wet = Footing.Wet(_map, now, Transform.position.y);
            if (!_shown) return;
            Idle(dt, !intent.Move, intent.Eat);
            Lean(dt, _walker.Lift);
            Animate(dt);
        }

        /// <summary>Коня ведёт телефон друга: здесь он идёт по присланным позам, но упереться в него по-прежнему можно.</summary>
        void Follow(float dt)
        {
            var s = Steed.Shown;
            _led = true;
            // Луг далеко: пока лошадь никому не видна, её тело стоит там же, но ничего не считает.
            if (Steed.Rider != null && _capsule.enabled || Steed.Rider == null && !_capsule.enabled) _capsule.enabled = Steed.Rider == null;
            _walker.Follow(s.Position.ToWorld(s.Elevation));
            Transform.rotation = Quaternion.Euler(0f, s.Yaw, 0f);
            _was = s.Position;
            _speed = s.Speed;
            _wet = Footing.Wet(_map, s.Position, s.Elevation);
            if (!_shown) return;
            bool leap = s.Act == 1;
            if (leap && _leap < 0f) { _act = null; _player.Play(_jump, 0.1f, 0f, s.Time); }
            if (!leap && _leap >= 0f) { _phase[(int)SteedGait.Gallop] = 0f; _player.Stop(0.1f); }
            _leap = leap ? s.Time : -1f;
            _air = leap ? 1f : 0f;
            if (leap) _player.Time = s.Time; else Idle(dt, Mathf.Abs(_speed) < 0.1f, s.Part == 1, s.Part);
            Lean(dt, 0f);
            Animate(dt);
        }
        bool _led;

        /// <summary>Поза для телефонов друзей.</summary>
        public Snap Pose() => new Snap { Position = Steed.Position, Elevation = Transform.position.y, Yaw = Steed.Yaw, Speed = _speed, Act = _leap >= 0f ? 1 : 0, Part = _act == _eat && _act != null ? 1 : 0, Time = Mathf.Max(0f, _leap) };

        // ---------------------------------------------------------------- под седлом

        /// <summary>Кадр езды. tilt и course — джойстик и его направление на карте, jump — нажатие прыжка.</summary>
        public void Ride(float dt, float tilt, bool sprint, float course, bool jump)
        {
            if (!_saddled) Saddle(true);
            var at = Transform.position;
            var here = at.ToMap();
            if (jump) Ask();

            _scan -= dt;
            if (_scan <= 0f) { _scan = 0.18f; Trail.Gather(_map, here, 13f, _trees, _near); }
            float was = Steed.Yaw;
            if (_leap >= 0f) { if (tilt >= 0.12f) Steed.Yaw = Angles.MoveTowards(Steed.Yaw, course, 26f * dt); }
            else
            {
                if (_slide == 0f && Steed.Speed < SteedMotion.Stroll && tilt >= 0.12f) course = SteedMotion.Around(here, Steed.Yaw, course, _near);
                float bend = _slide != 0f ? _slide : SteedMotion.Avoid(here, Steed.Yaw, Steed.Speed, _near);
                // Обходит только то, что лежит на пути: если всадник сам отворачивает, поправка не нужна.
                if (bend != 0f && Mathf.Abs(Angles.Delta(Steed.Yaw, course)) < 60f) course = Steed.Yaw + bend;
                SteedMotion.Ride(ref Steed.Speed, ref Steed.Yaw, tilt, sprint, course, dt, _s.Carts.Of(Steed) != null);
            }

            var forward = Vec2.FromYaw(Steed.Yaw);
            float free = Ahead(at, forward, out bool low), push = 0f;
            bool over = low && (_ask > 0f || _leap >= 0f);
            float limit = Mathf.Min(Steed.Held(), Mathf.Lerp(SteedMotion.Gallop, 2.6f, Mathf.InverseLerp(0.15f, 0.7f, _wet)));
            if (!over)
            {
                float stop = Mathf.Sqrt(2f * SteedMotion.Braking * Mathf.Max(0f, free));
                limit = Mathf.Min(limit, _slide != 0f ? Mathf.Max(stop, 2.2f) : stop);
                // Морда не проходит сквозь стену: на развороте конь отступает.
                if (free < 0f) push = Mathf.Max(free, -1.6f * dt);
            }
            if (Steed.Yaw != was || push < 0f)
            {
                float behind = Gap(at, forward * -1f, SteedMotion.Rump);
                if (behind < 0f && free < 0.05f) { Steed.Yaw = was; forward = Vec2.FromYaw(was); push = 0f; }
                else if (behind < 0f) push = Mathf.Min(-behind, 1.6f * dt);
            }
            if (Steed.Speed > limit) Steed.Speed = Mathf.Max(limit, Steed.Speed - 14f * dt);

            if (_ask > 0f && _leap < 0f && _air < 0.12f) Approach(dt, at, forward);
            if (_leap >= 0f) Leap(dt);
            Step(dt, at, forward * (Steed.Speed * dt + push));

            if (_leap < 0f)
            {
                if (tilt < 0.12f && Steed.Speed > 2f) _brake = true;
                else if (tilt >= 0.12f) _brake = false;
                if (_brake && Steed.Speed < 0.6f) { _brake = false; _act = _stop; _player.Play(_stop, 0.12f); }
                Idle(dt, tilt < 0.12f && Steed.Speed < 0.7f, false);
            }
            Lean(dt, 0f);
            Animate(dt);
        }

        void Step(float dt, Vector3 from, Vec2 step)
        {
            // Вниз по склону прижимает сильнее, чем быстрее конь идёт, иначе он отрывался бы от земли.
            float vy = _vy;
            if (_afloat && _vy <= 0f) vy = _vy = 0f;
            else if (_controller.isGrounded && _vy <= 0f) vy = _vy = -4.5f - Steed.Speed * 0.6f;
            else _vy -= HeroMotion.Gravity * dt;
            var move = Footing.Dry(_map, from.ToMap(), step, MapData.SwimDepth);
            _controller.Move(new Vector3(move.X, (vy + _vy) * 0.5f * dt, move.Z));
            var at = Transform.position;
            // Конь переплывает глубокое: над водой остаются спина, шея и всадник.
            float? held = Footing.Afloat(_map, at.ToMap(), MapData.FloatDepth);
            _afloat = held.HasValue && at.y <= held.Value + (_afloat ? 0.12f : 0.02f);
            if (_afloat) { _controller.Move(Vector3.up * Mathf.Clamp(held.Value - at.y, -1.6f * dt, 1.6f * dt)); at = Transform.position; }
            float ground = _map.Elevation(at.ToMap());
            if (at.y < ground - 1.5f) { Move(at = new Vector3(at.x, ground + 0.1f, at.z)); _vy = 0f; }
            _air = _controller.isGrounded || _afloat ? 0f : _air + dt;
            float real = new Vector2(at.x - from.x, at.z - from.z).magnitude / dt;
            // Упёрся во что-то: набранной скорости больше нет. Шаг остаётся: иначе, коснувшись предмета боком, конь не смог бы отойти.
            if (real < Steed.Speed * 0.75f && Steed.Speed > SteedMotion.Walk) Steed.Speed = Mathf.Max(SteedMotion.Walk, Mathf.MoveTowards(Steed.Speed, real, 26f * dt));
            _speed = Mathf.Lerp(_speed, Mathf.Min(real, SteedMotion.Gallop * 1.1f), 1f - Mathf.Exp(-12f * dt));
            Steed.Yaw = Mathf.Repeat(Steed.Yaw, 360f);
            Transform.rotation = Quaternion.Euler(0f, Steed.Yaw, 0f);
            Steed.Carry(at.ToMap(), at.y);
            _wet = Footing.Wet(_map, at.ToMap(), at.y);
        }

        /// <summary>Контроллер помнит своё место сам: переставить его можно только выключенным.</summary>
        void Move(Vector3 to) { _controller.enabled = false; Transform.position = to; _controller.enabled = true; }

        Vector3 Along(Vec2 forward) => forward.ToWorld(Mathf.Tan(_pitch * Mathf.Deg2Rad)).normalized;

        /// <summary>
        /// Сколько метров до преграды перед мордой, меньше нуля — уже задевает. Смотрит на длину тормозного пути. low — преграда по силам для прыжка.
        /// Если стена идёт наискось, _slide поворачивает вдоль неё.
        /// </summary>
        float Ahead(Vector3 at, Vec2 forward, out bool low)
        {
            low = false;
            _slide = 0f;
            var direction = Along(forward);
            float reach = SteedMotion.Nose - ProbeRadius + 0.3f + Steed.Speed * Steed.Speed / (2f * SteedMotion.Braking);
            if (!Physics.SphereCast(at + Vector3.up * ProbeHeight, ProbeRadius, direction, out var hit, reach, Layers.BarrierMask, QueryTriggerInteraction.Ignore)) return 99f;
            low = !Physics.SphereCast(at + Vector3.up * OverHeight, OverRadius, direction, out _, hit.distance + 1.2f, Layers.BarrierMask, QueryTriggerInteraction.Ignore);
            var normal = new Vec2(hit.normal.x, hit.normal.z);
            if (normal.Length > 0.3f)
            {
                var along = new Vec2(normal.Z, -normal.X);
                if (Vec2.Dot(along, forward) < 0f) along = along * -1f;
                float turn = Angles.Delta(Steed.Yaw, along.Yaw);
                if (Mathf.Abs(turn) < 50f) _slide = turn + Mathf.Sign(turn) * 6f;
            }
            return hit.distance + ProbeRadius - SteedMotion.Nose - 0.08f;
        }

        float Gap(Vector3 at, Vec2 direction, float length) =>
            Physics.SphereCast(at + Vector3.up * ProbeHeight, ProbeRadius, direction.ToWorld(0f), out var hit, length - ProbeRadius, Layers.BarrierMask, QueryTriggerInteraction.Ignore) ? hit.distance + ProbeRadius - length : 1f;

        // ---------------------------------------------------------------- прыжок

        /// <summary>Просьба прыгнуть. Перед оградой конь толкается сам в нужный миг, поэтому нажать можно и раньше.</summary>
        void Ask()
        {
            if (_leap >= 0f || _ask > 0f) return;
            if (_s.Carts.Of(Steed) != null) { Refused?.Invoke("С телегой конь не прыгает"); return; }
            if (Steed.Speed < SteedMotion.JumpMinSpeed) { Refused?.Invoke("Для прыжка коню нужен разбег"); return; }
            _ask = 1.1f;
        }

        void Approach(float dt, Vector3 at, Vec2 forward)
        {
            _ask -= dt;
            var direction = Along(forward);
            float start = SteedMotion.JumpFrom;
            if (Physics.SphereCast(at + Vector3.up * 0.7f, 0.22f, direction, out var hit, Steed.Speed * 1.15f + 1f, Layers.BarrierMask, QueryTriggerInteraction.Ignore))
            {
                // Стену не перепрыгнуть: конь осадит перед ней сам.
                if (Physics.SphereCast(at + Vector3.up * OverHeight, OverRadius, direction, out _, hit.distance + 1.4f, Layers.BarrierMask, QueryTriggerInteraction.Ignore)) { _ask = 0f; return; }
                start = SteedMotion.JumpStart(hit.distance + 0.22f + 0.12f, Steed.Speed);
                if (start < 0f) { _ask = Mathf.Max(_ask, 0.15f); return; }
                if (start > SteedMotion.JumpLaunch - 0.03f) { _ask = 0f; return; }
            }
            _ask = 0f;
            _leap = start;
            _act = null;
            Steed.Speed = Mathf.Max(Steed.Speed, SteedMotion.JumpCarry);
            _player.Play(_jump, 0.1f, 0f, start);
        }

        void Leap(float dt)
        {
            float before = _leap;
            _leap += dt;
            if (before < SteedMotion.JumpLaunch && _leap >= SteedMotion.JumpLaunch) { _vy = SteedMotion.JumpSpeed; _flying = true; }
            else if (_flying && _leap > SteedMotion.JumpLaunch + 0.15f && _controller.isGrounded)
            {
                _flying = false;
                // Клип ещё держал копыта над корнем: корень встаёт туда, где они коснулись земли.
                Move(Transform.position + Vector3.up * SteedMotion.HoofLift(before));
                _leap = Mathf.Max(_leap, 1.10f);
            }
            // С горки летит дольше: поза полёта держится до земли.
            if (_flying) _leap = Mathf.Min(_leap, 1.08f);
            Shape(_flying ? SteedMotion.HoofLift(_leap) : 0f);
            _player.Time = _leap;
            if (_leap < SteedMotion.JumpLength - 0.03f) return;
            _leap = -1f;
            _phase[(int)SteedGait.Gallop] = 0f;
            _player.Stop(0.1f);
        }

        /// <summary>В прыжке копыта поджаты, и капсула поднимается вместе с ними.</summary>
        void Shape(float lift)
        {
            _controller.radius = _flying ? 0.3f : Radius;
            _controller.center = new Vector3(0f, Middle + lift, 0f);
        }

        // ---------------------------------------------------------------- движения

        /// <summary>На месте конь щиплет траву, переминается, опускает голову. Все эти клипы начинаются и кончаются в позе покоя.</summary>
        void Idle(float dt, bool still, bool eat, int mood = 0)
        {
            var show = mood == Steed.Sniffs ? _sniff : mood == Steed.Calms ? _calm : mood == Steed.Spooks ? _spook : mood == Steed.Rears ? _rear : null;
            if (show != null && show != _mood) { _act = show; _player.Play(show, mood >= Steed.Spooks ? 0.08f : 0.25f); }
            _mood = show;
            if (_act != null)
            {
                if (still && _player.Time < _act.length - 0.35f) return;
                Calm(still ? 0.35f : 0.25f);
                return;
            }
            if (!still) return;
            if (eat) { Act(_eat); return; }
            _fidget -= dt;
            if (_fidget <= 0f) { float r = Random.value; Act(r < 0.4f ? _rest : r < 0.8f ? _low : _shake); }
        }

        AnimationClip _mood;

        void Act(AnimationClip clip) { _act = clip; _player.Play(clip, 0.3f); }

        void Calm(float fade) { _act = null; _player?.Stop(fade); _fidget = Random.Range(5f, 12f); }

        /// <summary>Тело ложится по склону: опора под передними и задними ногами своя.</summary>
        void Lean(float dt, float lift)
        {
            float pitch = 0f;
            var at = Transform.position;
            var half = Transform.forward * 0.7f;
            if (_air < 0.15f && !_afloat && Footing.Under(at + half, 1.1f, 1.3f, out float front) && Footing.Under(at - half, 1.1f, 1.3f, out float back))
            {
                pitch = Mathf.Clamp(Mathf.Atan2(front - back, 1.4f) * Mathf.Rad2Deg, -22f, 22f);
                lift = Mathf.Clamp((front + back) * 0.5f - at.y, -0.4f, 0.4f);
            }
            float k = 1f - Mathf.Exp(-9f * dt);
            _pitch = Mathf.Lerp(_pitch, pitch, k);
            _lift = Mathf.Lerp(_lift, lift, k);
            _body.Pivot.localPosition = Vector3.up * _lift;
            _body.Pivot.localRotation = Quaternion.Euler(-_pitch, 0f, 0f);
        }

        void Animate(float dt)
        {
            float pace = Mathf.Abs(_speed);
            _gait = SteedMotion.GaitFor(pace, _gait);
            // Гружёную телегу шагом тянет в натяг, а на месте поворачивается, переступая.
            float turn = Mathf.DeltaAngle(_faced, Steed.Yaw) / Mathf.Max(dt, 1e-4f);
            _faced = Steed.Yaw;
            _turning = Mathf.Lerp(_turning, turn, 1f - Mathf.Exp(-8f * dt));
            int move = _gait == SteedGait.Walk && _towing && pace < 1.7f ? Pull : _gait == SteedGait.Stand && _act == null && Mathf.Abs(_turning) > 14f ? (_turning < 0f ? Left : Right) : (int)_gait;
            for (int i = 0; i < Moves; i++) _weight[i] = Mathf.MoveTowards(_weight[i], i == move ? 1f : 0f, 4.5f * dt);
            _phase[3] = Mathf.Repeat(_phase[3] + SteedMotion.Cycles(SteedGait.Trot, pace) * dt, 1f);
            _phase[Pull] = Mathf.Repeat(_phase[Pull] + Mathf.Min(pace / (0.581f * SteedMotion.Size), 1.5f) * dt, 1f);
            _phase[Left] = _phase[Right] = Mathf.Repeat(_phase[Left] + Mathf.Clamp(Mathf.Abs(_turning) / 40f, 0.7f, 2.2f) * dt, 1f);
            _phase[0] = Mathf.Repeat(_phase[0] + dt / _breath, 1f);
            _phase[1] = Mathf.Repeat(_phase[1] + SteedMotion.Cycles(SteedGait.Walk, pace) * Mathf.Sign(_speed) * dt, 1f);
            if (_leap < 0f) _phase[2] = Mathf.Repeat(_phase[2] + SteedMotion.Cycles(SteedGait.Gallop, Mathf.Max(pace, 2.4f)) * dt, 1f);
            // Лёгкий галоп переходит в карьер плавно: скачок становится длиннее, шея вытягивается.
            float flat = SteedMotion.Flat(pace);
            for (int i = 0; i < Canter; i++) _player.Move(i, i == 2 ? _weight[2] * flat : _weight[i], _phase[i]);
            _player.Move(Canter, _weight[2] * (1f - flat), _phase[2]);
            _player.Tick(dt);
            // Шагом четыре удара копыт на круг, на скаку три.
            int beat = _gait == SteedGait.Walk ? (int)(_phase[1] * 4f) : _gait == SteedGait.Trot ? 8 + (int)(_phase[3] * 2f) : _gait == SteedGait.Gallop ? 4 + (int)(_phase[2] * 3f) : -1;
            if (beat != _beat && beat >= 0 && !_flying && pace > 0.2f) Stepped?.Invoke(Transform.position, _gait == SteedGait.Gallop);
            _beat = beat;
            if (_gait != SteedGait.Gallop || _flying || _wet > 0.02f || pace < Steed.ChargeSpeed) return;
            _hoof -= dt;
            if (_hoof > 0f) return;
            _hoof = 0.17f;
            Hoof?.Invoke(Transform.position + Transform.forward * Random.Range(-0.7f, 0.5f) + Transform.right * Random.Range(-0.2f, 0.2f));
        }

        /// <summary>После анимации: повод тянется за головой. held — насколько он уже в руке всадника.</summary>
        public void Show(Vector3 hand, float held) { if (_shown && !_bare) _reins.Show(hand, held); }

        /// <summary>Вдали не рисуется и не считает анимацию, но ходить продолжает. Под седлом виден всегда.</summary>
        public void Detail(float distance, LodProfile profile)
        {
            bool on = _saddled || Steed.Rider != null || distance < profile.BuildingFar * 0.7f;
            if (on != _shown)
            {
                _shown = on;
                foreach (var r in _body.Renderers) r.enabled = on;
                _bare = false;
                _reins.Renderer.enabled = on;
                _player.Run(on);
            }
            if (on && Steed.Wild != _bare) { _bare = Steed.Wild; foreach (var r in _tack) r.enabled = !_bare; _reins.Renderer.enabled = !_bare; }
            bool tow = on && _s.Carts.Of(Steed) != null;
            if (tow != _towing) { _towing = tow; foreach (var r in _harness) r.enabled = tow; }
            var shadows = distance < profile.ShadowDistance ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var r in _body.Renderers) if (r.shadowCastingMode != shadows) r.shadowCastingMode = shadows;
            if (!_body.ArtLod(on, distance, profile, _saddled || Steed.Rider != null))
                _body.Lod(on, distance > (profile == LodProfile.Low ? 9f : 16f));
        }
    }
}
