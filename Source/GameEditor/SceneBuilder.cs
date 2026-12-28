using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using FlaxEditor;
using FlaxEditor.Content.Settings;
using FlaxEngine;
using FlaxEngine.Json;

namespace Shashki.EditorTools
{
    /// <summary>Собирает сцены из кода, чтобы их содержимое было видно в истории изменений и повторялось из чистой копии.</summary>
    public static class SceneBuilder
    {
        internal static IEnumerator<int> Run()
        {
            foreach (var step in new Action[] { BuildBoot, BuildProbe, BuildStudio, BuildStreet, BuildVehicle, BuildMain })
            {
                step();
                yield return 2;
            }
        }

        private static void BuildBoot()
        {
            var selector = new EmptyActor { Name = "Выбор сцены" };
            selector.AddScript<Session.SceneSelector>();
            var id = Save("Game/Boot", new List<Actor> { selector });
            var settings = GameSettings.Load();
            settings.FirstScene = new SceneReference(id);
            settings.Icon = Content.Load<Texture>(Path.Combine(Globals.ProjectContentFolder, "Game/UI/AppIcon.flax")) ?? throw new FileNotFoundException("Нет значка приложения: сначала шаг textures");
            if (GameSettings.Save(settings))
                throw new InvalidOperationException("Не удалось записать первую сцену и значок в настройки");
        }

        private static void BuildProbe()
        {
            var sun = new DirectionalLight
            {
                Name = "Солнце", Orientation = Quaternion.Euler(42, 35, 0), Brightness = 8.0f, ShadowsDistance = 6000, CascadeCount = 3,
            };
            var actors = new List<Actor> { sun, new Sky { Name = "Небо", SunLight = sun } };
            actors.Add(new SkyLight { Name = "Рассеянный свет", Mode = SkyLight.Modes.CaptureScene, Radius = 1000000, Brightness = 1.0f });
            var box = Content.Load<Model>(Path.Combine(Globals.ProjectContentFolder, "Test/ControlCube.flax"));
            for (int i = 0; i < 3; i++)
                actors.Add(new StaticModel { Name = "Куб 100 см " + i, Model = box, Position = new Vector3((i - 1) * 180, 50, 0) });
            var plane = Content.LoadAsyncInternal<Model>("Engine/Models/SimpleBox");
            actors.Add(new StaticModel { Name = "Пол", Model = plane, Scale = new Float3(3000, 10, 3000), Position = new Vector3(0, -5, 0) });
            var camera = new Camera { Name = "Камера", Position = new Vector3(0, 180, -520), Orientation = Quaternion.Euler(12, 0, 0), FieldOfView = 55 };
            camera.AddScript<Diagnostics.ProbeCapture>();
            actors.Add(camera);
            Save("Test/Probe", actors);
        }

