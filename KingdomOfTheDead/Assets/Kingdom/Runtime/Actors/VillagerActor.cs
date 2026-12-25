using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Житель на сцене. Решения принимает мозг из ядра, дорогу находит Walker, а здесь тело, руки и предметы.
    /// Время рабочих клипов задаёт ядро, поэтому топор на экране и в правилах бьёт в один миг.
    /// </summary>
    public sealed class VillagerActor
    {
        public const float Height = 1.75f;
        /// <summary>Предметы из общего файла: в руках, на руке и перед грудью.</summary>
        public static readonly string[] Gear = { "Tool_Axe", "Tool_Hammer", "Tool_Hoe", "Tool_Blade", "Tool_Shield", "Tool_Sword", "Tool_Kite", "Tool_Bow", "Tool_StringLoose", "Tool_String", "Tool_Arrow", "Tool_BowBack", "Tool_Bucket", "Load_Wood", "Load_Food", "Load_Water" };
        public static string BodyName(VillagerDef def) => $"Villager_{def.Body:00}";
        /// <summary>Форма бойцов: её надевают, когда обучение закончено.</summary>
        public static readonly string[] Uniforms = { "Soldier_Archer", "Soldier_Sword" };
        public static string BodyName(Villager v) => v.Job == Job.Archer ? Uniforms[0] : v.Job == Job.Swordsman ? Uniforms[1] : BodyName(v.Def);
        /// <summary>Тело для дальнего вида: те же кости, вдвое меньше граней.</summary>
        public const string Far = "_Far";
        const float FarFrom = 15f;

        /// <summary>Где в клипах героя меч доходит до цели, с.</summary>
        static readonly float[] Cuts = { 0.2585f, 0.5585f };

        public readonly Villager Villager;
        /// <summary>Какое тело на нём сейчас. Выучился — тело собирают заново.</summary>
        public readonly string Uniform;
        readonly Renderer _near, _far;
        bool _distant;
        /// <summary>Лук в руках лучника.</summary>
        readonly Archery _archery;
        bool _bowInHand, _bowOnBack;
        float _pitch;
        public readonly Transform Transform;
        readonly CharacterBody _body;
        readonly ClipPlayer _player;
        readonly Walker _walker;
        readonly GameMap _map;
        readonly Transform _left, _right, _back;
        readonly Dictionary<string, Renderer> _gear = new Dictionary<string, Renderer>();
        /// <summary>Поворот предмета относительно тела в позе покоя: ровно и лицом вперёд.</summary>
        readonly Dictionary<string, Quaternion> _level = new Dictionary<string, Quaternion>();
        readonly AnimationClip _chop, _hammer, _dig, _draw, _take, _put, _carry, _fall, _sit, _hit, _climb, _vault, _warm, _talk, _charge, _loose, _up, _down;
        readonly AnimationClip[] _cuts;
        readonly float[] _gait = new float[4];

        /// <summary>Поворот тела относительно кости груди в позе покоя.</summary>
        readonly Quaternion _strap;

        VillagerAct _act;
        AnimationClip _pose;
        Soles _soles;
        /// <summary>Нога жителя встала на землю.</summary>
        public System.Action<VillagerActor, Vector3> Stepped;
        float _beat, _speed, _phase, _hitTime, _poseTime, _rise;
        /// <summary>Где тело было в прошлом кадре. NavMeshAgent двигает его между кадрами игры, поэтому скорость меряется от кадра к кадру, а не внутри шага.</summary>
        Vec2 _was;
        int _cut;
        bool _shown = true;

        /// <summary>Идёт, а не стоит: перед ним открывают створку.</summary>
        public bool Moving { get; private set; }
        /// <summary>Собирается идти: если при этом стоит на месте, значит, застрял.</summary>
        public bool Wants { get; private set; }
        /// <summary>Что делает руками и насколько далеко зашло движение, 0…1.</summary>
        public VillagerAct Act => _act;
        public float Beat => _beat;
        public Vector3 Chest => Transform.position + Vector3.up * 1.1f;
        public float Speed => _speed;

        public VillagerActor(GameContent content, Villager v, GameMap map, GameSession session, Transform parent, FolkLook look = null)
        {
            var entry = content.Villager;
            Villager = v;
            _map = map;
            var g = parent.Child(v.Name);
            g.layer = Layers.Creatures;
            Transform = g.transform;
            g.SetActive(false);
            _walker = new Walker(g, map, session, Villager.Radius, Height, 40 + v.Def.Id % 50, NavWorld.PeopleAreas);
            g.SetActive(true);

            _body = new CharacterBody(entry, Transform);
            string mine = Uniform = BodyName(v);
            for (int i = _body.Renderers.Count - 1; i >= 0; i--)
            {
                var r = _body.Renderers[i];
                if (r.name == mine) { _near = r; continue; }
                if (r.name == mine + Far) { _far = r; r.enabled = false; continue; }
                if (System.Array.IndexOf(Gear, r.name) >= 0)
                {
                    _gear[r.name] = r;
                    _level[r.name] = Quaternion.Inverse(Transform.rotation) * r.transform.rotation;
                    r.enabled = false;
                    continue;
                }
                // Остальные тела этому человеку не нужны.
                r.enabled = false;
                _body.Renderers.RemoveAt(i);
                Object.Destroy(r.gameObject);
            }
            _body.Wear(_near, _far, look);
            if (v.Job == Job.Archer || v.Trade == Job.Archer) _archery = Archery.Try(content, _body);
            _strap = Quaternion.Inverse(_body.Bone("UpperChest").rotation) * Transform.rotation;
            _left = _body.Bone("Left_Hand");
            _right = _body.Bone("Right_Hand");
            _back = _body.Bone("UpperChest");
            _chop = entry.Clip("Chop"); _hammer = entry.Clip("Hammer"); _dig = entry.Clip("Dig"); _draw = entry.Clip("Draw");
            _take = entry.Clip("Take"); _put = entry.Clip("Put"); _carry = entry.Clip("Carry"); _fall = entry.Clip("Fall"); _sit = entry.Clip("Sit");
            _climb = entry.Clip("Climb"); _vault = entry.Clip("Vault"); _warm = entry.Clip("Warm"); _talk = entry.Clip("Talk");
            _hit = entry.Clip("Shield_Hit_Front");
            _charge = entry.Clip("Bow_Charge"); _loose = entry.Clip("Bow_Release"); _up = entry.Clip("Tower_Climb"); _down = entry.Clip("Tower_Descend");
            _cuts = new[] { entry.Clip("Attack_01"), entry.Clip("Attack_02") };
            _player = new ClipPlayer(_body.Animator, new[] { entry.Clip("Idle_relaxed"), entry.Clip("Walk"), entry.Clip("Jog"), entry.Clip("Sprint") },
                new[] { _chop, _hammer, _dig, _draw, _take, _put, _fall, _sit, _hit, _cuts[0], _cuts[1], _climb, _vault, _warm, _talk, _charge, _loose, _up, _down }, new[] { _carry }, ClipPlayer.UpperBody(_body.Animator.transform, _body.Bone("Spine")));

            Transform.SetPositionAndRotation(v.Position.ToWorld(Floor()), Quaternion.Euler(0f, v.Yaw, 0f));
            _walker.Place();
            _was = v.Position;
            _phase = v.Def.Id * 0.29f % 1f;
            _poseTime = v.Def.Id * 0.7f;
        }

        /// <summary>Высота из сохранения может быть от прежней версии карты: под землю тело не ставится.</summary>
        float Floor()
        {
            var v = Villager;
            if (v.Perch != null) return v.Elevation;
            float ground = _map.Elevation(v.Position);
            return v.Elevation > ground - 0.1f && v.Elevation < ground + 4f ? v.Elevation : ground;
        }

        /// <summary>Сам объект удаляется вместе с партией.</summary>
        public void Dispose() => _player.Dispose();
        public void Remove() { Dispose(); Object.Destroy(Transform.gameObject); }

        // ---------------------------------------------------------------- шаг

        public VillagerIntent Tick(float dt, GameSession s, NavWorld nav)
        {
            var v = Villager;
            _body.Tick(dt);
            var intent = default(VillagerIntent);
            if (v.Riding) { Aboard(dt); return intent; }
            if (s.Owner != null && v.Stage != VillagerStage.Hidden) return Follow(dt);
            if (_walker.Climbing) { Cross(dt); v.Shown = new Snap { Position = v.Position, Elevation = v.Elevation, Yaw = v.Yaw, Time = _walker.ClimbTime, Flags = _walker.Climbing ? Snap.Climbing | (_walker.Climb.Vault ? Snap.Vaulting : 0) : 0 }; return intent; }
            if (v.Stage != VillagerStage.Hidden)
            {
                _walker.Take(out bool blocked, out bool arrived);
                bool perched = v.Perch != null;
                intent = v.Brain.Tick(dt, s, new VillagerSenses { Blocked = blocked, Arrived = arrived });
                if (perched || v.Perch != null || v.Moved) { ByRules(dt, intent); return intent; }
                // Поселение кончилось вместе с сердцем: идти некуда, пока его не поставят снова.
                // Сидел — сначала встаёт, потом идёт.
                if (Resting(_act) && !Resting(intent.Act) && !v.Wounded) _rise = 0.45f;
                _rise -= dt;
                if (intent.Move && _rise <= 0f && (intent.Straight || s.Heart != null)) _walker.Go(dt, s, nav, intent.Destination, intent.Slack, intent.Run ? Villager.RunPace : Villager.WalkPace, intent.Straight);
                else _walker.Stand(dt);
                _walker.Ground(dt);
                Settle(dt, intent.Act == VillagerAct.Sleep && !intent.Move);
                var now = Transform.position.ToMap();
                _walker.Watch(dt, intent.Move && _rise <= 0f && !intent.Straight);
                v.Position = now;
                v.Elevation = Transform.position.y + _walker.Lift;

                float moved = Vec2.Distance(_was, now) / dt;
                Wants = intent.Move;
                Moving = moved > 0.15f;
                _speed = Mathf.MoveTowards(_speed, Moving ? Mathf.Min(moved, Villager.RunPace) : 0f, 9f * dt);
                if (Moving) v.Yaw = Angles.MoveTowards(v.Yaw, (now - _was).Yaw, 420f * dt);
                else if (intent.Turn) v.Yaw = Angles.MoveTowards(v.Yaw, intent.FaceYaw, 360f * dt);
                _was = now;
                v.Yaw = Mathf.Repeat(v.Yaw, 360f);
                Transform.rotation = Quaternion.Euler(0f, v.Yaw, 0f);
                v.Shown = new Snap
                {
                    Position = v.Position, Elevation = Transform.position.y, Yaw = v.Yaw, Speed = _speed, Act = (int)intent.Act, Time = intent.Beat * intent.BeatTime, Extra = intent.BeatTime,
                    Flags = (Moving ? Snap.Walking : 0) | (v.Brain.InDoorway ? Snap.Doorway : 0)
                };
            }
            if (!_shown) return intent;
            Animate(dt, intent);
            Hold(intent);
            return intent;
        }

        /// <summary>На башне и её лестнице место, высоту и движение считает ядро: тело встаёт туда же, а своя навигация молчит.</summary>
        void ByRules(float dt, in VillagerIntent intent)
        {
            var v = Villager;
            var at = v.Position.ToWorld(v.Elevation);
            // С лестницы на землю сходят в сторону от уступа, поэтому последний сантиметр доводит уже обычный шаг.
            _walker.Follow(at);
            _walker.Place();
            float moved = Vec2.Distance(_was, v.Position) / Mathf.Max(dt, 1e-4f);
            Moving = intent.Paced && moved > 0.15f && moved < Villager.RunPace * 2f;
            Wants = false;
            _speed = Mathf.MoveTowards(_speed, Moving ? Mathf.Min(moved, Villager.RunPace) : 0f, 9f * dt);
            _was = v.Position;
            _rise = 0f;
            v.Moved = false;
            if (intent.Turn) v.Yaw = Mathf.Repeat(Angles.MoveTowards(v.Yaw, intent.FaceYaw, 420f * dt), 360f);
            Transform.rotation = Quaternion.Euler(0f, v.Yaw, 0f);
            Settle(dt, false);
            v.Shown = new Snap { Position = v.Position, Elevation = v.Elevation, Yaw = v.Yaw, Speed = _speed, Act = (int)intent.Act, Time = intent.Beat * intent.BeatTime, Extra = intent.BeatTime, Flags = Moving ? Snap.Walking : 0 };
            if (!_shown) return;
            Animate(dt, intent);
            Hold(intent);
        }

        /// <summary>В повозке: своих ног нет, место на скамье даёт сама телега.</summary>
        void Aboard(float dt)
        {
            var v = Villager;
            _walker.Follow(v.Position.ToWorld(v.Elevation));
            _walker.Place();
            _was = v.Position;
            _speed = _rise = 0f;
            Moving = Wants = false;
            if (_shown) { Animate(dt, default); foreach (var g in _gear.Values) if (g.enabled) g.enabled = false; }
        }

        public void Ride(WagonView wagon, CartDef def)
        {
            if (def.Benches.Length == 0) return;
            var b = def.Benches[Mathf.Clamp(Villager.Seat, 0, def.Benches.Length - 1)];
            // Сидят лицом друг к другу.
            _body.Pivot.localPosition = Vector3.zero;
            _body.Pivot.localRotation = Quaternion.identity;
            _body.Bench(Transform, wagon.Point(b.X, b.Y, b.Z), wagon.Transform.rotation * Quaternion.Euler(0f, b.X < 0f ? -90f : 90f, 0f), false);
        }

        float _lying;
        /// <summary>Высота тюфяка над тем местом, куда встают ноги: кровать твёрдая, и ноги уже на ней.</summary>
        const float Bedding = 0.13f;

        /// <summary>Тело над ногами: стоит, а в кровати ложится на спину головой к изголовью.</summary>
        void Settle(float dt, bool asleep)
        {
            _lying = Mathf.MoveTowards(_lying, asleep ? 1f : 0f, dt / 0.9f);
            float k = Mathf.SmoothStep(0f, 1f, _lying);
            _body.Pivot.localPosition = new Vector3(0f, _walker.Lift + Bedding * k, Height * 0.49f * k);
            _body.Pivot.localRotation = Quaternion.Euler(-90f * k, 0f, 0f);
        }

        /// <summary>В мире друга жителя ведёт его телефон: здесь видны присланные шаги, удары и прыжки через стену.</summary>
        VillagerIntent Follow(float dt)
        {
            var v = Villager;
            var s = v.Shown;
            _walker.Follow(v.Position.ToWorld(v.Elevation));
            Transform.rotation = Quaternion.Euler(0f, v.Yaw, 0f);
            _was = v.Position;
            _speed = s.Speed;
            Moving = s.Has(Snap.Walking);
            Wants = Moving;
            var intent = new VillagerIntent { Act = (VillagerAct)s.Act, BeatTime = s.Extra, Beat = s.Extra > 0.01f ? Mathf.Clamp01(s.Time / s.Extra) : 0f, Move = Moving };
            intent.Contact = intent.Act == _act && _beat < 0.5f && intent.Beat >= 0.5f;
            if (!_shown) { _act = intent.Act; _beat = intent.Beat; return intent; }
            if (s.Has(Snap.Climbing))
            {
                _body.Pivot.localPosition = Vector3.zero;
                Sling();
                Clamber(s.Has(Snap.Vaulting), s.Time);
                _player.Tick(dt);
                return default;
            }
            if (_pose == _climb || _pose == _vault) { _player.Stop(0.2f); _pose = null; }
            if (v.Perch == null) _walker.Ground(dt); else _walker.Place();
            Settle(dt, intent.Act == VillagerAct.Sleep && !Moving);
            Animate(dt, intent);
            Hold(intent);
            return intent;
        }

        /// <summary>Поза на стене идёт по секундам подъёма.</summary>
        void Clamber(bool vault, float time)
        {
            var clip = vault ? _vault : _climb;
            if (_pose != clip) { _pose = clip; _player.Play(clip, 0.12f, 0f); }
            _player.Time = Mathf.Min(time, clip.length - 0.01f);
            _player.StopUpper(0.1f);
            _player.Move(0, 1f, Time.time * 0.3f + Villager.Def.Id * 0.17f);
            for (int i = 1; i < 4; i++) _player.Move(i, 0f, _phase);
        }

        /// <summary>Сидит на земле: встать — отдельное движение.</summary>
        static bool Resting(VillagerAct act) => act == VillagerAct.Sit || act == VillagerAct.Down;

        /// <summary>Лезет через стену: тело ведёт Walker, поза идёт за ним по секундам, а мозг ждёт на той стороне.</summary>
        void Cross(float dt)
        {
            var v = Villager;
            var climb = _walker.Climb;
            var to = _walker.Landing;
            _walker.Over(dt);
            float time = _walker.ClimbTime;
            v.Landing = _walker.Climbing ? to.ToMap() : (Vec2?)null;
            var at = Transform.position;
            v.Position = _was = at.ToMap();
            v.Elevation = at.y;
            v.Yaw = Mathf.Repeat(Angles.MoveTowards(v.Yaw, (to.ToMap() - _walker.Start.ToMap()).Yaw, 540f * dt), 360f);
            Transform.rotation = Quaternion.Euler(0f, v.Yaw, 0f);
            _body.Pivot.localPosition = Vector3.zero;
            _speed = _rise = 0f;
            Moving = false;
            Wants = true;
            _act = VillagerAct.None;
            if (!_shown) return;
            Sling();
            Clamber(climb.Vault, time);
            if (!_walker.Climbing) { _player.Stop(0.2f); _pose = null; }
            _player.Tick(dt);
        }

        // ---------------------------------------------------------------- движения

        AnimationClip ClipOf(VillagerAct act)
        {
            switch (act)
            {
                case VillagerAct.Chop: return _chop;
                case VillagerAct.Hammer: return _hammer;
                case VillagerAct.Dig: return _dig;
                case VillagerAct.Draw: return _draw;
                case VillagerAct.Take: return _take;
                case VillagerAct.Put: return _put;
                case VillagerAct.ClimbUp: return _up;
                case VillagerAct.ClimbDown: return _down;
                default: return null;
            }
        }

        public void Flinch() { _body.Flash(); if ((Villager.Job == Job.Guard || Villager.Job == Job.Swordsman) && !Villager.Wounded) _hitTime = 0.45f; }

        void Animate(float dt, in VillagerIntent intent)
        {
            var v = Villager;
            _hitTime -= dt;
            var work = ClipOf(intent.Act);
            if (intent.Act == VillagerAct.Down)
            {
                // Падает один раз, дальше сидит до утра.
                bool down = _pose == _fall && _player.Time > _fall.length - 0.05f || _pose == _sit;
                Pose(down ? _sit : _fall, down ? 0.35f : 0.12f, dt);
            }
            else if (v.Stage == VillagerStage.Hidden || v.Inside != null && !Moving && !intent.Move && intent.Act == VillagerAct.None || intent.Act == VillagerAct.Sit) Pose(_sit, 0.5f, dt);
            else if (intent.Act == VillagerAct.Warm) Pose(_warm, 0.35f, dt);
            else if (intent.Act == VillagerAct.Talk) Pose(_talk, 0.35f, dt);
            else if (intent.Act == VillagerAct.Strike)
            {
                if (_act != VillagerAct.Strike || intent.Beat < _beat) { _cut = 1 - _cut; _player.Play(_cuts[_cut], 0.12f, 0f); _pose = null; }
                _player.Time = Cuts[_cut] + (intent.Beat - 0.5f) * intent.BeatTime;
            }
            else if (intent.Act == VillagerAct.Shoot)
            {
                // Тетива отпущена ровно на середине: до неё клип натяжения, после — выстрел.
                bool drawn = intent.Beat < 0.5f;
                if (_act != VillagerAct.Shoot || intent.Beat < _beat) _player.Play(drawn ? _charge : _loose, 0.16f, 0f);
                else if (!drawn && _beat < 0.5f) _player.Play(_loose, 0.05f, 0f);
                _pose = null;
                _player.Time = drawn ? intent.Beat * 2f * _charge.length : Mathf.Min((intent.Beat - 0.5f) * intent.BeatTime, _loose.length - 0.01f);
            }
            else if (_hitTime > 0f)
            {
                if (_pose != _hit) { _pose = _hit; _player.Play(_hit, 0.06f, 1.4f); }
            }
            else if (work != null)
            {
                if (_act != intent.Act || _pose != null) _player.Play(work, 0.18f, 0f);
                _pose = null;
                _player.Time = intent.Beat * work.length;
            }
            else if (_player.Playing) { _player.Stop(_pose == _sit ? 0.45f : 0.25f); _pose = null; }
            _act = intent.Act;
            _beat = intent.Beat;

            bool arms = !v.Carried.IsEmpty && v.Carried.Item != ItemId.Water && !_player.Playing;
            if (arms) _player.PlayUpper(_carry, 0.2f, 0f, 0.5f); else _player.StopUpper(0.2f);

            HeroMotion.Blend(_speed, _gait, out float cycles);
            _phase = Mathf.Repeat(_phase + cycles * dt, 1f);
            _player.Move(0, _gait[0], Time.time * 0.3f + v.Def.Id * 0.17f);
            for (int i = 1; i < 4; i++) _player.Move(i, _gait[i], _phase);
            if ((_soles ??= new Soles(_body)).Tick(dt, _phase, _speed, out var foot)) Stepped?.Invoke(this, foot);
            _player.Tick(dt);
        }

        /// <summary>Поза, которая держится, пока не сменится: клип крутится по кругу.</summary>
        void Pose(AnimationClip clip, float fade, float dt)
        {
            if (_pose != clip) { _pose = clip; _player.Play(clip, fade, clip == _fall ? 1f : 0f); }
            if (clip == _fall) return;
            _poseTime = Mathf.Repeat(_poseTime + dt, clip.length);
            _player.Time = _poseTime;
        }

        // ---------------------------------------------------------------- предметы

        void Hold(in VillagerIntent intent)
        {
            var v = Villager;
            bool idle = v.Settled && (v.Inside == null || intent.Act == VillagerAct.Hammer) && !v.Wounded, dig = intent.Act == VillagerAct.Dig;
            // Урожай лежит у грядки, пока фермер копает, а не у него в руках.
            bool load = !v.Carried.IsEmpty && !v.Wounded && !dig;
            var item = load ? v.Carried.Item : ItemId.None;
            Wear("Load_Wood", load && item != ItemId.Water && item != ItemId.Food);
            Wear("Load_Food", item == ItemId.Food);
            Wear("Load_Water", item == ItemId.Water);
            // Отдыхает и разговаривает с пустыми руками.
            bool free = idle && !load && intent.Act != VillagerAct.Take && intent.Act < VillagerAct.Sit;
            Arm(idle && !load && (intent.Act < VillagerAct.Sit || intent.Act >= VillagerAct.Shoot), intent);
            Wear("Tool_Axe", free && v.Job == Job.Woodcutter && v.Inside == null);
            Wear("Tool_Hammer", free && (v.Job == Job.Builder || v.Job == Job.Miner || intent.Act == VillagerAct.Hammer));
            Wear("Tool_Hoe", free && v.Job == Job.Farmer);
            Wear("Tool_Bucket", free && v.Job == Job.WaterCarrier);
            Wear("Tool_Blade", free && v.Job == Job.Guard);
            Wear("Tool_Shield", free && v.Job == Job.Guard);
        }

        /// <summary>Лук или меч со щитом: и у бойца, и у того, кто ещё учится. На лестнице лук за спиной.</summary>
        void Arm(bool ready, in VillagerIntent intent)
        {
            var v = Villager;
            var trade = v.Training ? v.Trade : v.Job;
            bool ladder = intent.Act == VillagerAct.ClimbUp || intent.Act == VillagerAct.ClimbDown, bow = trade == Job.Archer && ready && !ladder;
            _bowInHand = bow;
            _bowOnBack = trade == Job.Archer && !bow && !v.Wounded;
            _pitch = intent.Pitch;
            Wear("Tool_Sword", trade == Job.Swordsman && ready);
            Wear("Tool_Kite", trade == Job.Swordsman && ready);
        }

        /// <summary>Через стену лезут двумя руками: лук уходит за спину.</summary>
        void Sling()
        {
            if (!_bowInHand) return;
            _bowInHand = false;
            _bowOnBack = true;
        }

        void Wear(string name, bool on) { var r = _gear[name]; bool show = on && _shown; if (r.enabled != show) r.enabled = show; }

        /// <summary>После анимации: ноша лежит между ладонями и не наклоняется вместе с грудью, ведро висит отвесно.</summary>
        public void Show()
        {
            Bow(Time.deltaTime);
            if (!_shown) return;
            foreach (var kv in _gear)
            {
                if (!kv.Value.enabled) continue;
                var t = kv.Value.transform;
                // Через стену лезут двумя руками: ноша и инструмент за спиной.
                if (kv.Value is SkinnedMeshRenderer) continue;
                if (_walker.Climbing || Villager.Shown.Has(Snap.Climbing)) t.SetPositionAndRotation(_back.position + _back.rotation * _strap * new Vector3(0f, kv.Key.StartsWith("Load_", System.StringComparison.Ordinal) ? 0f : -0.28f, -0.2f), _back.rotation * _strap * Quaternion.Euler(-82f, 0f, 0f) * _level[kv.Key]);
                else if (kv.Key == "Load_Wood" || kv.Key == "Load_Food")
                    t.SetPositionAndRotation((_left.position + _right.position) * 0.5f + Transform.forward * 0.03f + Vector3.up * 0.048f, Transform.rotation * _level[kv.Key]);
                else if (kv.Key == "Load_Water" || kv.Key == "Tool_Bucket") t.rotation = Transform.rotation * _level[kv.Key];
            }
        }

        /// <summary>Лук ложится в ладони после анимации. До середины движения тетива тянется, на середине — выстрел.</summary>
        void Bow(float dt)
        {
            if (_archery == null) return;
            if (!_shown || !_bowInHand && !_bowOnBack) { _archery.Hide(); return; }
            bool shoots = _bowInHand && _act == VillagerAct.Shoot;
            _archery.Lod(_distant);
            _archery.Pose(dt, new Archery.Order
            {
                Weapon = ItemId.Bow, On = shoots, Loosed = shoots && _beat >= 0.5f && _beat < 0.82f, Slung = _bowOnBack, Busy = !shoots && _player.Playing,
                Draw = _beat < 0.5f ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.42f, _beat)) : 0f, Yaw = Transform.eulerAngles.y, Pitch = _pitch
            });
        }

        /// <summary>Вдали тело не рисуется и не считает анимацию, но ходить и работать продолжает.</summary>
        public void Detail(float distance, LodProfile profile)
        {
            bool on = distance < profile.BuildingFar * 0.6f;
            if (on != _shown)
            {
                _shown = on;
                if (!on) foreach (var r in _body.Renderers) r.enabled = false;
                _player.Run(on);
            }
            // Запас в метр, чтобы на границе тело не мигало.
            float from = profile == LodProfile.Low ? 8f : profile == LodProfile.Medium ? 11f : FarFrom;
            _distant = _far != null && distance > (_distant ? from - 1f : from);
            _near.enabled = on && !_distant;
            if (_far != null) _far.enabled = on && _distant;
            var shadows = distance < profile.ShadowDistance ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var r in _body.Renderers) if (r.shadowCastingMode != shadows) r.shadowCastingMode = shadows;
        }
    }
}
