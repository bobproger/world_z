using System.IO;
using FlaxEngine;
using Shashki.Diagnostics;

namespace Shashki.Session
{
    /// <summary>
    /// Первая сцена проекта: сразу загружает игру, а по ключу <c>-scene=Test/Studio</c> - выбранную тестовую сцену.
    /// </summary>
    public sealed class SceneSelector : Script
    {
        /// <summary>Сцена игры относительно Content.</summary>
        public string DefaultScene = "Game/Main";

        /// <inheritdoc />
        public override void OnStart()
        {
            var name = LaunchArgs.Get("scene") ?? DefaultScene;
            var path = StringUtils.CombinePaths(Globals.ProjectContentFolder, name + ".scene");
            if (!Content.GetAssetInfo(path, out var info))
                throw new FileNotFoundException("Сцены нет в сборке: " + name);
            GameLog.Info("Загрузка сцены " + name);
            Level.ChangeSceneAsync(info.ID);
        }
    }
}
