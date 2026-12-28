namespace Shashki.Core;

/// <summary>Тип машины трафика: размеры и предел динамики. Модель и материалы подбирает слой рендера по Id.</summary>
public sealed class TrafficTypeSpec
{
    public string Id = "";
    public double LengthCm = 450;
    public double WidthCm = 180;
    public double MassKg = 1400;
    public double MaxAccel = 180;      // см/с²
    public double ComfortDecel = 220;  // см/с²
    /// <summary>Множитель желаемой скорости: грузовик медленнее потока.</summary>
    public double SpeedFactor = 1;
    /// <summary>Вес в выборе типа.</summary>
    public double Weight = 1;
    /// <summary>Самая левая разрешённая полоса (0 — любая).</summary>
    public int MinLane;
    /// <summary>Число вариантов окраски и их веса.</summary>
    public double[] ColorWeights = { 1 };
}

/// <summary>Настройки потока. Скорости в км/ч, расстояния в метрах, время в секундах.</summary>
public sealed class TrafficConfig
{
    public int Capacity = 44;
    public TrafficTypeSpec[] Types = System.Array.Empty<TrafficTypeSpec>();

    // Желаемая скорость по полосам, км/ч: слева быстрее
    public double[] LaneSpeedKmh = { 96, 84, 74, 64 };
    public double SpeedSpreadKmh = 9;

    // IDM
    public double TimeHeadwayMin = 0.9, TimeHeadwayMax = 1.6;
    public double MinGapM = 2.2;
    /// <summary>Физический предел экстренного торможения, м/с².</summary>
    public double MaxBrake = 7.5;

    // MOBIL
    public double Politeness = 0.35;
    /// <summary>Минимальный выигрыш в ускорении для перестроения, м/с².</summary>
    public double ChangeThreshold = 0.25;
    /// <summary>Допустимое замедление заднего в целевой полосе, м/с².</summary>
    public double SafeBrake = 2.6;
    public double MinSecondsBetweenChanges = 7;
    /// <summary>Поворотник до начала движения, с.</summary>
    public double SignalSeconds = 1.1;
    public double ChangeSeconds = 3.2;
    /// <summary>Минимальное время до контакта с соседями целевой полосы, с.</summary>
    public double MinTimeToContact = 3.0;

    // Частоты решений: ближние машины думают чаще
    public double DecisionInterval = 0.35;
    public double FarDecisionInterval = 1.2;
    public double FarDistanceM = 260;

    // Спавн
    /// <summary>Ближе этой дистанции впереди машина не появляется: дальше её скрывают дымка и размер в пикселях.</summary>
    public double SpawnAheadM = 560;
    public double SpawnBandM = 140;
    public double DespawnAheadM = 820;
    public double DespawnBehindM = 170;
    /// <summary>Спавн позади для машин быстрее игрока.</summary>
    public double SpawnBehindM = 150;
    public double MinSpawnGapM = 18;
    /// <summary>Плотность, машин на километр дороги (все полосы).</summary>
    public double DensityStart = 15, DensityMax = 34;
    /// <summary>Пробег, на котором плотность проходит 63 % пути к максимуму, км.</summary>
    public double DensityGrowthKm = 7;

