using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FlaxEngine;
using Shashki.Core;
using Shashki.Road;
using Shashki.Vehicle;

namespace Shashki.Diagnostics
{
    /// <summary>
    /// Испытания машины игрока на пустой дороге с записью телеметрии: подвеска в покое, разгон, торможение с одинаковых скоростей, накат,
    /// перестроение, касание ограждения и удар в стоящую машину. Шаг тот же, что в игре; ключ <c>-out=папка</c> сохраняет CSV и сводку.
    /// </summary>
    public sealed class VehicleTest : Script
    {
        private readonly List<Func<IEnumerator<bool>>> _tests = new();
        private readonly StringBuilder _summary = new();
        private RoadCollision _road;
        private PlayerVehicle _car;
        private HeroVisual _visual;
        private RigidBody _target;
        private IEnumerator<bool> _running;
        private StringBuilder _csv;
        private DriverInput _input;
        private string _name, _folder;
        private int _next;
        private double _time, _impulse, _closing;

        /// <inheritdoc />
        public override void OnStart()
        {
            GamePhysics.TakeControl();
            _folder = LaunchArgs.Get("out");
            _road = new RoadCollision(Actor.Parent, new RoadSpec().Validate(), 400000);
            _car = new PlayerVehicle(Actor.Parent, new VehicleSpec());
            _visual = new HeroVisual(Actor.Parent, GameLayers.Default);
            _tests.Add(Settle);
            _tests.Add(Accelerate);
            foreach (var v in new[] { 60, 100, 150 })
                _tests.Add(() => Brake(v));
            _tests.Add(Coast);
            foreach (var v in new[] { 60, 100, 160, 200 })
                _tests.Add(() => LaneChange(v));
            _tests.Add(Bumps);
            _tests.Add(Barrier);
            _tests.Add(() => Crash(100, 1400, true));
            _tests.Add(() => Crash(12, 1400, false));
        }

        /// <inheritdoc />
        public override void OnUpdate()
        {
            for (int i = 0; i < 60; i++)
            {
                if (_running == null || !_running.MoveNext())
                {
                    Finish();
                    if (_next == _tests.Count)
                    {
                        if (_folder != null)
                            File.WriteAllText(_folder + "/vehicle.txt", _summary.ToString());
                        GameLog.Info("VEHICLE-TEST DONE");
                        Engine.RequestExit();
                        Enabled = false;
                        return;
                    }
                    _time = 0;
                    _impulse = _closing = 0;
                    _input = default;
                    _csv = new StringBuilder("t;v_kmh;x_cm;z_m;y_cm;long_g;lat_g;steer_deg;yaw_deg_s;heading_deg;roll_deg;pitch_deg;rpm;gear;long_slip;lat_slip;ground;brake;throttle;abs\n");
                    _running = _tests[_next++]();
                }
            }
            _car.Present(_visual, 1);
        }

        /// <inheritdoc />
        public override void OnDestroy()
        {
            _car?.Dispose();
            _road?.Dispose();
            _visual?.Dispose();
        }

        private void Finish()
        {
            if (_name != null && _folder != null)
                File.WriteAllText(_folder + "/" + _name + ".csv", _csv.ToString());
            _name = null;
        }

        private bool Step()
        {
            _car.BeforeStep(GamePhysics.Step, _input);
            GamePhysics.Advance();
            _car.AfterStep(GamePhysics.Step);
            for (int i = 0; i < _car.ContactCount; i++)
            {
                ref readonly var c = ref _car.Contact(i);
                _impulse = Math.Max(_impulse, c.Impulse);
                _closing = Math.Max(_closing, c.Closing);
            }
            if (_car.Position.Z > 300000)
                _car.ShiftOrigin(-300000);
            _time += GamePhysics.Step;
            ref var t = ref _car.Telemetry;
            _csv.Append(string.Format(CultureInfo.InvariantCulture, "{0:F3};{1:F2};{2:F1};{3:F2};{4:F2};{5:F3};{6:F3};{7:F2};{8:F2};{9:F2};{10:F2};{11:F2};{12:F0};{13};{14:F3};{15:F3};{16};{17:F2};{18:F2};{19}\n",
                _time, t.SpeedKmh, _car.Position.X, _car.Position.Z / 100, _car.Position.Y, t.LongitudinalG, t.LateralG, t.SteerDeg, t.YawRateDeg, t.HeadingDeg, t.RollDeg, t.PitchDeg, t.Rpm, t.Gear,
                t.MaxLongitudinalSlip, t.MaxLateralSlip, t.WheelsOnGround, t.BrakeInput, t.ThrottleInput, t.AbsActive ? 1 : 0));
            return true;
        }

