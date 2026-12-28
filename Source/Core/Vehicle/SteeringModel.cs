using System;

namespace Shashki.Core;

/// <summary>
/// Перевод руления игрока в угол колёс. На скорости предельный угол ограничен боковым ускорением,
/// поэтому один и тот же жест даёт предсказуемое перестроение и на 60, и на 200 км/ч.
/// </summary>
public sealed class SteeringModel
{
    /// <summary>Наибольшая боковая скорость при полном вводе, м/с: полоса 3.5 м пересекается примерно за секунду на любой скорости.</summary>
    private const double LateralSpeed = 5.8;
    /// <summary>Отношение угловой скорости к ошибке курса, 1/с.</summary>
    private const double HeadingGain = 4.2;
    /// <summary>Добавка угла колёс на недостаточную поворачиваемость, рад на 1 g.</summary>
    private const double UndersteerRad = 0.012;
    /// <summary>Угол колёс на ошибку угловой скорости, рад/(рад/с).</summary>
    private const double RateGain = 0.16;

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

    /// <summary>Наибольший угол курса к оси дороги, который держит полный ввод, рад.</summary>
    public double MaxHeadingRad(double speedCms)
    {
        double v = Math.Max(1.0, Math.Abs(speedCms) / Units.CmPerMeter);
        return Math.Asin(Math.Min(0.5, LateralSpeed / v));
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
        double direct = _filtered * max;

        // На парковочной скорости руль прямой, на магистрали палец задаёт курс: ввод -> курс -> угловая скорость -> угол колёс
        double v = Math.Max(0, speedCms) / Units.CmPerMeter;
        double fade = Math.Clamp((v - 4) / 6, 0, 1) * Assist;
        if (fade <= 0)
            return Math.Clamp(direct, -max, max);
        double wantedHeading = _filtered * MaxHeadingRad(speedCms);
        double rateLimit = _spec.MaxLateralG * 9.81 / v;
        double wantedRate = Math.Clamp((wantedHeading - headingRad) * HeadingGain, -rateLimit, rateLimit);
        double wheelbase = _spec.WheelbaseCm / Units.CmPerMeter;
        double held = Math.Atan(wheelbase * wantedRate / v) + UndersteerRad * wantedRate * v / 9.81 + (wantedRate - yawRate) * RateGain * Math.Min(1, 14 / v);
        double angle = direct + (held * 180 / Math.PI - direct) * fade;
        return Math.Clamp(angle, -max * 1.15, max * 1.15);
    }
}
