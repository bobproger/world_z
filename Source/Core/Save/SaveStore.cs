using System;
using System.IO;
using System.Text;

namespace Shashki.Core;

/// <summary>Минимум файловых операций. Подменяется в тестах, чтобы оборвать запись в любой точке.</summary>
public interface ISaveFiles
{
    bool Exists(string path);
    string ReadAll(string path);
    /// <summary>Пишет файл и сбрасывает его на носитель.</summary>
    void WriteDurable(string path, string text);
    /// <summary>Атомарная замена в пределах каталога.</summary>
    void Replace(string from, string to);
    void Copy(string from, string to);
}

public sealed class DiskSaveFiles : ISaveFiles
{
    public bool Exists(string path) => File.Exists(path);
    public string ReadAll(string path) => File.ReadAllText(path, Encoding.UTF8);

    public void WriteDurable(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        using var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        f.Write(bytes, 0, bytes.Length);
        f.Flush(true);
    }

    public void Replace(string from, string to) => File.Move(from, to, overwrite: true);
    public void Copy(string from, string to) => File.Copy(from, to, overwrite: true);
}

public enum LoadOutcome { Fresh, Loaded, RestoredFromBackup, ResetToDefaults }

/// <summary>
/// Атомарная запись: временный файл → fsync → резервная копия прежнего → переименование.
/// Обрыв на любом шаге оставляет целым либо основной файл, либо резервный.
/// </summary>
public sealed class SaveStore
{
    private readonly ISaveFiles _files;
    private readonly string _path;
    private readonly Action<string> _log;

    public SaveStore(ISaveFiles files, string path, Action<string> log)
    {
        _files = Check.NotNull(files, "files");
        _path = Check.NotNull(path, "path");
        _log = log ?? (_ => { });
    }

    public string BackupPath => _path + ".bak";
    public string TempPath => _path + ".tmp";
    /// <summary>Сюда откладывается нечитаемый файл: данные игрока не уничтожаются молча.</summary>
    public string BadPath => _path + ".bad";

    public SaveData Load(out LoadOutcome outcome)
    {
        bool had = _files.Exists(_path);
        if (had && TryRead(_path, out var data))
        {
            outcome = LoadOutcome.Loaded;
            return data;
        }
        if (had)
        {
            try { _files.Copy(_path, BadPath); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { _log($"Не удалось отложить повреждённое сохранение: {e.Message}"); }
        }
        if (_files.Exists(BackupPath) && TryRead(BackupPath, out data))
        {
            _log("Основной файл сохранения недоступен, восстановлена резервная копия.");
            outcome = LoadOutcome.RestoredFromBackup;
            return data;
        }
        outcome = had ? LoadOutcome.ResetToDefaults : LoadOutcome.Fresh;
        if (had)
            _log("Сохранение и резервная копия повреждены, использованы значения по умолчанию.");
        return new SaveData();
    }

    public void Save(SaveData data)
    {
        data.Sanitize();
        _files.WriteDurable(TempPath, SaveCodec.Encode(data));
        // Повреждённый основной файл не должен затереть исправную резервную копию
        if (_files.Exists(_path) && TryRead(_path, out _))
            _files.Copy(_path, BackupPath);
        _files.Replace(TempPath, _path);
    }

    private bool TryRead(string path, out SaveData data)
    {
        try
        {
            data = SaveCodec.Decode(_files.ReadAll(path));
            return true;
        }
        catch (Exception e) when (e is SaveFormatException or IOException or UnauthorizedAccessException)
        {
            _log($"Сохранение «{path}» не прочитано: {e.Message}");
            data = null;
            return false;
        }
    }
}
