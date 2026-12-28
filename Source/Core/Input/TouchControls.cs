using System;

namespace Shashki.Core;

public enum TouchZone { None = -1, Steer = 0, Gas = 1, Brake = 2, Left = 3, Right = 4 }

public enum SteeringScheme
{
    /// <summary>Ползунок: палец в левой половине, руль по горизонтальному смещению.</summary>
    Slider = 0,
    /// <summary>Две кнопки со стрелками.</summary>
    Buttons = 1,
    /// <summary>Наклон телефона.</summary>
    Tilt = 2,
}

/// <summary>Прямоугольник зоны в пикселях экрана (начало координат слева сверху).</summary>
public struct ZoneRect
{
    public double X, Y, W, H;
    public ZoneRect(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
    public bool Contains(double px, double py) => px >= X && px < X + W && py >= Y && py < Y + H;
}

/// <summary>
/// Маршрутизация касаний. Каждая зона захватывает свой touch ID и держит его до отпускания,
/// поэтому газ, тормоз и руль независимы, а палец может съехать за край кнопки, не отпуская её.
/// </summary>
public sealed class TouchControls : IInputSource
{
    private const int Zones = 5;
    private readonly int[] _owner = new int[Zones];
    private readonly ZoneRect[] _rects = new ZoneRect[Zones];
    private readonly double[] _anchorX = new double[Zones];
    private readonly double[] _x = new double[Zones];
    private double _gas, _brake, _buttons;
    private double _tiltNeutral;
    private bool _tiltCalibrated;
    private double _tilt;

    public SteeringScheme Scheme { get; private set; } = SteeringScheme.Slider;
    /// <summary>Ход ползунка от центра до упора, пикселей.</summary>
    public double SliderRadiusPx = 160;
    /// <summary>Мёртвая зона ползунка, доля хода.</summary>
    public double SliderDeadZone = 0.06;
    /// <summary>Мёртвая зона наклона, градусы.</summary>
    public double TiltDeadZoneDeg = 2.5;
    /// <summary>Наклон для полного поворота руля, градусы.</summary>
    public double TiltRangeDeg = 24;

    public TouchControls() => Release();

    public void SetScheme(SteeringScheme scheme)
    {
        if (Scheme == scheme)
            return;
        Release();
        Scheme = scheme;
        _tiltCalibrated = false;
    }

    public void SetZone(TouchZone zone, ZoneRect rect) => _rects[(int)zone] = rect;
    public bool IsHeld(TouchZone zone) => _owner[(int)zone] >= 0;
    public double AnchorX => _anchorX[(int)TouchZone.Steer];
    /// <summary>Положение ползунка -1..1 без мёртвой зоны — для отрисовки.</summary>
    public double SliderValue => IsHeld(TouchZone.Steer)
        ? Math.Clamp((_x[0] - _anchorX[0]) / Math.Max(1, SliderRadiusPx), -1, 1) : 0;

    /// <summary>Возвращает зону, захватившую касание, или None.</summary>
    public TouchZone Down(int id, double x, double y)
    {
        if (id < 0)
            return TouchZone.None;
        for (int z = 0; z < Zones; z++)
            if (_owner[z] == id)
                return (TouchZone)z; // повторный Down того же пальца
        // Кнопки важнее широкой зоны руля
        for (int z = Zones - 1; z >= 0; z--)
        {
            var zone = (TouchZone)z;
            if (!Enabled(zone) || _owner[z] >= 0 || !_rects[z].Contains(x, y))
                continue;
            _owner[z] = id;
            _anchorX[z] = x;
            _x[z] = x;
            return zone;
        }
        return TouchZone.None;
    }

    public void Move(int id, double x, double y)
    {
        for (int z = 0; z < Zones; z++)
        {
            if (_owner[z] != id)
                continue;
            _x[z] = x;
            if (z == (int)TouchZone.Steer)
            {
                // Центр ползунка тянется за пальцем: обратный ход реагирует сразу, а не после пустого пробега
                double d = _x[z] - _anchorX[z];
                if (Math.Abs(d) > SliderRadiusPx)
                    _anchorX[z] = _x[z] - Math.Sign(d) * SliderRadiusPx;
            }
        }
    }

    public void Up(int id)
    {
        for (int z = 0; z < Zones; z++)
            if (_owner[z] == id)
                _owner[z] = -1;
    }

    /// <summary>Отмена касания системой (шторка, звонок) равна отпусканию.</summary>
    public void Cancel(int id) => Up(id);

    public void Release()
    {
        Array.Fill(_owner, -1);
        _gas = _brake = _buttons = 0;
        _tilt = 0;
    }

    /// <summary>Крен телефона в градусах, вправо положительно. Первое значение принимается за нейтраль.</summary>
    public void SetTilt(double rollDeg)
    {
        if (double.IsNaN(rollDeg))
            return;
        if (!_tiltCalibrated)
        {
            _tiltNeutral = rollDeg;
            _tiltCalibrated = true;
        }
        _tilt = rollDeg - _tiltNeutral;
    }

    public void CalibrateTilt() => _tiltCalibrated = false;

    public DriverInput Read(double dt)
    {
        DriverInput r = default;
        _gas = Approach(_gas, IsHeld(TouchZone.Gas) ? 1 : 0, dt, 0.10, 0.06);
        _brake = Approach(_brake, IsHeld(TouchZone.Brake) ? 1 : 0, dt, 0.09, 0.05);
        r.Throttle = _gas;
        r.Brake = _brake;
        switch (Scheme)
        {
        case SteeringScheme.Slider:
            r.Steer = DeadZone(SliderValue, SliderDeadZone);
            break;
        case SteeringScheme.Buttons:
            double wanted = (IsHeld(TouchZone.Right) ? 1 : 0) - (IsHeld(TouchZone.Left) ? 1 : 0);
            _buttons = Approach(_buttons, wanted, dt, 0.16, 0.08);
            r.Steer = _buttons;
            break;
        case SteeringScheme.Tilt:
            r.Steer = DeadZone(Math.Clamp(_tilt / TiltRangeDeg, -1, 1), TiltDeadZoneDeg / TiltRangeDeg);
            break;
        }
        return r.Clamped();
    }

    private bool Enabled(TouchZone z) => z switch
    {
        TouchZone.Steer => Scheme == SteeringScheme.Slider,
        TouchZone.Left or TouchZone.Right => Scheme == SteeringScheme.Buttons,
        _ => true,
    };

    /// <summary>Мёртвая зона без скачка: значение растёт от нуля сразу за её краем.</summary>
    public static double DeadZone(double v, double zone)
    {
        double a = Math.Abs(v);
        return a <= zone ? 0 : Math.Sign(v) * (a - zone) / (1 - zone);
    }

    private static double Approach(double value, double target, double dt, double tauRise, double tauFall)
    {
        double tau = Math.Abs(target) > Math.Abs(value) ? tauRise : tauFall;
        double next = value + (target - value) * (1 - Math.Exp(-Math.Max(0, dt) / tau));
        return Math.Abs(next - target) < 0.004 ? target : next;
    }
}
