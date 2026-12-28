using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using FlaxEditor;
using FlaxEngine;
using FlaxEngine.Json;
using FlaxEngine.Tools;

namespace Shashki.EditorTools
{
    /// <summary>
    /// Импорт моделей, текстур и звука штатным импортёром Flax по списку ArtSource/manifest.json.
    /// Повторный запуск трогает только изменившиеся файлы: их хэши лежат в Cache/shashki-import.json.
    /// </summary>
    public static class AssetImporter
    {
        /// <summary>Строка списка импорта.</summary>
        public sealed class Entry
        {
            /// <summary>Исходный файл относительно ArtSource.</summary>
            public string Source;
            /// <summary>Путь ассета относительно Content, без расширения.</summary>
            public string Asset;
            /// <summary>model, color, colora, normal, linear, gray, hdr, ui, font, loop, sound, music.</summary>
            public string Kind;
            /// <summary>Наибольшая сторона текстуры, 0 - без ограничения.</summary>
            public int MaxSize;
            /// <summary>Контрольные габариты модели в сантиметрах; пустой массив - без проверки.</summary>
            public float[] Bounds;
            /// <summary>Ожидаемое число LOD, 0 - без проверки.</summary>
            public int Lods;
            /// <summary>Доли высоты экрана, с которых включается каждый LOD.</summary>
            public float[] LodSizes;
        }

        private static string Root => Globals.ProjectFolder;

        private static string CachePath => Path.Combine(Root, "Cache", "shashki-import.json");

