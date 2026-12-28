using System;

namespace Shashki.Core;

/// <summary>
/// Подбирает разрешение трёхмерной картинки под мощность телефона по времени кадра.
/// Частота кадров ограничена, поэтому запас мощности по времени кадра не виден: вверх идём пробой, а после неудачной пробы ждём вдвое дольше.
/// Если от снижения кадр не ускорился, виновато не разрешение: возвращаем чёткость и надолго отступаем.
/// </summary>
public sealed class ResolutionGovernor
{
    public const double Step = 0.08, Window = 2.0, FirstProbe = 20, LongestProbe = 320, GiveUp = 90;
    private const double SlowRatio = 1.10, FineRatio = 1.04, UsefulGain = 0.97, Spike = 10;

    private readonly double _target, _floor;
    private readonly FrameStats _frames = new(256);
    private double _elapsed, _fine, _probe = FirstProbe, _hold, _before, _origin;
    private int _drops;
    private bool _probing;

    /// <param name="targetMs">Желаемая длина кадра.</param>
    /// <param name="floor">Нижняя граница доли разрешения.</param>
    public ResolutionGovernor(double targetMs, double floor)
    {
        Check.Range(targetMs, 4, 200, "ResolutionGovernor.targetMs");
        Check.Range(floor, 0.3, 1, "ResolutionGovernor.floor");
        _target = targetMs;
        _floor = floor;
        Reset(1);
    }

    /// <summary>Верхняя граница: выбранный игроком уровень графики.</summary>
    public double Ceiling { get; private set; }
    /// <summary>Текущая доля разрешения.</summary>
    public double Scale { get; private set; }

    /// <summary>Начинает заново от заданной верхней границы.</summary>
    public void Reset(double ceiling)
    {
        Ceiling = Math.Max(ceiling, _floor);
        Scale = Ceiling;
        _probe = FirstProbe;
        _hold = 0;
        _drops = 0;
        _probing = false;
        Interrupt();
    }

    /// <summary>Забывает незавершённый замер: пауза, загрузка, возврат из свёрнутого состояния.</summary>
    public void Interrupt()
    {
        _frames.Clear();
        _elapsed = 0;
        _fine = 0;
    }

    /// <summary>Учитывает кадр. Возвращает true, если доля разрешения изменилась.</summary>
    public bool Add(double ms)
    {
        if (!(ms > 0) || ms > _target * Spike)
            return false; // одиночный провал - не свойство разрешения
        double dt = ms / 1000;
        if (_hold > 0)
        {
            _hold -= dt;
            return false;
        }
        _frames.Add(ms);
        _elapsed += dt;
        if (_elapsed < Window || _frames.Count < 16)
            return false;
        double median = _frames.Summarize().Median;
        _frames.Clear();
        _elapsed = 0;
        return median > _target * SlowRatio ? Slow(median) : median <= _target * FineRatio && Fine();
    }

    private bool Slow(double median)
    {
        _fine = 0;
        if (_probing)
        {
            _probing = false;
            _probe = Math.Min(_probe * 2, LongestProbe);
            return Set(Scale - Step);
        }
        if (_drops >= 2 && median > _before * UsefulGain)
        {
            _drops = 0;
            _hold = GiveUp;
            return Set(_origin);
        }
        if (_drops == 0)
        {
            _before = median;
            _origin = Scale;
        }
        _drops++;
        return Set(Scale - Step);
    }

    private bool Fine()
    {
        _drops = 0;
        _fine += Window;
        if (_probing && _fine >= Window * 3)
            _probing = false; // проба прижилась
        if (Scale >= Ceiling || _fine < _probe)
            return false;
        _fine = 0;
        _probing = true;
        return Set(Scale + Step);
    }

    private bool Set(double scale)
    {
        scale = Math.Clamp(scale, _floor, Ceiling);
        if (Math.Abs(scale - Scale) < 1e-6)
            return false;
        Scale = scale;
        return true;
    }
}
