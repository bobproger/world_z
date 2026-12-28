using System;

namespace Shashki.Core;

public enum GraphicsQualityLevel { Low = 0, Medium = 1, High = 2 }

/// <summary>Настройки игрока. Личных данных нет.</summary>
public sealed class GameSettings
{
    public double Sensitivity = 1.0;
    public SteeringScheme Scheme = SteeringScheme.Slider;
    public double MasterVolume = 0.9;
    public double EngineVolume = 0.85;
    public double EffectsVolume = 0.9;
    public bool Sound = true;
    public bool Vibration = true;
    public GraphicsQualityLevel Quality = GraphicsQualityLevel.Medium;
    public CameraMode Camera = CameraMode.Chase;
    /// <summary>Автоматический газ: на телефоне освобождает палец.</summary>
    public bool AutoThrottle;

    /// <summary>Возвращает в допустимые границы значения из файла.</summary>
    public void Sanitize()
    {
        Sensitivity = Clean(Sensitivity, 0.5, 1.6, 1.0);
        MasterVolume = Clean(MasterVolume, 0, 1, 0.9);
        EngineVolume = Clean(EngineVolume, 0, 1, 0.85);
        EffectsVolume = Clean(EffectsVolume, 0, 1, 0.9);
        if (!Enum.IsDefined(Scheme)) Scheme = SteeringScheme.Slider;
        if (!Enum.IsDefined(Quality)) Quality = GraphicsQualityLevel.Medium;
        if (!Enum.IsDefined(Camera)) Camera = CameraMode.Chase;
    }

    private static double Clean(double v, double lo, double hi, double fallback)
        => double.IsFinite(v) ? Math.Clamp(v, lo, hi) : fallback;
}

public sealed class GameRecords
{
    public long BestScore;
    public double BestDistanceM;
    public int BestOvertakes;
    public int BestChain;
    public double TopSpeedKmh;
    public int Runs;

    public void Sanitize()
    {
        BestScore = Math.Max(0, BestScore);
        BestDistanceM = double.IsFinite(BestDistanceM) ? Math.Max(0, BestDistanceM) : 0;
        TopSpeedKmh = double.IsFinite(TopSpeedKmh) ? Math.Clamp(TopSpeedKmh, 0, 1000) : 0;
        BestOvertakes = Math.Max(0, BestOvertakes);
        BestChain = Math.Max(0, BestChain);
        Runs = Math.Max(0, Runs);
    }

    /// <summary>Учитывает заезд. Рекорды меняются только от валидного результата. Возвращает true при новом рекорде очков.</summary>
    public bool Apply(ScoreSystem run)
    {
        Runs++;
        if (!run.IsValidForRecord)
            return false;
        BestDistanceM = Math.Max(BestDistanceM, run.DistanceCm / 100);
        BestOvertakes = Math.Max(BestOvertakes, run.Overtakes);
        BestChain = Math.Max(BestChain, run.BestChain);
        TopSpeedKmh = Math.Max(TopSpeedKmh, Units.CmsToKmh(run.TopSpeedCms));
        if (run.Total <= BestScore)
            return false;
        BestScore = run.Total;
        return true;
    }
}

public sealed class SaveData
{
    /// <summary>Версия формата. v1: очки и чувствительность в процентах; v2: текущая.</summary>
    public const int CurrentVersion = 2;
    public GameSettings Settings = new();
    public GameRecords Records = new();

    public void Sanitize()
    {
        Settings.Sanitize();
        Records.Sanitize();
    }
}