    public TrafficConfig Validate(RoadSpec road)
    {
        Check.Range(Capacity, 1, 256, "TrafficConfig.Capacity");
        Check.NotEmpty(Types, "TrafficConfig.Types");
        if (LaneSpeedKmh.Length != road.LaneCount)
            throw new ConfigException($"TrafficConfig.LaneSpeedKmh: задано {LaneSpeedKmh.Length} значений, полос {road.LaneCount}.");
        foreach (var t in Types)
        {
            Check.Range(t.LengthCm, 200, 2000, $"TrafficType[{t.Id}].LengthCm", "см");
            Check.Range(t.WidthCm, 100, road.LaneWidthCm - 40, $"TrafficType[{t.Id}].WidthCm", "см");
            Check.Range(t.MassKg, 200, 40000, $"TrafficType[{t.Id}].MassKg", "кг");
            Check.Range(t.Weight, 0, 1000, $"TrafficType[{t.Id}].Weight");
            Check.NotEmpty(t.ColorWeights, $"TrafficType[{t.Id}].ColorWeights");
        }
        Check.Range(TimeHeadwayMin, 0.3, 4, "TrafficConfig.TimeHeadwayMin", "с");
        Check.Range(TimeHeadwayMax, TimeHeadwayMin, 5, "TrafficConfig.TimeHeadwayMax", "с");
        Check.Range(MaxBrake, 3, 12, "TrafficConfig.MaxBrake", "м/с²");
        Check.Range(SpawnAheadM, 100, 5000, "TrafficConfig.SpawnAheadM", "м");
        Check.Range(DespawnAheadM, SpawnAheadM + SpawnBandM, 10000, "TrafficConfig.DespawnAheadM", "м");
        Check.Range(DespawnBehindM, 50, 2000, "TrafficConfig.DespawnBehindM", "м");
        Check.Range(DensityStart, 0, 80, "TrafficConfig.DensityStart", "маш/км");
        Check.Range(DensityMax, DensityStart, 80, "TrafficConfig.DensityMax", "маш/км");
        return this;
    }
}

public enum TrafficState : byte
{
    /// <summary>Слот свободен.</summary>
    Free,
    /// <summary>Едет по полосе.</summary>
    Cruise,
    /// <summary>Включил поворотник и ждёт.</summary>
    Signal,
    /// <summary>Перестраивается.</summary>
    Change,
    /// <summary>Столкнулась: движением управляет физика.</summary>
    Crashed,
}

/// <summary>Идентификатор конкретного появления машины: слот пула плюс поколение.</summary>
public readonly struct TrafficId : System.IEquatable<TrafficId>
{
    public readonly int Slot;
    public readonly int Generation;
    public TrafficId(int slot, int generation) { Slot = slot; Generation = generation; }
    public bool Equals(TrafficId o) => Slot == o.Slot && Generation == o.Generation;
    public override bool Equals(object obj) => obj is TrafficId o && Equals(o);
    public override int GetHashCode() => unchecked(Slot * 397 ^ Generation);
    public override string ToString() => $"#{Slot}:{Generation}";
}

/// <summary>Состояние одной машины. Продольная координата S — центр кузова на оси дороги, см от старта заезда.</summary>
public sealed class TrafficCar
{
    public int Slot;
    public int Generation;
    public TrafficState State;
    public int TypeIndex;
    public int ColorIndex;

    public double S;
    public double X;
    public double Speed;       // см/с
    public double Accel;       // см/с²
    public double LateralSpeed;
    public double DesiredSpeed;
    public double Headway;
    public double Length, Width, MassKg, MaxAccel, ComfortDecel;

    public int Lane;
    public int TargetLane;
    public double ChangeTime;
    public double ChangeFromX;
    public double SinceChange;
    public double NextDecision;

    /// <summary>-1 левый, 1 правый, 0 выключен, 2 аварийная сигнализация.</summary>
    public int Signal;
    public bool BrakeLight;

    // Учёт обгона игроком
    public bool WasAhead;
    public bool Scored;
    public bool Touched;
    public double MinSideGap;

    public TrafficId Id => new(Slot, Generation);
    public bool Active => State != TrafficState.Free;
    public double Front => S + Length * 0.5;
    public double Rear => S - Length * 0.5;
}

/// <summary>Положение игрока в координатах дороги.</summary>
public struct PlayerState
{
    public double S;
    public double X;
    public double Speed;        // вдоль дороги, см/с
    public double LateralSpeed;
    public double Length;
    public double Width;
    public double Front => S + Length * 0.5;
    public double Rear => S - Length * 0.5;
}

/// <summary>Запросы к потоку для остальных систем.</summary>
public interface ITrafficQuery
{
    int ActiveCount { get; }
    int Capacity { get; }
    TrafficCar Car(int slot);
    /// <summary>Ближайшая машина впереди точки s в полосе; null, если полоса свободна.</summary>
    TrafficCar Leader(int lane, double s);
    /// <summary>Ближайшая машина позади точки s в полосе; null, если полоса свободна.</summary>
    TrafficCar Follower(int lane, double s);
}
