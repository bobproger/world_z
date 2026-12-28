namespace Shashki.Core;

/// <summary>Нормализованное управление: руль -1..1, педали 0..1.</summary>
public struct DriverInput
{
    public double Steer;
    public double Throttle;
    public double Brake;

    public DriverInput Clamped()
    {
        DriverInput r;
        r.Steer = Clean(Steer, -1, 1);
        r.Throttle = Clean(Throttle, 0, 1);
        r.Brake = Clean(Brake, 0, 1);
        return r;
    }

    private static double Clean(double v, double lo, double hi)
        => double.IsNaN(v) ? 0 : v < lo ? lo : v > hi ? hi : v;
}

/// <summary>Источник управления: касания, наклон, клавиатура, геймпад или автопилот тестов.</summary>
public interface IInputSource
{
    DriverInput Read(double dt);
    /// <summary>Немедленно отпускает всё: пауза, потеря фокуса, отмена касания.</summary>
    void Release();
}
