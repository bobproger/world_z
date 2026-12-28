using System;

namespace Shashki.Core;

/// <summary>Сглаживание, результат которого не зависит от частоты кадров.</summary>
public static class Smooth
{
    /// <summary>Коэффициент 1 − exp(−dt/τ).</summary>
    public static double Factor(double dt, double tau) => tau <= 0 ? 1 : dt <= 0 ? 0 : 1 - Math.Exp(-dt / tau);

    public static double Exp(double current, double target, double dt, double tau)
        => current + (target - current) * Factor(dt, tau);

    /// <summary>Критически демпфированная пружина (точное решение), устойчива при любом dt.</summary>
    public static double Spring(double current, double target, ref double velocity, double dt, double omega)
    {
        if (dt <= 0)
            return current;
        double x = current - target;
        double e = Math.Exp(-omega * dt);
        double temp = (velocity + omega * x) * dt;
        velocity = (velocity - omega * temp) * e;
        return target + (x + temp) * e;
    }
}

public enum CameraMode { Chase = 0, Hood = 1, Cabin = 2 }

public sealed class CameraConfig
{
    public double ChaseDistanceCm = 560;
    public double ChaseHeightCm = 205;
    public double LookAheadCm = 900;
    public double LookHeightCm = 85;
    public double FovBase = 58;
    /// <summary>Предел расширения угла обзора: ощущение скорости не подменяет скорость.</summary>
    public double FovGain = 11;
    public double FovFullSpeedKmh = 220;
    public double LateralTau = 0.16;
    public double HeightTau = 0.28;
    public double FovTau = 0.45;

    public CameraConfig Validate()
    {
        Check.Range(ChaseDistanceCm, 250, 2000, "CameraConfig.ChaseDistanceCm", "см");
        Check.Range(FovBase, 30, 100, "CameraConfig.FovBase", "°");
        Check.Range(FovGain, 0, 25, "CameraConfig.FovGain", "°");
        return this;
    }
}

/// <summary>Состояние камеры преследования в локальных координатах дороги. Без шага симуляции не дрейфует.</summary>
public sealed class ChaseCamera
{
    private readonly CameraConfig _cfg;
    private double _xVelocity;
    private bool _ready;

    public ChaseCamera(CameraConfig cfg) => _cfg = Check.NotNull(cfg, "cfg").Validate();

    public double X { get; private set; }
    public double Y { get; private set; }
    public double Z { get; private set; }
    public double LookX { get; private set; }
    public double LookY { get; private set; }
    public double LookZ { get; private set; }
    public double Fov { get; private set; }
    private double _pull;

    public void Snap() => _ready = false;

    /// <param name="accelG">Продольное ускорение, g: камера чуть отстаёт при разгоне и догоняет при торможении.</param>
    public void Step(double dt, double carX, double carY, double carZ, double headingRad, double speedCms, double accelG)
    {
        double fovTarget = _cfg.FovBase + _cfg.FovGain * Math.Clamp(Units.CmsToKmh(speedCms) / _cfg.FovFullSpeedKmh, 0, 1);
        double pullTarget = Math.Clamp(accelG, -1, 0.8) * 55;
        // Камера смотрит вдоль дороги, а не вдоль кузова: змейка не раскачивает горизонт
        double targetX = carX * 0.94 - Math.Sin(headingRad) * _cfg.ChaseDistanceCm * 0.35;
        if (!_ready)
        {
            _ready = true;
            X = targetX;
            Y = carY + _cfg.ChaseHeightCm;
            Fov = fovTarget;
            LookX = carX;
            _pull = 0;
            _xVelocity = 0;
        }
        else if (dt > 0)
        {
            X = Smooth.Spring(X, targetX, ref _xVelocity, dt, 1 / _cfg.LateralTau);
            Y = Smooth.Exp(Y, carY + _cfg.ChaseHeightCm, dt, _cfg.HeightTau);
            Fov = Smooth.Exp(Fov, fovTarget, dt, _cfg.FovTau);
            _pull = Smooth.Exp(_pull, pullTarget, dt, 0.35);
            LookX = Smooth.Exp(LookX, carX + Math.Sin(headingRad) * _cfg.LookAheadCm * 0.5, dt, 0.12);
        }
        Z = carZ - _cfg.ChaseDistanceCm - _pull;
        LookY = Y - _cfg.ChaseHeightCm + _cfg.LookHeightCm;
        LookZ = carZ + _cfg.LookAheadCm;
    }

    /// <summary>Сдвиг начала координат: продольная позиция пересчитывается каждый шаг, поэтому достаточно Z.</summary>
    public void ShiftOrigin(double dz)
    {
        Z += dz;
        LookZ += dz;
    }
}
