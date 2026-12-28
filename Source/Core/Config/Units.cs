namespace Shashki.Core;

/// <summary>
/// Преобразования единиц. Flax: сантиметры, килограммы, секунды; X вправо, Y вверх, Z вперёд.
/// Все скорости симуляции хранятся в см/с, все расстояния в см, если в имени не указано иное.
/// </summary>
public static class Units
{
    /// <summary>Сантиметров в метре.</summary>
    public const double CmPerMeter = 100.0;

    /// <summary>1 км/ч в см/с: 100 / 3.6 = 27.7778.</summary>
    public const double CmPerSecondPerKmh = 100.0 / 3.6;

    /// <summary>Ускорение свободного падения, см/с².</summary>
    public const double GravityCm = 981.0;

    public static double KmhToCms(double kmh) => kmh * CmPerSecondPerKmh;
    public static double CmsToKmh(double cms) => cms / CmPerSecondPerKmh;
    public static double MetersToCm(double m) => m * CmPerMeter;
    public static double CmToMeters(double cm) => cm / CmPerMeter;
    public static double RpmToRadPerSecond(double rpm) => rpm * (System.Math.PI / 30.0);
    public static double RadPerSecondToRpm(double omega) => omega * (30.0 / System.Math.PI);
}
