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
        public static readonly string[] Gear = { "Tool_Axe", "Tool_Hammer", "Tool_Hoe", "Tool_Blade", "Tool_Shield", "Tool_Bucket", "Load_Wood", "Load_Food", "Load_Water" };
        public static string BodyName(VillagerDef def) => $"Villager_{def.Id:00}";

        /// <summary>Где в клипах героя меч доходит до цели, с.</summary>
        static readonly float[] Cuts = { 0.2585f, 0.5585f };

        public readonly Villager Villager;
        public readonly Transform Transform;
        readonly CharacterBody _body;
        readonly ClipPlayer _player;
        readonly Walker _walker;
        readonly GameMap _map;
        readonly Transform _left, _right;
        readonly Dictionary<string, Renderer> _gear = new Dictionary<string, Renderer>();
        /// <summary>Поворот предмета относительно тела в позе покоя: ровно и лицом вперёд.</summary>
        readonly Dictionary<string, Quaternion> _level = new Dictionary<string, Quaternion>();
        readonly AnimationClip _chop, _hammer, _dig, _draw, _take, _put, _carry, _fall, _sit, _hit;
        readonly AnimationClip[] _cuts;
        readonly float[] _gait = new float[4];

        VillagerAct _act;
        AnimationClip _pose;
        float _beat, _speed, _phase, _hitTime, _poseTime;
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

        public VillagerActor(CharacterEntry entry, Villager v, GameMap map, GameSession session, Transform parent)
        {
            Villager = v;
            _map = map;
            var g = parent.Child(v.Name);
            g.layer = Layers.Creatures;
            Transform = g.transform;
            g.SetActive(false);
            _walker = new Walker(g, map, session, Villager.Radius, Height, 40 + v.Def.Id, NavWorld.PeopleAreas);
            g.SetActive(true);

            _body = new CharacterBody(entry, Transform);
            string mine = BodyName(v.Def);
            for (int i = _body.Renderers.Count - 1; i >= 0; i--)
            {
                var r = _body.Renderers[i];
                if (r.name == mine) continue;
                if (System.Array.IndexOf(Gear, r.name) >= 0)
                {
                    _gear[r.name] = r;
                    _level[r.name] = Quaternion.Inverse(Transform.rotation) * r.transform.rotation;
                    r.enabled = false;
                    continue;
                }
                // Остальные одиннадцать тел этому человеку не нужны.
                r.enabled = false;
                _body.Renderers.RemoveAt(i);
                Object.Destroy(r.gameObject);
            }
            _left = _body.Bone("Left_Hand");
            _right = _body.Bone("Right_Hand");
            _chop = entry.Clip("Chop"); _hammer = entry.Clip("Hammer"); _dig = entry.Clip("Dig"); _draw = entry.Clip("Draw");
            _take = entry.Clip("Take"); _put = entry.Clip("Put"); _carry = entry.Clip("Carry"); _fall = entry.Clip("Fall"); _sit = entry.Clip("Sit");
            _hit = entry.Clip("Shield_Hit_Front");
            _cuts = new[] { entry.Clip("Attack_01"), entry.Clip("Attack_02") };
            _player = new ClipPlayer(_body.Animator, new[] { entry.Clip("Idle_relaxed"), entry.Clip("Walk"), entry.Clip("Jog"), entry.Clip("Sprint") },
                new[] { _chop, _hammer, _dig, _draw, _take, _put, _fall, _sit, _hit, _cuts[0], _cuts[1] }, new[] { _carry }, ClipPlayer.UpperBody(_body.Animator.transform, _body.Bone("Spine")));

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
            if (v.Stage != VillagerStage.Hidden)
            {
                _walker.Take(out bool blocked, out bool arrived);
                intent = v.Brain.Tick(dt, s, new VillagerSenses { Blocked = blocked, Arrived = arrived });
                // Поселение кончилось вместе с сердцем: идти некуда, пока его не поставят снова.
                if (intent.Move && (intent.Straight || s.Heart != null)) _walker.Go(dt, s, nav, intent.Destination, intent.Slack, intent.Run ? Villager.RunPace : Villager.WalkPace, intent.Straight);
                else _walker.Stand(dt);
                _walker.Ground(dt);
                _body.Pivot.localPosition = Vector3.up * _walker.Lift;
                var now = Transform.position.ToMap();
                _walker.Watch(dt, intent.Move && !intent.Straight);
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
            }
            if (!_shown) return intent;
            Animate(dt, intent);
            Hold(intent);
            return intent;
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
                default: return null;
            }
        }

        public void Flinch() { _body.Flash(); if (Villager.Job == Job.Guard && !Villager.Wounded) _hitTime = 0.45f; }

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
            else if (v.Stage == VillagerStage.Hidden || v.Inside != null && !Moving && !intent.Move) Pose(_sit, 0.5f, dt);
            else if (intent.Act == VillagerAct.Strike)
            {
                if (_act != VillagerAct.Strike || intent.Beat < _beat) { _cut = 1 - _cut; _player.Play(_cuts[_cut], 0.12f, 0f); _pose = null; }
                _player.Time = Cuts[_cut] + (intent.Beat - 0.5f) * intent.BeatTime;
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
            else if (_player.Playing) { _player.Stop(0.22f); _pose = null; }
            _act = intent.Act;
            _beat = intent.Beat;

            bool arms = !v.Carried.IsEmpty && v.Carried.Item != ItemId.Water && !_player.Playing;
            if (arms) _player.PlayUpper(_carry, 0.2f, 0f, 0.5f); else _player.StopUpper(0.2f);

            HeroMotion.Blend(_speed, _gait, out float cycles);
            _phase = Mathf.Repeat(_phase + cycles * dt, 1f);
            _player.Move(0, _gait[0], Time.time * 0.3f + v.Def.Id * 0.17f);
            for (int i = 1; i < 4; i++) _player.Move(i, _gait[i], _phase);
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
            bool idle = v.Settled && v.Inside == null && !v.Wounded, dig = intent.Act == VillagerAct.Dig;
            // Урожай лежит у грядки, пока фермер копает, а не у него в руках.
            bool load = !v.Carried.IsEmpty && !v.Wounded && !dig;
            var item = load ? v.Carried.Item : ItemId.None;
            Wear("Load_Wood", load && item != ItemId.Water && item != ItemId.Food);
            Wear("Load_Food", item == ItemId.Food);
            Wear("Load_Water", item == ItemId.Water);
            bool free = idle && !load && intent.Act != VillagerAct.Take;
            Wear("Tool_Axe", free && v.Job == Job.Woodcutter);
            Wear("Tool_Hammer", free && v.Job == Job.Builder);
            Wear("Tool_Hoe", free && v.Job == Job.Farmer);
            Wear("Tool_Bucket", free && v.Job == Job.WaterCarrier);
            Wear("Tool_Blade", free && v.Job == Job.Guard);
            Wear("Tool_Shield", free && v.Job == Job.Guard);
        }

        void Wear(string name, bool on) { var r = _gear[name]; bool show = on && _shown; if (r.enabled != show) r.enabled = show; }

        /// <summary>После анимации: ноша лежит между ладонями и не наклоняется вместе с грудью, ведро висит отвесно.</summary>
        public void Show()
        {
            if (!_shown) return;
            foreach (var kv in _gear)
            {
                if (!kv.Value.enabled) continue;
                var t = kv.Value.transform;
                if (kv.Key == "Load_Wood" || kv.Key == "Load_Food")
                    t.SetPositionAndRotation((_left.position + _right.position) * 0.5f + Transform.forward * 0.03f + Vector3.up * 0.048f, Transform.rotation * _level[kv.Key]);
                else if (kv.Key == "Load_Water" || kv.Key == "Tool_Bucket") t.rotation = Transform.rotation * _level[kv.Key];
            }
        }

        /// <summary>Вдали тело не рисуется и не считает анимацию, но ходить и работать продолжает.</summary>
        public void Detail(float distance, LodProfile profile)
        {
            bool on = distance < profile.BuildingFar * 0.6f;
            if (on != _shown)
            {
                _shown = on;
                foreach (var r in _body.Renderers) if (!_gear.ContainsKey(r.name)) r.enabled = on; else if (!on) r.enabled = false;
                _player.Run(on);
            }
            var shadows = distance < profile.ShadowDistance ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var r in _body.Renderers) if (r.shadowCastingMode != shadows) r.shadowCastingMode = shadows;
        }
    }
}
