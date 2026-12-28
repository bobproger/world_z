using System;
using FlaxEngine;
using Shashki.Core;
using Shashki.Road;
using Shashki.Traffic;
using Shashki.Vehicle;

namespace Shashki.Session
{
    /// <summary>
    /// Мир заезда: дорога, машина игрока, поток, очки и оценка ударов. Время двигается только вызовом <see cref="Step"/>,
    /// поэтому пауза не меняет ничего. Экран, звук и камера читают состояние отсюда и подписываются на события.
    /// </summary>
    public sealed class RunWorld : IDisposable
    {
        /// <summary>Порог сдвига начала координат, см: четыре сегмента по 150 м.</summary>
        private const double OriginThreshold = 60000;
        /// <summary>Место машины в меню: правая обочина.</summary>
        public const double ParkedX = 826;

        private readonly RoadCollision _collision;
        private readonly SpawnDirector _director;
        private bool _parked;
        private double _barrierTime;

        /// <summary>Собирает мир под родителем. Всё, что понадобится в заезде, создаётся здесь.</summary>
        public RunWorld(Actor parent, ulong seed, int segmentsAhead)
        {
            Road = new RoadSpec().Validate();
            var config = TrafficCatalog.Config(Road);
            Origin = new FloatingOrigin(Road.SegmentLengthCm, OriginThreshold);
            View = new RoadView(parent, Road, seed, segmentsAhead, 1);
            _collision = new RoadCollision(parent, Road);
            Car = new PlayerVehicle(parent, new VehicleSpec());
            Hero = new HeroVisual(parent, GameLayers.Default);
            Traffic = new TrafficSimulation(Road, config);
            _director = new SpawnDirector(Traffic, seed);
            Bodies = new TrafficBodies(parent, Traffic, config.Capacity);
            Cars = new TrafficView(parent, Traffic, Bodies, config.Capacity);
            Score = new ScoreSystem(new ScoreConfig());
            Judge = new CrashJudge(new CrashConfig(), Car.Spec.MassKg);
            Car.VelocityBeforeStep = Bodies.VelocityBeforeStep;
        }

        /// <summary>Паспорт дороги.</summary>
        public RoadSpec Road { get; }
        /// <summary>Кольцо сегментов улицы.</summary>
        public RoadView View { get; }
        /// <summary>Физическая машина игрока.</summary>
        public PlayerVehicle Car { get; }
        /// <summary>Видимая машина игрока.</summary>
        public HeroVisual Hero { get; }
        /// <summary>Симуляция потока.</summary>
        public TrafficSimulation Traffic { get; }
        /// <summary>Тела потока.</summary>
        public TrafficBodies Bodies { get; }
        /// <summary>Видимые машины потока.</summary>
        public TrafficView Cars { get; }
        /// <summary>Очки заезда.</summary>
        public ScoreSystem Score { get; }
        /// <summary>Оценка ударов.</summary>
        public CrashJudge Judge { get; }
        /// <summary>Перенос начала координат.</summary>
        public FloatingOrigin Origin { get; }
        /// <summary>Положение игрока на дороге после последнего шага.</summary>
        public PlayerState Player;
        /// <summary>Касается ли кузов ограждения прямо сейчас.</summary>
        public bool Scraping { get; private set; }
        /// <summary>Число сдвигов начала координат за заезд.</summary>
        public int OriginShifts { get; private set; }
        /// <summary>Номер шага с начала заезда.</summary>
        public long Steps { get; private set; }

        /// <summary>Удар: оценка, точка и нормаль в мире, скорость сближения в см/с.</summary>
        public event Action<ImpactReport, Vector3, Vector3, double> Hit;
        /// <summary>Мир сдвинут вдоль Z на указанное расстояние.</summary>
        public event Action<double> Shifted;

        /// <summary>Готовит новый заезд: пустая дорога рядом с игроком, поток впереди, машина уже едет в своей полосе.</summary>
        public void Restart(ulong seed, double cruiseKmh, int lane)
        {
            Clear(seed);
            _parked = false;
            double speed = Units.KmhToCms(cruiseKmh);
            Car.Reset(Road.LaneCenterX(lane), 0, speed);
            // Колёса и двигатель PhysX раскручиваются до показа, чтобы в первом кадре не было клевка
            for (int i = 0; i < 90; i++)
            {
                Car.BeforeStep(GamePhysics.Step, Cruise(cruiseKmh));
                GamePhysics.Advance();
                Car.AfterStep(GamePhysics.Step);
            }
            ReadPlayer();
            _director.Prewarm(Player, 90);
            Settle();
        }

        /// <summary>Ставит машину на обочину для меню; поток едет мимо.</summary>
        public void Park(ulong seed)
        {
            Clear(seed);
            _parked = true;
            Car.Reset(ParkedX, 0, 0);
            ReadPlayer();
            _director.Prewarm(Player, 20);
            Settle();
        }

        /// <summary>Ввод, который держит скорость и полосу без игрока.</summary>
        public DriverInput Cruise(double kmh) => new() { Throttle = Math.Clamp((kmh - Car.Telemetry.SpeedKmh) * 0.25 + 0.12, 0, 1), Brake = Car.Telemetry.SpeedKmh > kmh + 8 ? 0.2 : 0 };

