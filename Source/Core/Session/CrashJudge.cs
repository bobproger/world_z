using System;

namespace Shashki.Core;

public enum ContactSurface { Traffic, Barrier, Road }
public enum ImpactClass { None, Scrape, Light, Medium, Fatal }

public sealed class CrashConfig
{
    /// <summary>Изменение скорости игрока за удар (импульс / масса), км/ч, при котором заезд заканчивается сразу.</summary>
    public double FatalDeltaKmh = 26;
    public double MediumDeltaKmh = 9;
    public double LightDeltaKmh = 2.2;
    /// <summary>Запас прочности: сумма повреждений, после которой заезд тоже заканчивается.</summary>
    public double Durability = 100;
    public double LightDamage = 6, MediumDamage = 32;
    /// <summary>Повреждение от трения о барьер, единиц в секунду.</summary>
    public double ScrapePerSecond = 5;
    /// <summary>Повторный контакт с тем же объектом внутри этого окна не считается новым ударом, с.</summary>
    public double RepeatSeconds = 0.7;

    public CrashConfig Validate()
    {
        Check.Range(LightDeltaKmh, 0.1, 50, "CrashConfig.LightDeltaKmh", "км/ч");
        Check.Range(MediumDeltaKmh, LightDeltaKmh, 100, "CrashConfig.MediumDeltaKmh", "км/ч");
        Check.Range(FatalDeltaKmh, MediumDeltaKmh, 200, "CrashConfig.FatalDeltaKmh", "км/ч");
        Check.Range(Durability, 1, 100000, "CrashConfig.Durability");
        Check.Range(RepeatSeconds, 0, 10, "CrashConfig.RepeatSeconds", "с");
        return this;
    }
}

public readonly struct ImpactReport
{
    public readonly ImpactClass Class;
    public readonly ContactSurface Surface;
    public readonly double DeltaKmh;
    public readonly bool EndsRun;
    public readonly TrafficId Car;
    public ImpactReport(ImpactClass cls, ContactSurface surface, double delta, bool ends, TrafficId car)
    { Class = cls; Surface = surface; DeltaKmh = delta; EndsRun = ends; Car = car; }
}

/// <summary>
/// Оценка удара по импульсу контакта, который уже посчитал PhysX. Сам импульс повторно не прикладывается.
/// </summary>
public sealed class CrashJudge
{
    private readonly CrashConfig _cfg;
    private readonly double _massKg;
    private double _time;
    private double _barrierUntil;
    private TrafficId _lastCar;
    private double _lastCarUntil;
    private double _burst;

    public CrashJudge(CrashConfig cfg, double playerMassKg)
    {
        _cfg = Check.NotNull(cfg, "cfg").Validate();
        _massKg = Check.Range(playerMassKg, 100, 100000, "playerMassKg", "кг");
        Reset();
    }

    public double Damage { get; private set; }
    public double DamageFraction => Math.Clamp(Damage / _cfg.Durability, 0, 1);
    public bool RunEnded { get; private set; }

    public void Reset()
    {
        _time = 0;
        _barrierUntil = 0;
        _lastCar = new TrafficId(-1, -1);
        _lastCarUntil = 0;
        _burst = 0;
        Damage = 0;
        RunEnded = false;
    }

    public void Step(double dt)
    {
        _time += Math.Max(0, dt);
        if (_time >= Math.Max(_barrierUntil, _lastCarUntil))
            _burst = 0;
    }

    /// <param name="impulseKgCms">Модуль импульса контакта, кг·см/с.</param>
    /// <param name="closingCms">Скорость сближения вдоль нормали, см/с.</param>
    public ImpactReport Impact(ContactSurface surface, TrafficId car, double impulseKgCms, double closingCms)
    {
        if (RunEnded || surface == ContactSurface.Road || !(impulseKgCms > 0))
            return default;
        double delta = Units.CmsToKmh(impulseKgCms / _massKg);
        // Импульс не может изменить скорость сильнее, чем было сближение (плюс отскок):
        // защита от выбросов решателя при взаимном проникновении
        delta = Math.Min(delta, Units.CmsToKmh(Math.Abs(closingCms)) * 1.3 + 0.5);

        bool repeat = surface == ContactSurface.Barrier ? _time < _barrierUntil : car.Equals(_lastCar) && _time < _lastCarUntil;
        if (surface == ContactSurface.Barrier)
            _barrierUntil = _time + _cfg.RepeatSeconds;
        else
        {
            _lastCar = car;
            _lastCarUntil = _time + _cfg.RepeatSeconds;
        }

        // Удар может прийти несколькими контактами подряд: класс определяет сумма, а урон добавляется разницей
        double before = repeat ? _burst : 0;
        _burst = before + delta;
        double added = DamageOf(_burst) - (repeat ? DamageOf(before) : 0);
        Damage += Math.Max(0, added);
        var cls = Classify(_burst);
        bool ends = cls == ImpactClass.Fatal || Damage >= _cfg.Durability;
        if (ends)
            RunEnded = true;
        if (repeat && cls == Classify(before) && !ends)
            return default;
        return new ImpactReport(cls, surface, _burst, ends, car);
    }

    /// <summary>Скольжение вдоль барьера. Возвращает true, если прочность исчерпана.</summary>
    public bool Scrape(double dt)
    {
        if (RunEnded)
            return false;
        Damage += _cfg.ScrapePerSecond * Math.Max(0, dt);
        if (Damage < _cfg.Durability)
            return false;
        RunEnded = true;
        return true;
    }

    private ImpactClass Classify(double kmh) =>
        kmh >= _cfg.FatalDeltaKmh ? ImpactClass.Fatal
        : kmh >= _cfg.MediumDeltaKmh ? ImpactClass.Medium
        : kmh >= _cfg.LightDeltaKmh ? ImpactClass.Light
        : ImpactClass.Scrape;

    private double DamageOf(double kmh)
    {
        if (kmh < _cfg.LightDeltaKmh)
            return 0;
        if (kmh < _cfg.MediumDeltaKmh)
        {
            double t = (kmh - _cfg.LightDeltaKmh) / Math.Max(0.01, _cfg.MediumDeltaKmh - _cfg.LightDeltaKmh);
            return _cfg.LightDamage + (_cfg.MediumDamage * 0.6 - _cfg.LightDamage) * t;
        }
        double u = Math.Min(1, (kmh - _cfg.MediumDeltaKmh) / Math.Max(0.01, _cfg.FatalDeltaKmh - _cfg.MediumDeltaKmh));
        return _cfg.MediumDamage + (_cfg.Durability - _cfg.MediumDamage) * u;
    }
}
