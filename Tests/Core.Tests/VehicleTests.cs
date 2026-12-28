using System;
using System.Collections.Generic;
using Shashki.Core;
using Xunit;

namespace Shashki.Tests;

public class VehicleTests
{
    [Fact]
    public void Units_100KmhIs2777_78Cms() => Assert.Equal(2777.78, Units.KmhToCms(100), 2);

    [Fact]
    public void ReferenceDimensions()
    {
        var car = new VehicleSpec().Validate();
        var road = new RoadSpec().Validate();
        Assert.Equal(450, car.LengthCm);
        Assert.Equal(350, road.LaneWidthCm);
        Assert.Equal(new double[] { -525, -175, 175, 525 },
            new[] { road.LaneCenterX(0), road.LaneCenterX(1), road.LaneCenterX(2), road.LaneCenterX(3) });
        for (int l = 0; l < 4; l++) Assert.Equal(l, road.LaneAt(road.LaneCenterX(l)));
        Assert.Equal(0, road.LaneAt(-99999));
        Assert.Equal(3, road.LaneAt(99999));
    }

    [Fact]
    public void SuspensionFormula_MatchesReference()
    {
        var car = new VehicleSpec();
        double m = car.SprungMassPerWheelKg(true);
        double k = Math.Pow(2 * Math.PI * car.SuspensionHz, 2) * m;
        Assert.Equal(k, car.SpringRate(true), 6);
        Assert.Equal(2 * car.DampingRatio * Math.Sqrt(k * m), car.DamperRate(true), 6);
        Assert.InRange(k, 15000, 60000); // Н/м, легковой автомобиль
    }

    /// <summary>Одномерная модель: момент → сила → скорость, с сопротивлением воздуха и качения.</summary>
    private static double Advance(VehicleSpec s, Powertrain p, double v, double throttle, double dt)
    {
        double r = s.WheelRadiusCm / 100;
        p.Step(dt, throttle, v / r);
        double drive = Math.Min(p.DriveTorqueNm / r, s.MassKg * 9.81 * 0.95);
        double drag = 0.5 * 1.2 * s.DragAreaM2 * v * v + s.RollingResistance * s.MassKg * 9.81 * Math.Min(1, v);
        return Math.Max(0, v + (drive - drag - p.EngineBrakeTorqueNm / r) / s.MassKg * dt);
    }

    [Fact]
    public void Acceleration_IsPlausibleForSportSedan()
    {
        var spec = new VehicleSpec();
        var p = new Powertrain(spec);
        double v = 0, t = 0, t100 = 0;
        for (; t < 60; t += Kit.Dt)
        {
            v = Advance(spec, p, v, 1, Kit.Dt);
            if (t100 == 0 && v >= 100 / 3.6) t100 = t;
        }
        Assert.InRange(t100, 4.7, 8.0);
        Assert.InRange(v * 3.6, 210, 275);
        Assert.InRange(p.Rpm, 3000, spec.LimiterRpm + 50);
    }

    [Theory]
    [InlineData(0.15)]
    [InlineData(0.35)]
    [InlineData(0.6)]
    [InlineData(1.0)]
    public void Gearbox_NeverHunts(double throttle)
    {
        var spec = new VehicleSpec();
        var p = new Powertrain(spec);
        double v = 0;
        var gears = new List<int>();
        for (int i = 0; i < 60 * 90; i++)
        {
            v = Advance(spec, p, v, throttle, Kit.Dt);
            if (gears.Count == 0 || gears[^1] != p.Gear) gears.Add(p.Gear);
        }
        for (int i = 1; i < gears.Count; i++)
            Assert.True(gears[i] > gears[i - 1], $"Понижение при постоянном газе: {string.Join(",", gears)}");
    }

