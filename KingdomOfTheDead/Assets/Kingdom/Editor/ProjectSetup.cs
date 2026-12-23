using System;
using System.Reflection;
using Kotd.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.EditorTools
{
    /// <summary>Настройки проекта и сцена игры. В сцене всего три объекта: остальное создаёт GameRoot.</summary>
    static class ProjectSetup
    {
        /// <summary>true — изменилась система ввода, и она заработает только после перезапуска редактора.</summary>
        public static bool Configure(Report report)
        {
            PlayerSettings.productName = "Kingdom of the Dead";
            PlayerSettings.companyName = "Kingdom of the Dead";
            if (PlayerSettings.bundleVersion == "0.1" || PlayerSettings.bundleVersion == "1.0") PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.statusBarHidden = true;
            PlayerSettings.runInBackground = true;
            // Игра с другом идёт через сервер комнат.
            PlayerSettings.Android.forceInternetPermission = true;
            // Рендереры создаются в игре, и сборка не видит, какие каналы вершин им нужны: лишнего не вырезать.
            PlayerSettings.stripUnusedMeshComponents = false;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.renderOutsideSafeArea = true;
            ForAndroid(report, "SetApplicationIdentifier", Paths.Package);
            ForAndroid(report, "SetScriptingBackend", ScriptingImplementation.IL2CPP);
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(Paths.Kingdom + "UI/AppIcon.png");
            if (icon != null) DefaultIcon(report, icon);
            Layers(report);
            return OldInput(report);
        }

        /// <summary>С 2021.2 настройки платформы принимают NamedBuildTarget, раньше — BuildTargetGroup. Имя ищется на месте, чтобы код собирался в любой версии.</summary>
        static void ForAndroid(Report report, string method, object value)
        {
            if (!Invoke(method, Target("Android") ?? BuildTargetGroup.Android, value)) report.Warn($"PlayerSettings.{method} не найден: проверь настройку Android вручную");
        }

        static void DefaultIcon(Report report, Texture2D icon)
        {
            var kind = typeof(PlayerSettings).Assembly.GetType("UnityEditor.IconKind");
            object any = kind != null ? Enum.Parse(kind, "Any") : null;
            if (!Invoke("SetIcons", Target("Unknown") ?? BuildTargetGroup.Unknown, new[] { icon }, any)) report.Warn("Иконку приложения нужно назначить вручную: Player → Default Icon");
        }

        static object Target(string name)
        {
            var type = typeof(PlayerSettings).Assembly.GetType("UnityEditor.Build.NamedBuildTarget");
            return type?.GetField(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) ?? type?.GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        }

        static bool Invoke(string method, params object[] arguments)
        {
            foreach (var m in typeof(PlayerSettings).GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                var p = m.GetParameters();
                if (m.Name != method || p.Length != arguments.Length) continue;
                bool fits = true;
                for (int i = 0; i < p.Length; i++) fits &= arguments[i] != null && p[i].ParameterType.IsInstanceOfType(arguments[i]);
                if (!fits) continue;
                m.Invoke(null, arguments);
                return true;
            }
            return false;
        }

        public static SerializedObject Singleton(string path)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o != null) return new SerializedObject(o);
            return null;
        }

        static void Layers(Report report)
        {
            var tags = Singleton("ProjectSettings/TagManager.asset");
            var layers = tags?.FindProperty("layers");
            if (layers == null) { report.Warn("Имена слоёв не записаны: игра от них не зависит"); return; }
            foreach (var (index, name) in new[] { (Game.Layers.Ground, "Рельеф"), (Game.Layers.Static, "Дома"), (Game.Layers.Buildings, "Постройки"), (Game.Layers.Creatures, "Персонажи"), (Game.Layers.Nature, "Природа"), (Game.Layers.Rider, "Всадник") })
                layers.GetArrayElementAtIndex(index).stringValue = name;
            tags.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Игра читает касания через UnityEngine.Input. Отдельный пакет Input System ей не нужен.</summary>
        static bool OldInput(Report report)
        {
            var player = Singleton("ProjectSettings/ProjectSettings.asset");
            var handler = player?.FindProperty("activeInputHandler");
            if (handler == null) { report.Warn("Проверь вручную: Player → Active Input Handling = Input Manager (Old)"); return false; }
            if (handler.intValue == 0) return false;
            handler.intValue = 0;
            player.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        public static void BuildScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Новая сцена выгружает ассеты из памяти, поэтому контент берётся с диска уже после неё.
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(Paths.Content);

            var camera = new GameObject("Камера", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.nearClipPlane = 0.12f;
            camera.farClipPlane = 360f;
            camera.fieldOfView = 56f;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.allowHDR = false;
            camera.transform.position = new Vector3(0f, 60f, 0f);

            var sun = new GameObject("Солнце и луна", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.06f;
            sun.shadowNormalBias = 0.5f;
            sun.transform.rotation = Quaternion.Euler(35f, 300f, 0f);

            var root = new GameObject("Игра").AddComponent<GameRoot>();
            root.Content = content;
            root.Camera = camera;
            root.Sun = sun;

            // Туман обязан быть включён уже в сцене: по ней сборка решает, какие варианты шейдеров оставить.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 80f;
            RenderSettings.fogEndDistance = 285f;
            RenderSettings.fogColor = new Color(0.51f, 0.61f, 0.61f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.skybox = content.Sky;
            RenderSettings.sun = sun;

            EditorSceneManager.SaveScene(scene, Paths.Scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Paths.Scene, true) };
        }
    }
}
