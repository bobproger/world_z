using System;

namespace Shashki.Core;

/// <summary>Замечает, что машина упёрлась: газ нажат, а она стоит. Игроку в этот момент нужна подсказка про задний ход.</summary>
public sealed class StuckWatch
{
    public const double StandKmh = 4, FreeKmh = 10, Seconds = 1.5;
    private double _time;

    public bool Stuck { get; private set; }

    public void Reset()
    {
        _time = 0;
        Stuck = false;
    }

    /// <param name="speedKmh">Скорость вперёд; назад - отрицательная.</param>
    public bool Step(double dt, double throttle, double speedKmh)
    {
        if (speedKmh > FreeKmh)
            Reset();
        else if (throttle > 0.3 && Math.Abs(speedKmh) < StandKmh)
        {
            _time += Math.Max(0, dt);
            Stuck |= _time >= Seconds;
        }
        else if (!Stuck)
            _time = 0;
        return Stuck;
    }
}