    [Fact]
    public void Gearbox_MinimumTimeBetweenShifts()
    {
        var spec = new VehicleSpec();
        var p = new Powertrain(spec);
        double last = -10, t = 0;
        int count = 0;
        var rng = new DeterministicRandom(4);
        for (int i = 0; i < 60 * 120; i++, t += Kit.Dt)
        {
            // Худший случай: скорость колёс и газ скачут каждый кадр
            p.Step(Kit.Dt, rng.NextDouble(), rng.Range(0, 220));
            if (p.ShiftCount == count) continue;
            count = p.ShiftCount;
            Assert.True(t - last >= spec.MinSecondsBetweenShifts - 0.02, $"Интервал {t - last:F3} с");
            last = t;
        }
        Assert.True(count > 10);
    }

    [Fact]
    public void Limiter_CutsFuelWithHysteresis()
    {
        var spec = new VehicleSpec { GearRatios = new[] { 3.72 } };
        var p = new Powertrain(spec);
        double v = 0;
        double max = 0;
        int toggles = 0;
        bool cut = false;
        for (int i = 0; i < 60 * 30; i++)
        {
            v = Advance(spec, p, v, 1, Kit.Dt);
            max = Math.Max(max, p.Rpm);
            if (p.LimiterActive != cut) { cut = p.LimiterActive; toggles++; }
        }
        Assert.InRange(max, spec.LimiterRpm - 50, spec.LimiterRpm + 150);
        Assert.InRange(toggles, 2, 400);
    }

    [Fact]
    public void InvalidGearboxThresholds_AreRejected()
    {
        var spec = new VehicleSpec { DownshiftRpmFull = 5000 };
        Assert.Contains("гистерезис", Assert.Throws<ConfigException>(() => new Powertrain(spec)).Message);
    }

    [Fact]
    public void Steering_AngleShrinksWithSpeedAndSelfCenters()
    {
        var s = new SteeringModel(new VehicleSpec());
        double previous = double.PositiveInfinity;
        foreach (double kmh in new[] { 0.0, 20, 40, 80, 120, 200 })
        {
            double a = s.MaxAngleDeg(Units.KmhToCms(kmh));
            Assert.True(a <= previous && a > 0.5, $"{kmh} км/ч: {a}");
            previous = a;
        }
        double angle = 0;
        for (int i = 0; i < 60; i++) angle = s.Step(Kit.Dt, 1, Units.KmhToCms(100), 0, 0);
        Assert.True(angle > 0);
        for (int i = 0; i < 60; i++) angle = s.Step(Kit.Dt, 0, Units.KmhToCms(100), 0, 0);
        Assert.Equal(0, angle, 3);
        // Без ввода машину с отклонённым курсом возвращает к оси дороги
        Assert.True(s.Step(Kit.Dt, 0, Units.KmhToCms(100), 0.1, 0) < 0);
        Assert.True(double.IsFinite(s.Step(Kit.Dt, double.NaN, 0, 0, 0)));
    }

    [Fact]
    public void LaneChange_KinematicModel_IsQuickAndSettles()
    {
        // Велосипедная модель: удержание руля 0.45 с на 120 км/ч, затем отпускание
        var spec = new VehicleSpec();
        var steer = new SteeringModel(spec);
        double v = 120 / 3.6, x = 0, yaw = 0, rate = 0, peak = 0;
        for (int i = 0; i < 60 * 4; i++)
        {
            double angle = steer.Step(Kit.Dt, i < 27 ? 1 : 0, v * 100, yaw, rate) * Math.PI / 180;
            double wanted = v * Math.Tan(angle) / (2.7 * (1 + v * v / 900));
            rate += (wanted - rate) * (1 - Math.Exp(-Kit.Dt / 0.08));
            yaw += rate * Kit.Dt;
            x += v * Math.Sin(yaw) * Kit.Dt;
            peak = Math.Max(peak, Math.Abs(yaw));
        }
        Assert.InRange(x, 1.0, 6.5);
        Assert.True(Math.Abs(yaw) < 0.01, $"Курс не вернулся: {yaw}");
        Assert.True(peak < 0.35, $"Пик курса {peak}");
    }
}
