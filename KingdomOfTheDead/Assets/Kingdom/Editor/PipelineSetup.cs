using System;
using Kotd.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Четыре ассета URP под низкое, среднее, высокое и максимальное качество. Набор возможностей у них один и тот же, отличаются только числа:
    /// иначе Unity собрала бы вчетверо больше вариантов шейдеров, а при смене качества объекты могли бы стать розовыми.
    /// </summary>
    static class PipelineSetup
    {
        const string PackagePath = "Packages/com.unity.render-pipelines.universal";
        static readonly string[] FileNames = { "Low", "Medium", "High", "Ultra" };
        static readonly int[] Samples = { 1, 2, 4, 4 };

        public static RenderPipelineAsset[] Create(Report report)
        {
            Assets.Folder(Paths.Pipelines);
            var renderer = LoadOrCreate(Paths.Pipelines + "Renderer.asset", ScriptableObject.CreateInstance<UniversalRendererData>);
            // Post processing is camera-selected; weak devices keep the original fast path.
            Apply(renderer, report, ("m_RenderingMode", 0), ("m_IntermediateTextureMode", 0));
            Reload(renderer, report);
            var rich = Contact(report);

            var list = new RenderPipelineAsset[LodProfile.All.Length];
            for (int i = 0; i < list.Length; i++)
            {
                var p = LodProfile.All[i];
                var asset = LoadOrCreate(Paths.Pipelines + FileNames[i] + ".asset", () => UniversalRenderPipelineAsset.Create(i == 3 ? rich : renderer));
                Apply(asset, report,
                    ("m_RequireDepthTexture", false), ("m_RequireOpaqueTexture", false), ("m_SupportsHDR", i >= 2),
                    ("m_MSAA", Samples[i]), ("m_RenderScale", p.RenderScale),
                    ("m_MainLightRenderingMode", 1), ("m_MainLightShadowsSupported", true), ("m_MainLightShadowmapResolution", p.ShadowMap),
                    // Шейдеры рельефа, дорог и фундаментов комплекта умеют дополнительный свет только по вершинам (значение 2).
                    ("m_AdditionalLightsRenderingMode", 2), ("m_AdditionalLightsPerObjectLimit", 2), ("m_AdditionalLightShadowsSupported", false),
                    ("m_ShadowDistance", p.ShadowDistance), ("m_ShadowCascadeCount", i == 0 ? 1 : 2), ("m_Cascade2Split", 0.3f),
                    ("m_SoftShadowsSupported", true), ("m_SoftShadowQuality", i == 3 ? 2 : 1),
                    ("m_ReflectionProbeBlending", false), ("m_ReflectionProbeBoxProjection", false), ("m_SupportsLightLayers", false), ("m_SupportsLightCookies", false),
                    ("m_UseSRPBatcher", true), ("m_SupportsDynamicBatching", false));
                list[i] = asset;
            }
            Quality(list, report);
            report.Line("качество: " + string.Join(", ", Array.ConvertAll(LodProfile.All, p => $"{p.Name} ×{p.RenderScale:0.0}")));
            return list;
        }

        /// <summary>
        /// Рендерер «Максимума»: тот же, но с мягкими контактными тенями в углах и под предметами. Они ложатся на готовый кадр после непрозрачного,
        /// поэтому новых вариантов у игровых шейдеров не появляется.
        /// </summary>
        static UniversalRendererData Contact(Report report)
        {
            string path = Paths.Pipelines + "Renderer_Ultra.asset";
            var data = LoadOrCreate(path, ScriptableObject.CreateInstance<UniversalRendererData>);
            Apply(data, report, ("m_RenderingMode", 0), ("m_IntermediateTextureMode", 0));
            Reload(data, report);
            ScreenSpaceAmbientOcclusion shade = null;
            foreach (var f in data.rendererFeatures) shade ??= f as ScreenSpaceAmbientOcclusion;
            if (shade == null)
            {
                shade = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                shade.name = "Контактные тени";
                AssetDatabase.AddObjectToAsset(shade, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(shade, out _, out long id);
                data.rendererFeatures.Add(shade);
                var so = new SerializedObject(data);
                var map = so.FindProperty("m_RendererFeatureMap");
                map.arraySize = 1; map.GetArrayElementAtIndex(0).longValue = id;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Apply(shade, report, ("m_Settings.AOMethod", 1), ("m_Settings.Downsample", true), ("m_Settings.AfterOpaque", true), ("m_Settings.Source", 0), ("m_Settings.NormalSamples", 1), ("m_Settings.Intensity", 0.40f),
                ("m_Settings.Radius", 0.22f), ("m_Settings.Samples", 1), ("m_Settings.BlurQuality", 1), ("m_Settings.Falloff", 45f));
            EditorUtility.SetDirty(shade); EditorUtility.SetDirty(data);
            return data;
        }

        public static VolumeProfile FilmProfile()
        {
            // Serialized references prevent mobile shader stripping from removing used effects.
            string path = Paths.Pipelines + "FilmProfile.asset";
            var preset = LoadOrCreate(path, ScriptableObject.CreateInstance<VolumeProfile>);
            T Ensure<T>() where T : VolumeComponent
            {
                if (preset.TryGet<T>(out var old)) return old;
                var c = preset.Add<T>(true);
                AssetDatabase.AddObjectToAsset(c, preset);
                return c;
            }
            var tone = Ensure<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES);
            var bloom = Ensure<Bloom>(); bloom.intensity.Override(.13f); bloom.threshold.Override(1.15f);
            Ensure<Vignette>().intensity.Override(.10f);
            var color = Ensure<ColorAdjustments>(); color.contrast.Override(6f); color.saturation.Override(5f);
            EditorUtility.SetDirty(preset);
            foreach (var c in preset.components) EditorUtility.SetDirty(c);
            return preset;
        }

        static T LoadOrCreate<T>(string path, Func<T> create) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = create();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        /// <summary>Пишет поля по именам: часть настроек URP не имеет открытых свойств. Пропавшее имя видно в отчёте, а не молчит.</summary>
        static void Apply(ScriptableObject target, Report report, params (string Name, object Value)[] fields)
        {
            var so = new SerializedObject(target);
            foreach (var f in fields)
            {
                var p = so.FindProperty(f.Name);
                if (p == null) { report.Warn($"URP: у {target.GetType().Name} нет поля {f.Name}, осталось значение по умолчанию"); continue; }
                switch (f.Value)
                {
                    case bool b: p.boolValue = b; break;
                    case float x: p.floatValue = x; break;
                    case int n: p.intValue = n; break;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        /// <summary>Подтягивает служебные шейдеры URP в созданный из кода рендерер — то же делает меню Create. Класс ищется по имени: в разных версиях он менялся.</summary>
        static void Reload(ScriptableObject target, Report report)
        {
            var type = typeof(RenderPipelineManager).Assembly.GetType("UnityEngine.Rendering.ResourceReloader") ?? Type.GetType("UnityEngine.Rendering.ResourceReloader, Unity.RenderPipelines.Core.Runtime");
            var method = type?.GetMethod("ReloadAllNullIn", new[] { typeof(object), typeof(string) });
            if (method == null) { report.Line("URP сам подгружает свои ресурсы (ResourceReloader не найден)"); return; }
            method.Invoke(null, new object[] { target, PackagePath });
            EditorUtility.SetDirty(target);
        }

        /// <summary>Уровни качества проекта: по ним сборка понимает, какие ассеты URP и варианты шейдеров нужны.</summary>
        static void Quality(RenderPipelineAsset[] pipelines, Report report)
        {
            GraphicsSettings.defaultRenderPipeline = pipelines[1];
            var settings = ProjectSetup.Singleton("ProjectSettings/QualitySettings.asset");
            var levels = settings?.FindProperty("m_QualitySettings");
            if (levels == null) { report.Fail("Не читаются настройки качества"); return; }
            levels.arraySize = pipelines.Length;
            for (int i = 0; i < pipelines.Length; i++)
            {
                var level = levels.GetArrayElementAtIndex(i);
                void Set(string name, Action<SerializedProperty> write) { var p = level.FindPropertyRelative(name); if (p != null) write(p); else report.Warn("В уровне качества нет поля " + name); }
                Set("name", p => p.stringValue = LodProfile.All[i].Name);
                Set("customRenderPipeline", p => p.objectReferenceValue = pipelines[i]);
                Set("vSyncCount", p => p.intValue = 0);
                Set("anisotropicTextures", p => p.intValue = 1);
                Set("realtimeReflectionProbes", p => p.boolValue = false);
                Set("streamingMipmapsActive", p => p.boolValue = false);
                Set("skinWeights", p => p.intValue = i == 0 ? 2 : 4);
                Set("globalTextureMipmapLimit", p => p.intValue = i == 0 ? 1 : 0);
                Set("lodBias", p => p.floatValue = 1f);
                Set("excludedTargetPlatforms", p => p.arraySize = 0);
            }
            var defaults = settings.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; defaults != null && i < defaults.arraySize; i++)
            {
                var pair = defaults.GetArrayElementAtIndex(i);
                var value = pair.FindPropertyRelative("second");
                if (value != null) value.intValue = pair.FindPropertyRelative("first").stringValue == "Android" || pair.FindPropertyRelative("first").stringValue == "iPhone" ? 1 : 2;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            QualitySettings.SetQualityLevel(2, true);
        }
    }
}