        private void Report(FormattableString text)
        {
            var line = FormattableString.Invariant(text);
            _summary.AppendLine(line);
            GameLog.Info("VEHICLE " + line);
        }

        private IEnumerator<bool> Settle()
        {
            _name = "settle";
            _car.Reset(0, 0, 0);
            double low = 1e9, high = -1e9;
            while (_time < 4)
            {
                yield return Step();
                if (_time > 2)
                {
                    low = Math.Min(low, _car.Position.Y);
                    high = Math.Max(high, _car.Position.Y);
                }
            }
            Report($"settle: y={_car.Position.Y:F2} cm, ripple={high - low:F3} cm, wheels={_car.Telemetry.WheelsOnGround}, drift_z={_car.Position.Z:F2} cm");
        }

        private IEnumerator<bool> Accelerate()
        {
            _name = "accelerate";
            _car.Reset(0, 0, 0);
            double t60 = 0, t100 = 0, t200 = 0, peak = 0;
            while (_time < 60 && t200 == 0)
            {
                _input.Throttle = 1;
                yield return Step();
                double v = _car.Telemetry.SpeedKmh;
                peak = Math.Max(peak, _car.Telemetry.LongitudinalG);
                if (t60 == 0 && v >= 60) t60 = _time;
                if (t100 == 0 && v >= 100) t100 = _time;
                if (t200 == 0 && v >= 200) t200 = _time;
            }
            int shifts = _car.Telemetry.ShiftCount;
            double top = 0;
            for (double end = _time + 50; _time < end;)
            {
                yield return Step();
                top = Math.Max(top, _car.Telemetry.SpeedKmh);
            }
            Report($"accelerate: 0-60={t60:F2} s, 0-100={t100:F2} s, 0-200={t200:F2} s, peak={peak:F2} g, shifts={shifts}, top={top:F0} km/h");
        }

        private IEnumerator<bool> Cruise(double kmh, double seconds)
        {
            _car.Reset(-175, 0, Units.KmhToCms(kmh));
            while (_time < seconds)
            {
                _input.Throttle = Math.Clamp((kmh - _car.Telemetry.SpeedKmh) * 0.4 + 0.12, 0, 1);
                yield return Step();
            }
        }

        private IEnumerator<bool> Brake(double kmh)
        {
            _name = "brake" + kmh;
            for (var c = Cruise(kmh, 2); c.MoveNext();)
                yield return true;
            _input = new DriverInput { Brake = 1 };
            double from = _car.Position.Z, start = _time, v0 = _car.Telemetry.SpeedKmh, peak = 0, dive = 0;
            while (_car.Telemetry.SpeedKmh > 1 && _time < start + 15)
            {
                yield return Step();
                peak = Math.Min(peak, _car.Telemetry.LongitudinalG);
                dive = Math.Min(dive, _car.Telemetry.PitchDeg);
            }
            double ideal = Math.Pow(v0 / 3.6, 2) / (2 * 9.81 * _car.Spec.MaxDecelerationG);
            Report($"brake: {v0:F1}-0 km/h in {(_car.Position.Z - from) / 100:F1} m, {_time - start:F2} s, peak={peak:F2} g, dive={dive:F2} deg, ideal={ideal:F1} m, heading={_car.Telemetry.HeadingDeg:F2} deg");
        }

        private IEnumerator<bool> Coast()
        {
            _name = "coast";
            for (var c = Cruise(100, 2); c.MoveNext();)
                yield return true;
            _input = default;
            double v0 = _car.Telemetry.SpeedKmh, start = _time;
            while (_time < start + 5)
                yield return Step();
            Report($"coast: {v0:F1} -> {_car.Telemetry.SpeedKmh:F1} km/h in 5 s, mean={(_car.Telemetry.SpeedKmh - v0) / 3.6 / 5 / 9.81:F3} g");
        }

        private IEnumerator<bool> LaneChange(double kmh)
        {
            _name = "lane" + kmh;
            for (var c = Cruise(kmh, 2); c.MoveNext();)
                yield return true;
            double x0 = _car.Position.X, start = _time, lateral = 0, roll = 0, heading = 0, cross = 0, extreme = 0, slip = 0;
            // Полный жест вправо, пока не пройдено 60 % полосы, затем палец отпущен
            while (_time < start + 6)
            {
                _input.Steer = cross == 0 && _car.Position.X - x0 < 210 ? 1 : 0;
                if (_input.Steer == 0 && cross == 0)
                    cross = _time - start;
                _input.Throttle = Math.Clamp((kmh - _car.Telemetry.SpeedKmh) * 0.4 + 0.12, 0, 1);
                yield return Step();
                lateral = Math.Max(lateral, Math.Abs(_car.Telemetry.LateralG));
                roll = Math.Max(roll, Math.Abs(_car.Telemetry.RollDeg));
                heading = Math.Max(heading, Math.Abs(_car.Telemetry.HeadingDeg));
                extreme = Math.Max(extreme, _car.Position.X - x0);
                slip = Math.Max(slip, _car.Telemetry.MaxLateralSlip);
            }
            Report($"lane change {kmh} km/h: 210 cm in {cross:F2} s, final dx={_car.Position.X - x0:F0} cm, max dx={extreme:F0} cm, lat={lateral:F2} g, roll={roll:F2} deg, heading={heading:F1} deg, residual={_car.Telemetry.HeadingDeg:F2} deg, slip={slip:F3}");
        }

