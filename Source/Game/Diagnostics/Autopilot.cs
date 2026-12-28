using System;
using FlaxEngine;
using Shashki.Core;
using Shashki.Session;

namespace Shashki.Diagnostics
{
    /// <summary>
    /// Водитель для проверок: перестраивается в свободную полосу и держит заданную скорость. Результат с ним не идёт в рекорд.
    /// Ключ <c>-pilot=скорость</c>; <c>-pilotmode=crash|touch|bump|side|barrier|brake</c> - нарочно врезаться сзади на полном газу,
    /// мягко коснуться бампера, толкнуть до остановки и упереться, ударить бортом, прижаться к ограждению, тормозить.
    /// </summary>
    public sealed class Autopilot : IInputSource
    {
        private readonly RunWorld _world;
        private int _lane = 1;
        private double _hold, _back;

        /// <summary>Создаёт водителя.</summary>
        public Autopilot(RunWorld world, double speedKmh)
        {
            _world = world;
            SpeedKmh = speedKmh;
        }

        /// <summary>Желаемая скорость, км/ч.</summary>
        public double SpeedKmh;
        /// <summary>Режим: null - аккуратная езда.</summary>
        public string Mode;

        /// <inheritdoc />
        public DriverInput Read(double dt)
        {
            var p = _world.Player;
            var road = _world.Road;
            double speed = Math.Max(p.Speed, 300);
            if (Mode == "brake")
                return new DriverInput { Brake = 1 };
            if (Mode == "barrier")
                return new DriverInput { Throttle = 0.7, Steer = 0.55 };
            if (Mode is "touch" or "bump" or "side")
                return Provoke(p, road, speed);
            if (_back > 0 || _world.Car.Telemetry.Stuck && Math.Abs(_world.Car.Telemetry.SpeedKmh) < StuckWatch.StandKmh)
                return BackOut(dt, p, road);
            _hold -= dt;
            int best = _lane;
            double bestTime = Free(_lane, p, speed) * 1.25 + 0.2;
            for (int lane = 0; lane < road.LaneCount; lane++)
            {
                if (lane == _lane || Math.Abs(lane - road.LaneAt(p.X)) > 1 || !SideClear(lane, p, speed))
                    continue;
                double time = Free(lane, p, speed);
                if (time > bestTime)
                {
                    best = lane;
                    bestTime = time;
                }
            }
            if (best != _lane && _hold <= 0)
            {
                _lane = best;
                _hold = 0.7;
            }
            if (Mode == "crash")
            {
                // Самая близкая машина впереди в своей полосе или в соседней - цель
                var target = _world.Traffic.Leader(road.LaneAt(p.X), p.S);
                double aim = target?.X ?? p.X;
                return new DriverInput { Throttle = 1, Steer = Steer(aim, p, speed) };
            }
            double free = Free(_lane, p, speed);
            double wanted = SpeedKmh;
            var lead = _world.Traffic.Leader(_lane, p.S);
            bool danger = false;
            if (lead != null)
            {
                double gap = Math.Max(0, lead.Rear - p.Front), closing = p.Speed - lead.Speed;
                double need = closing > 0 ? closing * closing / (2 * Math.Max(60, gap - 350)) : 0;
                danger = need > 330;
                if (gap < 1400 || free < 1.2)
                    wanted = Math.Min(wanted, Units.CmsToKmh(lead.Speed) + (gap - 700) * 0.03);
            }
            // Разбитая машина прямо перед бампером: сначала оторваться, потом объезжать
            for (int i = 0; i < _world.Traffic.Capacity && !danger; i++)
            {
                var c = _world.Traffic.Car(i);
                double gap = c.Rear - p.Front;
                danger = c.Active && c.State == TrafficState.Crashed && Math.Abs(c.X - p.X) < 185 && gap > -120 && gap < 260 && p.Speed > c.Speed - 80;
            }
            double kmh = Units.CmsToKmh(p.Speed);
            return new DriverInput
            {
                Steer = Steer(road.LaneCenterX(_lane), p, speed),
                Throttle = danger ? 0 : Math.Clamp((wanted - kmh) * 0.12, 0, 1),
                Brake = danger ? 1 : Math.Clamp((kmh - wanted - 6) * 0.05, 0, 0.7),
            };
        }