        /// <param name="models">true - только модели, false - только текстуры и звук, null - всё.</param>
        internal static IEnumerator<int> Run(bool? models = null)
        {
            var manifestPath = Path.Combine(Root, "ArtSource", "manifest.json");
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("Нет списка импорта. Сначала выполните Tools/art/build_all.sh", manifestPath);
            var entries = JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(manifestPath));
            var cache = File.Exists(CachePath) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(CachePath)) : new Dictionary<string, string>();
            int done = 0, skipped = 0;
            var report = new StringBuilder();
            foreach (var entry in entries)
            {
                if (models.HasValue && models.Value != (entry.Kind == "model"))
                    continue;
                var source = Path.Combine(Root, "ArtSource", entry.Source);
                var output = StringUtils.NormalizePath(Path.Combine(Globals.ProjectContentFolder, entry.Asset + ".flax"));
                if (!File.Exists(source))
                    throw new FileNotFoundException($"Нет исходника для '{entry.Asset}'", source);
                var hash = Hash(source) + "|" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry))))[..16];
                if (File.Exists(output) && cache.TryGetValue(entry.Asset, out var old) && old == hash)
                {
                    skipped++;
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                Import(entry, source, output);
                cache[entry.Asset] = hash;
                done++;
                if (entry.Kind == "model")
                {
                    yield return 1;
                    var model = Content.Load<Model>(output);
                    if (!model || model.WaitForLoaded(20000.0))
                        throw new InvalidOperationException($"Модель '{entry.Asset}' импортирована, но не загружается");
                    for (int i = 0; i < 200 && model.LoadedLODs < model.LODs.Length; i++)
                        yield return 1;
                    report.AppendLine(FinishModel(entry, model));
                }
                if (done % 10 == 0)
                {
                    SaveCache(cache);
                    yield return 1;
                }
            }
            SaveCache(cache);
            Debug.Log($"SHASHKI-IMPORT: импортировано {done}, без изменений {skipped}\n{report}");
        }

        private static void SaveCache(Dictionary<string, string> cache)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
            File.WriteAllText(CachePath, JsonSerializer.Serialize(cache));
        }

        private static string Hash(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream))[..24];
        }

        private static void Import(Entry entry, string source, string output)
        {
            bool failed;
            switch (entry.Kind)
            {
            case "model":
            {
                var o = ModelTool.Options.Default;
                o.Type = ModelTool.ModelType.Model;
                o.CalculateNormals = false;
                o.CalculateTangents = true;
                o.ImportMaterials = true; // иначе движок сводит все сетки к одному слоту; сами материалы не создаются
                o.CreateEmptyMaterialSlots = true;
                o.RestoreMaterialsOnReimport = false; // слоты назначает FinishModel по именам
                o.ImportTextures = false;
                o.ImportLODs = true;
                o.GenerateLODs = false;
                o.MergeMeshes = true;
                o.OptimizeMeshes = true;
                o.ImportVertexColors = true;
                failed = Editor.Import(source, output, o);
                break;
            }
            case "font":
                failed = Editor.Import(source, output);
                break;
            case "loop":
            case "sound":
            case "music":
            {
                var o = AudioTool.Options.Default;
                // Петли хранятся без сжатия: кодек сместил бы шов на доли миллисекунды
                o.Format = entry.Kind == "loop" ? AudioFormat.Raw : AudioFormat.Vorbis;
                o.Quality = 0.7f;
                o.DisableStreaming = entry.Kind != "music";
                o.Is3D = entry.Asset.Contains("/traffic_");
                failed = Editor.Import(source, output, o);
                break;
            }
            default:
            {
                var o = TextureTool.Options.Default;
                                o.NeverStream = entry.Kind == "ui";
                o.Compress = true;
                if (entry.MaxSize > 0)
                    o.MaxSize = entry.MaxSize;
                switch (entry.Kind)
                {
                case "color": o.Type = TextureFormatType.ColorRGB; o.sRGB = true; break;
                case "colora": case "ui": o.Type = TextureFormatType.ColorRGBA; o.sRGB = true; break;
                case "normal": o.Type = TextureFormatType.NormalMap; o.sRGB = false; break;
                case "linear": o.Type = TextureFormatType.ColorRGB; o.sRGB = false; o.IndependentChannels = true; break;
                case "gray": o.Type = TextureFormatType.GrayScale; o.sRGB = false; break;
                case "hdr": o.Type = TextureFormatType.HdrRGB; o.sRGB = false; break;
                default: throw new ArgumentException($"Неизвестный вид ассета '{entry.Kind}' у '{entry.Asset}'");
                }
                failed = Editor.Import(source, output, o);
                break;
            }
            }
            if (failed)
                throw new InvalidOperationException($"Импортёр Flax отклонил '{source}'. Причина выше в журнале.");
        }

        /// <summary>Назначает материалы по именам слотов и сверяет габариты и LOD с ожиданием.</summary>
        private static string FinishModel(Entry entry, Model model)
        {
            var slots = model.MaterialSlots;
            foreach (var slot in slots)
            {
                var path = Path.Combine(Globals.ProjectContentFolder, "Materials", slot.Name + ".flax");
                if (!File.Exists(path))
                    throw new FileNotFoundException($"Модель '{entry.Asset}' ссылается на материал '{slot.Name}', которого нет", path);
                slot.Material = Content.Load<MaterialBase>(path);
            }
            if (entry.LodSizes != null)
            {
                var all = model.LODs;
                for (int i = 0; i < all.Length && i < entry.LodSizes.Length; i++)
                    all[i].ScreenSize = entry.LodSizes[i];
            }
            if (model.Save())
                throw new InvalidOperationException($"Не удалось сохранить '{entry.Asset}' после назначения материалов");
            var size = model.GetBox().Size;
            var lods = model.LODs;
            if (entry.Lods > 0 && lods.Length != entry.Lods)
                throw new InvalidOperationException($"'{entry.Asset}': LOD {lods.Length}, ожидалось {entry.Lods}");
            if (entry.Bounds != null && entry.Bounds.Length == 3)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (Mathf.Abs((float)size[i] - entry.Bounds[i]) > Mathf.Max(0.5f, entry.Bounds[i] * 0.01f))
                        throw new InvalidOperationException($"'{entry.Asset}': габарит {size} см, ожидалось {entry.Bounds[0]} x {entry.Bounds[1]} x {entry.Bounds[2]} см");
                }
            }
            var line = new StringBuilder($"  {entry.Asset}: {size.X:0.0} x {size.Y:0.0} x {size.Z:0.0} см, треугольники");
            foreach (var lod in lods)
            {
                int tris = 0;
                foreach (var mesh in lod.Meshes)
                    tris += mesh.TriangleCount;
                line.Append(' ').Append(tris);
            }
            return line.Append(", материалов ").Append(slots.Length).ToString();
        }
    }
}
