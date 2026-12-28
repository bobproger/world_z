using System.Collections.Generic;
using FlaxEditor;
using FlaxEditor.Content.Settings;
using FlaxEngine;

namespace Shashki.EditorTools
{
    /// <summary>Настройки проекта в одном месте: пересоздают Content/GameSettings.json и связанные файлы.</summary>
    public static class ProjectSetup
    {
        internal static IEnumerator<int> Run()
        {
            var old = GameSettings.Load(); // первую сцену и значок назначает SceneBuilder: отдельный запуск этого шага не должен их терять
            Save(new GameSettings
            {
                ProductName = "Шашки по городу", CompanyName = "Shashki Gorod", CopyrightNotice = string.Empty, NoSplashScreen = true,
                FirstScene = old?.FirstScene ?? default, Icon = old?.Icon,
            });
            yield return 4; // редактор перечитывает файл настроек в фоне
            Save(new TimeSettings
            {
                UpdateFPS = 30.0f, DrawFPS = 30.0f, PhysicsFPS = 60.0f, MaxUpdateDeltaTime = 0.1f, UnfocusedMaxFPS = 30.0f, UnfocusedPause = false,
            });
            yield return 4;
            var tags = new LayersAndTagsSettings();
            for (int i = 0; i < tags.Layers.Length; i++)
                tags.Layers[i] = i < GameLayers.Names.Length ? GameLayers.Names[i] : string.Empty;
            Save(tags);
            yield return 4;
            var physics = new PhysicsSettings
            {
                DefaultGravity = new Vector3(0, -981, 0),
                MaxDeltaTime = 1.0f / 20.0f,
                EnableSubstepping = false,
                SupportCookingAtRuntime = false,
                QueriesHitTriggers = false,
                LayerMasks = GameLayers.CollisionMatrix(),
            };
            Save(physics);
            yield return 4;
            var graphics = new GraphicsSettings
            {
                UseVSync = true,
                AAQuality = Quality.Medium,
                SSAOQuality = Quality.Medium,
                SSRQuality = Quality.Low,
                ShadowsQuality = Quality.Medium,
                ShadowMapsQuality = Quality.Medium,
                EnableGlobalSDF = false,
                GenerateSDFOnModelImport = false,
                DefaultProbeResolution = ProbeCubemapResolution._128,
                RenderColorFormat = GraphicsSettings.RenderColorFormats.R11G11B10,
                GammaColorSpace = false,
            };
            Save(graphics);
            yield return 4;
            Save(new AudioSettings { MuteOnFocusLoss = true, DopplerFactor = 0.0f });
            yield return 4;
            Save(new LinuxPlatformSettings { WindowMode = GameWindowMode.Windowed, ScreenWidth = 1600, ScreenHeight = 720, RunInBackground = true, SupportVulkan = true });
            yield return 4;
            Save(new AndroidPlatformSettings
            {
                PackageName = "com.shashkigorod.game",
                VersionCode = "1",
                MinimumAPILevel = "26",
                TargetAPILevel = "35",
                Permissions = new[] { "android.permission.VIBRATE" },
                DefaultOrientation = AndroidPlatformSettings.ScreenOrientation.SensorLandscape,
                TexturesQuality = AndroidPlatformSettings.TextureQuality.ASTC_Medium,
                BuildAAB = false,
            });
            yield return 4;
            Save(new BuildSettings
            {
                OutputName = "ShashkiGorod",
                MaxAssetsPerPackage = 4096,
                AdditionalAssetFolders = new[] { "Content/Game", "Content/Materials", "Content/Test" },
                Presets = new[]
                {
                    new BuildPreset
                    {
                        Name = "Release",
                        Targets = new[]
                        {
                            new BuildTarget { Name = "Android", Output = "Output/Android", Platform = BuildPlatform.AndroidARM64, Mode = BuildConfiguration.Release },
                            new BuildTarget { Name = "Linux", Output = "Output/Linux", Platform = BuildPlatform.LinuxX64, Mode = BuildConfiguration.Release },
                        },
                    },
                    new BuildPreset
                    {
                        Name = "Development",
                        Targets = new[]
                        {
                            new BuildTarget { Name = "Android", Output = "Output/AndroidDev", Platform = BuildPlatform.AndroidARM64, Mode = BuildConfiguration.Development },
                            new BuildTarget { Name = "Linux", Output = "Output/LinuxDev", Platform = BuildPlatform.LinuxX64, Mode = BuildConfiguration.Development },
                        },
                    },
                },
            });
            yield return 4;
            Debug.Log("SHASHKI-SETTINGS: записаны");
            yield return 2;
        }

        private static void Save<T>(T settings) where T : FlaxEditor.Content.Settings.SettingsBase
        {
            if (GameSettings.Save(settings))
                throw new System.InvalidOperationException("Не удалось записать " + typeof(T).Name);
        }
    }
}