        /// <summary>Упёрлись в разбитую машину: сдаём назад, заодно поворачивая нос к соседней полосе.</summary>
        private DriverInput BackOut(double dt, in PlayerState p, RoadSpec road)
        {
            if (_back <= 0)
            {
                _back = 2.6;
                int own = road.LaneAt(p.X);
                _lane = own + (own == road.LaneCount - 1 ? -1 : 1);
                _hold = 3.5; // не возвращаться в занятую полосу сразу после выезда
            }
            _back -= dt;
            return new DriverInput { Brake = 1, Steer = -Math.Sign(road.LaneCenterX(_lane) - p.X) * 0.8 };
        }

        /// <summary>Нарочное касание: touch - догнать машину в своей полосе на 8 км/ч быстрее, bump - на 30, side - поравняться и резко взять в её сторону.</summary>
        private DriverInput Provoke(in PlayerState p, RoadSpec road, double speed)
        {
            bool behind = Mode != "side";
            TrafficCar target = null;
            double nearest = double.MaxValue;
            int own = road.LaneAt(p.X);
            for (int i = 0; i < _world.Traffic.Capacity; i++)
            {
                var c = _world.Traffic.Car(i);
                if (!c.Active || c.State == TrafficState.Crashed || Math.Abs(c.Lane - own) != (behind ? 0 : 1))
                    continue;
                double ahead = c.S - p.S;
                if (behind ? ahead > 0 && ahead < nearest : Math.Abs(ahead) < Math.Abs(nearest))
                {
                    nearest = ahead;
                    target = c;
                }
            }
            double goal, kmh = Units.CmsToKmh(p.Speed), x = road.LaneCenterX(own);
            if (target == null)
                goal = 80;
            else if (behind)
            {
                goal = Units.CmsToKmh(target.Speed) + Math.Clamp((target.Rear - p.Front) * 0.03, Mode == "bump" ? 30 : 8, 60);
                x = target.X;
            }
            else
            {
                goal = Units.CmsToKmh(target.Speed) + Math.Clamp((nearest - 30) * 0.06, -25, 60);
                if (Math.Abs(nearest) < 260)
                    x = target.X;
                // В своей полосе тоже едут: до удара бортом нельзя никого догнать
                var lead = _world.Traffic.Leader(own, p.S);
                if (lead != null && lead.Rear - p.Front < 1100)
                    goal = Math.Min(goal, Units.CmsToKmh(lead.Speed) - 6);
            }
            return new DriverInput { Steer = Steer(x, p, speed), Throttle = Math.Clamp((goal - kmh) * 0.15 + 0.1, 0, 1), Brake = Math.Clamp((kmh - goal - 2) * 0.08, 0, 0.8) };
        }

        /// <inheritdoc />
        public void Release() { }

        private static double Steer(double x, in PlayerState p, double speed) => Math.Clamp((x - p.X) / 260 - p.LateralSpeed / 900, -1, 1);

        /// <summary>Секунды до контакта в полосе с запасом.</summary>
        private double Free(int lane, in PlayerState p, double speed)
        {
            var lead = _world.Traffic.Leader(lane, p.S - 100);
            if (lead == null)
                return 30;
            double gap = lead.Rear - p.Front - 500, closing = Math.Max(150, speed - lead.Speed);
            return Math.Clamp(gap / closing, 0, 30);
        }

        private bool SideClear(int lane, in PlayerState p, double speed)
        {
            double x = _world.Road.LaneCenterX(lane);
            for (int i = 0; i < _world.Traffic.Capacity; i++)
            {
                var c = _world.Traffic.Car(i);
                if (!c.Active || (Math.Abs(c.X - x) > 230 && c.TargetLane != lane))
                    continue;
                double front = c.Rear - p.Front, back = p.Rear - c.Front;
                if (front < 250 && back < 250)
                    return false;
                if (front >= 250 && front / Math.Max(100, speed - c.Speed) < 1.0 && speed > c.Speed)
                    return false;
                if (back >= 250 && c.Speed > speed && back / (c.Speed - speed) < 1.5)
                    return false;
            }
            return true;
        }
    }
}
