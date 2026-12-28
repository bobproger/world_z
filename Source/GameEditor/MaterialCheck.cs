using System;
using System.Collections.Generic;
using System.IO;
using FlaxEditor;
using FlaxEngine;

namespace Shashki.EditorTools
{
    /// <summary>
    /// Загружает материалы проекта по одному: движок генерирует по графу шейдер и компилирует его.
    /// Делается до упаковки, чтобы ошибка шейдера называла материал сразу, а упаковщик не конвертировал графы в своём потоке
    /// (в 1.13 это изредка роняет редактор).
    /// </summary>
    public static class MaterialCheck
    {
        internal static IEnumerator<int> Run()
        {
            var bad = new List<string>();
            int count = 0;
            foreach (var path in Directory.GetFiles(Path.Combine(Globals.ProjectContentFolder, "Materials"), "*.flax"))
            {
                var material = Content.LoadAsync<MaterialBase>(StringUtils.NormalizePath(path));
                if (!material || material.WaitForLoaded(60000.0))
                    bad.Add(Path.GetFileNameWithoutExtension(path));
                count++;
                yield return 1;
            }
            if (bad.Count > 0)
                throw new InvalidOperationException("Не собрались материалы: " + string.Join(", ", bad));
            Debug.Log($"SHASHKI-MATERIALS: проверено {count}");
        }
    }
}
