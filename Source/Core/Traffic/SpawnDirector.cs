using System;

namespace Shashki.Core;

/// <summary>
/// Наполняет дорогу: плотность растёт с пробегом, машины появляются только за пределами видимости,
/// а каждое появление проверяется на свободное место и проходимость ряда. При нехватке места спавн пропускается.
/// </summary>
public sealed class SpawnDirector
{
    private readonly TrafficSimulation _sim;
    private readonly TrafficConfig _cfg;
    private readonly RoadSpec _road;
    private readonly double[] _typeWeights;
    private DeterministicRandom _rng;
    private double _cooldown;

    public SpawnDirector(TrafficSimulation sim, ulong seed)
    {
        _sim = sim;
        _cfg = sim.Config;
        _road = sim.Road;
        _typeWeights = new double[_cfg.Types.Length];
        for (int i = 0; i < _typeWeights.Length; i++)
            _typeWeights[i] = _cfg.Types[i].Weight;
        Reset(seed);
    }

    public int Skipped { get; private set; }
    public int SpawnedTotal { get; private set; }

    public void Reset(ulong seed)
    {
        _rng = new DeterministicRandom(seed, 17);
        _cooldown = 0;
        Skipped = 0;
        SpawnedTotal = 0;
    }

    /// <summary>Целевая плотность, машин на километр: насыщающийся рост без скачков.</summary>
    public double DensityAt(double distanceCm)
    {
        double km = Math.Max(0, distanceCm) / 100000.0;
        return _cfg.DensityStart + (_cfg.DensityMax - _cfg.DensityStart) * (1 - Math.Exp(-km / Math.Max(0.1, _cfg.DensityGrowthKm)));
    }

    /// <summary>Начальное наполнение до старта: игрок ещё не видит дорогу, поэтому можно занять и ближнюю зону.</summary>
    public void Prewarm(in PlayerState player, double clearAheadM)
    {
        double from = player.S + clearAheadM * 100;
        double to = player.S + (_cfg.SpawnAheadM + _cfg.SpawnBandM) * 100;
        int target = TargetCount(0);
        for (int attempt = 0; attempt < target * 6 && _sim.ActiveCount < target; attempt++)
            TrySpawn(_rng.Range(from, to), -1);
    }

    private int TargetCount(double distanceCm)
    {
        double windowKm = (_cfg.SpawnAheadM + _cfg.SpawnBandM + _cfg.DespawnBehindM * 0.5) / 1000.0;
        return Math.Min(_cfg.Capacity, (int)Math.Round(DensityAt(distanceCm) * windowKm));
    }

    public void Step(double dt, in PlayerState player)
    {
        Recycle(player);
        _cooldown -= dt;
        if (_cooldown > 0)
            return;
        _cooldown = 0.12;
        if (_sim.ActiveCount >= TargetCount(player.S))
            return;

        double flow = Units.KmhToCms(_cfg.LaneSpeedKmh[0]);
        // Стоящего или медленного игрока догоняет поток сзади, быстрому нужны машины впереди
        bool fromBehind = player.Speed < flow * 0.75 && _rng.Chance(0.5);
        double s = fromBehind
            ? player.S - _rng.Range(_cfg.SpawnBehindM - 12, _cfg.SpawnBehindM + 12) * 100
            : player.S + (_cfg.SpawnAheadM + _rng.NextDouble() * _cfg.SpawnBandM) * 100;
        if (!TrySpawn(s, fromBehind ? 1 : 0))
            Skipped++;
    }

    private void Recycle(in PlayerState player)
    {
        double behind = player.S - _cfg.DespawnBehindM * 100;
        double ahead = player.S + _cfg.DespawnAheadM * 100;
        for (int i = 0; i < _sim.Capacity; i++)
        {
            var c = _sim.Car(i);
            if (c.Active && (c.S < behind || c.S > ahead))
                _sim.Despawn(c);
        }
    }

    private bool TrySpawn(double s, int behind)
    {
        int type = _rng.Weighted(_typeWeights);
        var spec = _cfg.Types[type];
        int color = _rng.Weighted(spec.ColorWeights);
        int minLane = Math.Min(spec.MinLane, _road.LaneCount - 1);
        int lane = minLane + _rng.Index(_road.LaneCount - minLane);
        double spread = _rng.Range(-_cfg.SpeedSpreadKmh, _cfg.SpeedSpreadKmh);
        double desired = Units.KmhToCms(Math.Max(20, (_cfg.LaneSpeedKmh[lane] + spread) * spec.SpeedFactor));
        double headway = _rng.Range(_cfg.TimeHeadwayMin, _cfg.TimeHeadwayMax);

        if (!_sim.IsFree(lane, s, spec.LengthCm, _cfg.MinSpawnGapM * 100))
            return false;
        // Запас тормозного пути до лидера и до машины позади
        var lead = _sim.Leader(lane, s);
        double speed = lead != null ? Math.Min(desired, Math.Max(lead.Speed, desired * 0.6)) : desired;
        if (lead != null && !Stops(lead.Rear - (s + spec.LengthCm * 0.5), speed, lead.Speed))
            return false;
        var rear = _sim.Follower(lane, s);
        if (rear != null && !Stops(s - spec.LengthCm * 0.5 - rear.Front, rear.Speed, speed))
            return false;
        if (WouldBlock(lane, s, spec.LengthCm))
            return false;
        if (_sim.Spawn(type, color, lane, s, speed, desired, headway) == null)
            return false;
        SpawnedTotal++;
        return true;
    }

    private bool Stops(double gap, double v, double vLead)
        => v <= vLead || gap > (v * v - vLead * vLead) / (2 * _cfg.SafeBrake * 100) + _cfg.MinGapM * 100;

    /// <summary>
    /// Не закрывает ли машина последнюю свободную полосу ряда. Окно в 2.5 длины кузова с каждой стороны
    /// оставляет игроку место для змейки.
    /// </summary>
    private bool WouldBlock(int lane, double s, double length)
    {
        double window = length * 0.5 + 1400;
        for (int l = 0; l < _road.LaneCount; l++)
        {
            if (l == lane)
                continue;
            if (_sim.IsFree(l, s, 0, window))
                return false;
        }
        return true;
    }
}
