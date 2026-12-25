using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Kotd.Game
{
    /// <summary>
    /// Проигрывает клипы без Animator Controller. Время каждого клипа задаёт игра, а не граф,
    /// поэтому окно удара в правилах и поза на экране совпадают кадр в кадр.
    /// </summary>
    public sealed class ClipPlayer : IDisposable
    {
        sealed class Track
        {
            public AnimationMixerPlayable Mixer;
            public AnimationClip[] Clips;
            public AnimationClipPlayable[] Nodes;
            public float[] Time, Weight;
            public int Active = -1;
            public float Rate = 10f, Speed = 1f;

            public Track(PlayableGraph graph, AnimationClip[] clips)
            {
                Clips = clips;
                Nodes = new AnimationClipPlayable[clips.Length];
                Time = new float[clips.Length];
                Weight = new float[clips.Length];
                Mixer = AnimationMixerPlayable.Create(graph, clips.Length);
                for (int i = 0; i < clips.Length; i++)
                {
                    Nodes[i] = AnimationClipPlayable.Create(graph, clips[i]);
                    Nodes[i].SetSpeed(0);
                    graph.Connect(Nodes[i], 0, Mixer, i);
                }
            }

            public int IndexOf(AnimationClip clip) { int i = Array.IndexOf(Clips, clip); return i >= 0 ? i : throw new ArgumentException("Клип не подключён: " + (clip != null ? clip.name : "null")); }

            /// <summary>Двигает время активного клипа и плавно меняет веса. Возвращает сумму весов.</summary>
            public float Step(float dt, int from)
            {
                float sum = 0f;
                for (int i = from; i < Clips.Length; i++)
                {
                    Weight[i] = Mathf.MoveTowards(Weight[i], i == Active ? 1f : 0f, Rate * dt);
                    if (i == Active) Time[i] = Mathf.Min(Time[i] + Speed * dt, Clips[i].length);
                    sum += Weight[i];
                }
                return sum;
            }

            public void Apply(int from, float scale)
            {
                for (int i = from; i < Clips.Length; i++)
                {
                    Mixer.SetInputWeight(i, Weight[i] * scale);
                    if (Weight[i] > 0f) Nodes[i].SetTime(Time[i]);
                }
            }
        }

        PlayableGraph _graph;
        AnimationLayerMixerPlayable _layers;
        readonly Track _body, _upper;
        readonly int _moves;
        readonly float[] _moveWeight, _movePhase;

        /// <summary>moves — клипы движения с общей фазой, actions — разовые, upper — действия верхней половины тела по маске.</summary>
        public ClipPlayer(Animator animator, AnimationClip[] moves, AnimationClip[] actions, AnimationClip[] upper = null, AvatarMask mask = null)
        {
            _moves = moves.Length;
            _moveWeight = new float[_moves];
            _movePhase = new float[_moves];
            _moveWeight[0] = 1f;
            var all = new AnimationClip[moves.Length + actions.Length];
            moves.CopyTo(all, 0);
            actions.CopyTo(all, moves.Length);

            _graph = PlayableGraph.Create(animator.gameObject.name);
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(_graph, "Поза", animator);
            _body = new Track(_graph, all);
            if (upper != null)
            {
                _upper = new Track(_graph, upper);
                _layers = AnimationLayerMixerPlayable.Create(_graph, 2);
                _graph.Connect(_body.Mixer, 0, _layers, 0);
                _graph.Connect(_upper.Mixer, 0, _layers, 1);
                _layers.SetInputWeight(0, 1f);
                _layers.SetInputWeight(1, 0f);
                _layers.SetLayerMaskFromAvatarMask(1, mask);
                output.SetSourcePlayable(_layers);
            }
            else output.SetSourcePlayable(_body.Mixer);
            Tick(0f);
            _graph.Play();
        }

        /// <summary>Вес и фаза (0–1) клипа движения.</summary>
        public void Move(int index, float weight, float phase) { _moveWeight[index] = weight; _movePhase[index] = phase - Mathf.Floor(phase); }

        public void Play(AnimationClip clip, float fade, float speed = 1f, float start = 0f)
        {
            int i = _body.IndexOf(clip);
            _body.Active = i;
            _body.Time[i] = start;
            _body.Speed = speed;
            _body.Rate = 1f / Mathf.Max(0.001f, fade);
        }

        public void Stop(float fade) { _body.Active = -1; _body.Rate = 1f / Mathf.Max(0.001f, fade); }

        public void PlayUpper(AnimationClip clip, float fade, float speed, float start = 0f)
        {
            int i = _upper.IndexOf(clip);
            if (_upper.Active != i || speed > 0f) _upper.Time[i] = start;
            _upper.Active = i;
            _upper.Speed = speed;
            _upper.Rate = 1f / Mathf.Max(0.001f, fade);
        }

        public void StopUpper(float fade) { if (_upper == null) return; _upper.Active = -1; _upper.Rate = 1f / Mathf.Max(0.001f, fade); }

        /// <summary>Время активного разового клипа. Правила задают его сами, когда поза обязана совпасть с окном удара.</summary>
        public float Time
        {
            get => _body.Active >= 0 ? _body.Time[_body.Active] : 0f;
            set { if (_body.Active >= 0) _body.Time[_body.Active] = Mathf.Clamp(value, 0f, _body.Clips[_body.Active].length); }
        }

        public bool Playing => _body.Active >= 0;

        /// <summary>Номер разового клипа с единицы, 0 — нет. По нему тот же клип играет герой на телефоне друга.</summary>
        public int Action => _body.Active >= 0 ? _body.Active - _moves + 1 : 0;
        /// <summary>Клип верхней половины тела по его номеру.</summary>
        public AnimationClip UpperClip(int upper) => _upper != null && upper > 0 && upper <= _upper.Clips.Length ? _upper.Clips[upper - 1] : null;
        public int Upper => _upper != null && _upper.Active >= 0 ? _upper.Active + 1 : 0;
        public float UpperTime { get => Upper > 0 ? _upper.Time[_upper.Active] : 0f; set { if (Upper > 0) _upper.Time[_upper.Active] = Mathf.Clamp(value, 0f, _upper.Clips[_upper.Active].length); } }
        public void PlayAction(int action, float fade) { int i = action - 1 + _moves; if (i >= _moves && i < _body.Clips.Length) Play(_body.Clips[i], fade, 0f); }
        public void PlayUpper(int upper, float fade) { if (upper > 0 && upper <= _upper.Clips.Length) PlayUpper(_upper.Clips[upper - 1], fade, 0f); }

        public void Tick(float dt)
        {
            float action = _body.Step(dt, _moves);
            float left = Mathf.Max(0f, 1f - action), total = 0f;
            for (int i = 0; i < _moves; i++) total += _moveWeight[i];
            // Сумма весов обязана быть единицей: недостающую долю Unity дополнила бы исходной Т-позой.
            for (int i = 0; i < _moves; i++)
            {
                _body.Weight[i] = left * _moveWeight[i] / Mathf.Max(1e-4f, total);
                _body.Time[i] = _movePhase[i] * _body.Clips[i].length;
            }
            _body.Apply(0, 1f / Mathf.Max(1f, action));
            if (_upper == null) return;
            float upper = _upper.Step(dt, 0);
            _upper.Apply(0, 1f / Mathf.Max(1e-4f, upper));
            _layers.SetInputWeight(1, Mathf.Min(1f, upper));
        }

        /// <summary>Анимация идёт и на паузе: для героя в сумке.</summary>
        public void Free() => _graph.SetTimeUpdateMode(DirectorUpdateMode.UnscaledGameTime);

        /// <summary>Выключенное тело из запаса не считает анимацию.</summary>
        public void Run(bool on) { if (on) _graph.Play(); else _graph.Stop(); }

        public void Dispose() { if (_graph.IsValid()) _graph.Destroy(); }

        /// <summary>Маска «всё выше таза» для костей под корнем root.</summary>
        public static AvatarMask UpperBody(Transform animatorRoot, Transform spine)
        {
            var bones = animatorRoot.GetComponentsInChildren<Transform>(true);
            var mask = new AvatarMask { transformCount = bones.Length };
            for (int i = 0; i < bones.Length; i++)
            {
                mask.SetTransformPath(i, PathOf(animatorRoot, bones[i]));
                mask.SetTransformActive(i, bones[i] == spine || bones[i].IsChildOf(spine));
            }
            return mask;
        }

        public static string PathOf(Transform root, Transform t)
        {
            string path = "";
            for (; t != null && t != root; t = t.parent) path = path.Length == 0 ? t.name : t.name + "/" + path;
            return path;
        }
    }
}
