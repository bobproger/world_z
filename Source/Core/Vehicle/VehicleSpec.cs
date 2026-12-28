namespace Shashki.Core;

/// <summary>Точка внешней характеристики двигателя.</summary>
public readonly struct TorquePoint
{
    public readonly double Rpm;
    public readonly double Nm;
    public TorquePoint(double rpm, double nm) { Rpm = rpm; Nm = nm; }
}

/// <summary>
/// Паспорт автомобиля игрока. Массы в кг, размеры в см, момент в Н·м, обороты в об/мин.
/// Конфигурация неизменна во время заезда; текущее состояние хранится в <see cref="Powertrain"/>.
/// </summary>
public sealed class VehicleSpec
{
    public string Id = "vektor-s";
    public string DisplayName = "Вектор С";

    // Габариты и массы
    public double MassKg = 1520;
    public double LengthCm = 450;
    public double WidthCm = 184;
    public double HeightCm = 142;
    public double WheelbaseCm = 270;
    public double TrackCm = 158;
    public double WheelRadiusCm = 32;
    public double WheelWidthCm = 23.5;
    public double WheelMassKg = 21;
    /// <summary>Высота центра масс над дорогой, см.</summary>
    public double CenterOfMassHeightCm = 50;
    /// <summary>Доля массы на передней оси.</summary>
    public double FrontWeightShare = 0.52;

    // Двигатель
    public TorquePoint[] TorqueCurve =
    {
        new(800, 185), new(1500, 290), new(2000, 350), new(3000, 372), new(4000, 375),
        new(5000, 362), new(5800, 332), new(6500, 285), new(7000, 230),
    };
    public double IdleRpm = 850;
    public double LimiterRpm = 6800;
    /// <summary>На сколько должны упасть обороты, чтобы ограничитель вернул подачу топлива.</summary>
    public double LimiterHysteresisRpm = 180;
    /// <summary>Тормозящий момент двигателя при закрытом дросселе на максимальных оборотах, Н·м.</summary>
    public double EngineBrakeNm = 70;
    /// <summary>Момент инерции коленвала, маховика и гидротрансформатора, кг·м²: часть тяги уходит на их раскрутку.</summary>
    public double EngineInertia = 0.19;

    // Трансмиссия
    public double[] GearRatios = { 3.72, 2.19, 1.52, 1.16, 0.93, 0.76 };
    public double FinalDrive = 3.55;
    public double DrivelineEfficiency = 0.90;
    public double ShiftSeconds = 0.22;
    /// <summary>Минимальная пауза между переключениями: вместе с разнесёнными порогами образует гистерезис.</summary>
    public double MinSecondsBetweenShifts = 0.65;
    public double UpshiftRpmLight = 2500, UpshiftRpmFull = 6450;
    public double DownshiftRpmLight = 1250, DownshiftRpmFull = 3300;

    // Сопротивления
    /// <summary>Произведение Cd·A, м².</summary>
    public double DragAreaM2 = 0.62;
    public double RollingResistance = 0.013;

    // Подвеска: собственная частота (Гц) и относительное демпфирование
    public double SuspensionHz = 1.114; // Flax 1.13 зашивает 7 рад/с; множитель массы поднял бы и клиренс (ADR-0004)
    public double DampingRatio = 0.55;
    public double SuspensionTravelUpCm = 8;
    public double SuspensionTravelDownCm = 9;

    // Тормоза и руль
    public double MaxDecelerationG = 1.05;
    public double FrontBrakeShare = 0.70; // доля нагрузки передней оси при 1 g: 0.52 + 50/270·1.05
    public double MaxSteerDeg = 34;
    /// <summary>Предел бокового ускорения, на который рассчитан руль на скорости, g.</summary>
    public double MaxLateralG = 0.72;

    public double SprungMassPerWheelKg(bool front)
        => (MassKg - 4 * WheelMassKg) * (front ? FrontWeightShare : 1 - FrontWeightShare) * 0.5;

    /// <summary>Жёсткость k = (2πf)²·m, Н/м.</summary>
    public double SpringRate(bool front)
    {
        double w = 2 * System.Math.PI * SuspensionHz;
        return w * w * SprungMassPerWheelKg(front);
    }

    /// <summary>Демпфер c = 2ζ√(k·m), Н·с/м.</summary>
    public double DamperRate(bool front)
        => 2 * DampingRatio * System.Math.Sqrt(SpringRate(front) * SprungMassPerWheelKg(front));

    public VehicleSpec Validate()
    {
        Check.Range(MassKg, 600, 4000, "VehicleSpec.MassKg", "кг");
        Check.Range(LengthCm, 300, 700, "VehicleSpec.LengthCm", "см");
        Check.Range(WheelbaseCm, 180, 420, "VehicleSpec.WheelbaseCm", "см");
        Check.Range(WheelRadiusCm, 20, 60, "VehicleSpec.WheelRadiusCm", "см");
        Check.Range(FrontWeightShare, 0.3, 0.7, "VehicleSpec.FrontWeightShare");
        Check.NotEmpty(TorqueCurve, "VehicleSpec.TorqueCurve");
        for (int i = 1; i < TorqueCurve.Length; i++)
            if (TorqueCurve[i].Rpm <= TorqueCurve[i - 1].Rpm)
                throw new ConfigException($"VehicleSpec.TorqueCurve: обороты должны возрастать, точка {i} = {TorqueCurve[i].Rpm}.");
        Check.NotEmpty(GearRatios, "VehicleSpec.GearRatios");
        for (int i = 1; i < GearRatios.Length; i++)
            if (GearRatios[i] >= GearRatios[i - 1])
                throw new ConfigException($"VehicleSpec.GearRatios: передаточные числа должны убывать, передача {i + 1} = {GearRatios[i]}.");
        Check.Range(FinalDrive, 1, 8, "VehicleSpec.FinalDrive");
        Check.Range(EngineInertia, 0, 2, "VehicleSpec.EngineInertia", "кг·м²");
        Check.Range(LimiterRpm, IdleRpm + 1000, 12000, "VehicleSpec.LimiterRpm", "об/мин");
        // Гистерезис: после повышения передачи обороты не должны попадать ниже порога понижения
        for (int g = 0; g < GearRatios.Length - 1; g++)
        {
            double drop = GearRatios[g + 1] / GearRatios[g];
            if (UpshiftRpmLight * drop <= DownshiftRpmLight || UpshiftRpmFull * drop <= DownshiftRpmFull)
                throw new ConfigException($"VehicleSpec: пороги переключения {g + 1}→{g + 2} не дают гистерезиса, коробка будет «охотиться».");
        }
        Check.Range(SuspensionHz, 0.8, 4, "VehicleSpec.SuspensionHz", "Гц");
        Check.Range(DampingRatio, 0.1, 1.5, "VehicleSpec.DampingRatio");
        Check.Range(MaxDecelerationG, 0.3, 2, "VehicleSpec.MaxDecelerationG", "g");
        Check.Range(MaxSteerDeg, 10, 50, "VehicleSpec.MaxSteerDeg", "°");
        return this;
    }

    public double TorqueAt(double rpm)
    {
        var c = TorqueCurve;
        if (rpm <= c[0].Rpm)
            return c[0].Nm * System.Math.Max(0, rpm / c[0].Rpm);
        for (int i = 1; i < c.Length; i++)
        {
            if (rpm <= c[i].Rpm)
            {
                double t = (rpm - c[i - 1].Rpm) / (c[i].Rpm - c[i - 1].Rpm);
                return c[i - 1].Nm + (c[i].Nm - c[i - 1].Nm) * t;
            }
        }
        return c[^1].Nm;
    }
}
