using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Тело дракона. Место, курс и состояние решает ядро, здесь — взмахи под скорость и набор высоты, крен на повороте и пламя из пасти.</summary>
    public sealed class DragonActor
    {
        public Dragon Dragon { get; private set; }
        public readonly Transform Transform;
        readonly CharacterBody _body;
        readonly ClipPlayer _player;
        readonly AnimationClip _breath, _roar, _hurt, _fall;
        readonly Transform _jaw;
        DragonState _shown;
        float _flap, _flight, _bank, _pitch, _yaw, _fire, _sink, _glide, _ember, _rage, _smoke;
        bool _fresh, _spat;
        /// <summary>Где в модели грудь: вокруг неё тело наклоняется и её место сообщает ядро.</summary>
        static readonly Vector3 Chest = new Vector3(0f, 3.67f, 1.26f);

        public Action<string, Vector3, float> Heard;
        public Vector3 Body => Transform.position;
        /// <summary>Над спиной: здесь полоска здоровья.</summary>
        public Vector3 Above => Transform.position + Vector3.up * (1.9f * (Dragon?.Size ?? 1f));

        public DragonActor(GameContent content, Transform parent)
        {
            Transform = parent.Child("Дракон").transform;
            var entry = content.Dragon;
            _body = new CharacterBody(entry, Transform);
            _body.Pivot.localPosition = -Chest;
            _jaw = _body.Bone("Jaw");
            _breath = entry.Clip("Breath"); _roar = entry.Clip("Roar"); _hurt = entry.Clip("Hurt"); _fall = entry.Clip("Fall");
            _player = new ClipPlayer(_body.Animator, new[] { entry.Clip("Fly"), entry.Clip("Glide") }, new[] { _breath, _roar, _hurt, _fall });
        }

        public void Take(Dragon d)
        {
            Dragon = d;
            _shown = DragonState.Circle;
            _yaw = d.Yaw;
            _bank = _pitch = _sink = _fire = _rage = _smoke = 0f;
            _flap = d.Id * 0.31f % 1f;
            _fresh = true;
            _body.Pivot.localScale = Vector3.one * d.Size;
            _body.Pivot.localPosition = -Chest * d.Size;
            _player.Stop(0f);
            Transform.gameObject.SetActive(true);
            _player.Run(true);
            Tick(0f);
        }

        public void Leave() { _player.Run(false); Transform.gameObject.SetActive(false); Dragon = null; }
        public void Dispose() => _player.Dispose();
        public void Flash() => _body.Flash();
        public void Flinch() { if (Dragon.Alive && Dragon.State != DragonState.Breathe) _player.Play(_hurt, 0.12f); }
        /// <summary>Ревёт и выдыхает огонь перед собой: раненый разозлился.</summary>
        public void Rage() { Roar(); _rage = 1.6f; }
        public void Roar() { if (Dragon.Alive && Dragon.State != DragonState.Breathe) _player.Play(_roar, 0.2f); }

        public void Tick(float dt)
        {
            var d = Dragon;
            if (d.State != _shown || _fresh)
            {
                _fresh = false;
                _shown = d.State;
                _spat = false;
                if (d.State == DragonState.Breathe) _player.Play(_breath, 0.3f, 0f, d.StateTime);
                else if (d.State == DragonState.Fall || d.State == DragonState.Down) { if (_player.Action != 4) _player.Play(_fall, 0.15f, 1f, d.State == DragonState.Down ? _fall.length : 0f); }
                else if (_player.Action == 1) _player.Stop(0.5f);
            }
            // Пасть открывается по времени правил, чтобы пламя и урон шли вместе.
            if (d.State == DragonState.Breathe) _player.Time = d.StateTime;
            else if (_player.Action == 2 && _player.Time >= _roar.length - 0.3f || _player.Action == 3 && _player.Time >= _hurt.length - 0.2f) _player.Stop(0.3f);

            float turn = dt > 0f ? Angles.Delta(_yaw, d.Yaw) / dt : 0f;
            _yaw = d.Yaw;
            float ease = 1f - Mathf.Exp(-3f * dt);
            bool falls = d.State == DragonState.Fall || d.State == DragonState.Down;
            // Сбитый заваливается набок и так и ложится.
            _bank = falls ? Mathf.MoveTowards(_bank, d.State == DragonState.Down ? 63f : 40f, (d.State == DragonState.Down ? 150f : 34f) * dt) : Mathf.Lerp(_bank, Mathf.Clamp(-turn * 0.55f, -34f, 34f), ease);
            _pitch = Mathf.Lerp(_pitch, falls || d.State == DragonState.Breathe ? 0f : Mathf.Clamp(-Mathf.Atan2(d.Rise, Mathf.Max(3f, d.Speed)) * Mathf.Rad2Deg * 0.75f, -30f, 30f), ease);
            if (d.State == DragonState.Down) _sink = d.StateTime > 7f ? _sink + dt * 0.5f : Mathf.MoveTowards(_sink, 0.42f, dt);
            Transform.SetPositionAndRotation(d.Position.ToWorld(d.Elevation - _sink), Quaternion.Euler(_pitch, d.Yaw, _bank));

            // Вниз планирует, вверх и по кругу машет: чем круче набор, тем чаще.
            _flight += dt;
            bool rests = d.State == DragonState.Circle && (_flight + d.Id * 1.7f) % 7f > 4.6f;
            _glide = Mathf.Lerp(_glide, d.Rise < -1.2f || rests ? 1f : 0f, 1f - Mathf.Exp(-2.5f * dt));
            float was = _flap;
            _flap = Mathf.Repeat(_flap + dt / 1.1f * (0.95f + Mathf.Clamp(d.Rise, 0f, 6f) * 0.07f), 1f);
            if (!falls && _glide < 0.5f && was < 0.3f && _flap >= 0.3f) Heard?.Invoke("Dragon_Wing", Body, 0.75f);
            _player.Move(0, 1f - _glide, _flap);
            _player.Move(1, _glide, _flight / 2f);
            _player.Tick(dt);
            _body.Tick(dt);
        }

        /// <summary>После того как кости встали на места: струя идёт из пасти в точку, которую жжёт ядро.</summary>
        public void Blaze(float dt, Effects fx, GameMap map)
        {
            var d = Dragon;
            var from = (_jaw != null ? _jaw.position : Body) + Transform.forward * 0.55f;
            if (!d.Burns)
            {
                // В пасти тлеет огонь: ночью по нему видно, где дракон и куда он повернул.
                // Чем он злее, тем ярче: искры сыплются, а из ран тянется дым.
                if (_rage > 0f && d.Alive)
                {
                    _rage -= dt;
                    var ahead = from + Transform.forward * (6f * d.Size) + Vector3.up * 1.2f;
                    if (_rage < 1.25f) for (_fire += dt * 70f; _fire >= 1f; _fire--) fx.Breath(from, ahead + UnityEngine.Random.insideUnitSphere * 1.2f, 0.42f);
                }
                if (d.Alive && d.Anger > 0 && (_smoke += dt * 7f * d.Anger) >= 1f) { _smoke = 0f; fx.Smoke(Body + UnityEngine.Random.insideUnitSphere * (0.8f * d.Size)); }
                if (d.Alive && (_ember += dt * (16f + 22f * d.Anger)) >= 1f) { _ember = 0f; fx.Ember(from, Vec2.FromYaw(d.Yaw).ToWorld(0f) * d.Speed + Vector3.up * d.Rise); }
                return;
            }
            if (!_spat) { _spat = true; Heard?.Invoke("Dragon_Fire", from, 1f); }
            var to = d.Hearth.ToWorld(Mathf.Max(0f, map.Grid.Elevation(d.Hearth)));
            for (_fire += dt * (d.Great ? 150f : 115f); _fire >= 1f; _fire--) fx.Breath(from, to + new Vector3(UnityEngine.Random.Range(-1f, 1f), 0f, UnityEngine.Random.Range(-1f, 1f)) * (d.Wide * 0.55f), d.Size);
            fx.Scorch(to, dt, d.Great ? Skies.EmberTime : 0f);
        }
    }

    /// <summary>Драконы на экране. Тела возвращаются в запас: следующий вылет не собирает их заново.</summary>
    public sealed class Flock
    {
        readonly GameContent _content;
        readonly GameMap _map;
        readonly GameSession _s;
        readonly Effects _fx;
        readonly Transform _root;
        readonly Dictionary<Dragon, DragonActor> _actors = new Dictionary<Dragon, DragonActor>();
        readonly Stack<DragonActor> _spare = new Stack<DragonActor>();
        readonly List<Dragon> _gone = new List<Dragon>();
        public Action<string, Vector3, float> Heard;

        public Flock(GameContent content, GameMap map, GameSession session, Effects fx, Transform parent)
        {
            _content = content; _map = map; _s = session; _fx = fx;
            _root = parent.Child("Небо").transform;
        }

        public DragonActor Find(Dragon d) => d != null && _actors.TryGetValue(d, out var a) ? a : null;
        public int Count => _actors.Count;
        public IEnumerable<DragonActor> Actors => _actors.Values;

        /// <summary>Тело собирается заранее, в сумерках той ночи, когда дракон прилетит.</summary>
        public void Prepare(int count) { if (_spare.Count + _actors.Count < count) { var a = Make(); a.Transform.gameObject.SetActive(false); _spare.Push(a); } }
        DragonActor Make() => new DragonActor(_content, _root) { Heard = (name, at, volume) => Heard?.Invoke(name, at, volume) };

        public void Tick(float dt)
        {
            foreach (var d in _s.Sky.Dragons)
            {
                if (_actors.ContainsKey(d)) continue;
                var a = _spare.Count > 0 ? _spare.Pop() : Make();
                a.Take(d);
                _actors[d] = a;
            }
            _gone.Clear();
            foreach (var kv in _actors)
            {
                if (!_s.Sky.Dragons.Contains(kv.Key)) { _gone.Add(kv.Key); continue; }
                kv.Value.Tick(dt);
            }
            foreach (var d in _gone) { var a = _actors[d]; _actors.Remove(d); a.Leave(); _spare.Push(a); }
        }

        public void Blaze(float dt) { foreach (var a in _actors.Values) a.Blaze(dt, _fx, _map); }

        public void Dispose()
        {
            foreach (var a in _actors.Values) a.Dispose();
            foreach (var a in _spare) a.Dispose();
        }
    }
}