        /// <summary>Один шаг мира.</summary>
        /// <param name="input">Управление игрока.</param>
        /// <param name="scoring">Начислять ли очки и оценивать ли удары: в отсчёте и после аварии - нет.</param>
        public void Step(in DriverInput input, bool scoring)
        {
            const double h = GamePhysics.Step;
            Steps++;
            Traffic.Step(h, Player);
            _director.Step(h, Player);
            Bodies.BeforeStep(h, Player.S);
            Car.BeforeStep(h, input);
            GamePhysics.Advance();
            Car.AfterStep(h);
            Judge.Step(h);
            HandleContacts(scoring);
            Bodies.AfterStep();
            Cars.AfterStep();
            ReadPlayer();
            if (scoring && !Judge.RunEnded)
                Score.Step(h, Player, Traffic);
            ShiftOrigin();
        }

        /// <summary>Расставляет видимые объекты между двумя шагами. Очередь перестановки сегментов ограничена, чтобы не было рывка.</summary>
        public void Present(float alpha, float dt, double eyeS)
        {
            Car.Present(Hero, alpha);
            Cars.Present(alpha, dt, eyeS);
            View.Update(Player.S, 1);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Cars.Dispose();
            Bodies.Dispose();
            Hero.Dispose();
            Car.Dispose();
            _collision.Dispose();
            View.Dispose();
        }

        private void Clear(ulong seed)
        {
            for (int i = 0; i < Traffic.Capacity; i++)
                Traffic.Despawn(Traffic.Car(i));
            Traffic.Clear();
            _director.Reset(seed);
            Score.Reset();
            Judge.Reset();
            Origin.Reset();
            OriginShifts = 0;
            Steps = 0;
            Scraping = false;
            _barrierTime = 0;
            Bodies.SetOrigin(0);
            Cars.SetOrigin(0);
            View.SetOrigin(0);
        }

        private void Settle()
        {
            View.Reset(Player.S);
            Bodies.BeforeStep(GamePhysics.Step, Player.S);
            Cars.AfterStep();
            Cars.AfterStep();
            Car.Present(Hero, 1);
            Cars.Present(1, 0, Player.S);
        }

        private void ReadPlayer()
        {
            var p = Car.Position;
            var v = Car.Velocity;
            Player = new PlayerState
            {
                S = Origin.ToAbsolute(p.Z), X = _parked ? 5000 : p.X, Speed = v.Z, LateralSpeed = v.X, Length = Car.Spec.LengthCm, Width = Car.Spec.WidthCm,
            };
        }

        private void HandleContacts(bool scoring)
        {
            for (int i = 0; i < Car.ContactCount; i++)
            {
                ref readonly var contact = ref Car.Contact(i);
                int slot = Bodies.SlotOf(contact.Other);
                bool barrier = contact.Other && contact.Other.Layer == GameLayers.Barrier;
                if (slot < 0 && !barrier)
                    continue;
                var car = slot >= 0 ? Traffic.Car(slot) : null;
                var report = scoring
                    ? Judge.Impact(barrier ? ContactSurface.Barrier : ContactSurface.Traffic, car?.Id ?? default, contact.Impulse, contact.Closing)
                    : new ImpactReport(Units.CmsToKmh(contact.Impulse / Car.Spec.MassKg) > 2 ? ImpactClass.Light : ImpactClass.None, barrier ? ContactSurface.Barrier : ContactSurface.Traffic, Units.CmsToKmh(contact.Impulse / Car.Spec.MassKg), false, car?.Id ?? default);
                if (scoring)
                    Score.OnContact(car);
                // Чирканье не выбивает машину из потока, ощутимый удар отдаёт её физике
                if (car != null && Units.CmsToKmh(contact.Impulse / Car.Spec.MassKg) > 1.5)
                    Bodies.Crash(slot);
                if (report.Class != ImpactClass.None)
                    Hit?.Invoke(report, contact.Point, contact.Normal, contact.Closing);
            }
            // Событие выхода приходит с опозданием на шаг, поэтому трение считается только при заметной скорости
            Scraping = Car.BarrierContacts > 0 && Math.Abs(Car.Telemetry.SpeedKmh) > 8;
            _barrierTime = Scraping ? _barrierTime + GamePhysics.Step : 0;
            if (scoring && _barrierTime > 0.25 && Judge.Scrape(GamePhysics.Step))
                Hit?.Invoke(new ImpactReport(ImpactClass.Fatal, ContactSurface.Barrier, 0, true, default), Car.Position, Vector3.Right, 0);
        }

        private void ShiftOrigin()
        {
            double dz = Origin.Update(Car.Position.Z);
            if (dz == 0)
                return;
            OriginShifts++;
            Car.ShiftOrigin(dz);
            Bodies.ShiftOrigin(dz, Origin.OriginS);
            Cars.SetOrigin(Origin.OriginS);
            View.SetOrigin(Origin.OriginS);
            Shifted?.Invoke(dz);
        }
    }
}
