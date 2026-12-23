using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityEditor
{
    // ---------------------------------------------------------------- импорт

    public enum ModelImporterMaterialImportMode { None, ImportStandard, ImportViaMaterialDescription }
    public enum ModelImporterMeshCompression { Off, Low, Medium, High }
    public enum ModelImporterNormals { Import, Calculate, None }
    public enum ModelImporterTangents { Import, CalculateLegacy, CalculateLegacyWithSplitTangents, CalculateMikk, None }
    public enum ModelImporterAnimationType { None, Legacy, Generic, Human }
    public enum ModelImporterAvatarSetup { NoAvatar, CreateFromThisModel, CopyFromOther }
    public enum ModelImporterAnimationCompression { Off, KeyframeReduction, KeyframeReductionAndCompression, Optimal }
    public enum TextureImporterType { Default, NormalMap, GUI, Sprite = 8 }
    public enum TextureImporterNPOTScale { None, ToNearest, ToLarger, ToSmaller }
    public enum TextureImporterAlphaSource { None, FromInput, FromGrayScale }
    public enum TextureImporterFormat { RGBA32 = 4, ASTC_4x4 = 48, ASTC_5x5, ASTC_6x6 }
    [Flags] public enum ImportAssetOptions { Default, ForceUpdate }

    public class AssetImporter : Object
    {
        public string assetPath { get; internal set; }
        public static AssetImporter GetAtPath(string path) { AssetDatabase.Load(path); return AssetDatabase.Importers.TryGetValue(path, out var i) ? i : null; }
    }

    public sealed class ModelImporterClipAnimation { public string name { get; set; } public bool loopTime { get; set; } internal Fbx.Take Take; }

    public sealed class ModelImporter : AssetImporter
    {
        internal Fbx File;
        public float globalScale { get; set; } = 1f;
        public bool useFileScale { get; set; }
        public bool preserveHierarchy { get; set; }
        public ModelImporterMaterialImportMode materialImportMode { get; set; }
        public bool importBlendShapes { get; set; }
        public bool importVisibility { get; set; }
        public bool importCameras { get; set; }
        public bool importLights { get; set; }
        public ModelImporterMeshCompression meshCompression { get; set; }
        public bool generateSecondaryUV { get; set; }
        public bool addCollider { get; set; }
        public bool swapUVChannels { get; set; }
        public bool optimizeGameObjects { get; set; }
        public bool isReadable { get; set; }
        // Начальные значения — те, что настоящая Unity берёт для метафайла из одного GUID.
        public ModelImporterIndexFormat indexFormat { get; set; } = ModelImporterIndexFormat.UInt16;
        public ModelImporterMaterialLocation materialLocation { get; set; } = ModelImporterMaterialLocation.External;
        public bool keepQuads { get; set; }
        public bool importConstraints { get; set; }
        public bool bakeAxisConversion { get; set; }
        public bool weldVertices { get; set; } = true;
        public bool useFileUnits { get; set; } = true;
        public bool sortHierarchyByName { get; set; } = true;
        public bool optimizeMeshPolygons { get; set; } = true;
        public bool optimizeMeshVertices { get; set; } = true;
        public ModelImporterSkinWeights skinWeights { get; set; }
        public ModelImporterNormals importNormals { get; set; }
        public ModelImporterTangents importTangents { get; set; }
        public bool importAnimation { get; set; } = true;
        public ModelImporterAnimationType animationType { get; set; }
        public ModelImporterAvatarSetup avatarSetup { get; set; }
        public ModelImporterAnimationCompression animationCompression { get; set; }
        public float animationRotationError { get; set; }
        public float animationPositionError { get; set; }
        public ModelImporterClipAnimation[] defaultClipAnimations => File.Takes.Select(t => new ModelImporterClipAnimation { name = t.Name, Take = t }).ToArray();
        ModelImporterClipAnimation[] _clips;
        public ModelImporterClipAnimation[] clipAnimations { get => _clips ?? defaultClipAnimations; set => _clips = value; }
    }

    public sealed class TextureImporterPlatformSettings { public string name { get; set; } public bool overridden { get; set; } public int maxTextureSize { get; set; } public TextureImporterFormat format { get; set; } public int compressionQuality { get; set; } }
    public sealed class TextureImporter : AssetImporter
    {
        public TextureImporterType textureType { get; set; }
        /// <summary>Для метафайла из одного GUID настоящая Unity берёт куб, пока правила импорта не скажут иначе.</summary>
        public TextureImporterShape textureShape { get; set; } = TextureImporterShape.TextureCube;
        public bool isReadable { get; set; }
        public bool convertToNormalmap { get; set; }
        public bool borderMipmap { get; set; }
        public bool streamingMipmaps { get; set; }
        public TextureImporterCompression textureCompression { get; set; }
        public bool sRGBTexture { get; set; }
        public TextureImporterNPOTScale npotScale { get; set; }
        public bool mipmapEnabled { get; set; }
        public TextureImporterAlphaSource alphaSource { get; set; }
        public bool alphaIsTransparency { get; set; }
        public TextureWrapMode wrapMode { get; set; }
        public TextureWrapMode wrapModeV { get; set; }
        public FilterMode filterMode { get; set; }
        public int anisoLevel { get; set; }
        public void SetPlatformTextureSettings(TextureImporterPlatformSettings s) { }
    }

    public enum ModelImporterIndexFormat { Auto, UInt16, UInt32 }
    public enum ModelImporterMaterialLocation { External, InPrefab }
    public enum ModelImporterSkinWeights { Standard, Custom }
    [Flags] public enum TextureImporterShape { Texture2D = 1, TextureCube = 2 }
    public enum TextureImporterCompression { Uncompressed, Compressed, CompressedHQ, CompressedLQ }

    public abstract class AssetPostprocessor
    {
        public string assetPath { get; internal set; }
        public AssetImporter assetImporter { get; internal set; }
        public virtual uint GetVersion() => 0;
        internal static void Tell(string method, AssetImporter importer)
        {
            foreach (var t in typeof(AssetPostprocessor).Assembly.GetTypes())
            {
                if (t.IsAbstract || !t.IsSubclassOf(typeof(AssetPostprocessor))) continue;
                var p = (AssetPostprocessor)Activator.CreateInstance(t, true);
                p.assetPath = importer.assetPath;
                p.assetImporter = importer;
                t.GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(p, null);
            }
        }
    }

    // ---------------------------------------------------------------- база ассетов

    /// <summary>Исходники читаются с диска, собранное живёт только в памяти: проект прогон не трогает.</summary>
    public static class AssetDatabase
    {
        static readonly Dictionary<string, Object[]> Loaded = new Dictionary<string, Object[]>();
        internal static readonly Dictionary<string, AssetImporter> Importers = new Dictionary<string, AssetImporter>();
        static readonly HashSet<string> Folders = new HashSet<string>();
        internal static int Created, Updated;

        internal static Object[] Load(string path)
        {
            if (Loaded.TryGetValue(path, out var all)) return all;
            if (path.StartsWith("ProjectSettings/")) return Loaded[path] = new Object[] { new Settings { name = path } };
            if (!File.Exists(path)) return Array.Empty<Object>();
            if (!File.Exists(path + ".meta")) Debug.LogWarning("Нет .meta: " + path);
            return Loaded[path] = Import(path);
        }

        static Object[] Import(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".fbx":
                    var m = new ModelImporter { assetPath = path, File = new Fbx(path) };
                    Importers[path] = m;
                    AssetPostprocessor.Tell("OnPreprocessModel", m);
                    if (!m.preserveHierarchy) throw new NotSupportedException("Без preserveHierarchy: " + path);
                    if (m.importAnimation) AssetPostprocessor.Tell("OnPreprocessAnimation", m);
                    Engine.Prefabs.Add(m.File.Root);
                    var list = new List<Object> { m.File.Root };
                    foreach (var mesh in m.File.Meshes) { mesh.Closed = !m.isReadable; list.Add(mesh); }
                    if (m.importAnimation)
                    {
                        if (m.animationType != ModelImporterAnimationType.None && m.File.Root.GetComponent<Animator>() == null) m.File.Root.AddComponent<Animator>();
                        foreach (var c in m.clipAnimations) list.Add(new AnimationClip { name = c.name, length = c.Take.Stop - c.Take.Start, Loop = c.loopTime, Paths = c.Take.Paths });
                        if (m.File.Takes.Count > 0) list.Add(new AnimationClip { name = "__preview__" + m.File.Takes[0].Name });
                    }
                    return list.ToArray();
                case ".png": case ".jpg":
                    var t = new TextureImporter { assetPath = path };
                    Importers[path] = t;
                    AssetPostprocessor.Tell("OnPreprocessTexture", t);
                    if (t.textureShape != TextureImporterShape.Texture2D) return Array.Empty<Object>();
                    var (w, h) = Size(path);
                    return new Object[] { new Texture2D { name = name, width = w, height = h, File = path } };
                case ".mat":
                    string yaml = File.ReadAllText(path);
                    string shader = Regex.Match(yaml, @"m_Shader: \{fileID: \d+, guid: (\w+)").Groups[1].Value;
                    return new Object[] { new Material(Shader.Find("из комплекта " + shader)) { name = name, enableInstancing = yaml.Contains("m_EnableInstancingVariants: 1") } };
                case ".bytes": case ".csv": case ".json": case ".txt": return new Object[] { new TextAsset { name = name, Data = File.ReadAllBytes(path) } };
                case ".ttf": var f = Font.Read(File.ReadAllBytes(path)); f.name = name; return new Object[] { f };
                default: return Array.Empty<Object>();
            }
        }

        static (int, int) Size(string path)
        {
            var d = File.ReadAllBytes(path);
            if (d[0] == 0x89) return (d[16] << 24 | d[17] << 16 | d[18] << 8 | d[19], d[20] << 24 | d[21] << 16 | d[22] << 8 | d[23]);
            for (int p = 2; p < d.Length;)
            {
                int kind = d[p + 1], size = d[p + 2] << 8 | d[p + 3];
                if (kind >= 0xC0 && kind <= 0xCF && kind != 0xC4 && kind != 0xC8 && kind != 0xCC) return (d[p + 7] << 8 | d[p + 8], d[p + 5] << 8 | d[p + 6]);
                p += 2 + size;
            }
            throw new InvalidDataException(path);
        }

        public static T LoadAssetAtPath<T>(string path) where T : Object => Load(path).OfType<T>().FirstOrDefault();
        public static Object[] LoadAllAssetsAtPath(string path) => Load(path).ToArray();
        public static bool IsValidFolder(string path) => Folders.Contains(path) || Directory.Exists(path);
        public static string CreateFolder(string parent, string name)
        {
            if (!IsValidFolder(parent)) { Debug.LogError("CreateFolder: нет папки " + parent); return ""; }
            Folders.Add(parent + "/" + name);
            return Guid.NewGuid().ToString("N");
        }
        public static void CreateAsset(Object asset, string path)
        {
            if (!IsValidFolder(Path.GetDirectoryName(path).Replace('\\', '/'))) throw new UnityException("Creating asset at path " + path + " failed.");
            if (path.IndexOfAny(new[] { '?', '<', '>', ':', '*', '|', '"' }) >= 0) throw new UnityException("Недопустимое имя файла " + path);
            Loaded[path] = new[] { asset };
            Created++;
        }
        public static void SaveAssets() { }
        public static void ImportAsset(string path, ImportAssetOptions o) { Loaded.Remove(path); Load(path); }
        internal static IEnumerable<Object> Generated => Loaded.Where(k => !File.Exists(k.Key)).SelectMany(k => k.Value);
    }

    public static class EditorUtility
    {
        /// <summary>Содержимое переезжает в прежний ассет, ссылки на него остаются верными.</summary>
        public static void CopySerialized(Object from, Object to)
        {
            if (from.GetType() != to.GetType()) throw new ArgumentException("Source and Destination Types do not match");
            AssetDatabase.Updated++;
            to.name = from.name;
            if (from is Mesh a) ((Mesh)to).Take(a);
            else if (from is Material b) ((Material)to).Take(b);
            else foreach (var f in from.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public)) f.SetValue(to, f.GetValue(from));
        }
        public static void SetDirty(Object o) { }
        public static void ClearProgressBar() { }
        public static void DisplayProgressBar(string title, string info, float k) { }
        public static bool DisplayDialog(string title, string text, string ok) => true;
        public static bool DisplayDialog(string title, string text, string ok, string cancel) => true;
        public static void RevealInFinder(string path) { }
    }

    public struct EditorCurveBinding { public string path; }
    public static class AnimationUtility { public static EditorCurveBinding[] GetCurveBindings(AnimationClip c) => Array.ConvertAll(c.Paths, p => new EditorCurveBinding { path = p }); }
    public struct ShaderMessage { public string message { get; } public string file { get; } public int line { get; } }
    public static class ShaderUtil { public static bool ShaderHasError(Shader s) => false; public static ShaderMessage[] GetShaderMessages(Shader s) => Array.Empty<ShaderMessage>(); }

    // ---------------------------------------------------------------- настройки проекта

    /// <summary>Файл из ProjectSettings: дерево свойств с теми же размерами массивов, что у нового проекта.</summary>
    sealed class Settings : Object { internal SerializedProperty Tree; }

    public sealed class SerializedProperty
    {
        readonly Dictionary<string, SerializedProperty> _kids = new Dictionary<string, SerializedProperty>();
        internal readonly List<SerializedProperty> Items = new List<SerializedProperty>();
        internal object Value;
        public SerializedProperty FindPropertyRelative(string name) { if (!_kids.TryGetValue(name, out var p)) _kids[name] = p = new SerializedProperty(); return p; }
        public int arraySize { get => Items.Count; set { while (Items.Count > value) Items.RemoveAt(Items.Count - 1); while (Items.Count < value) Items.Add(new SerializedProperty()); } }
        public SerializedProperty GetArrayElementAtIndex(int i) { if (i < 0 || i >= Items.Count) throw new IndexOutOfRangeException($"Retrieving array element that was out of bounds: {i} из {Items.Count}"); return Items[i]; }
        public bool boolValue { get => Value is true; set => Value = value; }
        public int intValue { get => Value is int v ? v : 0; set => Value = value; }
        public float floatValue { get => Value is float v ? v : 0f; set => Value = value; }
        public string stringValue { get => Value as string ?? ""; set => Value = value; }
        public Object objectReferenceValue { get => Value as Object; set => Value = value; }
    }

    public sealed class SerializedObject
    {
        static readonly Dictionary<Object, SerializedProperty> Trees = new Dictionary<Object, SerializedProperty>();
        readonly SerializedProperty _root;
        readonly Object _target;
        public SerializedObject(Object target)
        {
            if (target == null) throw new ArgumentException("Object at index 0 is null");
            _target = target;
            if (Trees.TryGetValue(target, out _root)) return;
            Trees[target] = _root = new SerializedProperty();
            if (target.name.EndsWith("TagManager.asset")) _root.FindPropertyRelative("layers").arraySize = 32;
            if (target.name.EndsWith("ProjectSettings.asset")) _root.FindPropertyRelative("activeInputHandler").intValue = 1;
            if (!target.name.EndsWith("QualitySettings.asset")) return;
            _root.FindPropertyRelative("m_QualitySettings").arraySize = 6;
            var defaults = _root.FindPropertyRelative("m_PerPlatformDefaultQuality");
            foreach (string platform in new[] { "Android", "Standalone", "iPhone" }) { defaults.arraySize++; defaults.Items[^1].FindPropertyRelative("first").stringValue = platform; }
        }
        public SerializedProperty FindProperty(string name) => _root.FindPropertyRelative(name);
        public bool ApplyModifiedPropertiesWithoutUndo()
        {
            if (!_target.name.EndsWith("QualitySettings.asset")) return true;
            var levels = _root.FindPropertyRelative("m_QualitySettings").Items;
            QualitySettings.Levels = levels.Select(l => l.FindPropertyRelative("name").stringValue).ToArray();
            QualitySettings.Pipelines = levels.Select(l => l.FindPropertyRelative("customRenderPipeline").objectReferenceValue as UnityEngine.Rendering.RenderPipelineAsset).ToArray();
            return true;
        }
    }

    public enum UIOrientation { Portrait, PortraitUpsideDown, LandscapeRight, LandscapeLeft, AutoRotation }
    public enum ScriptingImplementation { Mono2x, IL2CPP }
    public enum BuildTarget { StandaloneOSX = 2, Android = 13, StandaloneWindows64 = 19, StandaloneLinux64 = 24 }
    public enum BuildTargetGroup { Unknown, Android = 7 }
    [Flags] public enum AndroidArchitecture : uint { None = 0, ARMv7 = 1, ARM64 = 2, X86 = 4, X86_64 = 8 }
    [Flags] public enum BuildOptions { None, CompressWithLz4HC = 512 }
    public enum IconKind { Any = -1, Application }

    public static class PlayerSettings
    {
        public static string productName { get; set; }
        public static string companyName { get; set; }
        public static string bundleVersion { get; set; } = "0.1";
        public static ColorSpace colorSpace { get; set; }
        public static UIOrientation defaultInterfaceOrientation { get; set; }
        public static bool allowedAutorotateToLandscapeLeft { get; set; }
        public static bool allowedAutorotateToLandscapeRight { get; set; }
        public static bool allowedAutorotateToPortrait { get; set; }
        public static bool allowedAutorotateToPortraitUpsideDown { get; set; }
        public static bool statusBarHidden { get; set; }
        public static bool runInBackground { get; set; }
        public static bool stripUnusedMeshComponents { get; set; }
        internal static readonly List<string> Said = new List<string>();
        public static void SetApplicationIdentifier(Build.NamedBuildTarget t, string id) => Said.Add($"{t.Name}: {id}");
        public static void SetUseDefaultGraphicsAPIs(BuildTarget t, bool auto) { }
        public static void SetGraphicsAPIs(BuildTarget t, UnityEngine.Rendering.GraphicsDeviceType[] apis) { }
        public static void SetScriptingBackend(Build.NamedBuildTarget t, ScriptingImplementation b) => Said.Add($"{t.Name}: {b}");
        public static void SetIcons(Build.NamedBuildTarget t, Texture2D[] icons, IconKind kind) => Said.Add($"{t.Name}: иконка {icons[0].name}");
        public static class Android { public static AndroidArchitecture targetArchitectures { get; set; } public static bool renderOutsideSafeArea { get; set; } }
    }

    // ---------------------------------------------------------------- редактор

    public sealed class MenuItem : Attribute { public int priority; public MenuItem(string path) { } }
    public sealed class InitializeOnLoadMethodAttribute : Attribute { }
    public static class SessionState { public static bool GetBool(string key, bool fallback) => fallback; public static void SetBool(string key, bool v) { } }
    public static class EditorApplication
    {
        public delegate void CallbackFunction();
        public static CallbackFunction delayCall;
        internal static int? Code;
        public static bool isPlaying => Engine.Playing;
        public static void Exit(int code) => Code = code;
        public static void EnterPlaymode() { }
        public static void OpenProject(string path, params string[] args) { }
    }
    public static class EditorUserBuildSettings { public static BuildTarget activeBuildTarget => BuildTarget.Android; public static bool buildAppBundle { get; set; } public static bool SwitchActiveBuildTarget(BuildTargetGroup g, BuildTarget t) => true; }
    public sealed class EditorBuildSettingsScene { public EditorBuildSettingsScene(string path, bool on) { } }
    public static class EditorBuildSettings { public static EditorBuildSettingsScene[] scenes { get; set; } }
    public struct BuildPlayerOptions { public string[] scenes { get; set; } public string locationPathName { get; set; } public BuildTarget target { get; set; } public BuildTargetGroup targetGroup { get; set; } public BuildOptions options { get; set; } }
    public static class BuildPipeline
    {
        public static bool IsBuildTargetSupported(BuildTargetGroup g, BuildTarget t) => false;
        public static BuildTargetGroup GetBuildTargetGroup(BuildTarget t) => t == BuildTarget.Android ? BuildTargetGroup.Android : BuildTargetGroup.Unknown;
        public static Build.Reporting.BuildReport BuildPlayer(BuildPlayerOptions o) => throw new NotSupportedException("APK в сухом прогоне не собирается");
    }
}

