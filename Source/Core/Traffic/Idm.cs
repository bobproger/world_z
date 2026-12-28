using System;

namespace Shashki.Core;

/// <summary>Intelligent Driver Model в см, см/с, см/с².</summary>
public static class Idm
{
    /// <param name="v">Скорость, см/с.</param>
    /// <param name="v0">Желаемая скорость, см/с.</param>
    /// <param name="gap">Просвет до лидера бампер в бампер, см. Бесконечность — лидера нет.</param>
    /// <param name="approach">Скорость сближения v − vЛидера, см/с.</param>
    public static double Acceleration(double v, double v0, double gap, double approach,
        double headway, double minGap, double a, double b, double maxBrake)
    {
        v0 = Math.Max(v0, 1);
        double free = v <= v0
            ? a * (1 - Math.Pow(v / v0, 4))
            // Выше желаемой скорости тормозим мягко (вариант IIDM), а не с четвёртой степенью
            : -b * (1 - Math.Pow(v0 / v, a * 4 / b));
        if (double.IsPositiveInfinity(gap))
            return Math.Max(free, -maxBrake);

        double g = Math.Max(gap, 10);
        double wanted = minGap + Math.Max(0, v * headway + v * approach / (2 * Math.Sqrt(a * b)));
        double z = wanted / g;
        double result;
        if (v <= v0)
        {
            result = z >= 1 ? a * (1 - z * z)
                : free <= 1e-6 ? 0
                : free * (1 - Math.Pow(z, 2 * a / free));
        }
        else
        {
            result = z >= 1 ? free + a * (1 - z * z) : free;
        }
        return Math.Clamp(result, -maxBrake, a);
    }
}
