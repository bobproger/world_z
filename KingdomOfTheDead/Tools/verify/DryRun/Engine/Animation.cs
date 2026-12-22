using System;
using System.Collections.Generic;
using UnityEngine.Animations;

namespace UnityEngine
{
    public enum AnimatorCullingMode { AlwaysAnimate, CullUpdateTransforms, CullCompletely }

    public sealed class AnimationClip : Object
    {
        public float length { get; internal set; }
        internal bool Loop;
        internal string[] Paths = Array.Empty<string>();
    }
    public sealed class Animator : Behaviour
    {
        public bool applyRootMotion { get; set; } = true;
        public AnimatorCullingMode cullingMode { get; set; }
    }
    public sealed class AvatarMask : Object
    {
        internal string[] Paths = Array.Empty<string>();
        internal bool[] On = Array.Empty<bool>();
        public int transformCount { get => Paths.Length; set { Array.Resize(ref Paths, value); Array.Resize(ref On, value); } }
        public void SetTransformPath(int i, string path) => Paths[i] = path;
        public void SetTransformActive(int i, bool on) => On[i] = on;
    }
}

namespace UnityEngine.Playables
{
    public enum DirectorUpdateMode { DSPClock, GameTime, UnscaledGameTime, Manual }
    public interface IPlayable { internal Node At { get; } }
    public interface IPlayableOutput { internal Node Out { get; } }

    /// <summary>Узел графа анимации: смеситель, слои, клип или выход.</summary>
    sealed class Node
    {
        public Graph Owner;
        public string Kind;
        public Node[] Inputs = Array.Empty<Node>();
        public float[] Weights = Array.Empty<float>();
        public double Time, Speed = 1;
        public AnimationClip Clip;
        public Animator Target;
        public void Live() { if (Owner.Dead) throw new InvalidOperationException("The Playable is invalid: граф уже уничтожен"); }
    }

    sealed class Graph { public string Name; public bool Dead, Playing; public Node Output; public readonly List<Node> Nodes = new List<Node>(); public bool Reported; }

    public struct PlayableGraph
    {
        internal Graph G;
        public static PlayableGraph Create(string name) { var g = new Graph { Name = name }; Graphs.All.Add(g); return new PlayableGraph { G = g }; }
        internal Node Add(string kind, int inputs) { Live(); var n = new Node { Owner = G, Kind = kind, Inputs = new Node[inputs], Weights = new float[inputs] }; G.Nodes.Add(n); return n; }
        void Live() { if (G == null || G.Dead) throw new InvalidOperationException("The PlayableGraph is invalid."); }
        public bool IsValid() => G != null && !G.Dead;
        public void SetTimeUpdateMode(DirectorUpdateMode m) => Live();
        public bool Connect<U, V>(U from, int output, V to, int input) where U : struct, IPlayable where V : struct, IPlayable
        {
            Live();
            if (input < 0 || input >= to.At.Inputs.Length) throw new ArgumentOutOfRangeException(nameof(input));
            if (to.At.Inputs[input] != null) throw new InvalidOperationException("Cannot connect input port, it is already connected");
            to.At.Inputs[input] = from.At;
            return true;
        }
        public void Play() { Live(); G.Playing = true; }
        public void Stop() { Live(); G.Playing = false; }
        public void Destroy() { Live(); G.Dead = true; Graphs.All.Remove(G); }
    }

    public static class PlayableExtensions
    {
        public static void SetInputWeight<U>(this U p, int input, float weight) where U : struct, IPlayable
        {
            p.At.Live();
            if (input < 0 || input >= p.At.Weights.Length) throw new IndexOutOfRangeException($"Index {input} is out of range: у узла {p.At.Weights.Length} входов");
            if (!float.IsFinite(weight)) throw new ArgumentException("Вес клипа — не число");
            p.At.Weights[input] = weight;
        }
        public static void SetSpeed<U>(this U p, double v) where U : struct, IPlayable { p.At.Live(); p.At.Speed = v; }
        public static void SetTime<U>(this U p, double v) where U : struct, IPlayable { p.At.Live(); if (!double.IsFinite(v)) throw new ArgumentException("Время клипа — не число"); p.At.Time = v; }
    }
    public static class PlayableOutputExtensions
    {
        public static void SetSourcePlayable<U, V>(this U output, V source) where U : struct, IPlayableOutput where V : struct, IPlayable { output.Out.Live(); output.Out.Inputs = new[] { source.At }; }
    }
}

