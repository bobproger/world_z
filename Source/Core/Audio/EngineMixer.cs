using System;

namespace Shashki.Core;

/// <summary>
/// Смешивание слоёв двигателя. Каждый слой записан на своих оборотах; между соседними слоями —
/// равномощный кроссфейд, высота тона следует за оборотами, нагрузка смешивает «тягу» и «сброс».
/// </summary>
public sealed class EngineMixer
{
    private readonly double[] _layerRpm;

    public EngineMixer(double[] layerRpm)
    {
        _layerRpm = Check.NotEmpty(layerRpm, "layerRpm");
        for (int i = 1; i < layerRpm.Length; i++)
            if (layerRpm[i] <= layerRpm[i - 1])
                throw new ConfigException("Обороты слоёв двигателя должны возрастать.");
        OnLoad = new double[layerRpm.Length];
        OffLoad = new double[layerRpm.Length];
        Pitch = new double[layerRpm.Length];
    }

    public int Layers => _layerRpm.Length;
    public double[] OnLoad { get; }
    public double[] OffLoad { get; }
    public double[] Pitch { get; }

    public void Update(double rpm, double load, double master)
    {
        rpm = Math.Max(100, rpm);
        load = Math.Clamp(load, 0, 1);
        int n = _layerRpm.Length;
        int hi = 0;
        while (hi < n && _layerRpm[hi] < rpm)
            hi++;
        double t = 0;
        int lo = hi - 1;
        if (lo < 0) { lo = 0; hi = 0; }
        else if (hi >= n) { lo = hi = n - 1; }
        else // логарифмическая шкала: высота тона воспринимается по отношению частот
            t = Math.Log(rpm / _layerRpm[lo]) / Math.Log(_layerRpm[hi] / _layerRpm[lo]);

        double on = Math.Sin(load * Math.PI * 0.5);
        double off = Math.Cos(load * Math.PI * 0.5);
        // Запас по уровню: сумма двух соседних слоёв «тяга + сброс» не выходит за единицу
        double head = master * (0.62 + 0.18 * load);
        for (int i = 0; i < n; i++)
        {
            double g = 0;
            if (i == lo) g = lo == hi ? 1 : Math.Cos(t * Math.PI * 0.5);
            else if (i == hi) g = Math.Sin(t * Math.PI * 0.5);
            OnLoad[i] = g * on * head;
            OffLoad[i] = g * off * head * 0.8;
            Pitch[i] = Math.Clamp(rpm / _layerRpm[i], 0.5, 2.0);
        }
    }
}
