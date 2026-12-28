using System;

namespace Shashki.Core;

/// <summary>
/// Поток машин в координатах дороги. Соседи ищутся по отсортированным спискам полос:
/// порядок между шагами почти не меняется, поэтому сортировка вставками стоит O(n), а перебора всех пар нет.
/// Шаг не выделяет память.
/// </summary>
public sealed class TrafficSimulation : ITrafficQuery
{
    private readonly RoadSpec _road;
    private readonly TrafficConfig _cfg;
    private readonly TrafficCar[] _cars;
    private readonly TrafficCar[][] _lanes;
    private readonly int[] _laneCount;
    private readonly int[] _freeSlots;
    private int _freeCount;
    private double _time;
    private PlayerState _player;
    private bool _hasPlayer;

    public TrafficSimulation(RoadSpec road, TrafficConfig cfg)
    {
        _road = Check.NotNull(road, "road").Validate();
        _cfg = Check.NotNull(cfg, "cfg").Validate(road);
        _cars = new TrafficCar[cfg.Capacity];
        _freeSlots = new int[cfg.Capacity];
        _lanes = new TrafficCar[road.LaneCount][];
        _laneCount = new int[road.LaneCount];
        for (int i = 0; i < _lanes.Length; i++)
            _lanes[i] = new TrafficCar[cfg.Capacity];
        for (int i = 0; i < _cars.Length; i++)
            _cars[i] = new TrafficCar { Slot = i };
        Clear();
    }

    public RoadSpec Road => _road;
    public TrafficConfig Config => _cfg;
    public int Capacity => _cars.Length;
    public int ActiveCount => _cars.Length - _freeCount;
    public double Time => _time;
    /// <summary>Выполненные перестроения — для телеметрии и тестов.</summary>
    public int LaneChanges { get; private set; }

    public event Action<TrafficCar> Spawned;
    public event Action<TrafficCar> Despawned;

    public TrafficCar Car(int slot) => _cars[slot];

    /// <summary>Освобождает все машины. Поколения растут, поэтому старые TrafficId больше ни на что не укажут.</summary>
    public void Clear()
    {
        for (int i = 0; i < _cars.Length; i++)
            if (_cars[i].Active)
                Despawn(_cars[i]);
        _freeCount = _cars.Length;
        for (int i = 0; i < _cars.Length; i++)
            _freeSlots[i] = _cars.Length - 1 - i;
        Array.Clear(_laneCount, 0, _laneCount.Length);
        foreach (var lane in _lanes)
            Array.Clear(lane, 0, lane.Length);
        _time = 0;
        _hasPlayer = false;
        LaneChanges = 0;
    }

    /// <summary>Ставит машину в полосу. Возвращает null, если пул исчерпан или место занято.</summary>
    public TrafficCar Spawn(int typeIndex, int colorIndex, int lane, double s, double speedCms, double desiredCms, double headway)
    {
        if (_freeCount == 0)
            return null;
        var type = _cfg.Types[typeIndex];
        if (!IsFree(lane, s, type.LengthCm, _cfg.MinGapM * Units.CmPerMeter))
            return null;

        var car = _cars[_freeSlots[--_freeCount]];
        ResetCar(car);
        car.Generation++;
        car.State = TrafficState.Cruise;
        car.TypeIndex = typeIndex;
        car.ColorIndex = colorIndex;
        car.Length = type.LengthCm;
        car.Width = type.WidthCm;
        car.MassKg = type.MassKg;
        car.MaxAccel = type.MaxAccel;
        car.ComfortDecel = type.ComfortDecel;
        car.S = s;
        car.Lane = car.TargetLane = lane;
        car.X = _road.LaneCenterX(lane);
        car.Speed = speedCms;
        car.DesiredSpeed = desiredCms;
        car.Headway = headway;
        car.SinceChange = _cfg.MinSecondsBetweenChanges * 0.5;
        // Решения распределены по времени, чтобы не складываться в один кадр
        car.NextDecision = _time + _cfg.DecisionInterval * (car.Slot % 7) / 7.0;
        InsertSorted(lane, car);
        Spawned?.Invoke(car);
        return car;
    }

    public void Despawn(TrafficCar car)
    {
        if (!car.Active)
            return;
        RemoveFromLane(car.Lane, car);
        if (car.TargetLane != car.Lane)
            RemoveFromLane(car.TargetLane, car);
        Despawned?.Invoke(car);
        car.State = TrafficState.Free;
        _freeSlots[_freeCount++] = car.Slot;
    }

