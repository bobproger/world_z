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
        static readonly Color Sun = Hex(0xFFE5B4), LowSun = Hex(0xFFB374), Moon = Hex(0x8BABFF);
        static readonly Color DaySky = Hex(0x91B6C8), DuskSky = Hex(0xB2A6B8), NightSky = Hex(0x34496C);
        static readonly Color DayGround = Hex(0x4D5B48), DuskGround = Hex(0x6C6250), NightGround = Hex(0x202D3C);
        static readonly Color DayFog = Hex(0x8FA9AB), DuskFog = Hex(0xB98F74), NightFog = Hex(0x23384B);
        // Купол неба: зенит, горизонт, облака на свету и в тени.
        static readonly Color DayZenith = Hex(0x4E86B8), DuskZenith = Hex(0x56608F), NightZenith = Hex(0x0C1730);
        static readonly Color DayHorizon = Hex(0xB9D2D8), DuskHorizon = Hex(0xE8A878), NightHorizon = Hex(0x2A4160);
        static readonly Color DayCloud = Hex(0xFFFBF2), DuskCloud = Hex(0xFFC39A), NightCloud = Hex(0x3C5272);
        static readonly Color DayShade = Hex(0x9DB3C2), DuskShade = Hex(0x8A6F8C), NightShade = Hex(0x1A2740), Glow = Hex(0xFF7A3C);
        static readonly int Zenith = Shader.PropertyToID("_Zenith"), Horizon = Shader.PropertyToID("_Horizon"), Haze = Shader.PropertyToID("_Haze"),
            SunColor = Shader.PropertyToID("_SunColor"), GlowId = Shader.PropertyToID("_Glow"), CloudLight = Shader.PropertyToID("_CloudLight"),
            CloudShade = Shader.PropertyToID("_CloudShade"), SunAt = Shader.PropertyToID("_SunAt"), MoonAt = Shader.PropertyToID("_MoonAt"), Power = Shader.PropertyToID("_Night"), Overcast = Shader.PropertyToID("_Overcast"),
            SeasonId = Shader.PropertyToID("_KotdSeason"), WindId = Shader.PropertyToID("_KotdWind"),
            SkyHigh = Shader.PropertyToID("_KotdSkyHigh"), SkyLow = Shader.PropertyToID("_KotdSkyLow"), SkyGlow = Shader.PropertyToID("_KotdSkyGlow"), SkyCloud = Shader.PropertyToID("_KotdSkyCloud"), SkySun = Shader.PropertyToID("_KotdSkySun");
        static readonly Color GreyZenith = Hex(0x6E7F8C), GreyHorizon = Hex(0xA9B4B8), GreyCloud = Hex(0xC4CBCE), GreyShade = Hex(0x77858F), SnowHaze = Hex(0xC2CCD4);
        float _gust, _wet;
        static readonly int ShadeId = Shader.PropertyToID("_KotdShade");
        const float CloudScale = 0.0026f;
        Vector2 _shadeAt;
        readonly Color32[] _cover;
        const int CoverSide = 128;
        readonly System.Collections.Generic.List<(Material Skin, float Gloss)> _armour = new System.Collections.Generic.List<(Material, float)>();
        float _shine = -1f;

        /// <summary>Сырость земли, 0…1: растёт в дождь, сохнет минуты две.</summary>
        public float Wet => _wet;
        /// <summary>Сколько солнца доходит сюда сквозь облака и пасмурность, 0…1. Ночью ноль.</summary>
        public float Sunny { get; private set; }
        /// <summary>Солнце у самого горизонта: заря.</summary>
        public float Low { get; private set; }
        public Vector3 SunWay { get; private set; } = Vector3.up;
        public Color SunTint { get; private set; } = Color.white;

        readonly Light _main, _heart, _lamp;
        readonly Material _sky;
        readonly Camera _camera;
        readonly GroundGlow _heartGlow, _lampGlow, _bonfireGlow;
        Vector3 _bonfireAt;
        float _bonfire;
        Vector3 _lampAt;
        float _lampPower, _lampTime;
        readonly System.Collections.Generic.List<Material> _dead = new System.Collections.Generic.List<Material>();
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        float _pale = -1f;
        float _seen = -1f, _moonAge, _clock;

        public DayLight(Light main, Camera camera, GameContent content, GameMap map, Transform parent)
        {
            _main = main;
            _camera = camera;
            foreach (var z in content.Zombies)
                if (z?.MeshMaterials != null) foreach (var m in z.MeshMaterials) if (m != null && m.IsKeywordEnabled("_EMISSION") && !_dead.Contains(m)) _dead.Add(m);
            _sky = new Material(content.Sky);
            Shader.SetGlobalTexture("_KotdClouds", _sky.GetTexture("_Clouds"));
            _cover = Copy(_sky.GetTexture("_Clouds"));
            foreach (var skin in content.Hero.Model != null ? content.Hero.Model.GetComponentsInChildren<Renderer>(true) : new Renderer[0])
                foreach (var m in skin.sharedMaterials) if (m != null && m.HasProperty("_Smoothness") && !_armour.Exists(a => a.Skin == m)) _armour.Add((m, m.GetFloat("_Smoothness")));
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
            _bonfireGlow = new GroundGlow(map, content.Glow, parent, "Отсвет костра", 7.5f);
        }

        /// <summary>Мелкая копия облаков для процессора: по ней герой входит в тень облака вместе с землёй.</summary>
        static Color32[] Copy(Texture clouds)
        {
            if (clouds == null) return null;
            var small = RenderTexture.GetTemporary(CoverSide, CoverSide, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var before = RenderTexture.active;
            Graphics.Blit(clouds, small);
            RenderTexture.active = small;
            var t = new Texture2D(CoverSide, CoverSide, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, CoverSide, CoverSide), 0, 0);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(small);
            var pixels = t.GetPixels32();
            Object.Destroy(t);
            return pixels;
        }

        /// <summary>Доля солнца под облаком: то же, что KotdCloud.</summary>
        float Shaded(Vector3 at, float power)
        {
            if (_cover == null || power <= 0f) return 1f;
            float u = Mathf.Repeat(at.x * CloudScale + _shadeAt.x, 1f) * CoverSide - 0.5f, v = Mathf.Repeat(at.z * CloudScale + _shadeAt.y, 1f) * CoverSide - 0.5f;
            int x = Mathf.FloorToInt(u), y = Mathf.FloorToInt(v);
            float At(int i, int j) => _cover[(j & CoverSide - 1) * CoverSide + (i & CoverSide - 1)].r / 255f;
            float cover = Mathf.Lerp(Mathf.Lerp(At(x, y), At(x + 1, y), u - x), Mathf.Lerp(At(x, y + 1), At(x + 1, y + 1), u - x), v - y);
            float k = Mathf.Clamp01((cover - 0.28f) / 0.44f);
            return 1f - power * k * k * (3f - 2f * k);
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

        /// <summary>День, вечерняя или утренняя заря, ночь: смесь по тому, как низко солнце.</summary>
        static Color Blend(Color day, Color dusk, Color night, float daylight, float warm) => Color.Lerp(Color.Lerp(night, day, daylight), dusk, warm);

        static Vector3 Aim(float azimuth, float height)
        {
            float a = azimuth * Mathf.Deg2Rad, h = height * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * Mathf.Cos(h), Mathf.Sin(h), Mathf.Cos(a) * Mathf.Cos(h));
        }

        /// <summary>0 — ночь, 1 — день. progress — путь солнца от восхода до заката.</summary>
        public void Apply(float daylight, float progress, float landRange, float time, in Climate air, Vector3 hero = default)
        {
            float grey = Mathf.Clamp01(air.Clouds) * daylight, veil = Mathf.Max(air.Fog, 0.75f * air.Snowfall, 0.45f * air.Rain);
            float beat = Mathf.Clamp(time - _clock, 0f, 0.25f);
            // Земля мокнет за полминуты и сохнет за две.
            _wet = Mathf.MoveTowards(_wet, air.Rain > 0.15f ? 1f : 0f, beat / (air.Rain > 0.15f ? 30f : 120f));
            _gust = (_gust + beat * Mathf.Lerp(1.1f, 3.4f, air.Wind)) % 6283.1853f;
            Shader.SetGlobalVector(SeasonId, new Vector4(air.Snow, air.Autumn, air.Spring, _wet));
            var breeze = Skyfall.Breeze(1f);
            Shader.SetGlobalVector(WindId, new Vector4(0.25f + air.Wind, _gust, breeze.x, breeze.y));
            // Солнце на небе: утром поднимается из-за востока, днём высоко на юге, вечером садится на западе.
            float arc = Mathf.Sin(Mathf.PI * Mathf.Clamp01(progress)), height = 47f * arc + Mathf.Lerp(-8f, 3f, daylight);
            float azimuth = 90f + 180f * progress;
            // Заря: солнце у самого горизонта. Глубокой ночью её нет.
            float low = (height - 3f) / 9f, warm = Mathf.Exp(-low * low) * Mathf.Clamp01(daylight * 3f + 0.06f);

            // Луна восходит, когда стемнело, и всю ночь идёт по небу; к рассвету гаснет.
            float step = Mathf.Clamp(time - _clock, 0f, 0.25f);
            _clock = time;
            _moonAge = daylight > 0.9f ? 0f : _moonAge + step;
            float moonPath = _moonAge / (_moonAge + 200f), moonUp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.1f, daylight));
            var moonAt = Aim(Mathf.Lerp(105f, 250f, moonPath), 19f + 21f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(moonPath * 1.1f + 0.06f)));

            // Пока света меньше пятой части, солнце уже погасло, а луна ещё не взошла: смена источника не видна.
            bool sun = daylight > 0.2f;
            float strength = sun ? Mathf.InverseLerp(0.2f, 1f, daylight) : 1f - Mathf.InverseLerp(0f, 0.2f, daylight);
            if (sun)
            {
                _main.transform.rotation = Quaternion.LookRotation(-Aim(azimuth, Mathf.Max(19f, height)));
                _main.color = Color.Lerp(Sun, LowSun, Mathf.Clamp01(warm * 1.15f));
                _main.intensity = Mathf.Lerp(1.2f, 1.5f, warm) * strength * (1f - 0.58f * grey) * (1f - 0.18f * air.Snow);
                // Только сила существующей тени: ни карта теней, ни число источников не растут.
                _main.shadowStrength = LightMood.SunShadowStrength(daylight, grey, veil, air.Snow);
            }
            else
            {
                // Свет луны круче, чем она стоит на небе: иначе вся поляна лежала бы в тени леса.
                _main.transform.rotation = Quaternion.LookRotation(-Aim(Mathf.Lerp(105f, 250f, moonPath), 50f));
                _main.color = Moon;
                _main.intensity = 0.45f * strength * (1f - 0.35f * air.Clouds);
                _main.shadowStrength = 0.55f;
            }
            // Тени облаков бегут по ветру. Герой, дома и земля темнеют вместе: сила солнца уже с тенью над героем, остальное считает шейдер.
            _shadeAt -= Gale.Heading * (beat * CloudScale * Mathf.Lerp(3.5f, 9f, air.Wind));
            _shadeAt.x = Mathf.Repeat(_shadeAt.x, 1f); _shadeAt.y = Mathf.Repeat(_shadeAt.y, 1f);
            float veiled = sun ? 0.5f * Mathf.InverseLerp(0.3f, 0.85f, daylight) * (1f - grey) * (1f - Mathf.Clamp01(veil)) : 0f, open = Shaded(hero, veiled);
            Shader.SetGlobalVector(ShadeId, new Vector4(_shadeAt.x, _shadeAt.y, veiled, 1f / open));
            _main.intensity *= open;
            Sunny = sun ? strength * (1f - 0.92f * grey) * open * (1f - 0.7f * air.Rain) : 0f;
            Low = warm; SunWay = -_main.transform.forward; SunTint = _main.color;
            // Мокрые латы блестят сильнее сухих.
            if (Mathf.Abs(_wet - _shine) > 0.02f) { _shine = _wet; foreach (var a in _armour) a.Skin.SetFloat("_Smoothness", Mathf.Clamp01(a.Gloss * (1f + 0.35f * _wet) + 0.12f * _wet)); }
            // Лунный отсвет на мертвецах: ночь остаётся ночью, но силуэт у кромки леса виден и на солнечном экране телефона.
            float pale = Mathf.InverseLerp(0.35f, 0.05f, daylight);
            if (Mathf.Abs(pale - _pale) > 0.02f || pale != _pale && (pale == 0f || pale == 1f))
            {
                _pale = pale;
                foreach (var m in _dead) m.SetColor(Emission, new Color(0.17f, 0.22f, 0.32f) * pale);
            }
            float tint = warm * 0.62f;
            var ambient = Blend(DaySky, DuskSky, NightSky, daylight, tint);
            var ground = Blend(DayGround, DuskGround, NightGround, daylight, tint);
            ambient = Color.Lerp(ambient, new Color(ambient.grayscale, ambient.grayscale, ambient.grayscale) * 1.12f, 0.55f * grey);
            RenderSettings.ambientSkyColor = ambient;
            RenderSettings.ambientEquatorColor = Color.Lerp(ambient, ground, 0.45f);
            RenderSettings.ambientGroundColor = ground;
            var fog = Blend(DayFog, DuskFog, NightFog, daylight, tint);
            fog = Color.Lerp(fog, GreyHorizon * Mathf.Lerp(0.22f, 1f, daylight), 0.6f * air.Clouds);
            if (air.Snow > 0f) fog = Color.Lerp(fog, SnowHaze * Mathf.Lerp(0.26f, 1f, daylight), 0.5f * air.Snow);
            RenderSettings.fogColor = fog;
            RenderSettings.fogStartDistance = Mathf.Lerp(35f, landRange * 0.28f, daylight);
            RenderSettings.fogEndDistance = Mathf.Lerp(Mathf.Min(180f, landRange), landRange * 1.01f, daylight);
            // Туман, дождь и метель закрывают даль.
            RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, 6f, veil);
            RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, Mathf.Lerp(150f, 95f, air.Fog), veil * 0.92f);
            _camera.backgroundColor = fog;

            var high = Color.Lerp(Blend(DayZenith, DuskZenith, NightZenith, daylight, warm * 0.7f), GreyZenith, 0.75f * grey);
            _sky.SetColor(Zenith, high);
            var edge = Color.Lerp(Blend(DayHorizon, DuskHorizon, NightHorizon, daylight, warm * 0.85f), GreyHorizon, 0.7f * grey);
            _sky.SetColor(Horizon, edge);
            _sky.SetColor(Haze, fog);
            _sky.SetColor(SunColor, Color.Lerp(Sun, LowSun, warm));
            var glow = Glow;
            glow.a = warm * 0.95f * (1f - 0.7f * grey);
            _sky.SetColor(GlowId, glow);
            var cloud = Blend(DayCloud, DuskCloud, NightCloud, daylight, warm * 0.85f);
            cloud = Color.Lerp(cloud, GreyCloud, 0.8f * grey);
            cloud.a = Mathf.Lerp(0.6f, 0.9f, daylight);
            _sky.SetFloat(Overcast, air.Clouds);
            _sky.SetColor(CloudLight, cloud);
            var shade = Color.Lerp(Blend(DayShade, DuskShade, NightShade, daylight, warm * 0.8f), GreyShade, 0.8f * grey);
            _sky.SetColor(CloudShade, shade);
            // То же небо видит вода (Kingdom/Water).
            var side = Aim(azimuth, 0f);
            Shader.SetGlobalVector(SkyHigh, high.linear); Shader.SetGlobalVector(SkyLow, edge.linear); Shader.SetGlobalVector(SkyGlow, glow.linear);
            var overhead = Color.Lerp(shade, cloud, 0.6f); overhead.a = cloud.a;
            Shader.SetGlobalVector(SkyCloud, overhead.linear);
            Shader.SetGlobalVector(SkySun, new Vector4(side.x, side.z, time, air.Clouds));
            _sky.SetVector(SunAt, Aim(azimuth, height));
            _sky.SetVector(MoonAt, moonAt);
            // Облака и дымка скрывают рисунок ночного неба, но не гасят свет на игровой земле.
            float skyTransparency = LightMood.NightSkyTransmission(air.Clouds, veil);
            _sky.SetVector(Power, new Vector4(Mathf.InverseLerp(0.4f, 0f, daylight) * skyTransparency, moonUp * LightMood.MoonTransmission(skyTransparency), Mathf.InverseLerp(-7f, -1f, height) * (1f - 0.95f * Mathf.Clamp01(air.Clouds * 1.3f - 0.3f)), time % 3600f));
            // Отражения пересчитываются редко: это заметная работа для телефона.
            if (Mathf.Abs(_seen - daylight) > 0.12f) { _seen = daylight; DynamicGI.UpdateEnvironment(); }
        }

        /// <summary>Огонь сердца и ближайший зажжённый фонарь. Больше двух точечных источников на слабом телефоне не держим.</summary>
        public void Fires(Vector3? heart, float heartHealth, Vector3? lamp, bool torch, float daylight, float time, (Vector3 At, float Power) blaze = default, (Vector3 At, float Power) bonfire = default)
        {
            Kindle(heart, heartHealth, lamp, torch, daylight, time, blaze, bonfire);
            Tell(0, _heart);
            Tell(1, _lamp);
            Shader.SetGlobalVectorArray(FireAt, _fireAt);
            Shader.SetGlobalVectorArray(FireTint, _fireTint);
        }

        static readonly int FireAt = Shader.PropertyToID("_KotdFireAt"), FireTint = Shader.PropertyToID("_KotdFireTint");
        readonly Vector4[] _fireAt = new Vector4[2], _fireTint = new Vector4[2];

        /// <summary>Листья темнее земли и ловят свет ребром: без прибавки трава у костра оставалась бы чёрной.</summary>
        const float Leaves = 2.4f;

        /// <summary>Тот же огонь для травы и леса: они рисуются пачками и точечных источников не видят.</summary>
        void Tell(int i, Light l)
        {
            var p = l.transform.position;
            _fireAt[i] = new Vector4(p.x, p.y, p.z, 1f / (l.range * l.range));
            _fireTint[i] = l.enabled ? (Vector4)(l.color.linear * (l.intensity * Leaves)) : Vector4.zero;
        }

        void Kindle(Vector3? heart, float heartHealth, Vector3? lamp, bool torch, float daylight, float time, (Vector3 At, float Power) blaze, (Vector3 At, float Power) bonfire)
        {
            float flicker = 0.86f + 0.14f * Mathf.PerlinNoise(time * 3.1f, 0.37f), dark = Mathf.Lerp(1f, 0.28f, daylight);
            // Днём отсвет на земле не виден: солнце ярче огня.
            float ground = flicker * Mathf.Lerp(1f, 0.1f, daylight), life = Mathf.Lerp(0.45f, 1f, heartHealth);
            Fire(_heart, _heartGlow, heart, 3.4f * flicker * dark * life, new Color(0.66f, 0.46f, 0.3f) * (ground * life));
            // Огонёк переходит от фонаря к факелу не рывком: прежний гаснет, потом разгорается новый.
            float step = Mathf.Clamp(time - _lampTime, 0f, 0.1f) * 5f;
            _lampTime = time;
            bool same = lamp.HasValue && (lamp.Value - _lampAt).sqrMagnitude < 0.01f;
            _lampPower = Mathf.MoveTowards(_lampPower, same ? 1f : 0f, step);
            if (!same && _lampPower <= 0f && lamp.HasValue) _lampAt = lamp.Value;
            float glow = _lampPower * (torch ? 0f : 1f);
            // Большой огонь забирает себе свет фонаря: рядом с ним фонаря всё равно не видно, а третьего источника телефону не нужно.
            bool big = blaze.Power > 0.02f;
            // Костёр разгорается и гаснет плавно, как и фонарь.
            if (bonfire.Power > 0f && (_bonfire <= 0f || (bonfire.At - _bonfireAt).sqrMagnitude < 0.01f)) { _bonfireAt = bonfire.At; _bonfire = Mathf.MoveTowards(_bonfire, bonfire.Power, step * 0.4f); }
            else _bonfire = Mathf.MoveTowards(_bonfire, 0f, step);
            _lamp.range = big ? 21f : 9f;
            _lamp.color = big ? new Color(1f, 0.43f, 0.13f) : new Color(1f, 0.72f, 0.38f);
            if (big)
            {
                _bonfireGlow.Hide();
                float leap = 0.72f + 0.28f * Mathf.PerlinNoise(time * 11f, 4.2f);
                Fire(_lamp, _lampGlow, blaze.At, 11f * leap * blaze.Power * Mathf.Lerp(1f, 0.35f, daylight), new Color(1f, 0.55f, 0.28f) * (leap * blaze.Power * Mathf.Lerp(1f, 0.15f, daylight)));
                return;
            }
            if (_bonfire > 0f)
            {
                // Пламя дышит двумя волнами: медленной и частой, поэтому тени и отсветы живые.
                float breath = 0.78f + 0.16f * Mathf.PerlinNoise(time * 2.3f, 7.1f) + 0.12f * Mathf.PerlinNoise(time * 8.5f, 1.7f);
                _lamp.range = 13f;
                _lamp.color = new Color(1f, 0.52f, 0.2f);
                Fire(_lamp, _bonfireGlow, _bonfireAt, 5.2f * breath * dark * _bonfire, new Color(0.54f, 0.33f, 0.2f) * (breath * _bonfire * Mathf.Lerp(1f, 0.12f, daylight)));
                _lampGlow.Hide();
                return;
            }
            _bonfireGlow.Hide();
            Fire(_lamp, _lampGlow, _lampPower > 0f ? _lampAt : (Vector3?)null, 2.2f * flicker * dark * _lampPower, new Color(0.55f, 0.46f, 0.32f) * (ground * glow));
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
            _lampPower = _bonfire = 0f;
            Fires(null, 0f, null, false, 1f, 0f);
        }
    }
}