        private IEnumerator<bool> Bumps()
        {
            _name = "bumps";
            var strips = new EmptyActor { Name = "Неровности", Parent = Actor.Parent };
            for (int i = 0; i < 6; i++)
                new BoxCollider { Layer = GameLayers.Road, Parent = strips, Size = new Float3(700, 6, 40), Position = new Vector3(i % 2 == 0 ? -500 : 150, 0, 9000 + i * 900) };
            for (var c = Cruise(80, 2); c.MoveNext();)
                yield return true;
            double start = _time, up = 0, down = 0, roll = 0;
            int air = 0;
            while (_time < start + 6)
            {
                _input.Throttle = Math.Clamp((80 - _car.Telemetry.SpeedKmh) * 0.4 + 0.12, 0, 1);
                yield return Step();
                up = Math.Max(up, _car.Position.Y);
                down = Math.Min(down, _car.Position.Y);
                roll = Math.Max(roll, Math.Abs(_car.Telemetry.RollDeg));
                air += _car.Telemetry.WheelsOnGround < 4 ? 1 : 0;
            }
            Report($"bumps 3 cm at 80 km/h: y {down:F2}..{up:F2} cm, roll={roll:F2} deg, steps with a wheel in air={air}, rest y={_car.Position.Y:F2} cm, contacts dv={Units.CmsToKmh(_impulse / _car.Spec.MassKg):F1} km/h");
            Destroy(strips);
        }

        private IEnumerator<bool> Barrier()
        {
            _name = "barrier";
            for (var c = Cruise(100, 1.5); c.MoveNext();)
                yield return true;
            double start = _time, spin = 0, v0 = _car.Telemetry.SpeedKmh;
            while (_time < start + 6)
            {
                _input = new DriverInput { Steer = _time < start + 3.5 ? 0.7 : 0, Throttle = 0.3 };
                yield return Step();
                spin = Math.Max(spin, Math.Abs(_car.Telemetry.HeadingDeg));
            }
            Report($"barrier: {v0:F0} -> {_car.Telemetry.SpeedKmh:F0} km/h, dv={Units.CmsToKmh(_impulse / _car.Spec.MassKg):F1} km/h, closing={Units.CmsToKmh(_closing):F1} km/h, max heading={spin:F1} deg, x={_car.Position.X:F0} cm");
        }

        private IEnumerator<bool> Crash(double kmh, double mass, bool brakes)
        {
            _name = "crash" + kmh;
            for (var c = Cruise(kmh, 1.5); c.MoveNext();)
                yield return true;
            _target = new RigidBody { Name = "Препятствие", Layer = GameLayers.Traffic, OverrideMass = true, Mass = (float)mass, Position = new Vector3(-150, 5, _car.Position.Z + 2500), Parent = Actor.Parent };
            new MeshCollider { Layer = GameLayers.Traffic, Parent = _target, CollisionData = GameAssets.Load<CollisionData>("Game/Cars/hull_sedan") };
            double start = _time, y = 0, zTarget = _target.Position.Z, v0 = _car.Telemetry.SpeedKmh;
            while (_time < start + 8)
            {
                _input = new DriverInput { Throttle = _impulse > 0 ? 0 : Math.Clamp((kmh - _car.Telemetry.SpeedKmh) * 0.4 + 0.12, 0, 1), Brake = _impulse > 0 && brakes ? 0.4 : 0 };
                yield return Step();
                y = Math.Max(y, _car.Position.Y);
            }
            Report($"crash {kmh} km/h: dv={Units.CmsToKmh(_impulse / _car.Spec.MassKg):F1} km/h, closing={Units.CmsToKmh(_closing):F1} km/h, end={_car.Telemetry.SpeedKmh:F1} km/h, max y={y:F1} cm, target moved {(_target.Position.Z - zTarget) / 100:F1} m, roll={_car.Telemetry.RollDeg:F1} deg");
            Destroy(_target);
        }
    }
}
