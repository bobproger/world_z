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
        /// <summary>Когда зверь подаст голос сам.</summary>
        public float Voice;

        public BeastActor(GameContent content, BeastKind kind, Transform parent)
        {
            _def = BeastDef.Get(kind);
            Transform = parent.Child(_def.Name).transform;
            var entry = content.Beasts[(int)kind - 1];
            _body = new CharacterBody(entry, Transform);
            _graze = entry.Clip("Graze");
            _death = entry.Clip("Death");
            _attack = _def.Fights ? entry.Clip("Attack") : null;
            _player = new ClipPlayer(_body.Animator, new[] { entry.Clip("Idle"), entry.Clip("Walk"), entry.Clip("Run") }, _attack != null ? new[] { _graze, _attack, _death } : new[] { _graze, _death });
        }

        public void Take(Beast b)
        {
            Beast = b;
            _shown = BeastState.Idle;
            _sink = _speed = _pitch = 0f;
            _idle = b.Id * 0.37f % 1f;
            Voice = UnityEngine.Random.Range(2f, 12f);
            _player.Stop(0f);
            Transform.gameObject.SetActive(true);
            _player.Run(true);
            Place(1f);
        }

        public void Leave() { _player.Run(false); Transform.gameObject.SetActive(false); Beast = null; }
        public void Dispose() { _player.Dispose(); }
        public void Flash() => _body.Flash();

        void Place(float dt)
        {
            var b = Beast;
            // Клип гибели медведя кладёт его на бок на высоте подогнутых лап: туша опускается до земли здесь.
            float settle = _def.Kind == BeastKind.Bear && b.State == BeastState.Dead ? Mathf.SmoothStep(0f, 0.5f, (b.StateTime - 0.6f) / 0.7f) : 0f;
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
            _pitch = Mathf.Lerp(_pitch, Mathf.Clamp(slope, -30f, 30f), 1f - Mathf.Exp(-6f * dt));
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
                    case BeastState.Dead: _player.Play(_death, 0.08f, 1f, b.StateTime > 1.5f ? _death.length : 0f); break;
                    default: _player.Stop(b.State == BeastState.Flee || b.State == BeastState.Charge ? 0.12f : 0.3f); break;
                }
            }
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

        public void Tick(float dt, Vector3 eye)
        {
            bool made = false;
            foreach (var b in _s.Wild.Beasts)
            {
                if (!b.Present || _actors.ContainsKey(b)) continue;
                var spare = _spare[b.Def.Kind];
                // Новое тело собирается не больше одного за кадр: иначе у стада был бы рывок.
                if (spare.Count == 0) { if (made) continue; made = true; spare.Push(new BeastActor(_content, b.Def.Kind, _root)); }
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
