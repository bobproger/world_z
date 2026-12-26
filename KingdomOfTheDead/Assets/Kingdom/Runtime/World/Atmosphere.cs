using System;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Воздух вокруг камеры: пыльца и пылинки на солнце, мошкара у воды, утренняя дымка над ручьём, лучи сквозь кроны и всплески капель.
    /// Всё рисуется пачками без объектов на сцене. На низком качестве остаются только редкие пылинки и всплески.
    /// </summary>
    public sealed class Atmosphere
    {
        const int Motes = 96, Midges = 28, Banks = 44;
        static readonly int Tint = Shader.PropertyToID("_Color"), Kind = Shader.PropertyToID("_Glow"), Reach = Shader.PropertyToID("_Reach");
        static readonly Vector3 Box = new Vector3(15f, 7f, 15f);

        struct Mote { public Vector3 Cell; public float Phase, Size; }
        struct Bank { public Vector3 At; public float Wide, Phase, Life; }

        readonly GameMap _map;
        readonly Effects _effects;
        readonly Material _glint, _veil, _dark, _rays;
        readonly Mesh _quad;
        readonly Mesh[] _slices = new Mesh[2];
        readonly Mote[] _motes = new Mote[Motes], _midges = new Mote[Midges];
        readonly Bank[] _banks = new Bank[Banks];
        readonly Matrix4x4[] _items = new Matrix4x4[Motes];
        readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        readonly System.Random _dice = new System.Random();
        Vector3 _drift, _swarm;
        float _swarmLife, _time, _drops, _look;
        int _probe;
        /// <summary>Для проверок: сколько пылинок, мошек, полос дымки и видны ли лучи.</summary>
        public int MotesShown { get; private set; }
        public int MidgesShown { get; private set; }
        public int BanksShown { get; private set; }
        public float RaysShown { get; private set; }

        public Atmosphere(GameContent content, GameMap map, Effects effects)
        {
            _map = map; _effects = effects;
            if (content.Flutter == null) return;
            Material Copy(float kind) { var m = new Material(content.Flutter) { enableInstancing = true }; m.SetFloat(Kind, kind); return m; }
            _glint = Copy(1f); _veil = Copy(2f); _dark = Copy(2f);
            if (content.Rays != null) _rays = new Material(content.Rays);
            _quad = new Mesh { name = "Пылинка", vertices = new[] { new Vector3(-1, -1), new Vector3(-1, 1), new Vector3(1, 1), new Vector3(1, -1) }, uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right }, colors = new[] { Color.white, Color.white, Color.white, Color.white }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            _quad.bounds = new Bounds(Vector3.zero, Vector3.one * 2f); _quad.UploadMeshData(true);
            _slices[0] = Slices(9); _slices[1] = Slices(18);
            for (int i = 0; i < Motes; i++) _motes[i] = new Mote { Cell = new Vector3(Roll(0f, 1f), Roll(0f, 1f), Roll(0f, 1f)), Phase = Roll(0f, 60f), Size = Roll(0.0028f, 0.0065f) };
            for (int i = 0; i < Midges; i++) _midges[i] = new Mote { Cell = new Vector3(Roll(-1f, 1f), Roll(-1f, 1f), Roll(-1f, 1f)), Phase = Roll(0f, 60f), Size = Roll(0.005f, 0.008f) };
        }

        float Roll(float from, float to) => from + (to - from) * (float)_dice.NextDouble();

        /// <summary>Слои на весь экран один за другим: дальность и углы считает видеокарта.</summary>
        static Mesh Slices(int count)
        {
            var at = new Vector3[count * 4]; var index = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                // Дальние слои первыми.
                float z = 1f - i / (float)(count - 1);
                at[i * 4] = new Vector3(-1f, -1f, z); at[i * 4 + 1] = new Vector3(-1f, 1f, z); at[i * 4 + 2] = new Vector3(1f, 1f, z); at[i * 4 + 3] = new Vector3(1f, -1f, z);
                int o = i * 6, v = i * 4;
                index[o] = v; index[o + 1] = v + 1; index[o + 2] = v + 2; index[o + 3] = v; index[o + 4] = v + 2; index[o + 5] = v + 3;
            }
            var m = new Mesh { name = "Лучи", vertices = at, triangles = index, bounds = new Bounds(Vector3.zero, Vector3.one * 400f) };
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>progress — путь солнца: по нему видно утро. indoors — над героем крыша.</summary>
        public void Tick(float dt, Camera camera, Vector3 hero, in Climate air, float daylight, float progress, bool indoors, DayLight light, LodProfile profile)
        {
            MotesShown = MidgesShown = BanksShown = 0; RaysShown = 0f;
            if (_glint == null || dt <= 0f) return;
            _time += dt;
            int level = profile.Level;
            var eye = camera.transform.position;
            float dry = 1f - Mathf.Clamp01(air.Rain * 3f + air.Snowfall * 3f), sunny = light.Sunny;
            _look = Mathf.Clamp01(Vector3.Dot(camera.transform.forward, light.SunWay));
            if (!indoors) Splash(dt, eye, camera.transform.forward, air, level);
            Dust(dt, camera, eye, dry * sunny * (1f - 0.7f * air.Snow), level, light);
            Swarm(dt, camera, hero, indoors ? 0f : dry * (1f - air.Snow) * Mathf.Clamp01(daylight * 2f) * (1f - air.Wind), level);
            Mist(dt, camera, eye, Morning(air, daylight, progress), level, daylight, light);
            Rays(camera, eye, air, light, sunny * (indoors ? 0.5f : 1f), Morning(air, daylight, progress), level);
        }

        /// <summary>Сколько сейчас утренней дымки у воды, 0…1: густо на рассвете, к середине утра тает, ветер её сдувает.</summary>
        public static float Morning(in Climate air, float daylight, float progress)
        {
            float dawn = Mathf.Clamp01((daylight - 0.12f) * 4f) * (1f - Num.SmoothStep(0.10f, 0.26f, progress)), dusk = 0.3f * Num.SmoothStep(0.88f, 0.98f, progress) * Mathf.Clamp01(daylight * 3f);
            return Mathf.Clamp01((Mathf.Max(dawn, dusk) + 0.55f * air.Fog) * (1f - 0.75f * air.Wind) * (1f - air.Rain));
        }

        void Draw(Material source, Color color, int count, Vector3 middle, float wide)
        {
            if (count == 0) return;
            _block.SetColor(Tint, color);
            var rp = new RenderParams(source) { matProps = _block, worldBounds = new Bounds(middle, Vector3.one * wide), receiveShadows = false, shadowCastingMode = ShadowCastingMode.Off, lightProbeUsage = LightProbeUsage.Off };
            Graphics.RenderMeshInstanced(rp, _quad, 0, _items, count);
        }

        void Dust(float dt, Camera camera, Vector3 eye, float share, int level, DayLight light)
        {
            var push = Gale.Push(eye);
            _drift += new Vector3(push.x * 0.55f, -0.035f, push.z * 0.55f) * dt;
            int count = Mathf.RoundToInt((level == 0 ? 10 : level == 1 ? 34 : level == 2 ? 62 : Motes) * share);
            if (count == 0) return;
            var face = camera.transform.rotation; var ahead = camera.transform.forward;
            // Узор стоит в мире, а куб едет за камерой.
            var off = _drift - eye;
            for (int i = 0; i < count; i++)
            {
                ref var m = ref _motes[i];
                float t = _time + m.Phase;
                var p = new Vector3(Mathf.Repeat(m.Cell.x + off.x / Box.x, 1f) - 0.5f, Mathf.Repeat(m.Cell.y + off.y / Box.y, 1f) - 0.5f, Mathf.Repeat(m.Cell.z + off.z / Box.z, 1f) - 0.5f);
                var at = new Vector3(p.x * Box.x + 0.16f * Mathf.Sin(t * 0.7f), p.y * Box.y + 0.12f * Mathf.Sin(t * 0.53f + 2f), p.z * Box.z + 0.16f * Mathf.Cos(t * 0.61f));
                float far = at.magnitude;
                if (far < 0.7f || Vector3.Dot(at, ahead) < 0f) continue;
                // Против солнца пылинка вспыхивает, по солнцу еле видна; у края куба гаснет.
                float glare = 0.35f + 0.65f * Mathf.Pow(Mathf.Clamp01(Vector3.Dot(at / far, light.SunWay)), 3f), blink = 0.6f + 0.4f * Mathf.Sin(t * 1.9f);
                float edge = Mathf.Clamp01((1f - 2f * Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z))) * 4f) * Mathf.Clamp01((far - 0.7f) * 1.5f);
                float size = m.Size * glare * blink * edge * (0.75f + far * 0.12f);
                if (size < 0.0008f) continue;
                _items[MotesShown++] = Matrix4x4.TRS(eye + at, face, Vector3.one * size);
            }
            Draw(_glint, light.SunTint * 0.85f, MotesShown, eye, 40f);
        }

        void Swarm(float dt, Camera camera, Vector3 hero, float share, int level)
        {
            int count = level == 0 ? 0 : Mathf.RoundToInt((level == 1 ? 14 : Midges) * share);
            _swarmLife = Mathf.MoveTowards(_swarmLife, count > 0 && (_swarm - hero).sqrMagnitude < 18f * 18f ? 1f : 0f, dt * 0.8f);
            if (count == 0) return;
            if (_swarmLife <= 0f)
            {
                // Толчётся над берегом: у воды, но не над серединой реки.
                float turn = Roll(0f, 6.283f), away = Roll(4f, 13f);
                var p = new Vec2(hero.x + Mathf.Cos(turn) * away, hero.z + Mathf.Sin(turn) * away);
                if (!PlanningGrid.InBounds(p) || !_map.IsFreshWater(p)) return;
                _swarm = p.ToWorld(_map.Elevation(p) + _map.WaterDepth(p) + 1.35f);
                _swarmLife = 0.01f;
            }
            var face = camera.transform.rotation;
            for (int i = 0; i < count; i++)
            {
                ref var m = ref _midges[i];
                float t = (_time + m.Phase) * 2.6f;
                var at = _swarm + new Vector3(m.Cell.x * 0.55f + 0.16f * Mathf.Sin(t * 1.7f), m.Cell.y * 0.5f + 0.22f * Mathf.Sin(t * 1.1f + i), m.Cell.z * 0.55f + 0.16f * Mathf.Cos(t * 1.4f));
                _items[MidgesShown++] = Matrix4x4.TRS(at, face, Vector3.one * (m.Size * _swarmLife));
            }
            Draw(_dark, new Color(0.05f, 0.05f, 0.045f, 0.95f), MidgesShown, _swarm, 6f);
        }

        void Mist(float dt, Camera camera, Vector3 eye, float amount, int level, float daylight, DayLight light)
        {
            int most = level == 0 ? 0 : level == 1 ? 12 : level == 2 ? 28 : Banks;
            var forward = camera.transform.forward; forward.y = 0f;
            var face = Quaternion.LookRotation(forward.sqrMagnitude > 1e-4f ? forward : Vector3.forward);
            var push = Gale.Push(eye) * 0.35f;
            int shown = 0;
            for (int i = 0; i < Banks; i++)
            {
                ref var b = ref _banks[i];
                bool keep = i < most && amount > 0.03f && b.Wide > 0f && (b.At - eye).sqrMagnitude < 40f * 40f;
                b.Life = Mathf.MoveTowards(b.Life, keep ? 1f : 0f, dt * 0.35f);
                if (b.Life <= 0f)
                {
                    b.Wide = 0f;
                    // Одна проба за кадр: воду вокруг ищем понемногу.
                    if (i >= most || amount <= 0.03f || _probe != i % 4) continue;
                    float turn = Roll(0f, 6.283f), away = Roll(5f, 34f);
                    var p = new Vec2(eye.x + Mathf.Cos(turn) * away, eye.z + Mathf.Sin(turn) * away);
                    if (!PlanningGrid.InBounds(p)) continue;
                    float depth = _map.WaterDepth(p);
                    if (depth < 0.05f && !_map.IsFreshWater(p)) continue;
                    b.Wide = Roll(3.2f, 6.4f); b.Phase = Roll(0f, 40f); b.Life = 0.001f;
                    b.At = p.ToWorld(_map.Elevation(p) + depth + 0.62f);
                    continue;
                }
                b.At += push * dt;
                // Над берегом дымка приподнимается вместе с землёй: ровного среза о склон не видно.
                var over = b.At.ToMap();
                if (PlanningGrid.InBounds(over)) b.At.y = Mathf.Lerp(b.At.y, _map.Elevation(over) + _map.WaterDepth(over) + 0.62f, 1f - Mathf.Exp(-1.5f * dt));
                // У самой камеры дымка расступается: стены перед глазами нет.
                float near = Mathf.Clamp01(((b.At - eye).magnitude - 2.5f) / 5f), breath = 0.85f + 0.15f * Mathf.Sin(_time * 0.35f + b.Phase);
                float size = b.Life * near * breath;
                if (size < 0.02f) continue;
                _items[shown++] = Matrix4x4.TRS(b.At, face, new Vector3(b.Wide * (0.7f + 0.3f * size), 1.05f * size * (0.6f + 0.4f * amount), 1f));
            }
            _probe = (_probe + 1) % 4;
            BanksShown = shown;
            // Дымка светлее и холоднее берега: иначе на земле она читается как песок.
            var tone = Color.Lerp(RenderSettings.fogColor, new Color(0.80f, 0.86f, 0.92f), 0.45f) * Mathf.Lerp(0.55f, 1f, daylight);
            tone.a = 0.17f * amount;
            Draw(_veil, tone, shown, eye, 90f);
        }

        void Rays(Camera camera, Vector3 eye, in Climate air, DayLight light, float sunny, float morning, int level)
        {
            if (_rays == null || level < 2 || sunny <= 0.02f) return;
            // Утром и вечером лучи длинные, в тумане и после дождя видны лучше, в ясный полдень почти пропадают.
            float power = sunny * (0.0045f + 0.010f * light.Low + 0.008f * morning + 0.007f * air.Fog + 0.004f * light.Wet);
            power *= 0.12f + 0.88f * _look * _look;
            if (power < 0.0009f) return;
            RaysShown = power;
            var c = light.SunTint; c.a = power;
            _rays.SetColor(Tint, c);
            _rays.SetVector(Reach, new Vector4(1.6f, Mathf.Min(profileReach(level), 46f), level == 2 ? 9f : 18f, _time));
            var rp = new RenderParams(_rays) { worldBounds = new Bounds(eye, Vector3.one * 200f), camera = camera, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off };
            Graphics.RenderMesh(rp, _slices[level == 2 ? 0 : 1], 0, Matrix4x4.identity);
            static float profileReach(int l) => l == 2 ? 34f : 46f;
        }

        /// <summary>Капли разбиваются о землю вокруг героя: короткие всплески, на воде их рисует сама вода.</summary>
        void Splash(float dt, Vector3 eye, Vector3 ahead, in Climate air, int level)
        {
            if (air.Rain < 0.1f) return;
            _drops += dt * air.Rain * (level == 0 ? 14f : level == 1 ? 34f : level == 2 ? 62f : 105f);
            for (int n = 0; _drops >= 1f && n < 8; n++, _drops -= 1f)
            {
                float turn = Mathf.Atan2(ahead.z, ahead.x) + Roll(-0.75f, 0.75f), away = 2.2f + 9f * Mathf.Sqrt(Roll(0f, 1f));
                var p = new Vec2(eye.x + Mathf.Cos(turn) * away, eye.z + Mathf.Sin(turn) * away);
                if (!PlanningGrid.InBounds(p)) continue;
                _effects.Drop(p.ToWorld(_map.Elevation(p) + _map.WaterDepth(p) + 0.02f));
            }
            if (_drops > 8f) _drops = 0f;
        }

        public void Clear() { _swarmLife = 0f; for (int i = 0; i < Banks; i++) _banks[i] = default; }
    }
}
