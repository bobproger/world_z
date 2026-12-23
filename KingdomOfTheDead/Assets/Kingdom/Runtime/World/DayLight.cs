using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Солнце, луна, небо, туман и огонь сердца. Цвета и дальности — из Light_Profiles комплекта карты:
    /// тёплый свет, холодные тени, лёгкая дымка, без засветки и чёрных полос.
    /// </summary>
    public sealed class DayLight
    {
        static readonly Color Sun = Hex(0xFFE5B4), LowSun = Hex(0xFFB070), Moon = Hex(0x8BABFF);
        static readonly Color DaySky = Hex(0x91B6C8), DayGround = Hex(0x4D5B48), NightSky = Hex(0x34496C), NightGround = Hex(0x202D3C);
        static readonly Color DayFog = Hex(0x829C9C), DuskFog = Hex(0xA08A78), NightFog = Hex(0x23384B);
        static readonly int Exposure = Shader.PropertyToID("_Exposure"), Tint = Shader.PropertyToID("_Tint"), Turn = Shader.PropertyToID("_Rotation");

        readonly Light _main, _heart, _lamp;
        readonly Material _sky;
        readonly Camera _camera;
        readonly GroundGlow _heartGlow, _lampGlow;
        Vector3 _lampAt;
        float _lampPower, _lampTime;
        float _night = -1f;

        public DayLight(Light main, Camera camera, GameContent content, GameMap map, Transform parent)
        {
            _main = main;
            _camera = camera;
            _sky = new Material(content.Sky);
            RenderSettings.skybox = _sky;
            RenderSettings.sun = main;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            main.type = LightType.Directional;
            main.shadows = LightShadows.Soft;
            _heart = Point(parent, "Свет сердца", new Color(1f, 0.48f, 0.2f), 15f);
            _lamp = Point(parent, "Свет фонаря", new Color(1f, 0.72f, 0.38f), 9f);
            _heartGlow = new GroundGlow(map, content.Glow, parent, "Отсвет сердца", 9f);
            _lampGlow = new GroundGlow(map, content.Glow, parent, "Отсвет фонаря", 5.5f);
        }

        static Light Point(Transform parent, string name, Color color, float range)
        {
            var l = parent.Child(name).AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.shadows = LightShadows.None;
            l.enabled = false;
            return l;
        }

        static Color Hex(int rgb) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>0 — ночь, 1 — день. progress — путь солнца от восхода до заката.</summary>
        public void Apply(float daylight, float progress, float landRange, float time)
        {
            float high = Mathf.Sin(Mathf.PI * Mathf.Clamp01(progress));
            // Пока света меньше пятой части, солнце уже погасло, а луна ещё не взошла: смена источника не видна.
            bool sun = daylight > 0.2f;
            float strength = sun ? Mathf.InverseLerp(0.2f, 1f, daylight) : 1f - Mathf.InverseLerp(0f, 0.2f, daylight);
            if (sun)
            {
                _main.transform.rotation = Quaternion.Euler(Mathf.Lerp(16f, 47f, high), 270f + 180f * progress, 0f);
                _main.color = Color.Lerp(LowSun, Sun, Mathf.Clamp01(high * 1.8f));
                _main.intensity = 1.15f * strength;
                _main.shadowStrength = 0.72f;
            }
            else
            {
                _main.transform.rotation = Quaternion.Euler(52f, 205f, 0f);
                _main.color = Moon;
                _main.intensity = 0.42f * strength;
                _main.shadowStrength = 0.55f;
            }
            float dusk = sun ? (1f - high) * 0.55f * daylight : 0f;
            var ambient = Color.Lerp(NightSky, DaySky, daylight);
            var ground = Color.Lerp(NightGround, DayGround, daylight);
            RenderSettings.ambientSkyColor = ambient;
            RenderSettings.ambientEquatorColor = Color.Lerp(ambient, ground, 0.45f);
            RenderSettings.ambientGroundColor = ground;
            var fog = Color.Lerp(Color.Lerp(NightFog, DayFog, daylight), DuskFog, dusk);
            RenderSettings.fogColor = fog;
            RenderSettings.fogStartDistance = Mathf.Lerp(35f, landRange * 0.28f, daylight);
            RenderSettings.fogEndDistance = Mathf.Lerp(Mathf.Min(180f, landRange), landRange * 1.01f, daylight);
            _camera.backgroundColor = fog;
            _sky.SetFloat(Exposure, Mathf.Lerp(0.16f, 1f, daylight));
            _sky.SetColor(Tint, Color.Lerp(Color.Lerp(new Color(0.36f, 0.44f, 0.62f), new Color(0.5f, 0.5f, 0.5f), daylight), new Color(0.62f, 0.5f, 0.42f), dusk));
            _sky.SetFloat(Turn, time * 0.15f % 360f);
            if (Mathf.Abs(_night - daylight) > 0.02f) { _night = daylight; DynamicGI.UpdateEnvironment(); }
        }

        /// <summary>Огонь сердца и ближайший зажжённый фонарь. Больше двух точечных источников на слабом телефоне не держим.</summary>
        public void Fires(Vector3? heart, float heartHealth, Vector3? lamp, bool torch, float daylight, float time)
        {
            float flicker = 0.86f + 0.14f * Mathf.PerlinNoise(time * 3.1f, 0.37f), dark = Mathf.Lerp(1f, 0.28f, daylight);
            // Днём отсвет на земле не виден: солнце ярче огня.
            float ground = flicker * Mathf.Lerp(1f, 0.1f, daylight), life = Mathf.Lerp(0.45f, 1f, heartHealth);
            Fire(_heart, _heartGlow, heart, 3.4f * flicker * dark * life, new Color(0.5f, 0.33f, 0.19f) * (ground * life));
            // Огонёк переходит от фонаря к факелу не рывком: прежний гаснет, потом разгорается новый.
            float step = Mathf.Clamp(time - _lampTime, 0f, 0.1f) * 5f;
            _lampTime = time;
            bool same = lamp.HasValue && (lamp.Value - _lampAt).sqrMagnitude < 0.01f;
            _lampPower = Mathf.MoveTowards(_lampPower, same ? 1f : 0f, step);
            if (!same && _lampPower <= 0f && lamp.HasValue) _lampAt = lamp.Value;
            float glow = _lampPower * (torch ? 0f : 1f);
            Fire(_lamp, _lampGlow, _lampPower > 0f ? _lampAt : (Vector3?)null, 2.2f * flicker * dark * _lampPower, new Color(0.42f, 0.33f, 0.21f) * (ground * glow));
        }

        static void Fire(Light light, GroundGlow glow, Vector3? at, float intensity, Color color)
        {
            light.enabled = at.HasValue;
            if (!at.HasValue) { glow.Hide(); return; }
            light.transform.position = at.Value;
            light.intensity = intensity;
            glow.Show(at.Value, color);
        }

        /// <summary>Партия закрыта: её огни в меню не нужны.</summary>
        public void Extinguish()
        {
            _lampPower = 0f;
            Fires(null, 0f, null, false, 1f, 0f);
        }
    }
}
