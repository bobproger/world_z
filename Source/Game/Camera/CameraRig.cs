using System;
using FlaxEngine;
using Shashki.Core;
using Shashki.Session;
using Shashki.Vehicle;

namespace Shashki.View
{
    /// <summary>Что снимает камера.</summary>
    public enum CameraScene
    {
        /// <summary>Медленный облёт стоящей машины.</summary>
        Menu,
        /// <summary>Езда: погоня, капот или салон.</summary>
        Drive,
        /// <summary>Облёт после аварии.</summary>
        Crash,
    }

    /// <summary>
    /// Камера игры. Всё движение считается от времени симуляции: на паузе dt = 0, и камера стоит. Угол обзора ограничен,
    /// дрожание от подвески в вид не попадает, потому что погоня берёт положение кузова через пружину.
    /// </summary>
    public sealed class CameraRig
    {
        private static readonly Float3 HoodEye = new(0, 107, 92);
        private const float Clearance = 45, NarrowestHorizontal = 62;

        private readonly Camera _camera;
        private readonly RunWorld _world;
        private readonly ChaseCamera _chase = new(new CameraConfig());
        private double _lift, _orbit, _shake, _shakeTime, _pitch, _roll, _crashX, _crashY, _crashZ;
        private bool _snap = true;

        /// <summary>Камера уже стоит на сцене; здесь только управление.</summary>
        public CameraRig(Camera camera, RunWorld world)
        {
            _camera = camera;
            _world = world;
            world.Shifted += dz => _chase.ShiftOrigin(dz);
        }

        /// <summary>Режим вида в заезде.</summary>
        public CameraMode Mode { get; private set; } = CameraMode.Chase;

        /// <summary>Положение камеры вдоль дороги, см.</summary>
        public double EyeS => _world.Origin.ToAbsolute(_camera.Position.Z);

        /// <summary>Положение камеры в мире.</summary>
        public Vector3 Eye => _camera.Position;

        /// <summary>Переключает вид. Камера сразу встаёт на место: пролёт сквозь кузов недопустим.</summary>
        public void SetMode(CameraMode mode)
        {
            Mode = mode;
            Snap();
        }

        /// <summary>Следующий кадр без сглаживания: телепорт, старт, смена вида.</summary>
        public void Snap()
        {
            _snap = true;
            _chase.Snap();
            _lift = 0;
        }

        /// <summary>Толчок камеры от удара, 0..1.</summary>
        public void Kick(double strength) => _shake = Math.Min(1, Math.Max(_shake, strength));

        /// <summary>Обновляет вид. dt - время симуляции за кадр.</summary>
        public void Update(CameraScene scene, float alpha, double dt)
        {
            _world.Car.Interpolate(alpha, out var position, out var orientation);
            bool cabin = scene == CameraScene.Drive && Mode == CameraMode.Cabin;
            if (cabin != _world.Hero.CabinView)
                _world.Hero.SetCabinView(cabin);
            _camera.NearPlane = cabin ? 6 : 12;
            _world.Hero.SetClose(scene != CameraScene.Drive || Mode != CameraMode.Chase);
            var t = _world.Car.Telemetry;
            switch (scene)
            {
            case CameraScene.Menu:
                Menu(position, dt);
                break;
            case CameraScene.Crash:
                Crash(position, orientation, dt);
                break;
            default:
                if (Mode == CameraMode.Chase)
                    Chase(position, t, dt);
                else
                    Mounted(position, orientation, t, dt, cabin);
                break;
            }
            Shake(dt);
            _snap = false;
        }

        private void Menu(Vector3 car, double dt)
        {
            _orbit += dt * 0.10;
            // Взгляд всегда вдоль потока: сзади-слева и сбоку, появление машин позади не видно
            double angle = 0.62 + 0.34 * Math.Sin(_orbit), distance = 590 + 40 * Math.Sin(_orbit * 0.7);
            var eye = car + new Vector3((float)(-Math.Sin(angle) * distance), (float)(128 + 26 * Math.Sin(_orbit * 0.5)), (float)(-Math.Cos(angle) * distance));
            Look(eye, car + new Vector3(-95, 62, 60), 40);
        }

        private void Chase(Vector3 car, in VehicleTelemetry t, double dt)
        {
            double heading = t.HeadingDeg * Math.PI / 180;
            _chase.Step(dt, car.X, 0, car.Z, heading, Units.KmhToCms(t.SpeedKmh), t.LongitudinalG);
            double x = Math.Clamp(_chase.X, _world.Road.LeftBarrierX + Clearance, _world.Road.RightBarrierX - Clearance);
            double need = Obstacle(x, _chase.Y, _world.Origin.ToAbsolute(_chase.Z));
            // Вверх быстро, обратно плавно: крыша фургона позади не должна закрыть дорогу
            _lift = _snap ? need : Smooth.Exp(_lift, need, dt, need > _lift ? 0.09 : 0.7);
            var eye = new Vector3((float)x, (float)(_chase.Y + _lift), (float)_chase.Z);
            Look(eye, new Vector3((float)_chase.LookX, (float)(_chase.LookY + _lift * 0.5), (float)_chase.LookZ), (float)_chase.Fov);
        }