namespace UnityEditor.Build { public readonly struct NamedBuildTarget { public readonly string Name; NamedBuildTarget(string name) { Name = name; } public static readonly NamedBuildTarget Unknown = new NamedBuildTarget("Unknown"), Android = new NamedBuildTarget("Android"); } }

namespace UnityEditor.Build.Reporting
{
    public enum BuildResult { Unknown, Succeeded, Failed, Cancelled }
    public struct BuildSummary { public BuildResult result { get; } public ulong totalSize { get; } public TimeSpan totalTime { get; } public int totalErrors { get; } public int totalWarnings { get; } }
    public struct BuildStepMessage { public LogType type { get; } public string content { get; } }
    public struct BuildStep { public BuildStepMessage[] messages => Array.Empty<BuildStepMessage>(); }
    public sealed class BuildReport : Object { public BuildSummary summary => default; public BuildStep[] steps => Array.Empty<BuildStep>(); }
}

namespace UnityEditor.SceneManagement
{
    using UnityEngine.SceneManagement;
    public enum NewSceneSetup { EmptyScene, DefaultGameObjects }
    public enum NewSceneMode { Single, Additive }
    public static class EditorSceneManager
    {
        public static Scene NewScene(NewSceneSetup setup, NewSceneMode mode) { foreach (var t in Engine.Roots.ToArray()) if (!Engine.Prefabs.Contains(t.gameObject)) Object.DestroyImmediate(t.gameObject); return new Scene { Name = "новая" }; }
        public static Scene OpenScene(string path) => new Scene { Name = path };
        public static bool SaveScene(Scene s, string path) => true;
        public static bool SaveCurrentModifiedScenesIfUserWantsTo() => true;
    }
}
