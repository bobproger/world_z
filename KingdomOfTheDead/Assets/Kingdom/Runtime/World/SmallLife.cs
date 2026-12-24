using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Мелкая жизнь вокруг героя: стая в небе, вороны, взлетающие с поляны, бабочки днём и светлячки ночью.
    /// Пять вызовов отрисовки на всё и ни одного объекта на сцене. У каждого игрока своя: по сети не ходит.
    /// </summary>
    public sealed class SmallLife
    {
        static readonly int Tint = Shader.PropertyToID("_Color"), Glow = Shader.PropertyToID("_Glow");
        const int Flock = 9, Crows = 6, Flies = 12, Sparks = 26;

        struct Crow { public Vector3 At, Away; public float Yaw, Phase, Air; public bool Flying; }
        struct Fly { public Vector3 Home; public float Phase, Life; }

        readonly GameMap _map;
        readonly GroundCover _cover;
        readonly Material _solid, _light;
        readonly Mesh _bird, _perched, _wing, _spark;
        readonly Matrix4x4[] _items = new Matrix4x4[64];
        readonly Matrix4x4[] _still = new Matrix4x4[Crows];
        readonly Crow[] _crows = new Crow[Crows];
        readonly Fly[] _flies = new Fly[Flies], _sparks = new Fly[Sparks];
        readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        readonly System.Random _dice = new System.Random();
        Vector3 _sky, _last;
        float _wait = 3f, _speed, _time;
        int _sitting;
        /// <summary>Стайка вспорхнула: где. Для звука.</summary>
        public Action<Vector3> Flushed;
        public int Shown { get; private set; }
        /// <summary>Для протокола съёмки: где сидят вороны, порхает первая бабочка, сколько кого.</summary>
        public Vector3? Sitting => _sitting > 0 && !_crows[0].Flying ? _crows[0].At : (Vector3?)null;
        public Vector3? Butterfly { get; private set; }
        public int BirdsShown { get; private set; }
        public int FliesShown { get; private set; }
        public int SparksShown { get; private set; }

        public SmallLife(GameContent content, GameMap map)
        {
            _map = map; _cover = new GroundCover(content.GroundCover, content.GroundRoads);
            if (content.Flutter == null) return;
            _solid = new Material(content.Flutter) { enableInstancing = true };
            _light = new Material(content.Flutter) { enableInstancing = true };
            _light.SetFloat(Glow, 1f);
            _bird = Body(0.62f, 0.34f, 0.17f, 0.075f);
            _perched = Folded();
            _wing = Body(0.5f, 0.62f, 0f, 0f);
            _spark = Quad();
        }

        float Roll(float from, float to) => from + (to - from) * (float)_dice.NextDouble();

        /// <summary>Тело и два крыла; крылья лежат по диагонали, поэтому масштаб матрицы по x и y даёт точный взмах.</summary>
        static Mesh Body(float span, float chord, float length, float thick)
        {
            var at = new List<Vector3>(); var color = new List<Color>(); var index = new List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 c, float shade)
            {
                index.Add(at.Count); at.Add(a); index.Add(at.Count); at.Add(b); index.Add(at.Count); at.Add(c);
                for (int i = 0; i < 3; i++) color.Add(new Color(shade, shade, shade, 1f));
            }
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 W(float x, float z) => new Vector3(s * x, x, z);
                Tri(W(0f, chord * 0.5f), W(span * 0.55f, chord * 0.42f), W(0f, -chord * 0.4f), 1f);
                Tri(W(span * 0.55f, chord * 0.42f), W(span * 0.5f, -chord * 0.38f), W(0f, -chord * 0.4f), 0.92f);
                Tri(W(span * 0.55f, chord * 0.42f), W(span, -chord * 0.1f), W(span * 0.5f, -chord * 0.38f), 0.72f);
            }
            if (length > 0f)
            {
                var nose = new Vector3(0f, 0f, length * 1.5f); var tail = new Vector3(0f, 0f, -length * 1.7f);
                var ring = new[] { new Vector3(thick, 0f, 0f), new Vector3(0f, thick, 0f), new Vector3(-thick, 0f, 0f), new Vector3(0f, -thick, 0f) };
                for (int i = 0; i < 4; i++) { Tri(nose, ring[i], ring[(i + 1) % 4], 0.85f); Tri(tail, ring[(i + 1) % 4], ring[i], 0.7f); }
                Tri(new Vector3(0f, 0f, -length), new Vector3(thick * 1.6f, 0f, -length * 2.6f), new Vector3(-thick * 1.6f, 0f, -length * 2.6f), 0.7f);
            }
            var m = new Mesh { name = "Крылья" };
            m.SetVertices(at); m.SetColors(color); m.SetUVs(0, new Vector2[at.Count]); m.SetTriangles(index, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f); m.UploadMeshData(true);
            return m;
        }

        /// <summary>Сидящая ворона в метрах: тело, голова с клювом, хвост и сложенные крылья. Клюв смотрит вперёд, лапы на нуле.</summary>
        static Mesh Folded()
        {
            var at = new List<Vector3>(); var color = new List<Color>(); var index = new List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 c, float shade) { foreach (var v in new[] { a, b, c }) { index.Add(at.Count); at.Add(v); color.Add(new Color(shade, shade, shade, 1f)); } }
            // Кольца вдоль тела: высота середины, половина ширины, половина высоты, где по длине.
            var rings = new[] { (0.10f, 0.012f, 0.008f, -0.25f), (0.125f, 0.04f, 0.022f, -0.13f), (0.15f, 0.072f, 0.062f, -0.03f), (0.175f, 0.068f, 0.066f, 0.05f), (0.225f, 0.036f, 0.04f, 0.105f), (0.25f, 0.034f, 0.034f, 0.145f), (0.247f, 0.012f, 0.012f, 0.175f), (0.236f, 0.002f, 0.002f, 0.225f) };
            const int sides = 6;
            Vector3 On(int r, int k) { var (y, w, h, z) = rings[r]; float a = k * Mathf.PI * 2f / sides; return new Vector3(Mathf.Sin(a) * w, y + Mathf.Cos(a) * h, z); }
            for (int r = 0; r + 1 < rings.Length; r++)
                for (int k = 0; k < sides; k++)
                {
                    // Верх светлее от неба, брюхо темнее.
                    float shade = 0.72f + 0.42f * Mathf.Cos((k + 0.5f) * Mathf.PI * 2f / sides);
                    Tri(On(r, k), On(r + 1, k), On(r + 1, k + 1), shade); Tri(On(r, k), On(r + 1, k + 1), On(r, k + 1), shade);
                }
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 a = new Vector3(s * 0.07f, 0.205f, 0.07f), b = new Vector3(s * 0.088f, 0.125f, 0.02f), c = new Vector3(s * 0.03f, 0.105f, -0.24f), d = new Vector3(s * 0.045f, 0.185f, -0.08f);
                Tri(a, b, c, 1.05f); Tri(a, c, d, 1.25f);
                Tri(new Vector3(s * 0.022f, 0.1f, 0.0f), new Vector3(s * 0.034f, 0.1f, 0.0f), new Vector3(s * 0.03f, 0f, 0.012f), 0.8f);
            }
            var m = new Mesh { name = "Ворона" };
            m.SetVertices(at); m.SetColors(color); m.SetUVs(0, new Vector2[at.Count]); m.SetTriangles(index, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f); m.UploadMeshData(true);
            return m;
        }

        static Mesh Quad()
        {
            var m = new Mesh { name = "Огонёк", vertices = new[] { new Vector3(-1, -1), new Vector3(-1, 1), new Vector3(1, 1), new Vector3(1, -1) }, uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right }, colors = new[] { Color.white, Color.white, Color.white, Color.white }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f); m.UploadMeshData(true);
            return m;
        }

        public void Tick(float dt, Camera camera, Vector3 hero, in Climate air, float daylight, bool indoors, LodProfile profile)
        {
            Shown = BirdsShown = FliesShown = SparksShown = 0; Butterfly = null;
            if (_solid == null || dt <= 0f) return;
            _time += dt;
            _speed = Mathf.Lerp(_speed, Mathf.Min(14f, Vector3.Distance(hero, _last) / dt), Mathf.Min(1f, dt * 4f));
            if ((hero - _last).sqrMagnitude > 900f) { _sky = Vector3.zero; for (int i = 0; i < Crows; i++) _crows[i].Phase = 0f; _sitting = 0; _wait = 2f; }
            _last = hero;
            float share = profile == LodProfile.Low ? 0.5f : 1f, light = Mathf.Lerp(0.16f, 1f, daylight);
            Birds(dt, hero, Flutter.Birds(air, daylight) * share, light);
            Perched(dt, hero, indoors ? 0f : Flutter.Birds(air, daylight), light, share);
            if (indoors) return;
            Butterflies(dt, hero, Flutter.Butterflies(air, daylight) * share, light);
            Fireflies(dt, camera, hero, Flutter.Fireflies(air, daylight) * share);
        }

        void Draw(Mesh mesh, Material source, Color color, int count, Vector3 middle, float reach, Matrix4x4[] items = null)
        {
            if (count == 0) return;
            Shown += count;
            // Параметры копируются при вызове, поэтому блок один на всех.
            _block.SetColor(Tint, color);
            var rp = new RenderParams(source) { matProps = _block, worldBounds = new Bounds(middle, Vector3.one * reach), receiveShadows = false, shadowCastingMode = ShadowCastingMode.Off, lightProbeUsage = LightProbeUsage.Off };
            Graphics.RenderMeshInstanced(rp, mesh, 0, items ?? _items, count);
        }

        /// <summary>flap — угол крыла в радианах.</summary>
        static Matrix4x4 Pose(Vector3 at, Quaternion turn, float size, float flap)
            => Matrix4x4.TRS(at, turn, new Vector3(size * Mathf.Cos(flap), size * Mathf.Sin(flap), size));

        void Birds(float dt, Vector3 hero, float share, float light)
        {
            int count = Mathf.RoundToInt(Flock * share);
            if (count == 0) return;
            // Стая медленно плывёт за героем, а круги делает сама.
            var over = new Vector3(hero.x + 20f, hero.y + 27f, hero.z + 26f);
            _sky = _sky == Vector3.zero ? over : Vector3.MoveTowards(_sky, over, dt * 5f);
            for (int i = 0; i < count; i++)
            {
                float own = i * 1.7f, turn = _time * 0.17f + Mathf.Sin(own) * 0.35f + i * 0.09f, wide = 27f + 5f * Mathf.Sin(own * 2.3f) + 7f * Mathf.Sin(_time * 0.11f);
                var at = _sky + new Vector3(Mathf.Cos(turn) * wide, 3f * Mathf.Sin(_time * 0.3f + own) + i * 0.6f, Mathf.Sin(turn) * wide);
                var ahead = new Vector3(-Mathf.Sin(turn), 0.05f * Mathf.Cos(_time * 0.3f + own), Mathf.Cos(turn));
                // Несколько взмахов — и парит.
                float beat = Mathf.Repeat(_time * 0.34f + own, 1f), flap = beat < 0.55f ? Mathf.Sin(_time * 13f + own) * 0.6f + 0.1f : 0.16f;
                _items[i] = Pose(at, Quaternion.LookRotation(ahead) * Quaternion.Euler(0f, 0f, 18f), 1.55f, flap);
            }
            BirdsShown = count;
            Draw(_bird, _solid, new Color(0.11f * light, 0.11f * light, 0.13f * light, 1f), count, _sky, 120f);
        }

        void Perched(float dt, Vector3 hero, float share, float light, float thrift)
        {
            if (_sitting == 0)
            {
                _wait -= dt;
                if (_wait > 0f || share < 0.4f) return;
                _wait = 1.5f;
                // Место в лугу впереди или сбоку, не под носом и не у домов.
                float turn = Roll(0f, 6.283f), away = Roll(13f, 21f);
                var spot = new Vector2(hero.x + Mathf.Cos(turn) * away, hero.z + Mathf.Sin(turn) * away);
                var middle = new Vec2(spot.x, spot.y);
                _cover.At(middle, out float meadow, out _);
                if (meadow < 0.45f || _map.Grid.IsWater(middle)) return;
                int want = Mathf.Max(3, Mathf.RoundToInt(Crows * thrift));
                for (int i = 0; i < want; i++)
                {
                    var p = new Vec2(spot.x + Roll(-1.7f, 1.7f), spot.y + Roll(-1.7f, 1.7f));
                    _crows[i] = new Crow { At = p.ToWorld(_map.Elevation(p)), Yaw = Roll(0f, 360f), Phase = Roll(1f, 9f) };
                }
                _sitting = want;
                return;
            }
            var centre = _crows[0].At;
            bool rise = false;
            int left = 0, perched = 0;
            for (int i = 0; i < _sitting; i++)
            {
                ref var s = ref _crows[i];
                var flat = new Vector3(s.At.x - hero.x, 0f, s.At.z - hero.z);
                if (!s.Flying)
                {
                    if (flat.sqrMagnitude > 42f * 42f || share < 0.2f) continue;
                    s.Phase -= dt;
                    // Скачок на пару ладоней, потом клюёт.
                    if (s.Phase < 0f) { s.Phase = Roll(0.7f, 3f); s.Yaw += Roll(-70f, 70f); }
                    float hop = s.Phase < 0.22f ? 1f : 0f;
                    var way = Quaternion.Euler(0f, s.Yaw, 0f);
                    if (hop > 0f) { s.At += way * Vector3.forward * (dt * 1.4f); var p = s.At.ToMap(); s.At.y = _map.Elevation(p) ; }
                    float peck = Mathf.Repeat(s.Phase, 0.9f) < 0.2f ? 32f : 0f;
                    _still[perched++] = Matrix4x4.TRS(s.At + Vector3.up * (hop * Mathf.Sin(s.Phase / 0.22f * Mathf.PI) * 0.09f), way * Quaternion.Euler(peck, 0f, 0f), Vector3.one * 1.15f);
                    if (flat.magnitude < Flutter.Shy(_speed)) rise = true;
                    continue;
                }
                s.Air += dt;
                if (s.Air > 7f) continue;
                float quick = Mathf.Min(1f, s.Air * 1.6f);
                s.At += s.Away * (dt * 7.5f * quick) + Vector3.up * (dt * (3.6f - 0.35f * s.Air) + Mathf.Sin(s.Air * 9f + i) * dt * 0.9f);
                _items[left++] = Pose(s.At, Quaternion.LookRotation(s.Away + Vector3.up * 0.25f), 0.78f, 0.12f + Mathf.Sin(s.Air * 21f + i) * 0.85f);
            }
            if (rise)
            {
                for (int i = 0; i < _sitting; i++)
                {
                    ref var s = ref _crows[i];
                    if (s.Flying) continue;
                    var flat = new Vector3(s.At.x - hero.x, 0f, s.At.z - hero.z).normalized;
                    s.Flying = true; s.Air = -Roll(0f, 0.25f); s.Away = Quaternion.Euler(0f, Roll(-35f, 35f), 0f) * flat;
                }
                Flushed?.Invoke(centre);
            }
            if (left + perched == 0) { _sitting = 0; _wait = Roll(9f, 22f); return; }
            var coat = new Color(0.17f * light, 0.17f * light, 0.20f * light, 1f);
            Draw(_bird, _solid, coat, left, centre, 90f);
            Draw(_perched, _solid, coat, perched, centre, 90f, _still);
        }

        /// <summary>Перенести того, кто остался далеко, на новое место вокруг героя.</summary>
        bool Settle(ref Fly f, Vector3 hero, float near, float far, bool wood)
        {
            float turn = Roll(0f, 6.283f), away = Roll(near, far);
            var p = new Vec2(hero.x + Mathf.Cos(turn) * away, hero.z + Mathf.Sin(turn) * away);
            _cover.At(p, out float meadow, out float trees);
            if (meadow + (wood ? trees : 0f) < 0.4f) return false;
            f.Home = p.ToWorld(_map.Elevation(p)); f.Phase = Roll(0f, 50f); f.Life = 0f;
            return true;
        }

        void Butterflies(float dt, Vector3 hero, float share, float light)
        {
            int count = Mathf.RoundToInt(Flies * share), shown;
            for (int pass = 0; pass < 2; pass++)
            {
                shown = 0;
                for (int i = pass; i < count; i += 2)
                {
                    ref var f = ref _flies[i];
                    if (f.Phase == 0f || (f.Home - hero).sqrMagnitude > 19f * 19f) { if (!Settle(ref f, hero, 4f, 15f, false)) continue; }
                    f.Life += dt;
                    float t = _time + f.Phase;
                    var at = f.Home + new Vector3(Mathf.Sin(t * 0.55f) * 1.7f + Mathf.Sin(t * 1.7f) * 0.35f, 0.62f + 0.28f * Mathf.Sin(t * 1.3f) + 0.10f * Mathf.Sin(t * 5.1f), Mathf.Cos(t * 0.43f) * 1.7f);
                    var ahead = new Vector3(Mathf.Cos(t * 0.55f) * 0.93f + Mathf.Cos(t * 1.7f) * 0.6f, 0f, -Mathf.Sin(t * 0.43f) * 0.73f);
                    if (ahead.sqrMagnitude < 1e-4f) ahead = Vector3.forward;
                    float grow = Mathf.Min(1f, f.Life * 0.7f);
                    if (Butterfly == null && grow >= 1f) Butterfly = at;
                    _items[shown++] = Pose(at, Quaternion.LookRotation(ahead) * Quaternion.Euler(-14f, 0f, 0f), 0.105f * grow, 0.35f + Mathf.Sin(t * 21f) * 0.95f);
                }
                FliesShown += shown;
                Draw(_wing, _solid, pass == 0 ? new Color(0.93f * light, 0.90f * light, 0.78f * light, 1f) : new Color(0.92f * light, 0.50f * light, 0.13f * light, 1f), shown, hero, 60f);
            }
        }

        void Fireflies(float dt, Camera camera, Vector3 hero, float share)
        {
            int count = Mathf.RoundToInt(Sparks * share), shown = 0;
            var face = camera.transform.rotation;
            for (int i = 0; i < count; i++)
            {
                ref var f = ref _sparks[i];
                if (f.Phase == 0f || (f.Home - hero).sqrMagnitude > 24f * 24f) { if (!Settle(ref f, hero, 4f, 20f, true)) continue; }
                float t = _time + f.Phase, glow = Mathf.Clamp01(Mathf.Sin(t * 1.15f) * 1.6f);
                if (glow < 0.03f) continue;
                var at = f.Home + new Vector3(Mathf.Sin(t * 0.31f) * 1.3f, 0.7f + 0.45f * Mathf.Sin(t * 0.47f), Mathf.Cos(t * 0.37f) * 1.3f);
                // Вплотную к камере огонёк не должен становиться фонарём.
                float near = Mathf.Clamp((at - camera.transform.position).magnitude * 0.13f, 0.12f, 1f);
                _items[shown++] = Matrix4x4.TRS(at, face, Vector3.one * (0.085f * glow * near));
            }
            SparksShown = shown;
            Draw(_spark, _light, new Color(0.85f, 1.05f, 0.32f, 1f), shown, hero, 70f);
        }
    }
}
