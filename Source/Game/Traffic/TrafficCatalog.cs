using FlaxEngine;
using Shashki.Core;

namespace Shashki.Traffic
{
    /// <summary>Внешность типа машины: имена моделей и места колёс в сантиметрах. Числа совпадают с ArtSource/build/cars.json.</summary>
    public sealed class TrafficLook
    {
        public string Name;
        public float AxleFront, AxleRear, Track, WheelRadius;
    }

    /// <summary>Типы машин потока и палитра краски. Порядок типов общий для симуляции, физики и рендера.</summary>
    public static class TrafficCatalog
    {
        /// <summary>Внешность по номеру типа.</summary>
        public static readonly TrafficLook[] Looks =
        {
            new() { Name = "hatch", AxleFront = 126, AxleRear = -128, Track = 152, WheelRadius = 30.5f },
            new() { Name = "sedan", AxleFront = 141, AxleRear = -131, Track = 156, WheelRadius = 31.5f },
            new() { Name = "cross", AxleFront = 136, AxleRear = -131, Track = 160, WheelRadius = 35.5f },
            new() { Name = "van", AxleFront = 182, AxleRear = -148, Track = 172, WheelRadius = 34.0f },
        };

        /// <summary>Краска: линейный цвет и отделка (пыль, металлик, шероховатость лака, блик).</summary>
        public static readonly (Color Color, Float4 Finish)[] Paints =
        {
            (new Color(0.72f, 0.73f, 0.73f), new Float4(0.22f, 0.0f, 0.14f, 0.7f)),    // белый
            (new Color(0.36f, 0.38f, 0.40f), new Float4(0.18f, 0.9f, 0.13f, 0.8f)),    // серебристый
            (new Color(0.085f, 0.092f, 0.10f), new Float4(0.20f, 0.7f, 0.12f, 0.8f)),  // графит
            (new Color(0.010f, 0.011f, 0.013f), new Float4(0.24f, 0.2f, 0.10f, 0.8f)), // чёрный
            (new Color(0.018f, 0.055f, 0.17f), new Float4(0.18f, 0.7f, 0.12f, 0.8f)),  // синий
            (new Color(0.30f, 0.018f, 0.016f), new Float4(0.18f, 0.5f, 0.12f, 0.8f)),  // красный
            (new Color(0.025f, 0.075f, 0.050f), new Float4(0.20f, 0.6f, 0.13f, 0.8f)), // тёмно-зелёный
            (new Color(0.27f, 0.21f, 0.14f), new Float4(0.20f, 0.8f, 0.14f, 0.8f)),    // песочный
            (new Color(0.62f, 0.33f, 0.010f), new Float4(0.16f, 0.0f, 0.13f, 0.7f)),   // жёлтый
        };

        /// <summary>Настройки потока для дороги.</summary>
        public static TrafficConfig Config(RoadSpec road)
        {
            var cars = new double[] { 26, 20, 16, 15, 7, 6, 3, 4, 3 };
            var vans = new double[] { 70, 10, 6, 2, 6, 2, 0, 2, 2 };
            return new TrafficConfig
            {
                Capacity = 52, DensityStart = 32, DensityMax = 56, DensityGrowthKm = 6,
                Types = new[]
                {
                    new TrafficTypeSpec { Id = "hatch", LengthCm = 404, WidthCm = 177, MassKg = 1130, MaxAccel = 190, ComfortDecel = 230, Weight = 1.0, ColorWeights = cars },
                    new TrafficTypeSpec { Id = "sedan", LengthCm = 460, WidthCm = 181, MassKg = 1390, MaxAccel = 200, ComfortDecel = 230, Weight = 1.3, ColorWeights = cars },
                    new TrafficTypeSpec { Id = "cross", LengthCm = 442, WidthCm = 186, MassKg = 1640, MaxAccel = 190, ComfortDecel = 220, Weight = 1.0, ColorWeights = cars },
                    new TrafficTypeSpec { Id = "van", LengthCm = 555, WidthCm = 202, MassKg = 2650, MaxAccel = 130, ComfortDecel = 200, Weight = 0.5, SpeedFactor = 0.92, MinLane = 1, ColorWeights = vans },
                },
            }.Validate(road);
        }
    }
}