    private static void ResetCar(TrafficCar c)
    {
        c.S = c.X = c.Speed = c.Accel = c.LateralSpeed = c.DesiredSpeed = 0;
        c.Lane = c.TargetLane = 0;
        c.ChangeTime = c.ChangeFromX = c.SinceChange = c.NextDecision = 0;
        c.Signal = 0;
        c.BrakeLight = false;
        c.WasAhead = c.Scored = c.Touched = false;
        c.MinSideGap = double.PositiveInfinity;
    }

    /// <summary>Свободен ли участок полосы длиной length с запасом margin с обеих сторон.</summary>
    public bool IsFree(int lane, double s, double length, double margin)
    {
        double half = length * 0.5 + margin;
        var list = _lanes[lane];
        for (int i = 0; i < _laneCount[lane]; i++)
        {
            var c = list[i];
            if (Math.Abs(c.S - s) < half + c.Length * 0.5)
                return false;
        }
        if (_hasPlayer && PlayerInLane(lane) && Math.Abs(_player.S - s) < half + _player.Length * 0.5)
            return false;
        return true;
    }

    public TrafficCar Leader(int lane, double s)
    {
        int i = LowerBound(lane, s);
        return i < _laneCount[lane] ? _lanes[lane][i] : null;
    }

    public TrafficCar Follower(int lane, double s)
    {
        int i = LowerBound(lane, s) - 1;
        return i >= 0 ? _lanes[lane][i] : null;
    }

    /// <summary>Машину передали физике после удара.</summary>
    public void MarkCrashed(TrafficCar car)
    {
        if (!car.Active || car.State == TrafficState.Crashed)
            return;
        car.State = TrafficState.Crashed;
        car.Signal = 2;
        car.BrakeLight = true;
        car.Touched = true;
        car.Accel = 0;
        car.ChangeTime = 0;
    }

    /// <summary>Обратная связь от физики для разбитой машины: остальной поток объезжает её реальное положение.</summary>
    public void SetPhysicalState(TrafficCar car, double s, double x, double speed, double lateralSpeed)
    {
        car.S = s;
        car.X = x;
        car.Speed = speed;
        car.LateralSpeed = lateralSpeed;
        int lane = _road.LaneAt(x);
        if (lane != car.Lane)
        {
            RemoveFromLane(car.Lane, car);
            if (car.TargetLane != car.Lane)
                RemoveFromLane(car.TargetLane, car);
            car.Lane = car.TargetLane = lane;
            InsertSorted(lane, car);
        }
        else if (car.TargetLane != car.Lane)
        {
            RemoveFromLane(car.TargetLane, car);
            car.TargetLane = car.Lane;
        }
    }

    public void Step(double dt, in PlayerState player)
    {
        if (!(dt > 0))
            return;
        _time += dt;
        _player = player;
        _hasPlayer = true;
        for (int lane = 0; lane < _lanes.Length; lane++)
            SortLane(lane);

        // Сначала все ускорения по текущему состоянию, затем движение: результат не зависит от порядка слотов
        for (int i = 0; i < _cars.Length; i++)
        {
            var c = _cars[i];
            if (c.State == TrafficState.Free || c.State == TrafficState.Crashed)
                continue;
            c.Accel = AccelerationFor(c, c.Lane);
            if (c.TargetLane != c.Lane)
                c.Accel = Math.Min(c.Accel, AccelerationFor(c, c.TargetLane));
            if (c.State == TrafficState.Cruise && _time >= c.NextDecision)
                Decide(c);
        }
        for (int i = 0; i < _cars.Length; i++)
        {
            var c = _cars[i];
            if (c.State == TrafficState.Free || c.State == TrafficState.Crashed)
                continue;
            Integrate(c, dt);
        }
    }

