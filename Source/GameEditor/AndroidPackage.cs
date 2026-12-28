using System;
using System.IO;
using FlaxEditor;
using FlaxEditor.Content.Settings;
using FlaxEngine;

namespace Shashki.EditorTools
{
    /// <summary>
    /// Доводит Gradle-проект, который движок кладёт в папку сборки: снимает лишние разрешения и отладку с выпускной сборки,
    /// не даёт системе пересоздавать экран при смене конфигурации, обновляет Gradle и убирает закрытый репозиторий jcenter.
    /// Вызывается движком перед запуском Gradle (событие <see cref="GameCooker.PackageFiles"/>).
    /// </summary>
    public static class AndroidPackage
    {
        /// <summary>Проверенная пара: работает с JDK 17-23 и знает Android API 35.</summary>
        private const string PluginVersion = "8.7.3", GradleVersion = "8.14.9";

        /// <summary>Подключает правку. Парный вызов: <see cref="Detach"/>.</summary>
        public static void Attach() => GameCooker.PackageFiles += OnPackageFiles;

        /// <summary>Отключает правку.</summary>
        public static void Detach() => GameCooker.PackageFiles -= OnPackageFiles;

        private static void OnPackageFiles()
        {
            var data = GameCooker.CurrentData;
            if (data == null || data.Platform != BuildPlatform.AndroidARM64)
                return;
            var root = data.OriginalOutputPath;
            var release = data.Configuration == BuildConfiguration.Release;

            // Игра пишет только в собственную папку приложения: доступ к общей памяти телефона ей не нужен
            Edit(Path.Combine(root, "app/src/main/AndroidManifest.xml"),
                ("\n    <uses-permission android:name=\"android.permission.READ_EXTERNAL_STORAGE\" />", ""),
                ("\n    <uses-permission android:name=\"android.permission.WRITE_EXTERNAL_STORAGE\" />", ""),
                // Без этого список изменений неполный, и Android уничтожает экран вместе с заездом
                ("\"orientation|keyboardHidden|screenSize\"", "\"orientation|keyboard|keyboardHidden|navigation|screenLayout|screenSize|smallestScreenSize|uiMode|density|fontScale|locale|layoutDirection\""),
                // package в манифесте запрещён новыми версиями плагина, имя уже задано в namespace
                ("\n    package=\"" + PackageName(root) + "\"", ""));
            var target = TargetApi();
            Edit(Path.Combine(root, "app/build.gradle"),
                ("debuggable true", release ? "debuggable false" : "debuggable true"),
                ("    compileSdk " + target + "\n", "    compileSdk " + target + "\n    buildToolsVersion \"" + target + ".0.0\"\n    lint {\n        checkReleaseBuilds false\n    }\n"));
            // Шаблон движка рассчитан на Java до 20 и Android API до 34: Gradle 8.3 с плагином 8.1.1
            Edit(Path.Combine(root, "build.gradle"), ("jcenter()", "mavenCentral()"), ("com.android.tools.build:gradle:8.1.1", "com.android.tools.build:gradle:" + PluginVersion));
            Edit(Path.Combine(root, "gradle/wrapper/gradle-wrapper.properties"), ("gradle-8.3-bin.zip", "gradle-" + GradleVersion + "-bin.zip"));
            var gradle = Environment.GetEnvironmentVariable("GRADLE_BIN");
            if (!string.IsNullOrEmpty(gradle))
                File.WriteAllText(Path.Combine(root, "gradlew"), "#!/bin/sh\nexec \"" + gradle + "\" \"$@\"\n"); // установленный Gradle вместо скачивания
            Debug.Log("SHASHKI-ANDROID: проект Gradle подготовлен, отладка " + (release ? "выключена" : "включена"));
        }

        private static string TargetApi()
        {
            var path = Path.Combine(Globals.ProjectContentFolder, "Settings/Android Platform Settings.json");
            return Content.Load<JsonAsset>(path).GetInstance<AndroidPlatformSettings>().TargetAPILevel;
        }

        private static string PackageName(string root)
        {
            var gradle = File.ReadAllText(Path.Combine(root, "app/build.gradle"));
            const string Key = "namespace \"";
            var start = gradle.IndexOf(Key, StringComparison.Ordinal) + Key.Length;
            return gradle.Substring(start, gradle.IndexOf('"', start) - start);
        }

        private static void Edit(string path, params (string From, string To)[] changes)
        {
            var text = File.ReadAllText(path).Replace("\r\n", "\n");
            foreach (var (from, to) in changes)
            {
                if (!text.Contains(from, StringComparison.Ordinal))
                    throw new InvalidOperationException($"В {path} нет ожидаемой строки '{from}': шаблон движка изменился, правку нужно пересмотреть");
                text = text.Replace(from, to, StringComparison.Ordinal);
            }
            File.WriteAllText(path, text);
        }
    }
}
