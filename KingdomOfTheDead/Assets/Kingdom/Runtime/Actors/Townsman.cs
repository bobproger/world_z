using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Человек чужого королевства: торговец, страж, правитель или просто житель. Ходит и стоит по часам города, поэтому мозга у него нет.</summary>
    public sealed class Townsman
    {
        public readonly Transform Transform;
        readonly CharacterBody _body;
        readonly ClipPlayer _player;
        readonly Transform _hand, _spear;
        readonly AnimationClip _talk, _workTake, _workPut, _workCarry;
        readonly Renderer _load;
        readonly MarketLoadGrip _grip;
        MarketWorkPose _workFrame;
        readonly AvatarMask _workMask;
        readonly float[] _gait = new float[4];
        readonly float _seed;
        float _speed, _phase, _pose;
        AnimationClip _now;
        /// <summary>Издали тело проще.</summary>
        readonly Renderer _near, _far;

        /// <summary>name — модель королевства, «Trader_North» и подобные. Пусто — обычный житель с телом number.</summary>
        public Townsman(GameContent content, string name, int number, Transform parent, string carrierLoad = null)
        {
            Transform = parent.Child(name ?? "Горожанин").transform;
            var entry = name != null ? content.Royal(name) : content.Villager;
            _body = new CharacterBody(entry, Transform);
            _seed = number * 0.37f;
            if (name == null)
            {
                string mine = VillagerActor.BodyName(VillagerDef.All[number % VillagerDef.All.Length]);
                for (int i = _body.Renderers.Count - 1; i >= 0; i--)
                {
                    var r = _body.Renderers[i];
                    if (r.name == mine) { _near = r; continue; }
                    if (r.name == mine + VillagerActor.Far) { _far = r; r.enabled = false; continue; }
                    if (carrierLoad != null && r.name == carrierLoad) {
                        _load=r;r.enabled=false;continue;
                    }
                    r.enabled = false;
                    _body.Renderers.RemoveAt(i);
                    Object.Destroy(r.gameObject);
                }
                _body.Wear(_near, _far, content.FolkOf(mine));
            }
            else if (name.StartsWith("Guard"))
            {
                _hand = _body.Bone("Right_Hand");
                var spear = content.Realm("KD_Spear_" + (name.EndsWith("Gold") ? "Gold" : "North")).Part("Body");
                _spear = Transform.MeshChild("Копьё", spear.Lods[0], spear.Material, Layers.Creatures).transform;
            }
            _talk = entry.Clip("Talk");
            var moves = new[] { entry.Clip("Idle_relaxed"), entry.Clip("Walk"), entry.Clip("Jog"), entry.Clip("Sprint") };
            if (carrierLoad != null && _load != null) {
                _grip=new MarketLoadGrip(Transform,_body,_load,carrierLoad=="Load_Wood");
                _workTake=entry.Clip("Take");_workPut=entry.Clip("Put");_workCarry=entry.Clip("Carry");
                _workMask=ClipPlayer.UpperBody(_body.Animator.transform,_body.Bone("Spine"));
                _player = new ClipPlayer(_body.Animator, moves, new[] {_talk,_workTake,_workPut}, new[] {_workCarry}, _workMask);
            } else _player = new ClipPlayer(_body.Animator,moves,new[]{_talk});
        }

        /// <summary>Стоящего не пройти насквозь.</summary>
        public void Block()
        {
            var c = Transform.gameObject.AddComponent<CapsuleCollider>();
            Transform.gameObject.layer = Layers.Creatures;
            c.radius = 0.3f; c.height = 1.75f; c.center = new Vector3(0f, 0.88f, 0f);
        }

        /// <summary>Насколько голова выше места, где человек стоит: для проверки, что никто не лежит.</summary>
        public float Height => _body.Bone("Head").position.y - Transform.position.y;
        /// <summary>Носильщик нагнулся к грузу.</summary>
        public bool Stoops => _now != null && (_now == _workTake || _now == _workPut);
        public Vector3 Chest => Transform.position + Vector3.up * 1.2f;

        public void Place(Vector3 at, float yaw, float dt, float turn = 360f)
        {
            float now = Transform.eulerAngles.y;
            Transform.SetPositionAndRotation(at, Quaternion.Euler(0f, dt <= 0f ? yaw : Mathf.MoveTowardsAngle(now, yaw, turn * dt), 0f));
        }

        public void Tick(float dt, float speed, bool talks = false, MarketWorkPose work = default)
        {
            _speed = Mathf.MoveTowards(_speed, speed, 5f * dt);
            bool working = _load != null;
            var want = working && work.Act == MarketWorkAct.Take ? _workTake : working && work.Act == MarketWorkAct.Put ? _workPut : talks && _speed < 0.1f ? _talk : null;
            if (want != _now)
            {
                _now = want;
                if (want != null) _player.Play(want, 0.35f, 0f); else _player.Stop(0.35f);
            }
            if (want != null) {
                if (working && (want == _workTake || want == _workPut)) _player.Time=work.Beat*want.length;
                else { _pose = Mathf.Repeat(_pose + dt, want.length); _player.Time = _pose; }
            }
            if (working) { if (work.Act == MarketWorkAct.Carry) _player.PlayUpper(_workCarry,.18f,0f,.5f); else _player.StopUpper(.18f); }
            HeroMotion.Blend(_speed, _gait, out float cycles);
            _phase = Mathf.Repeat(_phase + cycles * dt, 1f);
            _player.Move(0, _gait[0], Time.time * 0.3f + _seed);
            for (int i = 1; i < 4; i++) _player.Move(i, _gait[i], _phase);
            _player.Tick(dt); if(working) _workFrame=work;
        }

        /// <summary>На козлах: сидит и держит вожжи. Звать после анимации.</summary>
        public void Sit(Vector3 seat, Quaternion facing) => _body.Bench(Transform, seat, facing, true);

        /// <summary>После анимации: копьё стоит у ноги и держится за ладонь.</summary>
        public void Show(float distance, LodProfile profile)
        {
            bool far = distance > (profile == LodProfile.Low ? 10f : 16f), shadows = distance < profile.ShadowDistance;
            if (!_body.ArtLod(true, distance, profile)) _body.Lod(true, far);
            _grip?.Show(_workFrame,distance<22f);
            if (_far != null && _near != null && _far.enabled != far) { _far.enabled = far; _near.enabled = !far; }
            var mode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var r in _body.Renderers) if (r.shadowCastingMode != mode) r.shadowCastingMode = mode;
            if (_spear == null) return;
            var palm = _hand.position;
            // Древко проходит через кулак, а конец стоит на земле или чуть над ней, пока страж идёт.
            _spear.SetPositionAndRotation(new Vector3(palm.x, Transform.position.y + (_speed > 0.2f ? 0.14f : 0f), palm.z), Quaternion.Euler(_speed > 0.2f ? 6f : 0f, Transform.eulerAngles.y + 180f, 0f));
        }

        public void Dispose() { _player.Dispose(); if(_workMask != null) Object.Destroy(_workMask); }
        public void Remove() { Dispose(); Object.Destroy(Transform.gameObject); }
    }

    /// <summary>Жители двух городов: живут на сцене, только пока герой рядом, и не больше, чем потянет телефон.</summary>
    public sealed class Townsfolk
    {
        sealed class One { public Resident Resident; public Town Town; public Townsman Body; public Vec2 Was; }
        readonly GameContent _content;
        readonly GameSession _s;
        readonly Transform _root;
        readonly List<One> _all = new List<One>();
        readonly List<Resident> _wanted = new List<Resident>();
        float _wait;
        double _clock;
        Town _town;
        MarketWorkShift _shift;
        MarketWorkPose _work;
        Vec2 At(Resident resident, double time, out float yaw, out bool moving) {
            if (_shift!=null && resident==_shift.Worker) { yaw=_work.Yaw;moving=_work.Moving;return _work.At; }
            return resident.At(time,out yaw,out moving);
        }
        void Sample() { if(_shift!=null)_work=_shift.At(_s.Cycle.Day,_s.Cycle.Phase,_s.Cycle.PhaseTime,_s.Config.DayLength); }

        public Townsfolk(GameContent content, GameSession session, Transform parent) { _content = content; _s = session; _root = parent.Child("Горожане").transform; }

        public static string Model(Town t, Resident r)
        {
            bool gold = t.Key == "Gold";
            switch (r.Role)
            {
                case ResidentRole.Guard: return gold ? "Guard_Gold" : "Guard_North";
                case ResidentRole.Trader: return gold ? "Trader_Gold" : "Trader_North";
                case ResidentRole.Ruler: return gold ? "Queen_Gold" : "King_North";
                default: return null;
            }
        }

        public int Count => _all.Count;
        public float Shortest { get { float h = 9f; foreach (var o in _all) if (!o.Body.Stoops) h = Mathf.Min(h, o.Body.Height); return h; } }

        public void Tick(float dt, Vec2 hero, LodProfile profile)
        {
            Sample();
            _wait -= dt;
            if (_wait <= 0f) { _wait = 0.12f; Settle(hero, profile); }
            _clock += dt;
            double time = _clock;
            foreach (var one in _all)
            {
                var at = At(one.Resident, time, out float yaw, out bool moving);
                float ground = one.Town.Elevation + (one.Resident.Role == ResidentRole.Ruler ? Town.KeepFloor : 0f);
                float near = Vec2.Distance(at, hero);
                // Кто стоит на месте, поворачивается к подошедшему герою и говорит с ним.
                bool talks = !one.Resident.Walks && near < 3.4f;
                if (talks) yaw = (hero - at).Yaw;
                one.Body.Place(at.ToWorld(ground), yaw, dt, talks ? 140f : 260f);
                one.Body.Tick(dt, moving ? Vec2.Distance(one.Was, at) / Mathf.Max(dt, 1e-3f) : 0f, talks && one.Resident.Role != ResidentRole.Guard, _shift != null && one.Resident == _shift.Worker ? _work : default);
                one.Was = at;
            }
        }

        void Settle(Vec2 hero, LodProfile profile)
        {
            float range = profile == LodProfile.Low ? 48f : profile == LodProfile.Medium ? 62f : 80f;
            int most = profile == LodProfile.Low ? 9 : profile == LodProfile.Medium ? 13 : 18;
            double time = _clock;
            Town previous = _town; _town = null;
            foreach (var r in _s.Realms.All) if (r.Town.Contains(hero, range)) _town = r.Town;
            if (previous != _town) { _shift = _town == null ? null : new MarketWorkShift(_town); Sample(); }
            _wanted.Clear();
            if (_town != null)
            {
                foreach (var r in _town.People) if (Vec2.Distance(At(r,time, out _, out _), hero) < range) _wanted.Add(r);
                _wanted.Sort((a, b) => Vec2.SqrDistance(At(a,time, out _, out _), hero).CompareTo(Vec2.SqrDistance(At(b,time, out _, out _), hero)));
                if (_wanted.Count > most) _wanted.RemoveRange(most, _wanted.Count - most);
            }
            for (int i = _all.Count - 1; i >= 0; i--)
                if (!_wanted.Contains(_all[i].Resident)) { _all[i].Body.Remove(); _all.RemoveAt(i); }
            foreach (var r in _wanted)
            {
                if (_all.Exists(o => o.Resident == r)) continue;
                var body = new Townsman(_content, Model(_town, r), r.Number, _root, _shift != null && r == _shift.Worker ? (_town.Key == "Gold" ? "Load_Food" : "Load_Wood") : null);
                if (!r.Walks) body.Block();
                var at = At(r,time,out float yaw,out _);
                body.Place(at.ToWorld(_town.Elevation), yaw, 0f);
                _all.Add(new One { Resident = r, Town = _town, Body = body, Was = at });
                // Одно новое тело за раз: сборка модели — это рывок.
                break;
            }
        }

        public void Show(Vector3 camera, LodProfile profile) { foreach (var o in _all) o.Body.Show(Vector3.Distance(o.Body.Transform.position, camera), profile); }

        public void Dispose() { foreach (var o in _all) o.Body.Dispose(); _all.Clear(); }
    }
}