        /// <summary>Солнце, небо, рассеянный свет, проба отражений, дымка и постобработка: одинаковы в игре и в тестовых сценах.</summary>
        private static List<Actor> Atmosphere(bool fog)
        {
            var env = JsonSerializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(Globals.ProjectFolder, "ArtSource/build/environment.json")));
            float azimuth = Convert.ToSingle(env["sun_azimuth"]), elevation = Convert.ToSingle(env["sun_elevation"]);
            var cube = Content.Load<CubeTexture>(Path.Combine(Globals.ProjectContentFolder, "Game/Environment/Street.flax"));
            var sun = new DirectionalLight
            {
                Name = "Солнце", Orientation = Quaternion.Euler(elevation, azimuth + 180, 0), Brightness = 9.0f, Color = new Color(1.0f, 0.945f, 0.86f),
                ShadowsDistance = 9000, CascadeCount = 3, ShadowsSharpness = 1.0f, ShadowsDepthBias = 0.005f, ShadowsNormalOffsetScale = 8, ShadowsFadeDistance = 1200,
            };
            var actors = new List<Actor>
            {
                sun,
                new Skybox { Name = "Небо", CustomMaterial = Content.Load<MaterialBase>(Path.Combine(Globals.ProjectContentFolder, "Materials/Sky.flax")) },
                new SkyLight { Name = "Рассеянный свет", Mode = SkyLight.Modes.CustomTexture, CustomTexture = cube, Color = new Color(1.0f, 0.93f, 0.83f), Radius = 1.0e8f, Brightness = 2.2f },
                new EnvironmentProbe { Name = "Отражения улицы", CustomProbe = cube, Radius = 1.0e8f, Brightness = 1.35f },
            };
            if (fog)
            {
                actors.Add(new ExponentialHeightFog
                {
                    Name = "Дымка", FogDensity = 0.0022f, FogHeightFalloff = 0.02f, FogInscatteringColor = new Color(0.60f, 0.70f, 0.80f), FogMaxOpacity = 0.92f, StartDistance = 6000, Position = Vector3.Zero,
                });
            }
            var post = new PostFxVolume { Name = "Постобработка", IsBounded = false };
            post.EyeAdaptation = new EyeAdaptationSettings { OverrideFlags = EyeAdaptationSettingsOverride.Mode | EyeAdaptationSettingsOverride.PreExposure | EyeAdaptationSettingsOverride.PostExposure, Mode = EyeAdaptationMode.None, PreExposure = 0.0f, PostExposure = 0.0f };
            post.ToneMapping = new ToneMappingSettings { OverrideFlags = ToneMappingSettingsOverride.Mode, Mode = ToneMappingMode.ACES };
            post.MotionBlur = new MotionBlurSettings { OverrideFlags = MotionBlurSettingsOverride.Enabled, Enabled = false };
            post.AntiAliasing = new AntiAliasingSettings { OverrideFlags = AntiAliasingSettingsOverride.Mode, Mode = AntialiasingMode.FastApproximateAntialiasing };
            post.AmbientOcclusion = new AmbientOcclusionSettings { OverrideFlags = AmbientOcclusionSettingsOverride.Enabled | AmbientOcclusionSettingsOverride.Intensity | AmbientOcclusionSettingsOverride.Radius | AmbientOcclusionSettingsOverride.FadeOutDistance, Enabled = true, Intensity = 0.6f, Radius = 0.7f, FadeOutDistance = 6000 };
            post.Bloom = new BloomSettings { OverrideFlags = BloomSettingsOverride.Enabled | BloomSettingsOverride.Intensity | BloomSettingsOverride.Threshold, Enabled = true, Intensity = 0.35f, Threshold = 2.5f };
            post.ScreenSpaceReflections = new ScreenSpaceReflectionsSettings { OverrideFlags = ScreenSpaceReflectionsSettingsOverride.Intensity, Intensity = 0 };
            post.CameraArtifacts = new CameraArtifactsSettings { OverrideFlags = CameraArtifactsSettingsOverride.VignetteIntensity | CameraArtifactsSettingsOverride.GrainAmount | CameraArtifactsSettingsOverride.ChromaticDistortion, VignetteIntensity = 0, GrainAmount = 0, ChromaticDistortion = 0 };
            actors.Add(post);
            return actors;
        }

        private static void BuildStudio()
        {
            var actors = Atmosphere(false);
            var ground = new StaticModel { Name = "Пол", Model = Content.LoadAsyncInternal<Model>("Engine/Models/SimpleBox"), Scale = new Float3(6000, 10, 6000), Position = new Vector3(0, -5, 0), StaticFlags = StaticFlags.FullyStatic };
            var ball = new StaticModel { Name = "Шар", Model = Content.Load<Model>(Path.Combine(Globals.ProjectContentFolder, "Test/StudioBall.flax")), Position = new Vector3(220, 0, 60) };
            var plate = new StaticModel { Name = "Плоскость", Model = Content.Load<Model>(Path.Combine(Globals.ProjectContentFolder, "Test/StudioPlate.flax")), Position = new Vector3(-230, 8, 60), Orientation = Quaternion.Euler(-20, 200, 0) };
            actors.Add(ground);
            actors.Add(ball);
            actors.Add(plate);
            var camera = new Camera { Name = "Камера", FieldOfView = 40, NearPlane = 5, FarPlane = 200000 };
            camera.AddScript<Diagnostics.Studio>();
            camera.AddScript<Diagnostics.ShotCamera>();
            actors.Add(camera);
            Save("Test/Studio", actors);
        }

        private static void BuildStreet()
        {
            var actors = Atmosphere(true);
            var camera = new Camera { Name = "Камера", FieldOfView = 58, NearPlane = 10, FarPlane = 250000, Position = new Vector3(175, 205, 0) };
            camera.AddScript<Diagnostics.StreetTest>();
            camera.AddScript<Diagnostics.ShotCamera>().DefaultViews = "road:175,205,0:175,110,1000:58";
            actors.Add(camera);
            Save("Test/Street", actors);
        }

        private static void BuildMain()
        {
            var actors = Atmosphere(true);
            var camera = new Camera { Name = "Камера", FieldOfView = 58, NearPlane = 12, FarPlane = 250000, Position = new Vector3(175, 205, -560) };
            actors.Add(camera);
            var root = new EmptyActor { Name = "Игра" };
            root.AddScript<Session.GameRoot>().View = camera;
            root.AddScript<Diagnostics.PlayTest>();
            actors.Add(root);
            Save("Game/Main", actors);
        }

        private static void BuildVehicle()
        {
            var actors = Atmosphere(false);
            var camera = new Camera { Name = "Камера", FieldOfView = 50, NearPlane = 10, FarPlane = 100000, Position = new Vector3(600, 220, -500), Orientation = Quaternion.Euler(12, -50, 0) };
            camera.AddScript<Diagnostics.VehicleTest>();
            actors.Add(camera);
            Save("Test/Vehicle", actors);
        }

        internal static Guid Save(string name, List<Actor> actors)
        {
            var path = StringUtils.NormalizePath(Path.Combine(Globals.ProjectContentFolder, name + ".scene"));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var scene = new Scene { Name = Path.GetFileName(name) };
            foreach (var actor in actors)
                actor.SetParent(scene, false);
            var text = Encoding.UTF8.GetString(Level.SaveSceneToBytes(scene) ?? Array.Empty<byte>());
            if (text.Length == 0)
                throw new InvalidOperationException("Не удалось записать сцену " + path);
            // Постоянный идентификатор: настройки проекта ссылаются на сцену после пересборки
            var stable = new Guid(MD5.HashData(Encoding.UTF8.GetBytes("scene:" + name)));
            text = text.Replace(JsonSerializer.GetStringID(scene.ID), JsonSerializer.GetStringID(stable));
            File.WriteAllText(path, text);
            FlaxEngine.Object.Destroy(ref scene);
            return stable;
        }
    }
}
