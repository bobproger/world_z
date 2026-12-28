using System;
using System.IO;
using FlaxEditor;
using FlaxEngine;

namespace Shashki.EditorTools
{
    /// <summary>
    /// Доводит Gradle-проект, который движок кладёт в папку сборки: снимает лишние разрешения и отладку с выпускной сборки,
    /// не даёт системе пересоздавать экран при смене конфигурации и убирает закрытый репозиторий jcenter.
    /// Вызывается движком перед запуском Gradle (событие <see cref="GameCooker.PackageFiles"/>).
    /// </summary>
    public static class AndroidPackage
    {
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
            Edit(Path.Combine(root, "app/build.gradle"), ("debuggable true", release ? "debuggable false" : "debuggable true"));
            Edit(Path.Combine(root, "build.gradle"), ("jcenter()", "mavenCentral()"));
            Debug.Log("SHASHKI-ANDROID: проект Gradle подготовлен, отладка " + (release ? "выключена" : "включена"));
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