        private void Mounted(Vector3 position, Quaternion orientation, in VehicleTelemetry t, double dt, bool cabin)
        {
            var euler = orientation.EulerAngles;
            double pitch = Mathf.UnwindDegrees(euler.X) * 0.7, roll = Mathf.UnwindDegrees(euler.Z) * 0.6;
            _pitch = _snap ? pitch : Smooth.Exp(_pitch, pitch, dt, 0.10);
            _roll = _snap ? roll : Smooth.Exp(_roll, roll, dt, 0.10);
            float fov = (float)((cabin ? 50 : 56) + 7 * Math.Clamp(t.SpeedKmh / 220, 0, 1));
            _camera.Position = position + Vector3.Transform(cabin ? HeroLayout.DriverEye : HoodEye, orientation);
            _camera.Orientation = Quaternion.Euler((float)_pitch + (cabin ? 2.5f : 3.5f), euler.Y, (float)_roll);
            _camera.FieldOfView = Fov(fov);
        }

        private void Crash(Vector3 car, Quaternion orientation, double dt)
        {
            if (_snap || _crashZ == 0)
            {
                _orbit = 0;
                _crashX = _camera.Position.X;
                _crashY = _camera.Position.Y;
                _crashZ = _camera.Position.Z - car.Z;
            }
            _orbit += dt;
            double side = car.X > (_world.Road.LeftBarrierX + _world.Road.RightBarrierX) * 0.5 ? -1 : 1, a = 0.35 + _orbit * 0.22;
            double tx = Math.Clamp(car.X + side * Math.Sin(a) * 620, _world.Road.LeftBarrierX + Clearance, _world.Road.RightBarrierX - Clearance), tz = -Math.Cos(a) * 620;
            _crashX = Smooth.Exp(_crashX, tx, dt, 0.8);
            _crashY = Smooth.Exp(_crashY, 215, dt, 0.8);
            _crashZ = Smooth.Exp(_crashZ, tz, dt, 0.6);
            double lift = Obstacle(_crashX, _crashY, _world.Origin.ToAbsolute(car.Z + _crashZ));
            _lift = Smooth.Exp(_lift, lift, dt, 0.12);
            Look(new Vector3((float)_crashX, (float)(_crashY + _lift), (float)(car.Z + _crashZ)), car + new Vector3(0, 60, 0), 52);
        }

        /// <summary>Начало облёта после аварии.</summary>
        public void BeginCrash() => _crashZ = 0;

        /// <summary>На сколько поднять камеру, чтобы она не оказалась внутри машины потока.</summary>
        private double Obstacle(double x, double y, double s)
        {
            double lift = 0;
            var traffic = _world.Traffic;
            for (int i = 0; i < traffic.Capacity; i++)
            {
                var c = traffic.Car(i);
                if (!c.Active)
                    continue;
                double ds = Math.Abs(c.S - s) - c.Length * 0.5, dx = Math.Abs(c.X - x) - c.Width * 0.5;
                if (ds > 260 || dx > 90)
                    continue;
                double roof = c.TypeIndex == 3 ? 262 : 195;
                double weight = Math.Clamp((260 - ds) / 180, 0, 1) * Math.Clamp((90 - dx) / 60, 0, 1);
                lift = Math.Max(lift, (roof - y) * weight);
            }
            return lift;
        }

        private void Look(Vector3 eye, Vector3 target, float fov)
        {
            _camera.Position = eye;
            _camera.Orientation = Quaternion.LookRotation(Vector3.Normalize(target - eye), Vector3.Up);
            _camera.FieldOfView = Fov(fov);
        }

        /// <summary>На узком экране вертикальный угол растёт, чтобы по горизонтали помещались соседние полосы.</summary>
        private static float Fov(float vertical)
        {
            var size = Screen.Size;
            float aspect = size.Y > 1 ? size.X / size.Y : 2;
            float narrow = 2 * Mathf.Atan(Mathf.Tan(NarrowestHorizontal * 0.5f * Mathf.DegreesToRadians) / aspect) * Mathf.RadiansToDegrees;
            return Mathf.Clamp(Mathf.Max(vertical, narrow), 30, 95);
        }

        private void Shake(double dt)
        {
            if (_shake < 0.004)
                return;
            _shakeTime += dt;
            _shake *= Math.Exp(-dt / 0.22);
            double a = _shake * _shake * 2.6;
            _camera.Orientation *= Quaternion.Euler((float)(Math.Sin(_shakeTime * 71) * a), (float)(Math.Sin(_shakeTime * 57 + 1) * a), (float)(Math.Sin(_shakeTime * 43 + 2) * a * 0.7));
        }
    }
}
