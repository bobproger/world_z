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
            foreach (var step in new Action[] { BuildProbe })
            {
                step();
                yield return 2;
            }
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
            var id = Save("Test/Probe", actors);
            var settings = GameSettings.Load();
            settings.FirstScene = new SceneReference(id);
            if (GameSettings.Save(settings))
                throw new InvalidOperationException("Не удалось записать первую сцену в настройки");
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
