using System;

namespace Shashki.Core;

/// <summary>
/// Перевод руления игрока в угол колёс. На скорости предельный угол ограничен боковым ускорением,
/// поэтому один и тот же жест даёт предсказуемое перестроение и на 60, и на 200 км/ч.
/// </summary>
public sealed class SteeringModel
{
    private readonly VehicleSpec _spec;
    private double _filtered;

    /// <summary>Чувствительность из настроек, 0.5..1.6.</summary>
    public double Sensitivity = 1.0;
    /// <summary>Сила помощи в удержании курса, 0..1.</summary>
    public double Assist = 1.0;

    public SteeringModel(VehicleSpec spec) => _spec = Check.NotNull(spec, "spec");

    /// <summary>Отфильтрованный ввод -1..1 (для руля в салоне).</summary>
    public double Filtered => _filtered;

    public void Reset() => _filtered = 0;

    /// <summary>Максимальный угол колёс при данной скорости, градусы.</summary>
    public double MaxAngleDeg(double speedCms)
    {
        double v = Math.Max(1.0, Math.Abs(speedCms) / Units.CmPerMeter);
        double wheelbase = _spec.WheelbaseCm / Units.CmPerMeter;
        double lateral = _spec.MaxLateralG * 9.81;
        double kinematic = Math.Atan(wheelbase * lateral / (v * v));
        // Запас на увод шин: без него на высокой скорости руль кажется ватным
        double slip = 1.6 * Math.PI / 180 * Math.Min(1, v / 25);
        double angle = (kinematic + slip) * 180 / Math.PI;
        return Math.Min(_spec.MaxSteerDeg, angle);
    }

    /// <param name="input">Руление игрока -1..1, вправо положительно.</param>
    /// <param name="speedCms">Скорость вперёд, см/с.</param>
    /// <param name="headingRad">Курс относительно оси дороги, рад; вправо положительно.</param>
    /// <param name="yawRate">Угловая скорость рыскания, рад/с; вправо положительно.</param>
    /// <returns>Угол передних колёс, градусы.</returns>
    public double Step(double dt, double input, double speedCms, double headingRad, double yawRate)
    {
        input = Math.Clamp(double.IsNaN(input) ? 0 : input, -1, 1);
        double shaped = Math.Sign(input) * Math.Pow(Math.Abs(input), 1.25) * Sensitivity;
        shaped = Math.Clamp(shaped, -1, 1);
        // Возврат руля быстрее нажатия: отпускание должно останавливать перестроение
        double tau = Math.Abs(shaped) < Math.Abs(_filtered) ? 0.055 : 0.085;
        _filtered += (shaped - _filtered) * (1 - Math.Exp(-dt / tau));
        if (Math.Abs(_filtered) < 1e-4 && shaped == 0)
            _filtered = 0;

        double max = MaxAngleDeg(speedCms);
        double angle = _filtered * max;

        double v = Math.Max(0, speedCms) / Units.CmPerMeter;
        double fade = Math.Clamp((v - 4) / 10, 0, 1) * Assist;
        if (fade > 0)
        {
            // Ограничение угла курса: на магистрали не нужны развороты поперёк дороги
            double headingLimit = 0.30 * Math.Min(1, 22 / Math.Max(v, 1));
            double wanted = _filtered * headingLimit;
            double release = 1 - Math.Min(1, Math.Abs(_filtered) * 1.4);
            double correction = (wanted - headingRad) * (0.55 + 0.45 * release) - yawRate * 0.10;
            angle += correction * 180 / Math.PI * fade * Math.Min(1, 14 / Math.Max(v, 1));
        }
        return Math.Clamp(angle, -max * 1.15, max * 1.15);
    }
}
