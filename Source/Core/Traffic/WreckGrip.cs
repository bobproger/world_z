using System;

namespace Shashki.Core;

/// <summary>
/// Шины разбитой попутной машины: вбок колёса держат, вперёд катятся, а тормозит водитель не сразу, а после паузы на реакцию.
/// Без этого машина скользила бы как брусок: скользящее трение не сопротивляется вбок, и она прилипала бы к бамперу игрока.
/// </summary>
public static class WreckGrip
{
    public const double Reaction = 1.0, FullBrakeAt = 2.2, RollCms2 = 40, BrakeCms2 = 400, GripCms2 = 720, Relaxation = 0.7;

    /// <summary>Замедление от тормозов через <paramref name="seconds"/> после удара, см/с².</summary>
    public static double Brake(double seconds)
    {
        double t = Math.Clamp((seconds - Reaction) / (FullBrakeAt - Reaction), 0, 1);
        return RollCms2 + (BrakeCms2 - RollCms2) * t;
    }

    /// <summary>Сила одной оси в осях машины, кг·см/с². Не больше сцепления и никогда не разгоняет.</summary>
    /// <param name="forward">Скорость оси вдоль машины, см/с.</param>
    /// <param name="side">Скорость оси поперёк машины, см/с.</param>
    /// <param name="massKg">Масса, приходящаяся на ось.</param>
    public static (double Along, double Across) Axle(double forward, double side, double massKg, double brakeCms2, double h)
    {
        double along = -Math.Sign(forward) * Math.Min(Math.Abs(forward) / h, brakeCms2), across = -side / h * Relaxation;
        double total = Math.Sqrt(along * along + across * across);
        if (total > GripCms2)
        {
            along *= GripCms2 / total;
            across *= GripCms2 / total;
        }
        return (along * massKg, across * massKg);
    }
}
