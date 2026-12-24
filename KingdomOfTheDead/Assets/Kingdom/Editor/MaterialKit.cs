using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Один общий материал на семейство моделей, как задумано в комплекте: у семейства один атлас, и весь лес рисуется несколькими пачками.
    /// Готовые материалы рельефа, воды, дорог и фундаментов берутся из комплекта без изменений.
    /// </summary>
    sealed class MaterialKit
    {
        const string Urp = "Universal Render Pipeline/";
        readonly Report _report;

        public readonly Material Forest, Field, Settlement, SettlementLeaves, Indoor, Heritage, HeritageLeaves, Undergrowth, Textile, Stains, HeartGlow;
        public readonly Material Terrain, Ocean, Stream, Roads, Foundations;
        public readonly Material SettlementPalette, Banner, WeatheredStory, DevelopmentAtlas;
        public readonly Material Hero, Equipment, Villagers, Horse, Animals, Dragon;
        public readonly Material[] Zombies;
        public readonly Material GhostGood, GhostBad, GhostPlan, Particle, Chip, Line, Glow, Mist, Sky, FreshWood, FreshRock;

        public MaterialKit(Report report, string[] zombieKinds)
        {
            _report = report;
            const string map = Paths.Map;
            Forest = Painted("Forest", map + "Trees/Textures/Veyrholm_PaintedForest_v4.png");
            // Трава, папоротник, цветы и ботва — тонкие листы: им нужны обе стороны, остальному хватает лицевой.
            Field = Painted("Field", map + "Nature/Textures/VH_FieldPalette.png", true);
            Settlement = Painted("Settlement", map + "SettlementProps/Textures/VH_Settlement_Atlas.png");
            SettlementLeaves = Painted("SettlementLeaves", map + "SettlementProps/Textures/VH_Settlement_Atlas.png", true);
            Indoor = Painted("Indoor", map + "InteriorFurniture/Textures/VH_Indoor_Atlas.png");
            Heritage = Painted("Heritage", map + "Buildings/Textures/Veyrholm_BuiltHeritage.png");
            Banner = Painted("Banner", Paths.Kingdom + "Buildings/Textures/Banner_BaseColor.png");
            SettlementPalette = Painted("SettlementDevelopment", Paths.Kingdom + "Buildings/Textures/Settlement_Palette.png");
            DevelopmentAtlas=Painted("ResearchDevelopment",Paths.Kingdom+"Buildings/Textures/KD_DevelopmentAtlas.png");
            WeatheredStory = Painted("WeatheredStory", Paths.Kingdom + "Buildings/Textures/Veyrholm_WeatheredAtlas.png");
            HeritageLeaves = Painted("HeritageLeaves", map + "Buildings/Textures/Veyrholm_BuiltHeritage.png", true);
            Undergrowth = Painted("Undergrowth", map + "Shrubs/Textures/VH7_Leaf_Pigments.png");
            Textile = Painted("Textile", map + "Textiles/Textures/VH_WovenTextiles.png");

            var stains = Create("Simple Lit", "Stains", map + "StoryStains/Textures/VH_Dried_Stains.png");
            Transparent(stains, true);
            Stains = Store(stains);

            var glow = Create("Simple Lit", "HeartGlow", null);
            Matte(glow);
            glow.SetColor("_BaseColor", new Color(0.55f, 0.16f, 0.05f));
            Emission(glow, new Color(1.25f, 0.5f, 0.14f));
            HeartGlow = Store(glow);

            Terrain = Provided(map + "Terrain/VH_Terrain_FINAL.mat");
            Ocean = Provided(map + "Water/VH_Water_Ocean_v2.mat");
            Stream = Provided(map + "Water/VH_Water_Stream_v3.mat");
            Roads = Provided(map + "Settlement/VH_Paths_FINAL.mat");
            Foundations = Provided(map + "Settlement/VH_Foundations_FINAL.mat");

            const string hero = Paths.Hero + "Textures/";
            Hero = Metal("Hero", hero + "Hero_BaseColor.jpg", hero + "Hero_MetallicSmoothness.png", hero + "Hero_Normal.png", hero + "Hero_Occlusion.jpg");
            Equipment = Metal("Equipment", hero + "Equipment_BaseColor.jpg", hero + "Equipment_MetallicSmoothness.png", null, null);

            Villagers = Painted("Villagers", Paths.Villagers + "Textures/Villagers_Palette.png");
            // Ночью он летит на тёмном небе: слабое собственное свечение той же картинкой, чтобы стрелку было видно, куда целиться.
            var dragon = Create("Simple Lit", "Dragon", Paths.Dragon + "Textures/Dragon_BaseColor.png");
            Matte(dragon);
            Set(dragon, "_Cull", (float)CullMode.Off);
            dragon.doubleSidedGI = true;
            dragon.SetTexture("_EmissionMap", dragon.GetTexture("_BaseMap"));
            Emission(dragon, new Color(1.25f, 1.2f, 1.45f));
            Dragon = Store(dragon);
            Animals = Painted("Animals", Paths.Animals + "Textures/Animals_Palette.png");
            const string horse = Paths.Horse + "Textures/Horse_";
            Horse = Metal("Horse", horse + "BaseColor.jpg", horse + "MetallicSmoothness.png", horse + "Normal.png", null);

            Zombies = new Material[zombieKinds.Length];
            for (int i = 0; i < zombieKinds.Length; i++)
            {
                string stem = $"{Paths.Zombies}{zombieKinds[i]}/Zombie_{zombieKinds[i]}";
                string color = AssetDatabase.LoadAssetAtPath<Texture2D>(stem + "_BaseColor.png") != null ? stem + "_BaseColor.png" : stem + "_BaseColor.jpg";
                var m = Create("Simple Lit", "Zombie_" + zombieKinds[i], color);
                Matte(m);
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(stem + "_Normal.png");
                if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
                Zombies[i] = Store(m);
            }

            GhostGood = Ghost("GhostGood", new Color(0.32f, 0.95f, 0.42f, 0.46f));
            GhostBad = Ghost("GhostBad", new Color(1f, 0.26f, 0.2f, 0.46f));
            // Намеченное для строителей стоит часами: бледнее превью и другого цвета.
            GhostPlan = Ghost("GhostPlan", new Color(1f, 0.74f, 0.36f, 0.3f));
            // Частицы и стрелы берут цвет из вершин.
            Particle = Store(Create("Particles/Unlit", "Particle", null));
            Chip = Store(Create("Particles/Simple Lit", "Chip", null));
            // Свежий срез и скол: та же роспись, но светлее коры и видна даже в тени.
            FreshWood = Fresh("FreshWood", map + "Trees/Textures/Veyrholm_PaintedForest_v4.png", new Color(1.18f, 1.14f, 1.06f), new Color(0.13f, 0.1f, 0.06f));
            FreshRock = Fresh("FreshRock", map + "Nature/Textures/VH_FieldPalette.png", new Color(1.2f, 1.2f, 1.2f), new Color(0.05f, 0.052f, 0.055f));
            Line = Store(Create("Particles/Unlit", "Line", null));

            var light = Create("Particles/Unlit", "Glow", null);
            Transparent(light, true);
            Set(light, "_Blend", 2f);
            Set(light, "_DstBlend", (float)BlendMode.One);
            Glow = Store(light);
            // Пыль и след клинка: полупрозрачные, цвет из вершин.
            var mist = Create("Particles/Unlit", "Mist", null);
            Transparent(mist, false);
            Set(mist, "_Cull", (float)CullMode.Off);
            Mist = Store(mist);

            var sky = new Material(Find("Kingdom/Sky")) { name = "Sky" };
            Texture(sky, "_Clouds", Paths.Kingdom + "Textures/Sky_Clouds.png");
            Texture(sky, "_Moon", Paths.Kingdom + "Textures/Sky_Moon.png");
            Sky = Store(sky);
        }

        Shader Find(string name)
        {
            var s = Shader.Find(name);
            if (s != null) return s;
            _report.Fail("Нет шейдера " + name + ": проверь, что установлен пакет Universal RP");
            return Shader.Find("Hidden/InternalErrorShader");
        }

        Material Create(string shader, string name, string texture)
        {
            var m = new Material(Find(Urp + shader)) { name = name, enableInstancing = true };
            if (texture != null) Texture(m, "_BaseMap", texture);
            return m;
        }

        /// <summary>Матовая ручная роспись: без бликов, поэтому дёшево для телефона.</summary>
        Material Painted(string name, string texture, bool bothSides = false)
        {
            var m = Create("Simple Lit", name, texture);
            Matte(m);
            if (bothSides) { Set(m, "_Cull", (float)CullMode.Off); m.doubleSidedGI = true; }
            return Store(m);
        }

        Material Fresh(string name, string texture, Color tint, Color glow)
        {
            var m = Create("Simple Lit", name, texture);
            Matte(m);
            m.SetColor("_BaseColor", tint);
            Emission(m, glow);
            return Store(m);
        }

        Material Metal(string name, string color, string metallic, string normal, string occlusion)
        {
            var m = Create("Lit", name, color);
            Texture(m, "_MetallicGlossMap", metallic);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            Set(m, "_Smoothness", 1f);
            if (normal != null) { Texture(m, "_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
            if (occlusion != null) { Texture(m, "_OcclusionMap", occlusion); m.EnableKeyword("_OCCLUSIONMAP"); }
            return Store(m);
        }

        /// <summary>Превью постройки: видно и днём, и ночью, поэтому слегка светится само.</summary>
        Material Ghost(string name, Color color)
        {
            var m = Create("Simple Lit", name, null);
            m.SetColor("_BaseColor", color);
            Emission(m, new Color(color.r, color.g, color.b) * 0.3f);
            Transparent(m, false);
            return Store(m);
        }

        void Emission(Material m, Color color)
        {
            m.SetColor("_EmissionColor", color);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        /// <summary>То же, что делает инспектор URP при выборе Surface Type = Transparent, Blending Mode = Alpha.</summary>
        void Transparent(Material m, bool decal)
        {
            Set(m, "_Surface", 1f);
            Set(m, "_Blend", 0f);
            Set(m, "_SrcBlend", (float)BlendMode.SrcAlpha);
            Set(m, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            Set(m, "_ZWrite", 0f);
            if (m.HasProperty("_SpecColor")) Matte(m);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
            // Следы лежат на полу и рисуются раньше воды и превью.
            int shift = decal ? -10 : 0;
            Set(m, "_QueueOffset", shift);
            m.renderQueue = (int)RenderQueue.Transparent + shift;
        }

        /// <summary>В Simple Lit единица означает «без бликов» (SpecularSource.NoSpecular); чёрный цвет блика — на случай, если это изменится.</summary>
        void Matte(Material m)
        {
            Set(m, "_SpecularHighlights", 1f);
            m.SetColor("_SpecColor", Color.clear);
            m.DisableKeyword("_SPECULAR_COLOR");
        }

        void Set(Material m, string property, float value)
        {
            if (m.HasProperty(property)) m.SetFloat(property, value);
            else _report.Warn($"У шейдера {m.shader.name} нет свойства {property}");
        }

        void Texture(Material m, string property, string path)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) _report.Fail("Нет текстуры " + path);
            else if (!m.HasProperty(property)) _report.Fail($"У шейдера {m.shader.name} нет свойства {property}");
            else m.SetTexture(property, t);
        }

        Material Provided(string path)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) _report.Fail("Нет материала комплекта " + path);
            return m;
        }

        static Material Store(Material m) => Assets.Save(m, Paths.Materials + m.name + ".mat");
    }
}
