namespace Shashki.Core;

public sealed class ScoreConfig
{
    public int OvertakePoints = 100;
    /// <summary>Очки за каждые 100 м пробега.</summary>
    public double PointsPer100M = 10;
    /// <summary>Просвет борт в борт, который ещё считается обгоном, см. Дальше — просто проезд через полосу.</summary>
    public double MaxSideGapCm = 560;
    /// <summary>Впритирку: просвет меньше этого значения, см.</summary>
    public double CloseGapCm = 75;
    public int ClosePoints = 60;
    /// <summary>«Шашка»: обгон с другой стороны, чем предыдущий.</summary>
    public int WeavePoints = 40;
    /// <summary>Скорость, ниже которой обгон не засчитывается, км/ч.</summary>
    public double MinSpeedKmh = 40;
    /// <summary>Серия гаснет, если за это время не было обгона, с симуляции.</summary>
    public double ChainSeconds = 9;
    /// <summary>Обгонов на каждую ступень множителя.</summary>
    public int OvertakesPerStep = 4;
    public int MaxMultiplier = 5;
    /// <summary>Минимальный пробег для записи рекорда, м.</summary>
    public double MinRecordDistanceM = 300;

    public ScoreConfig Validate()
    {
        Check.Range(OvertakePoints, 1, 100000, "ScoreConfig.OvertakePoints");
        Check.Range(MaxSideGapCm, 50, 2000, "ScoreConfig.MaxSideGapCm", "см");
        Check.Range(CloseGapCm, 0, MaxSideGapCm, "ScoreConfig.CloseGapCm", "см");
        Check.Range(ChainSeconds, 0.5, 120, "ScoreConfig.ChainSeconds", "с");
        Check.Range(OvertakesPerStep, 1, 100, "ScoreConfig.OvertakesPerStep");
        Check.Range(MaxMultiplier, 1, 50, "ScoreConfig.MaxMultiplier");
        return this;
    }
}

/// <summary>Засчитанный обгон для HUD и звука.</summary>
public readonly struct OvertakeEvent
{
    public readonly TrafficId Car;
    public readonly int Points;
    public readonly int Multiplier;
    public readonly bool Close;
    public readonly bool Weave;
    /// <summary>-1 — обогнали слева от машины, 1 — справа.</summary>
    public readonly int Side;
    public readonly double SideGapCm;

    public OvertakeEvent(TrafficId car, int points, int multiplier, bool close, bool weave, int side, double gap)
    {
        Car = car; Points = points; Multiplier = multiplier; Close = close; Weave = weave; Side = side; SideGapCm = gap;
    }
}
