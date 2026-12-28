using System;

namespace Shashki.Core;

/// <summary>
/// Очки за дистанцию, обгоны и серию. Обгон — переход машины из положения «впереди» в «позади» без контакта,
/// он засчитывается один раз на экземпляр (слот и поколение пула). Время берётся только из шагов симуляции,
/// поэтому пауза не влияет ни на очки, ни на серию.
/// </summary>
public sealed class ScoreSystem
{
    private readonly ScoreConfig _cfg;
    private double _distanceScore;
    private double _chainTimer;
    private int _lastSide;
    private double _startS;
    private bool _started;
    private bool _tainted;

    public ScoreSystem(ScoreConfig cfg) => _cfg = Check.NotNull(cfg, "cfg").Validate();

    public long OvertakeScore { get; private set; }
    public long Total => OvertakeScore + (long)_distanceScore;
    public double DistanceCm { get; private set; }
    public int Overtakes { get; private set; }
    public int CloseOvertakes { get; private set; }
    public int Chain { get; private set; }
    public int BestChain { get; private set; }
    public double TopSpeedCms { get; private set; }
    public double SimulatedSeconds { get; private set; }
    public int Multiplier => Math.Min(_cfg.MaxMultiplier, 1 + Chain / _cfg.OvertakesPerStep);
    /// <summary>Остаток времени серии 0..1.</summary>
    public double ChainFraction => Chain > 0 ? Math.Clamp(_chainTimer / _cfg.ChainSeconds, 0, 1) : 0;

    /// <summary>Результат, пригодный для рекорда: конечные числа, достаточный пробег, без отладочных вмешательств.</summary>
    public bool IsValidForRecord =>
        !_tainted && double.IsFinite(DistanceCm) && DistanceCm >= _cfg.MinRecordDistanceM * 100 && Total >= 0;

    public event Action<OvertakeEvent> Overtaken;
    public event Action ChainLost;

    public void Reset()
    {
        _distanceScore = 0;
        _chainTimer = 0;
        _lastSide = 0;
        _started = false;
        _tainted = false;
        OvertakeScore = 0;
        DistanceCm = 0;
        Overtakes = CloseOvertakes = Chain = BestChain = 0;
        TopSpeedCms = 0;
        SimulatedSeconds = 0;
    }

    /// <summary>Автопилот, телепортация и другие отладочные режимы лишают результат права на рекорд.</summary>
    public void MarkTainted() => _tainted = true;

    public void Step(double dt, in PlayerState player, ITrafficQuery traffic)
    {
        if (!(dt > 0))
            return;
        SimulatedSeconds += dt;
        if (!_started)
        {
            _started = true;
            _startS = player.S;
        }
        double travelled = Math.Max(DistanceCm, player.S - _startS);
        _distanceScore += (travelled - DistanceCm) / 10000.0 * _cfg.PointsPer100M;
        DistanceCm = travelled;
        TopSpeedCms = Math.Max(TopSpeedCms, player.Speed);

        if (Chain > 0)
        {
            _chainTimer -= dt;
            if (_chainTimer <= 0)
                BreakChain();
        }

        bool fastEnough = player.Speed >= Units.KmhToCms(_cfg.MinSpeedKmh);
        for (int i = 0; i < traffic.Capacity; i++)
        {
            var c = traffic.Car(i);
            if (!c.Active)
                continue;
            bool ahead = c.Rear > player.Front;
            bool behind = c.Front < player.Rear;
            if (ahead)
            {
                c.WasAhead = true;
                c.MinSideGap = double.PositiveInfinity;
                continue;
            }
            if (!behind)
            {
                double gap = Math.Abs(c.X - player.X) - (c.Width + player.Width) * 0.5;
                if (gap < c.MinSideGap)
                    c.MinSideGap = gap;
                continue;
            }
            // Машина позади: засчитываем, только если до этого она была впереди и шла борт в борт
            if (c.WasAhead && !c.Scored && !c.Touched && c.State != TrafficState.Crashed && fastEnough)
            {
                // На большой разнице скоростей фаза «борт в борт» может уместиться между шагами
                double gap = double.IsPositiveInfinity(c.MinSideGap)
                    ? Math.Abs(c.X - player.X) - (c.Width + player.Width) * 0.5
                    : c.MinSideGap;
                if (gap > 0 && gap <= _cfg.MaxSideGapCm)
                    Award(c, gap, player.X < c.X ? -1 : 1);
            }
            c.WasAhead = false;
        }
    }

    private void Award(TrafficCar c, double gap, int side)
    {
        c.Scored = true;
        Overtakes++;
        Chain++;
        BestChain = Math.Max(BestChain, Chain);
        _chainTimer = _cfg.ChainSeconds;
        bool close = gap <= _cfg.CloseGapCm;
        bool weave = _lastSide != 0 && side != _lastSide;
        _lastSide = side;
        if (close)
            CloseOvertakes++;
        int multiplier = Multiplier;
        int points = (_cfg.OvertakePoints + (close ? _cfg.ClosePoints : 0) + (weave ? _cfg.WeavePoints : 0)) * multiplier;
        OvertakeScore += points;
        Overtaken?.Invoke(new OvertakeEvent(c.Id, points, multiplier, close, weave, side, gap));
    }

    /// <summary>Любой контакт обрывает серию, а задетая машина больше не принесёт очков.</summary>
    public void OnContact(TrafficCar car)
    {
        if (car != null)
            car.Touched = true;
        BreakChain();
    }

    private void BreakChain()
    {
        if (Chain == 0)
            return;
        Chain = 0;
        _chainTimer = 0;
        _lastSide = 0;
        ChainLost?.Invoke();
    }
}
