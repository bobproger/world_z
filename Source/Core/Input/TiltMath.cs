using System;

namespace Shashki.Core;

/// <summary>Крен телефона по датчику силы тяжести.</summary>
public static class TiltMath
{
    /// <summary>
    /// Насколько правый край экрана опущен относительно левого, градусы -90..90. Наклон экрана от себя и к себе на ответ не влияет.
    /// </summary>
    /// <param name="x">Реакция опоры вдоль короткой стороны телефона: вправо от экрана в естественном положении, м/с².</param>
    /// <param name="y">Вдоль длинной стороны, к верхнему краю.</param>
    /// <param name="z">Из экрана.</param>
    /// <param name="rotation">Поворот картинки в четвертях оборота, как Display.getRotation: 1 и 3 - альбомные положения.</param>
    /// <returns>Крен либо NaN, если данных нет или телефон в свободном падении.</returns>
    public static double RollDegrees(double x, double y, double z, int rotation)
    {
        double right = rotation switch { 0 => x, 1 => -y, 2 => -x, 3 => y, _ => double.NaN };
        double length = Math.Sqrt(x * x + y * y + z * z);
        if (double.IsNaN(right) || length < 2)
            return double.NaN;
        return Math.Asin(Math.Clamp(-right / length, -1, 1)) * 180 / Math.PI;
    }
}
