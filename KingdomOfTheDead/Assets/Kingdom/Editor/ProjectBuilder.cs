using System.IO;
using Kotd.Game;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Меню Kingdom. Каждый шаг можно запустить и без окна редактора:
    /// Unity -batchmode -quit -projectPath KingdomOfTheDead -executeMethod Kotd.EditorTools.ProjectBuilder.BuildAll -buildTarget Android
    /// </summary>
    public static class ProjectBuilder
    {
        // ---------------------------------------------------------------- 1. собрать

        [MenuItem("Kingdom/1. Собрать проект", priority = 1)]
        static void AssembleMenu()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Kingdom of the Dead", "Сначала останови игру.", "Понятно"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            bool ok = Assemble(out bool restart);
            string text = ok ? "Проект собран, сцена открыта. Нажми Play." : "Собрано с ошибками. Подробности в консоли и в Logs/kingdom.txt.";
            if (!restart) { EditorUtility.DisplayDialog("Kingdom of the Dead", text, "Хорошо"); return; }
            if (EditorUtility.DisplayDialog("Kingdom of the Dead", text + "\n\nСистема ввода переключена на Input Manager. Она заработает после перезапуска редактора.", "Перезапустить", "Позже"))
                EditorApplication.OpenProject(Directory.GetCurrentDirectory());
        }

        /// <summary>Настройки → качество → материалы → модели → контент → сцена → проверка. true — без ошибок.</summary>
        static bool Assemble(out bool restart)
        {
            var report = new Report("Сборка проекта");
            restart = false;
            try
            {
                report.Progress("Настройки проекта", 0.02f);
                restart = ProjectSetup.Configure(report);
                var pipelines = PipelineSetup.Create(report);
                report.Progress("Калибровка карты", 0.08f);
                Reimport(report);
                var baker = MeshBaker.Create(report);
                if (baker == null) return report.Finish();
                report.Progress("Материалы", 0.12f);
                var content = ScriptableObject.CreateInstance<GameContent>();
                content.Pipelines = pipelines;
                content.FilmProfile = PipelineSetup.FilmProfile();
                new ContentBuilder(report, baker, new MaterialKit(report, CharacterBuilder.Kinds)).Fill(content);
                Assets.Save(content, Paths.Content);
                AssetDatabase.SaveAssets();
                report.Progress("Сцена", 0.85f);
                ProjectSetup.BuildScene();
                AssetDatabase.SaveAssets();
                report.Progress("Проверка", 0.9f);
                ProjectCheck.Run(AssetDatabase.LoadAssetAtPath<GameContent>(Paths.Content), report);
            }
            catch (System.Exception e) { report.Fail(e.ToString()); }
            return report.Finish();
        }

        /// <summary>Модели, попавшие в проект раньше правил импорта, переимпортируются: у них ещё нет своего корня.</summary>
        static void Reimport(Report report)
        {
            int count = 0;
            foreach (string folder in new[] { Paths.Map, Paths.Structures, Paths.Kingdom + "Characters/" })
                foreach (string file in Assets.Files(folder, ".fbx"))
                    if (AssetImporter.GetAtPath(file) is ModelImporter m && !m.preserveHierarchy) { AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceUpdate); count++; }
            if (count > 0) report.Line($"переимпортировано моделей: {count}");
        }

        // ---------------------------------------------------------------- 2. проверить

        [MenuItem("Kingdom/2. Проверить", priority = 2)]
        static void Check()
        {
            var report = new Report("Проверка проекта");
            try { ProjectCheck.Run(AssetDatabase.LoadAssetAtPath<GameContent>(Paths.Content), report); }
            catch (System.Exception e) { report.Fail(e.ToString()); }
            bool ok = report.Finish();
            EditorUtility.DisplayDialog("Kingdom of the Dead", ok ? "Всё на месте." : report.Failures.Count + " ошибок. Подробности в консоли и в Logs/kingdom.txt.", "Хорошо");
        }

        // ---------------------------------------------------------------- 3. APK

        [MenuItem("Kingdom/3. Собрать APK", priority = 3)]
        static void ApkMenu()
        {
            if (!BuildApk(out string message)) { EditorUtility.DisplayDialog("Kingdom of the Dead", message, "Понятно"); return; }
            EditorUtility.RevealInFinder(Paths.Apk);
        }

        static bool BuildApk(out string message)
        {
            var report = new Report("Сборка APK");
            message = "";
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                message = "В этом редакторе нет модуля Android. Добавь его в Unity Hub: Installs → шестерёнка → Add modules → Android Build Support вместе с OpenJDK и SDK & NDK Tools.";
            else if (AssetDatabase.LoadAssetAtPath<GameContent>(Paths.Content) == null || !File.Exists(Paths.Scene))
                message = "Проект ещё не собран: выполни Kingdom → 1. Собрать проект.";
            if (message.Length > 0) { report.Fail(message); report.Finish(); return false; }

            // Без окна платформу задаёт ключ -buildTarget Android: переключить её на ходу Unity не умеет.
            if (!Application.isBatchMode && EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            EditorUserBuildSettings.buildAppBundle = false;
            if (!Player(report, Paths.Apk, BuildTarget.Android, BuildOptions.CompressWithLz4HC, out message)) return false;
            report.Line("Установка: adb install -r " + Paths.Apk);
            report.Line("Автопрогон на телефоне описан в Docs/BUILD_RU.md");
            return report.Finish();
        }

        static bool Player(Report report, string path, BuildTarget target, BuildOptions options, out string message)
        {
            message = "";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Paths.Scene }, locationPathName = path, target = target, targetGroup = BuildPipeline.GetBuildTargetGroup(target), options = options
            });
            var s = result.summary;
            if (s.result == BuildResult.Succeeded)
            {
                report.Line($"{path}, {s.totalSize / 1048576f:0} МБ, {s.totalTime.TotalMinutes:0.0} мин, предупреждений {s.totalWarnings}");
                return true;
            }
            foreach (var step in result.steps)
                foreach (var m in step.messages)
                    if (m.type == LogType.Error || m.type == LogType.Exception) report.Fail(m.content);
            message = $"Сборка не удалась: {s.result}, ошибок {s.totalErrors}. Подробности в консоли и в Logs/kingdom.txt.";
            report.Fail(message);
            report.Finish();
            return false;
        }

        // ---------------------------------------------------------------- 4. автопрогон

        [MenuItem("Kingdom/4. Автопрогон сценария", priority = 4)]
        static void Autopilot()
        {
            if (EditorApplication.isPlaying) return;
            if (!File.Exists(Paths.Scene)) { EditorUtility.DisplayDialog("Kingdom of the Dead", "Сначала выполни Kingdom → 1. Собрать проект.", "Понятно"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(Paths.Scene);
            PlayerPrefs.SetInt(AutoPilot.Flag, 1);
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("Kingdom/Открыть папку сохранений и автопрогона", priority = 20)]
        static void OpenSaves() => EditorUtility.RevealInFinder(Application.persistentDataPath);

        // ---------------------------------------------------------------- без окна

        /// <summary>Собирает проект и APK; код выхода 0 — успех. Для сборочного сервера.</summary>
        public static void BuildAll()
        {
            bool ok = Assemble(out _) && BuildApk(out _);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>
        /// Проект и APK для эмулятора Android на компьютере: у него процессор x86_64, а обычный APK собран только под
        /// телефоны. Содержимое то же самое.
        /// </summary>
        public static void BuildEmulator()
        {
            bool ok = Assemble(out _);
            if (ok)
            {
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.X86_64;
                try { ok = BuildApk(out _); }
                finally { PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64; }
            }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>
        /// Проект и сборка для компьютера: автопрогон проходит на настоящем движке без телефона. Платформу задаёт ключ,
        /// например -buildTarget Linux64, а готовую игру запускают с -kotdAutopilot.
        /// </summary>
        public static void BuildDesktop()
        {
            var target = EditorUserBuildSettings.activeBuildTarget;
            bool ok = Assemble(out _);
            if (ok)
            {
                // Под Linux сборку гоняют и без видеокарты, программным OpenGL.
                if (target == BuildTarget.StandaloneLinux64)
                {
                    PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                    PlayerSettings.SetGraphicsAPIs(target, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLCore });
                }
                var report = new Report("Сборка для компьютера");
                string file = target == BuildTarget.StandaloneWindows64 ? "Kingdom.exe" : target == BuildTarget.StandaloneOSX ? "Kingdom.app" : "Kingdom.x86_64";
                ok = Player(report, Paths.Desktop + file, target, BuildOptions.None, out _) && report.Finish();
            }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Только сборка проекта и проверка, без APK.</summary>
        public static void AssembleOnly() => EditorApplication.Exit(Assemble(out _) ? 0 : 1);

        [InitializeOnLoadMethod]
        static void Welcome()
        {
            if (Application.isBatchMode || File.Exists(Paths.Content) || SessionState.GetBool("kotd.welcome", false)) return;
            SessionState.SetBool("kotd.welcome", true);
            EditorApplication.delayCall += () =>
            {
                if (EditorUtility.DisplayDialog("Kingdom of the Dead", "Проект открыт впервые. Собрать игру из ассетов? Это займёт несколько минут, исходные файлы не меняются.", "Собрать", "Позже")) AssembleMenu();
            };
        }
    }
}
