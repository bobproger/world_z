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

        public readonly Material Field, Settlement, SettlementLeaves, Indoor, Heritage, HeritageLeaves, Undergrowth, Textile, Stains, HeartGlow;
        public readonly Material Terrain, Ocean, Stream, Roads, Foundations;
        public readonly Material SettlementPalette, Banner, BannerBlue, BannerBlack, WeatheredStory, DevelopmentAtlas;
        public readonly Material TrailStory;
        public readonly Material OldFordStory;
        public readonly Material[] Coats, Manes;
        /// <summary>Телеги, города, постройки торговли, вещи дракона, природа новых земель и люди королевств: у каждого набора свой атлас.</summary>
        public readonly Material Carts, North, Gold, Trade, Wild, Pine, Birch, Treasures, Royals, Bear, FireGlow, HeartFire;
        public readonly Material CityLiving;
        public readonly Material Hero, Equipment, Villagers, Horse, Mane, Animals, Deer, Boar, Dragon;
        /// <summary>Лук с арбалетом и стрелы.</summary>
        public readonly Material Archery, Arrows;
        public readonly Material[] Zombies;
        public readonly Material GhostGood, GhostBad, GhostPlan, Particle, Chip, Line, Glow, Mist, Sky, FreshWood, FreshRock, Weather, Flutter, Rays, UndergrowthGreen;
        /// <summary>Подлесок из живых веток, папоротник и валуны.</summary>
        public readonly Material Shrub, Juniper, Fern, Rock, Meadow, Litter, Mushroom;

        public MaterialKit(Report report, string[] zombieKinds)
        {
            _report = report;
            const string map = Paths.Map;
            // Ели и пихты осенью не желтеют, а снег держат лучше всех.
            // Трава, папоротник, цветы и ботва — тонкие листы: им нужны обе стороны, остальному хватает лицевой.
            Field = World("Field", map + "Nature/Textures/VH_FieldPalette.png", true, fall: 0.85f, cap: 0.9f, sway: 1.4f);
            Settlement = World("Settlement", map + "SettlementProps/Textures/VH_Settlement_Atlas.png", cap: 0.75f, from: 0.25f);
            SettlementLeaves = World("SettlementLeaves", map + "SettlementProps/Textures/VH_Settlement_Atlas.png", true, fall: 1f);
            // Мебель с тем же волокном, что и дома; под крышей ни снега, ни сырости.
            Indoor = World("Indoor", map + "InteriorFurniture/Textures/VH_Indoor_Atlas.png", cap: 0f, from: 1000f);
            Set(Indoor, "_Grime", 0f); Set(Indoor, "_Rough", 1.1f);
            // Полы и крыльцо под крышей остаются чистыми: снег лежит выше человеческого роста.
            Heritage = World("Heritage", map + "Buildings/Textures/Veyrholm_BuiltHeritage.png", from: 1.9f);
            Banner = Painted("Banner", Paths.Kingdom + "Buildings/Textures/Banner_BaseColor.png");
            BannerBlue = Painted("BannerBlue", Paths.Kingdom + "Buildings/Textures/BannerBlue_BaseColor.png");
            BannerBlack = Painted("BannerBlack", Paths.Kingdom + "Buildings/Textures/BannerBlack_BaseColor.png");
            SettlementPalette = World("SettlementDevelopment", Paths.Kingdom + "Buildings/Textures/Settlement_Palette.png", from: 1.9f);
            DevelopmentAtlas = World("ResearchDevelopment", Paths.Kingdom + "Buildings/Textures/KD_DevelopmentAtlas.png", from: 1.9f);
            WeatheredStory = World("WeatheredStory", Paths.Kingdom + "Buildings/Textures/Veyrholm_WeatheredAtlas.png", from: 0.2f);
            TrailStory = World("TrailStory", Paths.Kingdom + "Buildings/Textures/KD_TR_FieldTales_Atlas.png", from: 0.2f);
            OldFordStory = World("OldFordStory", Paths.Kingdom + "Buildings/Textures/KD_OF_Aftermath_Atlas.png", from: 0.2f);
            HeritageLeaves = World("HeritageLeaves", map + "Buildings/Textures/Veyrholm_BuiltHeritage.png", true, cap: 0f);
            Undergrowth = World("Undergrowth", map + "Shrubs/Textures/VH7_Leaf_Pigments.png", fall: 0.9f, leaf: 0.8f, sway: 1.2f);
            UndergrowthGreen = World("UndergrowthGreen", map + "Shrubs/Textures/VH7_Leaf_Pigments.png", sway: 0.8f);
            Textile = Painted("Textile", map + "Textiles/Textures/VH_WovenTextiles.png");

            var stains = Create("Simple Lit", "Stains", map + "StoryStains/Textures/VH_Dried_Stains.png");
            Transparent(stains, true);
            Stains = Store(stains);

            HeartGlow = Store(new Material(Find("Kingdom/Crystal")) { name = "HeartGlow", enableInstancing = true });

            Terrain = Reshaded("Ground", map + "Terrain/VH_Terrain_FINAL.mat", "Kingdom/Ground");
            // Живая земля вместо красок комплекта; где какая лежит, по-прежнему решают вершины карты.
            foreach (string ground in new[] { "Meadow", "ForestFloor", "Slate", "Riverbank", "BeachSand" }) Texture(Terrain, "_" + ground, Paths.Kingdom + "Ground/" + ground + "_BaseColor.png");
            EditorUtility.SetDirty(Terrain);
            Ocean = Reshaded("Ocean", map + "Water/VH_Water_Ocean_v2.mat", "Kingdom/Water");
            Stream = Reshaded("Stream", map + "Water/VH_Water_Stream_v3.mat", "Kingdom/Water");
            Set(Ocean, "_Surf", 0.75f); Set(Stream, "_Surf", 0.45f);
            // Речки мелкие: с прежней прозрачностью вода в них серая от песка на дне.
            Set(Stream, "_BodyAbsorption", 1.75f); Set(Stream, "_Relief", 0.85f);
            Stream.SetColor("_Medium", new Color(0.19f, 0.33f, 0.33f)); Stream.SetColor("_Deep", new Color(0.10f, 0.22f, 0.24f));
            Roads = Reshaded("Paths", map + "Settlement/VH_Paths_FINAL.mat", "Kingdom/Paths");
            Foundations = Provided(map + "Settlement/VH_Foundations_FINAL.mat");

            const string hero = Paths.Hero + "Textures/";
            Hero = Metal("Hero", hero + "Hero_BaseColor.jpg", hero + "Hero_MetallicSmoothness.png", hero + "Hero_Normal.png", hero + "Hero_Occlusion.jpg");
            // Тот же материал, но с живым плащом и каплями дождя на латах.
            Hero.shader = Find("Kingdom/Knight"); EditorUtility.SetDirty(Hero);
            Equipment = Metal("Equipment", hero + "Equipment_BaseColor.jpg", hero + "Equipment_MetallicSmoothness.png", null, null);

            const string war = Paths.Hero + "Equipment/";
            Archery = Metal("Archery", war + "War_Archery.png", war + "War_Archery_MetallicSmoothness.png", null, null);
            Arrows = Painted("Arrows", war + "War_Arrow.png", true);

            Villagers = Painted("Villagers", Paths.Villagers + "Textures/Villagers_Palette.png");
            // Ночью он летит на тёмном небе: слабое собственное свечение той же картинкой, чтобы стрелку было видно, куда целиться.
            var dragon = Create("Simple Lit", "Dragon", Paths.Dragon + "Textures/Dragon_BaseColor.png");
            Matte(dragon);
            Set(dragon, "_Cull", (float)CullMode.Off);
            dragon.doubleSidedGI = true;
            dragon.SetTexture("_EmissionMap", dragon.GetTexture("_BaseMap"));
            Emission(dragon, new Color(1.25f, 1.2f, 1.45f));
            Dragon = Store(dragon);
            Animals = Painted("Animals", Paths.Animals + "Textures/Animals_Coat.png");
            Deer = Painted("Deer", Paths.Animals + "Textures/Deer_Coat.png");
            Boar = Painted("Boar", Paths.Animals + "Textures/Boar_Coat.png");
            Horse = Steed("Chestnut");
            Mane = Strands("Chestnut", new Color32(0xE4, 0xD3, 0xB2, 255));
            // Порядок как в Stud: гнедая, вороная, серая, соловая, пегая.
            var coats = new (string Name, uint Paint)[] { ("Bay", 0x2A211C), ("Black", 0x1E1A17), ("Grey", 0xA5A6AA), ("Palomino", 0xF2E8D2), ("Pinto", 0x4A3A30) };
            Coats = new Material[coats.Length]; Manes = new Material[coats.Length];
            for (int i = 0; i < coats.Length; i++)
            {
                var (coat, paint) = coats[i];
                Coats[i] = Steed(coat);
                Manes[i] = Strands(coat, new Color32((byte)(paint >> 16), (byte)(paint >> 8), (byte)paint, 255));
            }
            Bear = Painted("Bear", Paths.Animals + "Textures/Bear_BaseColor.png");
            Royals = Painted("Royals", Paths.Royals + "Textures/People_Atlas.png");
            CityLiving = World("CityLiving", Paths.RealmArt + "KD_CityLiving_Atlas.png", from: 1.9f);
            Carts = World("Carts", Paths.RealmArt + "Carts_Atlas.png", from: 1.9f);
            North = World("North", Paths.RealmArt + "North_Atlas.png", from: 2.6f);
            Gold = World("Gold", Paths.RealmArt + "Gold_Atlas.png", from: 2.6f);
            // Baked short-range ambient visibility. No new pass, realtime light or AO texture.
            Set(North, "_RealmOcclusion", .45f); Set(Gold, "_RealmOcclusion", .45f);
            EditorUtility.SetDirty(North); EditorUtility.SetDirty(Gold);
            Trade = World("Trade", Paths.RealmArt + "Player_Atlas.png", from: 1.9f);
            // Скалы и мосты ветер не качает; горная сосна осенью не желтеет, берёза — да.
            Wild = World("Wild", Paths.RealmArt + "Nature_Atlas.png", from: 0.6f);
            Litter = World("Litter", Paths.RealmArt + "Forest_Atlas.png", cap: 0.9f);
            Set(Litter, "_Moss", 0.95f);
            Mushroom = World("Mushroom", Paths.RealmArt + "Forest_Atlas.png", cap: 0.5f);
            Pine = Leafy(World("Pine", Paths.RealmArt + "Forest_Atlas.png", true, sway: 0.35f), 1.6f, 0.86f);
            Shrub = Leafy(World("Shrub", Paths.RealmArt + "Forest_Atlas.png", true, fall: 0.9f, leaf: 0.8f, sway: 1.1f), 0.6f);
            Juniper = Leafy(World("Juniper", Paths.RealmArt + "Forest_Atlas.png", true, sway: 0.6f), 0.55f);
            // Куст низкий и редкий, солнце проходит его насквозь: без этого он темнее травы вокруг и бурый.
            Shrub.SetColor("_BaseColor", new Color(1.05f, 1.10f, 0.96f));
            Juniper.SetColor("_BaseColor", new Color(1.05f, 1.11f, 1.03f));
            EditorUtility.SetDirty(Shrub); EditorUtility.SetDirty(Juniper);
            Fern = Leafy(World("Fern", Paths.RealmArt + "Fern_Frond.png", true, fall: 0.8f, leaf: 0.5f, sway: 0.9f));
            Meadow = Leafy(World("Meadow", Paths.RealmArt + "Meadow_Tufts.png", true, fall: 0.8f, leaf: 0f, cap: 0.9f, sway: 45f));
            // Трава ложится под ногами целиком, папоротник мягче, куст только раздвигается.
            Set(Meadow, "_Give", 1f); Set(Fern, "_Give", 0.8f); Set(Shrub, "_Give", 0.3f);
            EditorUtility.SetDirty(Meadow); EditorUtility.SetDirty(Fern); EditorUtility.SetDirty(Shrub);
            Rock = World("Rock", Paths.RealmArt + "Rock_Surface.png");
            Set(Rock, "_Moss", 0.75f);
            EditorUtility.SetDirty(Rock);
            Birch = Leafy(World("Birch", Paths.RealmArt + "Forest_Atlas.png", true, fall: 1f, leaf: 1f, sway: 0.6f), 2.6f, 0.7f);
            Treasures = Painted("Treasures", Paths.RealmArt + "Items_Atlas.png");
            // Лезвие огненного меча и сердце дракона светятся сами.
            FireGlow = Shining("FireGlow", new Color(0.9f, 0.3f, 0.06f), new Color(2.6f, 0.95f, 0.2f));
            HeartFire = Shining("HeartFire", new Color(0.6f, 0.05f, 0.04f), new Color(1.9f, 0.22f, 0.12f));

            Zombies = new Material[zombieKinds.Length];
            for (int i = 0; i < zombieKinds.Length; i++)
            {
                string stem = $"{Paths.Zombies}{zombieKinds[i]}/Zombie_{zombieKinds[i]}";
                string color = AssetDatabase.LoadAssetAtPath<Texture2D>(stem + "_BaseColor.png") != null ? stem + "_BaseColor.png" : stem + "_BaseColor.jpg";
                // Поверх росписи запечены гниль, грязь и рельеф (Tools/assets/build_zombie_rot.py).
                bool rot = AssetDatabase.LoadAssetAtPath<Texture2D>(stem + "_Rot.jpg") != null;
                if (rot) color = stem + "_Rot.jpg";
                var m = Create("Simple Lit", "Zombie_" + zombieKinds[i], color);
                Matte(m);
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(stem + (rot ? "_Rot_Normal.png" : "_Normal.png"));
                if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
                // Ночью их подсвечивает луна (DayLight): та же роспись, днём сила ноль.
                m.SetTexture("_EmissionMap", m.GetTexture("_BaseMap"));
                Emission(m, new Color(0.004f, 0.004f, 0.005f));
                Zombies[i] = Store(m);
            }

            GhostGood = Ghost("GhostGood", new Color(0.32f, 0.95f, 0.42f, 0.46f));
            GhostBad = Ghost("GhostBad", new Color(1f, 0.26f, 0.2f, 0.46f));
            // Намеченное для строителей стоит часами: бледнее превью и другого цвета.
            GhostPlan = Ghost("GhostPlan", new Color(0.93f, 0.86f, 0.68f, 0.2f), 0.03f);
            // Видна только ближняя поверхность: десятки жердей частокола не складываются в сплошную жёлтую глыбу.
            Set(GhostPlan, "_ZWrite", 1f);
            // Частицы и стрелы берут цвет из вершин.
            Particle = Store(Create("Particles/Unlit", "Particle", null));
            Chip = Store(Create("Particles/Simple Lit", "Chip", null));
            // Свежий срез и скол: та же роспись, но светлее коры и видна даже в тени.
            FreshWood = Fresh("FreshWood", Paths.RealmArt + "Forest_Atlas.png", new Color(1.18f, 1.14f, 1.06f), new Color(0.13f, 0.1f, 0.06f));
            FreshRock = Fresh("FreshRock", map + "Nature/Textures/VH_FieldPalette.png", new Color(1.2f, 1.2f, 1.2f), new Color(0.05f, 0.052f, 0.055f));
            Line = Store(Create("Particles/Unlit", "Line", null));

            var light = Create("Particles/Unlit", "Glow", null);
            Transparent(light, true);
            Set(light, "_Blend", 2f);
            Set(light, "_DstBlend", (float)BlendMode.One);
            // Свет ложится на рисунок травы, а не закрашивает землю ровным пятном.
            Texture(light, "_BaseMap", Paths.Kingdom + "Ground/Meadow_BaseColor.png");
            Glow = Store(light);
            // Пыль и след клинка: полупрозрачные, цвет из вершин.
            var mist = Create("Particles/Unlit", "Mist", null);
            Transparent(mist, false);
            Set(mist, "_Cull", (float)CullMode.Off);
            Mist = Store(mist);

            Weather = Store(new Material(Find("Kingdom/Weather")) { name = "Weather" });
            Flutter = Store(new Material(Find("Kingdom/Flutter")) { name = "Flutter", enableInstancing = true });
            Rays = Store(new Material(Find("Kingdom/Rays")) { name = "Rays" });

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

        Material Shining(string name, Color color, Color light)
        {
            var m = Create("Simple Lit", name, null);
            Matte(m);
            m.SetColor("_BaseColor", color);
            Emission(m, light);
            return Store(m);
        }

        /// <summary>Матовая ручная роспись: без бликов, поэтому дёшево для телефона.</summary>
        Material Painted(string name, string texture, bool bothSides = false)
        {
            var m = Create("Simple Lit", name, texture);
            Matte(m);
            if (bothSides) { Set(m, "_Cull", (float)CullMode.Off); m.doubleSidedGI = true; }
            return Store(m);
        }

        /// <summary>То, что стоит под открытым небом: та же матовая роспись, но со временем года.
        /// fall — желтеет осенью, leaf — листва дерева, cap — держит снег, from — снег только выше этого, м; sway — качается на ветру, м.</summary>
        Material World(string name, string texture, bool bothSides = false, float fall = 0f, float leaf = 0f, float cap = 1f, float from = -100f, float sway = 0f)
        {
            var m = new Material(Find("Kingdom/Painted")) { name = name, enableInstancing = true };
            Texture(m, "_BaseMap", texture);
            Set(m, "_Fall", fall); Set(m, "_Leaf", leaf); Set(m, "_SnowCap", cap); Set(m, "_SnowFrom", from); Set(m, "_Sway", sway);
            Set(m, "_Cull", (float)(bothSides ? CullMode.Off : CullMode.Back));
            m.doubleSidedGI = bothSides;
            if (!bothSides && SurfaceGrain.Knows(System.IO.Path.GetFileNameWithoutExtension(texture)))
            {
                // Доски, камень и штукатурка с настоящей фактурой; у замков кладка уже нарисована, поэтому слабее.
                bool castle = name == "North" || name == "Gold";
                Texture(m, "_Grain", Paths.RealmArt + "Surface_Grain.png");
                Set(m, "_Rough", castle ? 0.9f : 1.35f); Set(m, "_Grime", castle ? 0.55f : 0.75f); Set(m, "_RealmOcclusion", 0.55f);
            }
            return Store(m);
        }

        /// <summary>Имя картинки постройки, если на ней есть фактура.</summary>
        public string Atlas(Material m)
        {
            if (m == null || !m.HasProperty("_Grain") || m.IsKeywordEnabled("_ALPHATEST_ON")) return null;
            var map = m.GetTexture("_BaseMap");
            return map != null && SurfaceGrain.Knows(map.name) ? map.name : null;
        }

        /// <summary>Листва вырезана по прозрачности, кора из той же картинки остаётся сплошной.</summary>
        /// <param name="crown">Радиус кроны, м. 0 — трава и папоротник: у них кроны нет.</param>
        Material Leafy(Material m, float crown = 0f, float bark = 1f)
        {
            m.EnableKeyword("_ALPHATEST_ON");
            Set(m, "_Crown", crown); Set(m, "_Bark", bark);
            if (crown > 0f) Texture(m, "_Grain", Paths.RealmArt + "Leaf_Noise.png");
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Материал комплекта с нашим шейдером: текстуры и числа те же, исходный файл не меняется.</summary>
        Material Reshaded(string name, string path, string shader)
        {
            var source = Provided(path);
            var m = new Material(source) { name = name, shader = Find(shader) };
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

        /// <summary>Мостовая ложится поверх дорог карты, край обрывается отдельными камнями: высоту камня хранит альфа картинки.</summary>
        public Material Paving(string town)
        {
            var m = new Material(Roads) { name = "Paving_" + town, renderQueue = Roads.renderQueue + 1 };
            m.SetColor("_Tint", Color.white);
            m.SetFloat("_StoneEdge", 1f);
            Texture(m, "_RoadDetail", Paths.Kingdom + "Ground/Paving_" + town + ".png");
            return Store(m);
        }

        /// <summary>Двор поселения: тот же грунт дорог, но с галькой, соломой и вмятинами; край рвётся клочьями, а не тает ровной дымкой.</summary>
        public Material Yard()
        {
            var m = new Material(Roads) { name = "Yard", renderQueue = Roads.renderQueue };
            m.SetColor("_Tint", new Color(1.34f, 1.34f, 1.34f));
            m.SetFloat("_StoneEdge", 0.62f);
            Texture(m, "_RoadDetail", Paths.Kingdom + "Ground/Yard_Earth.png");
            return Store(m);
        }

        public Material HallSurface() => Metal("HallFurnishings", Paths.RealmArt + "KD_Hall_Albedo.png", Paths.RealmArt + "KD_Hall_MetallicSmoothness.png", null, null);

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

        /// <summary>Шерсть коня: рельеф волоса, у каждой точки своя гладкость. Небо в ней не отражается, иначе бока блестят как пластик.</summary>
        Material Steed(string coat)
        {
            string folder = Paths.Steed + "Textures/Steed_", shine = folder + "MetallicSmoothness.png";
            return Dull(Metal("Steed_" + coat, folder + coat + ".jpg", shine, folder + "Normal.png", shine));
        }

        /// <summary>Пряди гривы и хвоста: общая картинка волос, цвет — от масти.</summary>
        Material Strands(string coat, Color paint)
        {
            var m = Create("Lit", "Steed_Mane_" + coat, Paths.Steed + "Textures/Steed_Hair.png");
            m.SetColor("_BaseColor", paint);
            Set(m, "_Smoothness", 0.3f); Set(m, "_Metallic", 0f);
            Set(m, "_Cull", (float)CullMode.Off); m.doubleSidedGI = true;
            Set(m, "_AlphaClip", 1f); Set(m, "_Cutoff", 0.35f);
            m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = (int)RenderQueue.AlphaTest;
            return Dull(Store(m));
        }

        Material Dull(Material m)
        {
            Set(m, "_EnvironmentReflections", 0f);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Превью постройки: видно и днём, и ночью, поэтому слегка светится само.</summary>
        /// <param name="shine">Собственный свет: план — намёк, а выбор места читается и ночью.</param>
        Material Ghost(string name, Color color, float shine = 0.14f)
        {
            var m = Create("Simple Lit", name, null);
            m.SetColor("_BaseColor", color);
            Emission(m, new Color(color.r, color.g, color.b) * shine);
            Transparent(m, false);
            return Store(m);
        }

        void Emission(Material m, Color color)
        {
            m.SetColor("_EmissionColor", color);
            m.EnableKeyword("_EMISSION");
            // С флагом None URP при перезаписи материала снимает свечение: сердце и огненный меч гаснут.
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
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
