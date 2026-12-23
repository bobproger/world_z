using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Короткие эффекты: падающее дерево, щепа, крошка, искры, стрелы башни. Всё из общих запасов, без создания на каждый удар.</summary>
    public sealed class Effects
    {
        sealed class Falling { public Transform Body; public Mesh Mesh; public Vector3 Axis, Hinge, Lip, Side; public float Time, Speed, Angle, Rest, Length; public bool Landed; public string Species; }
        sealed class Bolt { public LineRenderer Line; public Vector3 From, To; public float Time; }

        readonly Transform _root;
        readonly ParticleSystem _debris, _sparks, _leaves;
        readonly List<Falling> _falling = new List<Falling>();
        readonly List<Bolt> _bolts = new List<Bolt>();
        readonly Material _line;
        /// <summary>Щепа и пыль рисуются без освещения, поэтому ночью их приглушает сам эффект. Искры светятся всегда.</summary>
        public float Daylight = 1f;
        /// <summary>Просьба встряхнуть камеру: сила 0–1.</summary>
        public System.Action<float> Shake;
        /// <summary>Дерево легло: откуда, в какую сторону, какой длины. Кого придавило, решает партия.</summary>
        public System.Action<Vector3, Vector3, float> TreeLanded;

        public static readonly Color Wood = new Color(0.62f, 0.45f, 0.28f), Rock = new Color(0.55f, 0.57f, 0.55f), Dark = new Color(0.32f, 0.12f, 0.1f), Dust = new Color(0.55f, 0.5f, 0.42f), Fire = new Color(1f, 0.62f, 0.25f), Steel = new Color(1f, 0.92f, 0.7f), FreshWood = new Color(0.86f, 0.7f, 0.46f), Rust = new Color(0.62f, 0.34f, 0.2f);
        /// <summary>На каком угле смыкается зарубка: дальше ствол опирается на край пня.</summary>
        const float Closed = 27.5f;

        public Effects(GameContent content, Transform parent)
        {
            _root = parent.Child("Эффекты").transform;
            _line = content.Line;
            _debris = Particles("Щепа", content.Particle, 1.4f, 0.09f);
            _sparks = Particles("Искры", content.Particle, 0.5f, 0.045f);
            _leaves = Particles("Листва", content.Particle, 0.13f, 0.085f);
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
            if (ps != _sparks) color *= Mathf.Lerp(0.3f, 1f, Daylight);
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

        /// <summary>Щепа из зарубки: крупная, светлая, летит навстречу удару.</summary>
        public void Woodchips(Vector3 at, Vector3 towards, float count) => Burst(_debris, at, towards * 3.2f, FreshWood, (int)count, 1.3f, 0.75f);
        /// <summary>Удар по камню: крошка, а если в камне жила — и рыжая пыль.</summary>
        public void RockChips(Vector3 at, Vector3 towards, bool ore)
        {
            Burst(_debris, at, towards * 3f, Rock, 7, 1.4f, 0.6f);
            Burst(_sparks, at, towards * 2f, Steel, 5, 1.9f, 0.22f);
            if (ore) Burst(_debris, at, towards * 2f, Rust, 4, 1f, 0.6f);
        }

        /// <summary>С кроны от каждого удара сыплются листья или хвоя.</summary>
        public void Leaves(Vector3 crown, float radius, string species, int count)
        {
            var color = species == "ElderOak" ? new Color(0.42f, 0.4f, 0.16f) : species == "StreamAlder" ? new Color(0.44f, 0.48f, 0.2f) : new Color(0.2f, 0.31f, 0.19f);
            for (int i = 0; i < count; i++) Burst(_leaves, crown + Vector3.Scale(Random.insideUnitSphere, new Vector3(radius, radius * 0.8f, radius)), Vector3.down * 0.3f, color, 1, 0.45f, 3.4f);
        }

        /// <summary>
        /// Настоящее дерево карты падает в сторону зарубки, пень остаётся на месте. Сперва ствол поворачивается на недорубленной полоске,
        /// а когда зарубка сомкнулась — перекатывается через край пня, как и бывает при валке.
        /// </summary>
        public void Fell(Mesh mesh, Material material, in VhmpRecord tree, Vector3 pivot, Vec2 side, float bark, float ground, in Species species)
        {
            var body = _root.MeshChild("Падающее дерево", mesh, material, 0).transform;
            var cut = tree.Position.ToWorld(tree.Elevation + pivot.y * tree.Scale);
            body.SetPositionAndRotation(cut, Space3.FromMap(tree.YawDeg));
            body.localScale = Vector3.one * tree.Scale;
            var dir = side.ToWorld(0f);
            // Склон: ствол ложится вдоль земли, а не под прямым углом к вертикали.
            float drop = cut.y - ground;
            _falling.Add(new Falling
            {
                Body = body, Mesh = mesh, Axis = Vector3.Cross(Vector3.up, dir), Side = dir, Hinge = cut - dir * (bark * 0.8f), Lip = cut + dir * (bark * 0.96f),
                Rest = 86f + Mathf.Clamp(drop * 2f, -14f, 14f), Speed = 4f, Length = species.Height * tree.Scale, Species = species.Name
            });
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
                    float turn = Mathf.Min(f.Speed * dt, f.Rest - f.Angle);
                    var around = f.Angle < Closed ? f.Hinge : f.Lip;
                    var q = Quaternion.AngleAxis(turn, f.Axis);
                    f.Body.SetPositionAndRotation(around + q * (f.Body.position - around), q * f.Body.rotation);
                    f.Angle += turn;
                    if (f.Angle < f.Rest - 0.01f) continue;
                    f.Landed = true;
                    f.Time = 0f;
                    for (int k = 1; k <= 4; k++) Crumble(f.Lip + f.Side * (k * f.Length * 0.18f), Dust, 0.5f);
                    Leaves(f.Lip + f.Side * (f.Length * 0.62f) + Vector3.up * 0.8f, f.Length * 0.17f, f.Species, 40);
                    Shake?.Invoke(0.5f);
                    TreeLanded?.Invoke(f.Lip, f.Side, f.Length);
                    continue;
                }
                // Полежало — и уходит в землю.
                if (f.Time < 2f) continue;
                f.Body.position += Vector3.down * ((f.Time - 2f) * 3.4f * dt);
                if (f.Time < 3.4f) continue;
                Remove(f);
                _falling.RemoveAt(i);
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

        /// <summary>Сетка упавшего дерева вырезана для него одного и сама не исчезает.</summary>
        static void Remove(Falling f)
        {
            Object.Destroy(f.Body.gameObject);
            Object.Destroy(f.Mesh);
        }

        public void Clear()
        {
            foreach (var f in _falling) Remove(f);
            _falling.Clear();
            foreach (var b in _bolts) b.Line.enabled = false;
            _debris.Clear();
            _sparks.Clear();
            _leaves.Clear();
        }
    }
}
