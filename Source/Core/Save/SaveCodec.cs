using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Shashki.Core;

public sealed class SaveFormatException : Exception
{
    public SaveFormatException(string message) : base(message) { }
}

/// <summary>
/// Текстовый формат «ключ=значение» с версией и CRC32. Не использует рефлексию,
/// поэтому одинаково работает в Mono AOT на Android и в .NET на ПК.
/// </summary>
public static class SaveCodec
{
    private const string Magic = "SHASHKI-SAVE";

    public static string Encode(SaveData d)
    {
        var b = new StringBuilder(512);
        void Put(string key, string value) => b.Append(key).Append('=').Append(value).Append('\n');
        string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        string I(long v) => v.ToString(CultureInfo.InvariantCulture);
        var s = d.Settings;
        Put("settings.sensitivity", N(s.Sensitivity));
        Put("settings.scheme", I((int)s.Scheme));
        Put("settings.master", N(s.MasterVolume));
        Put("settings.engine", N(s.EngineVolume));
        Put("settings.effects", N(s.EffectsVolume));
        Put("settings.sound", s.Sound ? "1" : "0");
        Put("settings.vibration", s.Vibration ? "1" : "0");
        Put("settings.quality", I((int)s.Quality));
        Put("settings.camera", I((int)s.Camera));
        Put("settings.autothrottle", s.AutoThrottle ? "1" : "0");
        var r = d.Records;
        Put("records.score", I(r.BestScore));
        Put("records.distance_m", N(r.BestDistanceM));
        Put("records.overtakes", I(r.BestOvertakes));
        Put("records.chain", I(r.BestChain));
        Put("records.top_kmh", N(r.TopSpeedKmh));
        Put("records.runs", I(r.Runs));
        string body = b.ToString();
        return $"{Magic} {SaveData.CurrentVersion}\ncrc={Crc32(body):x8}\n{body}";
    }

    public static SaveData Decode(string text)
    {
        if (string.IsNullOrEmpty(text))
            throw new SaveFormatException("Файл сохранения пуст.");
        text = text.Replace("\r\n", "\n");
        int line1 = text.IndexOf('\n');
        if (line1 < 0 || !text.StartsWith(Magic + " ", StringComparison.Ordinal))
            throw new SaveFormatException("Это не файл сохранения «Шашки по городу»: нет заголовка.");
        if (!int.TryParse(text.AsSpan(Magic.Length + 1, line1 - Magic.Length - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int version))
            throw new SaveFormatException("Не удалось прочитать номер версии сохранения.");
        if (version < 1 || version > SaveData.CurrentVersion)
            throw new SaveFormatException($"Версия сохранения {version} не поддерживается (текущая {SaveData.CurrentVersion}).");
        int line2 = text.IndexOf('\n', line1 + 1);
        if (line2 < 0 || string.CompareOrdinal(text, line1 + 1, "crc=", 0, 4) != 0)
            throw new SaveFormatException("Нет контрольной суммы.");
        string body = text[(line2 + 1)..];
        string expected = text.Substring(line1 + 5, line2 - line1 - 5);
        string actual = Crc32(body).ToString("x8", CultureInfo.InvariantCulture);
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
            throw new SaveFormatException($"Контрольная сумма не совпала: в файле {expected}, посчитано {actual}.");

        var map = new Dictionary<string, string>(32);
        foreach (string line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = line.IndexOf('=');
            if (eq <= 0)
                throw new SaveFormatException($"Строка без «=»: {line}");
            map[line[..eq]] = line[(eq + 1)..];
        }
        if (version == 1)
            MigrateV1(map);
        var data = Read(map);
        data.Sanitize();
        return data;
    }

    /// <summary>v1 хранила чувствительность в процентах и рекорд дистанции в километрах.</summary>
    private static void MigrateV1(Dictionary<string, string> m)
    {
        if (m.Remove("sensitivity_percent", out string p) && Double(p, out double percent))
            m["settings.sensitivity"] = (percent / 100).ToString("R", CultureInfo.InvariantCulture);
        if (m.Remove("best_km", out string km) && Double(km, out double value))
            m["records.distance_m"] = (value * 1000).ToString("R", CultureInfo.InvariantCulture);
        if (m.Remove("best_score", out string score))
            m["records.score"] = score;
        if (m.Remove("sound", out string sound))
            m["settings.sound"] = sound;
    }

    private static SaveData Read(Dictionary<string, string> m)
    {
        var d = new SaveData();
        double F(string k, double fallback) => m.TryGetValue(k, out var v) && Double(v, out double x) ? x : fallback;
        long L(string k, long fallback) => m.TryGetValue(k, out var v) && long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long x) ? x : fallback;
        bool B(string k, bool fallback) => L(k, fallback ? 1 : 0) != 0;
        int Int(string k, int fallback) => (int)Math.Clamp(L(k, fallback), int.MinValue, int.MaxValue);
        var s = d.Settings;
        s.Sensitivity = F("settings.sensitivity", s.Sensitivity);
        s.Scheme = (SteeringScheme)Int("settings.scheme", (int)s.Scheme);
        s.MasterVolume = F("settings.master", s.MasterVolume);
        s.EngineVolume = F("settings.engine", s.EngineVolume);
        s.EffectsVolume = F("settings.effects", s.EffectsVolume);
        s.Sound = B("settings.sound", s.Sound);
        s.Vibration = B("settings.vibration", s.Vibration);
        s.Quality = (GraphicsQualityLevel)Int("settings.quality", (int)s.Quality);
        s.Camera = (CameraMode)Int("settings.camera", (int)s.Camera);
        s.AutoThrottle = B("settings.autothrottle", s.AutoThrottle);
        var r = d.Records;
        r.BestScore = L("records.score", 0);
        r.BestDistanceM = F("records.distance_m", 0);
        r.BestOvertakes = Int("records.overtakes", 0);
        r.BestChain = Int("records.chain", 0);
        r.TopSpeedKmh = F("records.top_kmh", 0);
        r.Runs = Int("records.runs", 0);
        return d;
    }

    private static bool Double(string s, out double v)
        => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    public static uint Crc32(string text)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in Encoding.UTF8.GetBytes(text))
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }
}