namespace UnityEngine.Animations
{
    using Playables;

    public struct AnimationClipPlayable : IPlayable
    {
        Node _n;
        Node IPlayable.At => _n;
        public static AnimationClipPlayable Create(PlayableGraph g, AnimationClip clip) { if (clip == null) throw new ArgumentNullException(nameof(clip)); var n = g.Add("клип", 0); n.Clip = clip; return new AnimationClipPlayable { _n = n }; }
    }
    public struct AnimationMixerPlayable : IPlayable
    {
        Node _n;
        Node IPlayable.At => _n;
        public static AnimationMixerPlayable Create(PlayableGraph g, int inputs) => new AnimationMixerPlayable { _n = g.Add("смеситель", inputs) };
    }
    public struct AnimationLayerMixerPlayable : IPlayable
    {
        Node _n;
        Node IPlayable.At => _n;
        public static AnimationLayerMixerPlayable Create(PlayableGraph g, int inputs) => new AnimationLayerMixerPlayable { _n = g.Add("слои", inputs) };
        public void SetLayerMaskFromAvatarMask(uint layer, AvatarMask mask)
        {
            _n.Live();
            if (layer >= _n.Inputs.Length) throw new ArgumentOutOfRangeException(nameof(layer));
            if (mask == null) throw new ArgumentNullException(nameof(mask));
            if (Array.IndexOf(mask.On, true) < 0) Debug.LogError("Маска слоя пуста");
        }
    }
    public struct AnimationPlayableOutput : IPlayableOutput
    {
        Node _n;
        Node IPlayableOutput.Out => _n;
        public static AnimationPlayableOutput Create(PlayableGraph g, string name, Animator target) { if (target == null) throw new ArgumentNullException(nameof(target)); var n = g.Add("выход", 0); n.Target = target; g.G.Output = n; return new AnimationPlayableOutput { _n = n }; }
    }

    static class Graphs
    {
        public static readonly List<Graph> All = new List<Graph>();
        public static int Checked;

        /// <summary>Каждый кадр: веса складываются в единицу, иначе Unity подмешала бы исходную позу; тело с графом ещё живо.</summary>
        public static void Check()
        {
            foreach (var g in All)
            {
                if (!g.Playing || g.Reported || g.Output == null) continue;
                Checked++;
                string wrong = g.Output.Target.Dead ? "тело уничтожено, а граф остался" : g.Output.Inputs.Length == 0 ? "у выхода нет источника" : Wrong(g.Output.Inputs[0]);
                if (wrong == null) continue;
                g.Reported = true;
                Debug.LogError($"Анимация {g.Name}: {wrong}");
            }
        }

        static string Wrong(Node n)
        {
            if (n.Kind == "слои")
            {
                for (int i = 0; i < n.Inputs.Length; i++) if (n.Weights[i] > 0f && Wrong(n.Inputs[i]) is { } bad) return $"слой {i}, {bad}";
                return n.Weights[0] == 1f ? null : "основной слой не в полную силу";
            }
            if (n.Kind != "смеситель") return null;
            float sum = 0f;
            for (int i = 0; i < n.Weights.Length; i++)
            {
                float w = n.Weights[i];
                if (w < 0f) return "отрицательный вес клипа " + n.Inputs[i].Clip.name;
                sum += w;
                if (w > 0f && (n.Inputs[i].Time < 0 || n.Inputs[i].Time > n.Inputs[i].Clip.length + 0.001)) return $"клип {n.Inputs[i].Clip.name} за своей длиной: {n.Inputs[i].Time:0.00} из {n.Inputs[i].Clip.length:0.00}";
            }
            return MathF.Abs(sum - 1f) < 0.01f ? null : $"сумма весов {sum:0.00}";
        }
    }
}
