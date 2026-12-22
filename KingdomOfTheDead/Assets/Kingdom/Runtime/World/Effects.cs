using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Короткие эффекты: падающее дерево, щепа, крошка, искры, стрелы башни. Всё из общих запасов, без создания на каждый удар.</summary>
    public sealed class Effects
    {
        sealed class Falling { public Transform Pivot; public MeshRenderer Renderer; public Vector3 Axis; public float Time, Speed, Angle, Rest; public bool Landed; }
        sealed class Bolt { public LineRenderer Line; public Vector3 From, To; public float Time; }

        readonly Transform _root;
        readonly ParticleSystem _debris, _sparks;
        readonly List<Falling> _falling = new List<Falling>();
        readonly List<Bolt> _bolts = new List<Bolt>();
        readonly Material _line;
        /// <summary>Щепа и пыль рисуются без освещения, поэтому ночью их приглушает сам эффект. Искры светятся всегда.</summary>
        public float Daylight = 1f;
        /// <summary>Просьба встряхнуть камеру: сила 0–1.</summary>
        public System.Action<float> Shake;

        public static readonly Color Wood = new Color(0.62f, 0.45f, 0.28f), Rock = new Color(0.55f, 0.57f, 0.55f), Dark = new Color(0.32f, 0.12f, 0.1f), Dust = new Color(0.55f, 0.5f, 0.42f), Fire = new Color(1f, 0.62f, 0.25f), Steel = new Color(1f, 0.92f, 0.7f);

        public Effects(GameContent content, Transform parent)
        {
            _root = parent.Child("Эффекты").transform;
            _line = content.Line;
            _debris = Particles("Щепа", content.Particle, 1.4f, 0.09f);
            _sparks = Particles("Искры", content.Particle, 0.5f, 0.045f);
        }

        ParticleSystem Particles(string name, Material material, float gravity, float size)
        {
            var g = _root.Child(name);
            var ps = g.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.startSize = size;
            main.maxParticles = 160;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var fade = ps.sizeOverLifetime;
            fade.enabled = true;
            fade.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var r = g.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // Система всё время идёт, но сама ничего не выпускает: частицы даёт только Burst.
            ps.Play();
            return ps;
        }

        void Burst(ParticleSystem ps, Vector3 at, Vector3 push, Color color, int count, float speed, float life)
        {
            if (ps == _debris) color *= Mathf.Lerp(0.3f, 1f, Daylight);
            color.a = 1f;
            for (int i = 0; i < count; i++)
            {
                var e = new ParticleSystem.EmitParams
                {
                    position = at + Random.insideUnitSphere * 0.08f,
                    velocity = push + Random.insideUnitSphere * speed + Vector3.up * speed * 0.6f,
                    startLifetime = life * Random.Range(0.6f, 1.2f),
                    startColor = Color.Lerp(color, new Color(color.r * 0.6f, color.g * 0.6f, color.b * 0.6f), Random.value)
                };
                ps.Emit(e, 1);
            }
        }

        public void Chips(Vector3 at, Vector3 towards, Color color) => Burst(_debris, at, towards * 1.2f, color, 7, 1.5f, 0.7f);
        public void Hit(Vector3 at, Vector3 away) { Burst(_debris, at, away * 1.4f, Dark, 8, 1.3f, 0.5f); }
        public void Clang(Vector3 at) => Burst(_sparks, at, Vector3.zero, Steel, 10, 2.4f, 0.28f);
        public void Crumble(Vector3 at, Color color, float size) => Burst(_debris, at + Vector3.up * size * 0.4f, Vector3.zero, color, 26, 1.6f + size, 1f);
        public void Embers(Vector3 at) => Burst(_sparks, at, Vector3.up * 0.7f, Fire, 2, 0.35f, 1.1f);

        /// <summary>Настоящее дерево карты падает от героя вокруг места реза и ложится на землю, пень остаётся на карте.</summary>
        public void Fell(ModelEntry entry, in VhmpRecord tree, Vector3 away, float ground)
        {
            var part = entry.Part("Fell");
            if (part == null) return;
            var pivot = _root.Child("Падающее дерево").transform;
            pivot.SetPositionAndRotation(tree.Position.ToWorld(tree.Elevation) + Vector3.up * (part.Pivot.y * tree.Scale), Quaternion.identity);
            var r = pivot.MeshChild("Крона", part.Lods[0], part.Material, 0);
            r.transform.localRotation = Space3.FromMap(tree.YawDeg);
            r.transform.localScale = Vector3.one * tree.Scale;
            away.y = 0f;
            away = away.sqrMagnitude < 0.01f ? Vector3.forward : away.normalized;
            // Склон: ствол ложится вдоль земли, а не под прямым углом к вертикали.
            float drop = pivot.position.y - ground;
            _falling.Add(new Falling { Pivot = pivot, Renderer = r, Axis = Vector3.Cross(Vector3.up, away), Rest = 86f + Mathf.Clamp(drop * 2f, -14f, 14f), Speed = 5f });
        }

        public void Arrow(Vector3 from, Vector3 to)
        {
            Bolt bolt = null;
            foreach (var b in _bolts) if (!b.Line.enabled) { bolt = b; break; }
            if (bolt == null)
            {
                var line = _root.Child("Стрела").AddComponent<LineRenderer>();
                line.sharedMaterial = _line;
                line.positionCount = 2;
                line.startWidth = 0.025f;
                line.endWidth = 0.045f;
                line.startColor = line.endColor = new Color(0.86f, 0.78f, 0.62f);
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _bolts.Add(bolt = new Bolt { Line = line });
            }
            bolt.From = from;
            bolt.To = to;
            bolt.Time = 0f;
            bolt.Line.enabled = true;
        }

        public void Tick(float dt)
        {
            for (int i = _falling.Count - 1; i >= 0; i--)
            {
                var f = _falling[i];
                f.Time += dt;
                if (!f.Landed)
                {
                    // Сначала ствол нехотя наклоняется, затем набирает скорость, как настоящий маятник.
                    f.Speed += (12f + 150f * Mathf.Sin(f.Angle * Mathf.Deg2Rad)) * dt;
                    f.Angle += f.Speed * dt;
                    if (f.Angle >= f.Rest)
                    {
                        f.Angle = f.Rest;
                        f.Landed = true;
                        f.Time = 0f;
                        var dir = Vector3.Cross(f.Axis, Vector3.up);
                        for (int k = 1; k <= 4; k++) Crumble(f.Pivot.position + dir * (k * 2.2f), Dust, 0.5f);
                        Shake?.Invoke(0.5f);
                    }
                    f.Pivot.rotation = Quaternion.AngleAxis(f.Angle, f.Axis);
                    continue;
                }
                if (f.Time < 2.2f) continue;
                float left = 1f - (f.Time - 2.2f) / 0.7f;
                if (left <= 0f) { Object.Destroy(f.Pivot.gameObject); _falling.RemoveAt(i); continue; }
                f.Pivot.localScale = Vector3.one * left;
            }
            foreach (var b in _bolts)
            {
                if (!b.Line.enabled) continue;
                b.Time += dt / 0.22f;
                if (b.Time >= 1f) { b.Line.enabled = false; continue; }
                b.Line.SetPosition(0, Vector3.Lerp(b.From, b.To, Mathf.Max(0f, b.Time - 0.12f)));
                b.Line.SetPosition(1, Vector3.Lerp(b.From, b.To, b.Time));
            }
        }

        public void Clear()
        {
            foreach (var f in _falling) Object.Destroy(f.Pivot.gameObject);
            _falling.Clear();
            foreach (var b in _bolts) b.Line.enabled = false;
            _debris.Clear();
            _sparks.Clear();
        }
    }
}
