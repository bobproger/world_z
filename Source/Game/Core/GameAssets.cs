using System.IO;
using FlaxEngine;

namespace Shashki
{
    /// <summary>Загрузка ассетов игры по пути внутри Content. Отсутствие ассета - явная ошибка с его именем.</summary>
    public static class GameAssets
    {
        /// <summary>Загружает ассет и ждёт его заголовка; графические данные догружаются потоком.</summary>
        /// <param name="path">Путь без расширения, например <c>Game/Cars/hero_body</c>.</param>
        public static T Load<T>(string path) where T : Asset
        {
            var asset = Content.Load<T>(StringUtils.CombinePaths(Globals.ProjectContentFolder, path + ".flax"));
            if (!asset || asset.WaitForLoaded())
                throw new FileNotFoundException("Нет ассета " + typeof(T).Name + " '" + path + "'. Выполните Tools/build_content.sh");
            return asset;
        }

        /// <summary>Материал из Content/Materials.</summary>
        public static MaterialBase Material(string name) => Load<MaterialBase>("Materials/" + name);

        /// <summary>Экземпляр материала для отдельного объекта; хозяин обязан уничтожить его.</summary>
        public static MaterialInstance Instance(string name) => Material(name).CreateVirtualInstance();
    }
}
