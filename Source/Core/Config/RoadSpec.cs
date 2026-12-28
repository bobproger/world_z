namespace Shashki.Core;

/// <summary>Геометрия магистрали. Полосы нумеруются слева направо: 0 — крайняя левая (быстрая), 3 — крайняя правая.</summary>
public sealed class RoadSpec
{
    public int LaneCount = 4;
    /// <summary>Ширина полосы, см.</summary>
    public double LaneWidthCm = 350;
    /// <summary>Длина модульного сегмента, см.</summary>
    public double SegmentLengthCm = 15000;
    /// <summary>Левая полоса безопасности у разделителя, см.</summary>
    public double LeftShoulderCm = 100;
    /// <summary>Правая обочина, см.</summary>
    public double RightShoulderCm = 250;

    public double CarriagewayWidthCm => LaneCount * LaneWidthCm;
    public double LeftBarrierX => -CarriagewayWidthCm * 0.5 - LeftShoulderCm;
    public double RightBarrierX => CarriagewayWidthCm * 0.5 + RightShoulderCm;

    public double LaneCenterX(int lane) => (lane - (LaneCount - 1) * 0.5) * LaneWidthCm;

    /// <summary>Номер полосы по поперечной координате, с ограничением краями дороги.</summary>
    public int LaneAt(double x)
    {
        int lane = (int)System.Math.Floor((x + CarriagewayWidthCm * 0.5) / LaneWidthCm);
        return lane < 0 ? 0 : lane >= LaneCount ? LaneCount - 1 : lane;
    }

    public RoadSpec Validate()
    {
        Check.Range(LaneCount, 2, 8, "RoadSpec.LaneCount");
        Check.Range(LaneWidthCm, 250, 450, "RoadSpec.LaneWidthCm", "см");
        Check.Range(SegmentLengthCm, 2000, 50000, "RoadSpec.SegmentLengthCm", "см");
        Check.Range(LeftShoulderCm, 0, 1000, "RoadSpec.LeftShoulderCm", "см");
        Check.Range(RightShoulderCm, 0, 1000, "RoadSpec.RightShoulderCm", "см");
        return this;
    }
}
