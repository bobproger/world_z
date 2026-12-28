using System;
using Shashki.Core;

namespace Shashki.Tests;

internal static class Kit
{
    public const double Dt = 1.0 / 60;
    public static RoadSpec Road() => new();

    public static TrafficTypeSpec[] Types() => new[]
    {
        new TrafficTypeSpec { Id = "hatch", LengthCm = 405, WidthCm = 176, MassKg = 1180, Weight = 30, ColorWeights = new[] { 3.0, 2, 1 } },
        new TrafficTypeSpec { Id = "sedan", LengthCm = 462, WidthCm = 182, MassKg = 1420, Weight = 34, ColorWeights = new[] { 3.0, 2, 1 } },
        new TrafficTypeSpec { Id = "suv", LengthCm = 470, WidthCm = 192, MassKg = 1900, Weight = 22, ColorWeights = new[] { 1.0, 1 } },
        new TrafficTypeSpec { Id = "van", LengthCm = 560, WidthCm = 205, MassKg = 2400, Weight = 9, SpeedFactor = 0.92, MinLane = 1, MaxAccel = 130, ColorWeights = new[] { 1.0 } },
        new TrafficTypeSpec { Id = "truck", LengthCm = 780, WidthCm = 240, MassKg = 7500, Weight = 5, SpeedFactor = 0.85, MinLane = 2, MaxAccel = 90, ColorWeights = new[] { 1.0 } },
    };

    public static TrafficConfig Config() => new() { Types = Types() };

    public static PlayerState Player(double s, double x, double kmh) => new()
    {
        S = s, X = x, Speed = Units.KmhToCms(kmh), Length = 450, Width = 184,
    };

    public static TrafficCar Put(TrafficSimulation sim, int lane, double sM, double kmh, double desiredKmh = 0, int type = 1)
        => sim.Spawn(type, 0, lane, sM * 100, Units.KmhToCms(kmh), Units.KmhToCms(desiredKmh > 0 ? desiredKmh : kmh), 1.2)
           ?? throw new InvalidOperationException("Тестовая машина не поместилась.");

    /// <summary>Наименьший зазор между прямоугольниками кузовов по всем парам; отрицательный — пересечение.</summary>
    public static double WorstOverlap(TrafficSimulation sim)
    {
        double worst = double.PositiveInfinity;
        for (int i = 0; i < sim.Capacity; i++)
        {
            var a = sim.Car(i);
            if (!a.Active) continue;
            for (int j = i + 1; j < sim.Capacity; j++)
            {
                var b = sim.Car(j);
                if (!b.Active) continue;
                double gs = Math.Abs(a.S - b.S) - (a.Length + b.Length) * 0.5;
                double gx = Math.Abs(a.X - b.X) - (a.Width + b.Width) * 0.5;
                worst = Math.Min(worst, Math.Max(gs, gx));
            }
        }
        return worst;
    }
}
