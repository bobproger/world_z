using Kotd.Core;
using UnityEditor;
using UnityEngine;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Настройки импорта по папкам. Без них Unity переставит корни моделей, посчитает лишние данные
    /// и примет линейные карты за цветные, поэтому правила живут в коде, а не в чьей-то памяти.
    /// </summary>
    sealed class ImportRules : AssetPostprocessor
    {
        /// <summary>Поднять, если правила изменились: Unity сама переимпортирует затронутые файлы.</summary>
        public override uint GetVersion() => 8;

        static bool Ours(string path) => path.StartsWith(Paths.Map) || path.StartsWith(Paths.Kingdom);
        static bool IsCharacter(string path) => path.StartsWith(Paths.Kingdom + "Characters/") && !path.StartsWith(Paths.Hero + "Equipment/");

        // ---------------------------------------------------------------- модели

        void OnPreprocessModel()
        {
            if (!Ours(assetPath)) return;
            var m = (ModelImporter)assetImporter;
            bool character = IsCharacter(assetPath);
            m.globalScale = 1f;
            m.useFileScale = true;
            // Корень всегда свой: иначе пути костей в файлах анимаций и в модели героя разойдутся.
            m.preserveHierarchy = true;
            // Только новый opt-in FBX: сохранить имена его реальных слотов. Старые ассеты без изменений.
            m.materialImportMode = (ApprovedActorPolicy.RoyalPath(assetPath) || ApprovedActorPolicy.HorsePath(assetPath)) ? ModelImporterMaterialImportMode.ImportStandard : ModelImporterMaterialImportMode.None;
            m.importBlendShapes = m.importVisibility = m.importCameras = m.importLights = false;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.generateSecondaryUV = m.addCollider = m.swapUVChannels = m.optimizeGameObjects = false;
            // Метафайл с одним GUID Unity читает как запись самой старой версии, и всё, что не задано здесь, получает давние значения:
            // сетки режутся по 65 тысяч вершин, картинки из FBX распаковываются в папки рядом с моделью.
            m.indexFormat = ModelImporterIndexFormat.Auto;
            m.materialLocation = ModelImporterMaterialLocation.InPrefab;
            if (m.materialImportMode == ModelImporterMaterialImportMode.ImportStandard)
            {
                m.materialName = ModelImporterMaterialName.BasedOnMaterialName;
                m.materialSearch = ModelImporterMaterialSearch.Local;
            }
            m.keepQuads = m.importConstraints = m.bakeAxisConversion = false;
            m.weldVertices = m.useFileUnits = m.sortHierarchyByName = true;
            m.optimizeMeshPolygons = m.optimizeMeshVertices = true;
            m.skinWeights = ModelImporterSkinWeights.Standard;
            m.isReadable = !character;
            m.importNormals = ModelImporterNormals.Import;
            m.importTangents = character || assetPath == Paths.Terrain ? ModelImporterTangents.CalculateMikk : ModelImporterTangents.None;
            m.importAnimation = character;
            m.animationType = character ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
            if (!character) return;
            m.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            m.animationCompression = ModelImporterAnimationCompression.Optimal;
            m.animationRotationError = 0.25f;
            m.animationPositionError = 0.25f;
        }

        void OnPreprocessAnimation()
        {
            if (!IsCharacter(assetPath)) return;
            var m = (ModelImporter)assetImporter;
            var clips = m.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = ClipName(assetPath, c.name, clips.Length == 1);
                c.loopTime = Loops(c.name);
            }
            if (clips.Length > 0) m.clipAnimations = clips;
        }

        /// <summary>У героя клип назван по файлу, у зомби — по записи внутри FBX: «Zombie_Rig|Walk» становится «Walk».</summary>
        internal static string ClipName(string path, string take, bool single)
        {
            if (single && path.Contains("/Animations/")) return System.IO.Path.GetFileNameWithoutExtension(path).Replace("_InPlace", "");
            return take.Substring(take.LastIndexOf('|') + 1);
        }

        static bool Loops(string clip) => clip == "Idle" || clip == "Idle_relaxed" || clip == "Walk" || clip == "Fly" || clip == "Glide" || clip == "Jog" || clip == "Run" || clip == "Sprint" ||
            clip == "Chop" || clip == "Hammer" || clip == "Dig" || clip == "Carry" || clip == "Sit" || clip == "Warm" || clip == "Talk" ||
            clip == "Gallop" || clip == "Idle_2" || clip == "Idle_Headlow" || clip == "Ride" || clip == "Ride_Walk" || clip == "Ride_Gallop" ||
            clip == "Trot" || clip == "Canter" || clip == "Pull_Walk" || clip == "Turn_Left" || clip == "Turn_Right";

        // ---------------------------------------------------------------- картинки

        /// <summary>Блеск, металл и затенение меняются плавно: грубое сжатие на них не видно, а весят они как цвет.</summary>
        static bool Coarse(string name) => name.EndsWith("_MetallicSmoothness") || name.EndsWith("_MetalSmooth") || name.EndsWith("_Occlusion") || name.EndsWith("_Metal");

        void OnPreprocessTexture()
        {
            if (!Ours(assetPath)) return;
            var t = (TextureImporter)assetImporter;
            string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            bool ui = assetPath.StartsWith(Paths.Kingdom + "UI/"), sky = assetPath.StartsWith(Paths.Map + "Sky/"), normal = name.EndsWith("_Normal");
            // Палитра — это готовые краски по клеткам 16 пикселей: мельчать и сжиматься ей нельзя.
            bool palette = name.EndsWith("_Palette");
            bool royalV4 = ApprovedActorPolicy.RoyalPath(assetPath);
            bool horseDetail = ApprovedActorPolicy.HorsePath(assetPath);
            bool groom = royalV4 && ApprovedActorPolicy.RoyalGroom(name) || horseDetail && ApprovedActorPolicy.HorseGroom(name);
            bool data = royalV4 && ApprovedActorPolicy.RoyalMetal(name) || horseDetail && ApprovedActorPolicy.HorseData(name) || normal || name == "Surface_Grain" || name == "Leaf_Noise" || name.EndsWith("_MetallicSmoothness") || name.EndsWith("_Metal") || name.EndsWith("Sky_Clouds") || name.EndsWith("_Occlusion") || name.EndsWith("MacroTint") || name.EndsWith("Road_Detail") || name.EndsWith("_RGBA");
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            // Иначе картинка с метафайлом из одного GUID становится кубической картой.
            t.textureShape = TextureImporterShape.Texture2D;
            t.isReadable = t.convertToNormalmap = t.borderMipmap = t.streamingMipmaps = false;
            t.textureCompression = palette ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
            t.sRGBTexture = !data;
            t.npotScale = TextureImporterNPOTScale.None;
            bool living = assetPath.StartsWith(Paths.Kingdom + "Ground/"), leaves = name == "Forest_Atlas" || name == "Fern_Frond" || name == "Meadow_Tufts";
            // Без этого листва издали редеет: в уменьшенных копиях прозрачность размывается.
            t.mipMapsPreserveCoverage = leaves || groom || name == "Steed_Hair";
            t.alphaTestReferenceValue = groom ? (horseDetail ? .26f : .30f) : name == "Steed_Hair" ? .35f : .4f;
            // Карта оттенков не степень двойки: с уменьшенными копиями Unity оставляет её несжатой, а это 9 МБ. Она плавная, копии ей не нужны.
            bool tint = name.EndsWith("MacroTint");
            t.mipmapEnabled = !ui && !sky && !palette && !tint;
            t.alphaSource = TextureImporterAlphaSource.FromInput;
            t.alphaIsTransparency = groom || name == "Steed_Hair" || ui || name == "VH_Dried_Stains";
            t.wrapMode = ui || palette || name == "VH_Dried_Stains" || name.EndsWith("MacroTint") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            // У панорамы неба края по горизонтали сходятся, а полюса — нет.
            if (sky) t.wrapModeV = TextureWrapMode.Clamp;
            bool ground = assetPath.StartsWith(Paths.Map + "Terrain/") || assetPath.StartsWith(Paths.Map + "Water/") || living || name.EndsWith("Road_Detail") || name == "Surface_Grain";
            t.filterMode = ground ? FilterMode.Trilinear : FilterMode.Bilinear;
            t.anisoLevel = ground ? 4 : 1;

            // Мелкие атласы держим чёткими: соседние краски не должны затекать друг в друга.
            bool character = IsCharacter(assetPath), steed = assetPath.StartsWith(Paths.Steed);
            var format = palette ? TextureImporterFormat.RGBA32 : name.EndsWith("_Rot_Normal") || name == "Leaf_Noise" || Coarse(name) ? TextureImporterFormat.ASTC_8x8 : name.StartsWith("Hero_") && assetPath.Contains("/KingdomLook/") || name == "VH_Dried_Stains" ? TextureImporterFormat.ASTC_6x6 : name.EndsWith("_Atlas") || name == "KD_Hall_Albedo" || name == "Veyrholm_BuiltHeritage" || name == "Rock_Surface" ? TextureImporterFormat.ASTC_5x5 : name == "Surface_Grain" || living || leaves || name == "Nature_Atlas" || steed || character && !normal ? TextureImporterFormat.ASTC_6x6 : tint ? TextureImporterFormat.ASTC_4x4 : ground || sky || normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_4x4;
            int size = royalV4 && name.EndsWith("_Color") || steed ? 2048 : character && !(name == "Hero_BaseColor") ? 1024 : 2048;
            // Настольная сборка — для проверок: пусть показывает людей и коня с теми же картинками, что телефон.
            if (royalV4 || horseDetail || steed) t.maxTextureSize = size;
            t.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = size, format = format, compressionQuality = 50 });
        }
    }
}
