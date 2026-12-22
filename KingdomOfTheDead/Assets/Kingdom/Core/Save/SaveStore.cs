using System;
using System.IO;
using System.Text;

namespace Kotd.Core
{
    /// <summary>
    /// Атомарная запись: временный файл → сброс на диск → замена. Прошлое сохранение остаётся резервной копией.
    /// Первая строка хранит контрольную сумму, поэтому оборванная запись распознаётся и берётся копия.
    /// </summary>
    public sealed class SaveStore
    {
        const string Magic = "KOTD1 ";
        readonly string _path, _backup, _temp;

        public SaveStore(string directory, string name = "save")
        {
            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, name + ".json");
            _backup = Path.Combine(directory, name + ".bak.json");
            _temp = Path.Combine(directory, name + ".tmp");
        }

        public bool Exists => File.Exists(_path) || File.Exists(_backup);
        public string MainPath => _path;
        public string BackupPath => _backup;

        public void Write(string body)
        {
            var bytes = new UTF8Encoding(false).GetBytes(Magic + Checksum(body) + "\n" + body);
            using (var f = new FileStream(_temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                f.Write(bytes, 0, bytes.Length);
                f.Flush(true);
            }
            // Копией становится только целое сохранение: повреждённое не должно вытеснить последнюю хорошую копию.
            if (File.Exists(_path) && TryRead(_path, out _))
            {
                if (File.Exists(_backup)) File.Delete(_backup);
                File.Move(_path, _backup);
            }
            else if (File.Exists(_path)) File.Delete(_path);
            File.Move(_temp, _path);
        }

        /// <summary>Возвращает самое свежее целое сохранение; fromBackup — основной файл был повреждён или пропал.</summary>
        public bool TryLoad(out string body, out bool fromBackup)
        {
            fromBackup = false;
            if (TryRead(_path, out body)) return true;
            fromBackup = true;
            return TryRead(_backup, out body);
        }

        public bool TryLoadBackup(out string body) => TryRead(_backup, out body);

        public void Delete()
        {
            foreach (var p in new[] { _path, _backup, _temp }) if (File.Exists(p)) File.Delete(p);
        }

        static bool TryRead(string path, out string body)
        {
            body = null;
            try
            {
                if (!File.Exists(path)) return false;
                string text = File.ReadAllText(path, Encoding.UTF8);
                int line = text.IndexOf('\n');
                if (line < 0 || !text.StartsWith(Magic, StringComparison.Ordinal)) return false;
                string content = text.Substring(line + 1);
                if (text.Substring(Magic.Length, line - Magic.Length) != Checksum(content)) return false;
                body = content;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static string Checksum(string s) => Rng.Hash(s).ToString("x16") + s.Length.ToString("x");
    }
}