    private void Integrate(TrafficCar c, double dt)
    {
        double v = Math.Max(0, c.Speed + c.Accel * dt);
        c.S += (c.Speed + v) * 0.5 * dt;
        c.Speed = v;
        c.SinceChange += dt;
        // Стоп-сигнал с гистерезисом, чтобы не мигал около порога
        if (c.BrakeLight)
            c.BrakeLight = c.Accel < -35 || v < 5;
        else
            c.BrakeLight = c.Accel < -90 || v < 5; // стоящий в потоке держит тормоз

        if (c.State == TrafficState.Signal)
        {
            c.ChangeTime += dt;
            if (c.ChangeTime >= _cfg.SignalSeconds)
            {
                // Перед началом манёвра интервал проверяется заново: за время сигнала обстановка могла измениться
                if (IsLaneSafe(c, c.TargetLane, out _))
                {
                    c.State = TrafficState.Change;
                    c.ChangeTime = 0;
                    c.ChangeFromX = c.X;
                    LaneChanges++;
                }
                else
                    CancelChange(c);
            }
        }
        else if (c.State == TrafficState.Change)
        {
            c.ChangeTime += dt;
            double t = Math.Min(1, c.ChangeTime / _cfg.ChangeSeconds);
            double targetX = _road.LaneCenterX(c.TargetLane);
            double smooth = t * t * t * (t * (t * 6 - 15) + 10);
            double x = c.ChangeFromX + (targetX - c.ChangeFromX) * smooth;
            c.LateralSpeed = (x - c.X) / dt;
            c.X = x;
            if (t >= 1)
            {
                RemoveFromLane(c.Lane, c);
                c.Lane = c.TargetLane;
                c.X = targetX;
                c.LateralSpeed = 0;
                c.State = TrafficState.Cruise;
                c.Signal = 0;
                c.SinceChange = 0;
                c.NextDecision = _time + _cfg.DecisionInterval;
            }
        }
    }

    private void CancelChange(TrafficCar c)
    {
        if (c.TargetLane != c.Lane)
            RemoveFromLane(c.TargetLane, c);
        c.TargetLane = c.Lane;
        c.State = TrafficState.Cruise;
        c.Signal = 0;
        c.ChangeTime = 0;
        c.SinceChange = _cfg.MinSecondsBetweenChanges * 0.5;
        c.NextDecision = _time + _cfg.DecisionInterval;
    }

    private double AccelerationFor(TrafficCar c, int lane)
    {
        LeaderInfo(c, lane, out double gap, out double leaderSpeed);
        return Idm.Acceleration(c.Speed, c.DesiredSpeed, gap, c.Speed - leaderSpeed, c.Headway,
            _cfg.MinGapM * Units.CmPerMeter, c.MaxAccel, c.ComfortDecel, _cfg.MaxBrake * Units.CmPerMeter);
    }

    /// <summary>Просвет до ближайшего препятствия впереди: машина потока или игрок.</summary>
    private void LeaderInfo(TrafficCar c, int lane, out double gap, out double speed)
    {
        gap = double.PositiveInfinity;
        speed = 0;
        var list = _lanes[lane];
        for (int i = IndexAfter(lane, c); i < _laneCount[lane]; i++)
        {
            var other = list[i];
            if (ReferenceEquals(other, c))
                continue;
            gap = other.Rear - c.Front;
            speed = other.Speed;
            break;
        }
        if (_hasPlayer && _player.S > c.S && PlayerInLane(lane))
        {
            double g = _player.Rear - c.Front;
            if (g < gap)
            {
                gap = g;
                speed = _player.Speed;
            }
        }
    }

    /// <summary>
    /// Игрок занимает полосу, если его кузов заходит в неё больше чем на 35 см.
    /// Учитывается только текущее положение: AI не предсказывает намерений игрока.
    /// </summary>
    private bool PlayerInLane(int lane)
    {
        double center = _road.LaneCenterX(lane);
        double reach = _road.LaneWidthCm * 0.5 + _player.Width * 0.5 - 35;
        return Math.Abs(_player.X - center) < reach;
    }

    private void Decide(TrafficCar c)
    {
        bool far = Math.Abs(c.S - _player.S) > _cfg.FarDistanceM * Units.CmPerMeter;
        c.NextDecision = _time + (far ? _cfg.FarDecisionInterval : _cfg.DecisionInterval);
        // Вдали перестроения не видны: упрощённая симуляция держит полосу
        if (far || c.SinceChange < _cfg.MinSecondsBetweenChanges || c.Speed < 300)
            return;

        int best = -1;
        double bestGain = _cfg.ChangeThreshold * Units.CmPerMeter;
        for (int d = -1; d <= 1; d += 2)
        {
            int lane = c.Lane + d;
            if (lane < _cfg.Types[c.TypeIndex].MinLane || lane >= _road.LaneCount)
                continue;
            if (!IsLaneSafe(c, lane, out double followerLoss))
                continue;
            double own = AccelerationFor(c, lane) - c.Accel;
            double bias = d > 0 ? 6 : -6; // при равных условиях возвращаемся вправо
            double gain = own - _cfg.Politeness * followerLoss + bias;
            if (gain > bestGain)
            {
                bestGain = gain;
                best = lane;
            }
        }
        if (best >= 0)
        {
            c.TargetLane = best;
            c.State = TrafficState.Signal;
            c.ChangeTime = 0;
            c.Signal = best < c.Lane ? -1 : 1;
            // Резервирование: машина сразу попадает в список целевой полосы и видна остальным
            InsertSorted(best, c);
        }
    }

