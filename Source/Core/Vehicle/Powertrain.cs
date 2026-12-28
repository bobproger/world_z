using System;

namespace Shashki.Core;

/// <summary>
/// Двигатель, сцепление и автоматическая коробка с гистерезисом.
/// Flax 1.13 не позволяет задать кривую момента и передаточные числа WheeledVehicle (см. ADR-0004),
/// поэтому модель считает требуемый момент на колёсах, а мост физики передаёт его в PhysX.
/// </summary>
public sealed class Powertrain
{
    private readonly VehicleSpec _spec;
    private double _shiftTimer;
    private double _sinceShift;
    private bool _limiterCut;

    public Powertrain(VehicleSpec spec)
    {
        _spec = Check.NotNull(spec, "spec").Validate();
        Reset();
    }

    /// <summary>Передача 1..N.</summary>
    public int Gear { get; private set; }
    public double Rpm { get; private set; }
    /// <summary>Нагрузка 0..1 для звука и приборов.</summary>
    public double Load { get; private set; }
    public bool IsShifting => _shiftTimer > 0;
    public bool LimiterActive => _limiterCut;
    /// <summary>Число выполненных переключений; звук и тесты отслеживают изменение счётчика.</summary>
    public int ShiftCount { get; private set; }
    /// <summary>Суммарный тяговый момент на ведущих колёсах, Н·м (0 и больше).</summary>
    public double DriveTorqueNm { get; private set; }
    /// <summary>Суммарный момент торможения двигателем на колёсах, Н·м (0 и больше).</summary>
    public double EngineBrakeTorqueNm { get; private set; }

    public void Reset()
    {
        Gear = 1;
        Rpm = _spec.IdleRpm;
        Load = 0;
        DriveTorqueNm = 0;
        EngineBrakeTorqueNm = 0;
        ShiftCount = 0;
        _shiftTimer = 0;
        _sinceShift = 10;
        _limiterCut = false;
    }

    /// <summary>Ставит передачу, подходящую скорости, без переключений (старт с хода).</summary>
    public void SnapToSpeed(double wheelRadPerSec)
    {
        Gear = 1;
        while (Gear < _spec.GearRatios.Length && WheelRpm(wheelRadPerSec, Gear) > _spec.UpshiftRpmLight * 1.4)
            Gear++;
        Rpm = Math.Max(_spec.IdleRpm, WheelRpm(wheelRadPerSec, Gear));
        _shiftTimer = 0;
        _sinceShift = 10;
    }

    /// <param name="dt">Шаг, с.</param>
    /// <param name="throttle">Газ 0..1.</param>
    /// <param name="wheelRadPerSec">Средняя угловая скорость ведущих колёс, рад/с.</param>
    public void Step(double dt, double throttle, double wheelRadPerSec)
    {
        if (!(dt > 0))
            return;
        throttle = Math.Clamp(double.IsNaN(throttle) ? 0 : throttle, 0, 1);
        wheelRadPerSec = Math.Max(0, wheelRadPerSec);
        _sinceShift += dt;
        if (_shiftTimer > 0)
            _shiftTimer = Math.Max(0, _shiftTimer - dt);

        SelectGear(throttle, wheelRadPerSec);

        double geared = WheelRpm(wheelRadPerSec, Gear);
        // Гидротрансформатор: на малой скорости двигатель проскальзывает и держит обороты трогания
        double launch = _spec.IdleRpm + throttle * 1500;
        double slip = Math.Clamp(1 - geared / (_spec.IdleRpm + 1900), 0, 1);
        double target = Math.Max(_spec.IdleRpm, geared + Math.Max(0, launch - geared) * slip);
        double tau = _shiftTimer > 0 ? 0.07 : 0.045;
        Rpm += (target - Rpm) * (1 - Math.Exp(-dt / tau));

        if (_limiterCut)
            _limiterCut = Rpm > _spec.LimiterRpm - _spec.LimiterHysteresisRpm;
        else
            _limiterCut = Rpm >= _spec.LimiterRpm;

        double ratio = _spec.GearRatios[Gear - 1] * _spec.FinalDrive;
        bool fuel = throttle > 0.01 && _shiftTimer <= 0 && !_limiterCut;
        // Умножение момента гидротрансформатором при трогании
        double converter = 1 + 0.55 * slip;
        // Приведённая к кузову масса вращающихся частей двигателя: Iдв·i²/r²
        double r = _spec.WheelRadiusCm / 100;
        double rotating = _spec.MassKg / (_spec.MassKg + _spec.EngineInertia * ratio * ratio / (r * r));
        DriveTorqueNm = fuel ? _spec.TorqueAt(Rpm) * throttle * ratio * _spec.DrivelineEfficiency * converter * rotating : 0;
        double coast = _shiftTimer > 0 ? 0 : 1 - Math.Min(1, throttle * 8);
        double aboveIdle = Math.Clamp((geared - _spec.IdleRpm) / (_spec.LimiterRpm - _spec.IdleRpm), 0, 1);
        EngineBrakeTorqueNm = coast * _spec.EngineBrakeNm * (0.25 + 0.75 * aboveIdle) * ratio * Math.Min(1, geared / _spec.IdleRpm);

        double loadTarget = _shiftTimer > 0 ? 0.1 : _limiterCut ? 0.35 : throttle;
        Load += (loadTarget - Load) * (1 - Math.Exp(-dt / 0.06));
    }

    private void SelectGear(double throttle, double wheel)
    {
        if (_shiftTimer > 0 || _sinceShift < _spec.MinSecondsBetweenShifts)
            return;
        double rpm = WheelRpm(wheel, Gear);
        double up = Lerp(_spec.UpshiftRpmLight, _spec.UpshiftRpmFull, throttle);
        double down = Lerp(_spec.DownshiftRpmLight, _spec.DownshiftRpmFull, throttle);
        if (rpm > up && Gear < _spec.GearRatios.Length)
            Shift(Gear + 1);
        else if (rpm < down && Gear > 1 && WheelRpm(wheel, Gear - 1) < up * 0.97)
            Shift(Gear - 1);
    }

    private void Shift(int gear)
    {
        Gear = gear;
        ShiftCount++;
        _shiftTimer = _spec.ShiftSeconds;
        _sinceShift = 0;
    }

    private double WheelRpm(double wheelRadPerSec, int gear)
        => Units.RadPerSecondToRpm(wheelRadPerSec * _spec.GearRatios[gear - 1] * _spec.FinalDrive);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
