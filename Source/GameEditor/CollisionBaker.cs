using System;
using System.Collections.Generic;
using System.IO;
using FlaxEditor;
using FlaxEngine;

namespace Shashki.EditorTools
{
    /// <summary>
    /// Готовит выпуклые коллайдеры кузовов из моделей Content/Cooking. В игре готовка отключена: на телефоне остаются только готовые данные.
    /// </summary>
    public static class CollisionBaker
    {
        /// <summary>Модели-оболочки без префикса <c>hull_</c>.</summary>
        public static readonly string[] Cars = { "hero", "hatch", "sedan", "cross", "van" };

        internal static IEnumerator<int> Run()
        {
            foreach (var car in Cars)
            {
                var model = Content.Load<Model>(Path.Combine(Globals.ProjectContentFolder, "Cooking/hull_" + car + ".flax"));
                if (!model || model.WaitForLoaded())
                    throw new FileNotFoundException("Нет оболочки кузова " + car + ": выполните ArtSource/kit/hulls.py и импорт моделей");
                var path = StringUtils.NormalizePath(Path.Combine(Globals.ProjectContentFolder, "Game/Cars/hull_" + car + ".flax"));
                if (Editor.CookMeshCollision(path, CollisionDataType.ConvexMesh, model, 0, uint.MaxValue, ConvexMeshGenerationFlags.None, 64))
                    throw new InvalidOperationException("Не удалось приготовить коллизию " + car);
                yield return 2;
            }
            Debug.Log($"SHASHKI-COLLISION: готово {Cars.Length}");
        }
    }
}