    /// <summary>Интервалы и время до контакта в целевой полосе, включая игрока и чужие резервы.</summary>
    private bool IsLaneSafe(TrafficCar c, int lane, out double followerLoss)
    {
        followerLoss = 0;
        double minGap = _cfg.MinGapM * Units.CmPerMeter;
        double ttc = _cfg.MinTimeToContact;
        TrafficCar ahead = null, behind = null;
        var list = _lanes[lane];
        int n = _laneCount[lane];
        int at = LowerBound(lane, c.S);
        for (int i = at; i < n; i++)
            if (!ReferenceEquals(list[i], c)) { ahead = list[i]; break; }
        for (int i = Math.Min(at, n) - 1; i >= 0; i--)
            if (!ReferenceEquals(list[i], c)) { behind = list[i]; break; }

        if (ahead != null && !GapOk(ahead.Rear - c.Front, c.Speed - ahead.Speed, c.Speed, minGap, ttc))
            return false;
        if (behind != null)
        {
            double gap = c.Rear - behind.Front;
            if (!GapOk(gap, behind.Speed - c.Speed, behind.Speed, minGap, ttc))
                return false;
            double after = Idm.Acceleration(behind.Speed, behind.DesiredSpeed, gap, behind.Speed - c.Speed, behind.Headway,
                minGap, behind.MaxAccel, behind.ComfortDecel, _cfg.MaxBrake * Units.CmPerMeter);
            if (after < -_cfg.SafeBrake * Units.CmPerMeter)
                return false;
            followerLoss = Math.Max(0, behind.Accel - after);
        }
        if (_hasPlayer && PlayerInLane(lane))
        {
            if (_player.S >= c.S)
            {
                if (!GapOk(_player.Rear - c.Front, c.Speed - _player.Speed, c.Speed, minGap, ttc))
                    return false;
            }
            else if (!GapOk(c.Rear - _player.Front, _player.Speed - c.Speed, _player.Speed, minGap, ttc))
                return false;
        }
        return true;
    }

    private static bool GapOk(double gap, double approach, double speed, double minGap, double ttc)
    {
        if (gap < minGap + speed * 0.35)
            return false;
        return approach <= 0 || gap / approach > ttc;
    }

    // --- Списки полос, отсортированные по S ---

    private int LowerBound(int lane, double s)
    {
        var list = _lanes[lane];
        int lo = 0, hi = _laneCount[lane];
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (list[mid].S <= s) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    private int IndexAfter(int lane, TrafficCar c)
    {
        int i = LowerBound(lane, c.S);
        return i;
    }

    private void SortLane(int lane)
    {
        var list = _lanes[lane];
        int n = _laneCount[lane];
        for (int i = 1; i < n; i++)
        {
            var c = list[i];
            int j = i - 1;
            while (j >= 0 && list[j].S > c.S)
            {
                list[j + 1] = list[j];
                j--;
            }
            list[j + 1] = c;
        }
    }

    private void InsertSorted(int lane, TrafficCar c)
    {
        var list = _lanes[lane];
        int n = _laneCount[lane]++;
        int j = n - 1;
        while (j >= 0 && list[j].S > c.S)
        {
            list[j + 1] = list[j];
            j--;
        }
        list[j + 1] = c;
    }

    private void RemoveFromLane(int lane, TrafficCar c)
    {
        var list = _lanes[lane];
        int n = _laneCount[lane];
        for (int i = 0; i < n; i++)
        {
            if (!ReferenceEquals(list[i], c))
                continue;
            for (int k = i; k < n - 1; k++)
                list[k] = list[k + 1];
            list[n - 1] = null;
            _laneCount[lane] = n - 1;
            return;
        }
    }
}
