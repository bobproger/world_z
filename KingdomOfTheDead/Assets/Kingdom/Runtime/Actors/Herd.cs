using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Тело одного зверя. Где он и что делает, решает ядро, здесь — движения под его настоящую скорость, наклон по склону и кровь.</summary>
    public sealed class BeastActor
    {
        public Beast Beast { get; private set; }
        public readonly Transform Transform;
        readonly CharacterBody _body;
        readonly ClipPlayer _player;
        readonly AnimationClip _graze, _attack, _death;
        readonly BeastDef _def;
        BeastState _shown;
        float _walk, _run, _idle, _speed, _pitch, _sink, _skipped;
        bool _near = true;

        public Vector3 Chest => Transform.position + Vector3.up * _def.Aim;
        public bool Gone => _sink > 1.6f;
        /// <summary>Копыта только что ударили о землю.</summary>
        public bool Thud;
        /// <summary>Туша только что легла; кровь под ней, а не там, где зверя ударили.</summary>
        public bool Fell;
        public bool Topples => Falling.Near(Transform.position) && Body() != null;
        public Vector3 Lies => _falling != null && _falling.Active ? _falling.Middle : Transform.position + Vector3.up * 0.3f;
        /// <summary>Когда зверь подаст голос сам.</summary>
        public float Voice;

        readonly GameMap _map;
        public BeastActor(GameContent content, BeastKind kind, Transform parent, GameMap map)
        {
            _map = map;
            _def = BeastDef.Get(kind);
            Transform = parent.Child(_def.Name).transform;
            var entry = content.Beasts[(int)kind - 1];
            _body = new CharacterBody(entry, Transform);
            // Пока поза покоя цела: по ней видно, где у ноги копыто.
            if (map != null) Body();
            _graze = entry.Clip("Graze");
            _death = entry.Clip("Death");
            _attack = _def.Fights ? entry.Clip("Attack") : null;
            _player = new ClipPlayer(_body.Animator, new[] { entry.Clip("Idle"), entry.Clip("Walk"), entry.Clip("Run") }, _attack != null ? new[] { _graze, _attack, _death } : new[] { _graze, _death });
        }

        public void Take(Beast b)
        {
            Beast = b;
            _falling?.Restore();
            _shown = BeastState.Idle;
            _sink = _speed = _pitch = 0f;
            _idle = b.Id * 0.37f % 1f;
            Voice = UnityEngine.Random.Range(2f, 12f);
            _player.Stop(0f);
            Transform.gameObject.SetActive(true);
            _player.Run(true);
            Place(1f);
        }

        Falling _falling;
        bool _canFall = true;
        Vector3 _blow;
        float _blowAt = -9f;
        public void Shove(Vec2 way) { _blow = way.ToWorld(0.1f); _blowAt = Time.time; }

        static readonly string[] Trunk = { "Hips", "Spine", "Chest", "Neck", "Head" }, BearTrunk = { "hips", "spine2", "chest", "neck_01", "head" };
        static readonly bool[] Hind = { false, true }, Fore = { true, false };

        Falling Body()
        {
            if (_falling != null || !_canFall) return _falling;
            string[] Leg(string side) => new[] { side + "_Upper", side + "_Lower", side + "_Foot" };
            switch (_def.Kind)
            {
                case BeastKind.Hen: break;
                case BeastKind.Bear:
                    _falling = Falling.Beast(_body, Transform, _map, new[] { new[] { "rearUpr.L", "rearLwr.L", "rearFoot.L" }, new[] { "rearUpr.R", "rearLwr.R", "rearFoot.R" }, new[] { "frontLwr.L", "frontHorselink.L", "frontFoot.L" }, new[] { "frontLwr.R", "frontHorselink.R", "frontFoot.R" } }, BearTrunk, Hind, Fore, 0.36f, 220f);
                    break;
                default:
                    float girth = _def.Kind == BeastKind.Deer ? 0.19f : _def.Kind == BeastKind.Boar ? 0.21f : 0.07f, mass = _def.Kind == BeastKind.Deer ? 90f : _def.Kind == BeastKind.Boar ? 110f : 4f;
                    _falling = Falling.Beast(_body, Transform, _map, new[] { Leg("BL"), Leg("BR"), Leg("FL"), Leg("FR") }, Trunk, Hind, Fore, girth, mass);
                    break;
            }
            _canFall = _falling != null;
            return _falling;
        }

        public void Leave() { _falling?.Restore(); _player.Run(false); Transform.gameObject.SetActive(false); Beast = null; }
        public void Dispose() { _player.Dispose(); }
        public void Flash() => _body.Flash();

        void Place(float dt)
        {
            var b = Beast;
            // Клип гибели медведя кладёт его на бок на высоте подогнутых лап: туша опускается до земли здесь.
            float settle = _def.Kind == BeastKind.Bear && (_falling == null || !_falling.Active) && b.State == BeastState.Dead ? Mathf.SmoothStep(0f, 0.5f, (b.StateTime - 0.6f) / 0.7f) : 0f;
            Transform.SetPositionAndRotation(b.Position.ToWorld(b.Elevation - settle - Mathf.Max(0f, _sink) * 0.45f), Quaternion.Euler(_pitch, b.Yaw, 0f));
        }

        public void Tick(float dt, GameMap map, Vector3 eye)
        {
            var b = Beast;
            // Мясо забрали или прошло время: тело уходит в землю, а не гаснет на глазах.
            if (!b.Present) _sink += b.Alive ? 9f : dt;
            float far = (Transform.position - eye).sqrMagnitude;
            bool near = far < 28f * 28f;
            if (near != _near) { _near = near; foreach (var r in _body.Renderers) r.shadowCastingMode = near ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off; }
            _speed = Mathf.Lerp(_speed, b.Speed, 1f - Mathf.Exp(-12f * dt));
            var along = Vec2.FromYaw(b.Yaw) * (_def.Radius * 1.4f);
            float slope = Mathf.Atan2(map.Grid.Elevation(b.Position - along) - map.Grid.Elevation(b.Position + along), _def.Radius * 2.8f) * Mathf.Rad2Deg;
            if (b.State != BeastState.Dead) _pitch = Mathf.Lerp(_pitch, Mathf.Clamp(slope, -30f, 30f), 1f - Mathf.Exp(-6f * dt));
            Place(dt);
            _body.Tick(dt);
            // Издали поза обновляется через кадр: разницы не видно, а телефону легче.
            _skipped += dt;
            if (far > 45f * 45f && _skipped < 0.066f) return;
            dt = _skipped;
            _skipped = 0f;
            Pose(b, dt);
        }

        void Pose(Beast b, float dt)
        {
            if (b.State != _shown)
            {
                _shown = b.State;
                switch (b.State)
                {
                    case BeastState.Graze: _player.Play(_graze, 0.35f); break;
                    case BeastState.Attack: if (_attack != null) _player.Play(_attack, 0.1f, 1f, Mathf.Min(b.StateTime, 0.2f)); break;
                    case BeastState.Dead when b.StateTime < 0.8f && Falling.Near(Transform.position) && Body() != null:
                    {
                        // Подстреленный на бегу летит кувырком вперёд, стоявший заваливается набок от удара.
                        var way = Time.time - _blowAt < 0.6f ? _blow : Transform.right * ((b.Id & 1) == 0 ? 1f : -1f);
                        var side = Vector3.Dot(way, Transform.right) < 0f ? -Transform.right : Transform.right;
                        _falling.Drop(Transform.forward * Mathf.Min(_speed, 5.5f), way * 0.7f + side * 1.3f, Transform.position + Vector3.up * _def.Aim, b.Id);
                        break;
                    }
                    case BeastState.Dead: _player.Play(_death, 0.08f, 1f, b.StateTime > 1.5f ? _death.length : 0f); break;
                    default: _player.Stop(b.State == BeastState.Flee || b.State == BeastState.Charge ? 0.12f : 0.3f); break;
                }
            }
            if (_falling != null && _falling.Active) { _falling.Tick(dt); if (_falling.Thud) Fell = true; return; }
            float run = Mathf.InverseLerp(_def.Walk * 1.3f, Mathf.Max(_def.Walk * 1.9f, _def.Run * 0.45f), _speed), move = Mathf.InverseLerp(0.04f, _def.Walk * 0.6f, _speed);
            _idle = Mathf.Repeat(_idle + dt / 3f, 1f);
            _walk = Mathf.Repeat(_walk + _speed * dt / _def.WalkStride, 1f);
            float was = _run;
            _run = Mathf.Repeat(_run + _speed * dt / _def.RunStride, 1f);
            // У галопа два слышных толчка: передними и задними.
            if (run > 0.5f && (was > _run || was < 0.5f && _run >= 0.5f)) Thud = true;
            _player.Move(0, 1f - move, _idle);
            _player.Move(1, move * (1f - run), _walk);
            _player.Move(2, move * run, _run);
            _player.Tick(dt);
        }
    }

    /// <summary>Звери вокруг героя. Тела берутся из запаса и возвращаются в него: на карте их сотня, на экране — единицы.</summary>
    public sealed class Herd
    {
        readonly GameContent _content;
        readonly GameMap _map;
        readonly GameSession _s;
        readonly Transform _root;
        readonly Dictionary<Beast, BeastActor> _actors = new Dictionary<Beast, BeastActor>();
        readonly Dictionary<BeastKind, Stack<BeastActor>> _spare = new Dictionary<BeastKind, Stack<BeastActor>>();
        readonly List<Beast> _gone = new List<Beast>();

        public Herd(GameContent content, GameMap map, GameSession session, Transform parent)
        {
            _content = content; _map = map; _s = session;
            _root = parent.Child("Звери").transform;
            foreach (var d in BeastDef.All) _spare[d.Kind] = new Stack<BeastActor>();
        }

        public BeastActor Find(Beast b) => b != null && _actors.TryGetValue(b, out var a) ? a : null;
        public int Count => _actors.Count;
        /// <summary>Слышно зверя: что, где, громкость.</summary>
        public Action<string, Vector3, float> Heard;
        public Action<BeastActor> Fallen;

        public void Tick(float dt, Vector3 eye)
        {
            bool made = false;
            foreach (var b in _s.Wild.Beasts)
            {
                if (!b.Present || _actors.ContainsKey(b)) continue;
                var spare = _spare[b.Def.Kind];
                // Новое тело собирается не больше одного за кадр: иначе у стада был бы рывок.
                if (spare.Count == 0) { if (made) continue; made = true; spare.Push(new BeastActor(_content, b.Def.Kind, _root, _map)); }
                var a = spare.Pop();
                a.Take(b);
                _actors[b] = a;
            }
            _gone.Clear();
            foreach (var kv in _actors)
            {
                kv.Value.Tick(dt, _map, eye);
                Listen(kv.Value, dt, eye);
                if (kv.Value.Gone) _gone.Add(kv.Key);
            }
            foreach (var b in _gone) { var a = _actors[b]; _actors.Remove(b); a.Leave(); _spare[b.Def.Kind].Push(a); }
        }

        void Listen(BeastActor a, float dt, Vector3 eye)
        {
            var b = a.Beast;
            bool heavy = b.Def.Fights;
            float far = (a.Transform.position - eye).sqrMagnitude;
            if (a.Fell) { a.Fell = false; Fallen?.Invoke(a); }
            if (a.Thud)
            {
                a.Thud = false;
                if (heavy && far < 20f * 20f) Heard?.Invoke("Hoof_Walk", a.Transform.position, b.Def.Fierce ? .4f : .32f);
            }
            a.Voice -= dt;
            if (a.Voice > 0f || !b.Alive) return;
            a.Voice = UnityEngine.Random.Range(7f, 18f);
            if (far > 24f * 24f) return;
            if (b.Def.Fierce) Heard?.Invoke("Boar_Grunt", a.Chest, .7f);
            else if (b.Def.Kind == BeastKind.Hen) Heard?.Invoke("Hen_Cluck", a.Chest, .6f);
        }

        public void Dispose()
        {
            foreach (var a in _actors.Values) a.Dispose();
            foreach (var s in _spare.Values) foreach (var a in s) a.Dispose();
        }
    }
}
