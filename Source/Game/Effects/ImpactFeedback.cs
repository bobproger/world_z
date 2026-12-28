using System;
using FlaxEngine;
using Shashki.Core;
using Shashki.Platforms;
using Shashki.Session;
using Shashki.Vehicle;
using Shashki.View;

namespace Shashki.Effects
{
    /// <summary>Отклик на удары и скольжение: вмятины, искры, дым, толчок камеры, вибрация. Скорости и импульсы тел не трогает.</summary>
    public sealed class ImpactFeedback : IDisposable
    {
        private readonly RunWorld _world;
        private readonly CameraRig _rig;
        private readonly ParticlePool _particles;
        private readonly IDevice _device;
        private readonly GameSettings _settings;
        private double _smoke, _sparks, _vibrated;

        /// <summary>Связывает мир с эффектами.</summary>
        public ImpactFeedback(RunWorld world, CameraRig rig, ParticlePool particles, IDevice device, GameSettings settings)
        {
            _world = world;
            _rig = rig;
            _particles = particles;
            _device = device;
            _settings = settings;
        }

        /// <summary>Один удар, уже оценённый правилами.</summary>
        public void OnHit(ImpactReport report, Vector3 point, Vector3 normal, double closing)
        {
            float power = report.Class switch { ImpactClass.Fatal => 1, ImpactClass.Medium => 0.6f, ImpactClass.Light => 0.3f, _ => 0.1f };
            var drift = _world.Car.Velocity;
            _world.Car.Interpolate(1, out var position, out var orientation);
            var pose = new Transform(position, orientation);
            var local = Surface((Float3)pose.WorldToLocal(point), (Float3)pose.WorldToLocalVector(normal), out var along);
            GameLog.Info($"Удар: {report.Surface} {report.Class}, изменение скорости {report.DeltaKmh:0.0} км/ч, сближение {Units.CmsToKmh(closing):0.0} км/ч, место {local.X:0},{local.Y:0},{local.Z:0} см");
            if (report.Class >= ImpactClass.Light)
            {
                float depth = Mathf.Clamp((float)report.DeltaKmh * 0.42f, 2.0f, 15.0f);
                _world.Hero.AddDamage(local, report.Surface == ContactSurface.Barrier ? depth * 0.6f : depth);
                if (report.Class == ImpactClass.Fatal && report.Surface == ContactSurface.Traffic)
                {
                    // Сильный удар мнёт всю сторону, а не одну точку
                    _world.Hero.AddDamage(local + along * 52, depth * 0.8f);
                    _world.Hero.AddDamage(local - along * 52, depth * 0.7f);
                }
                _rig.LookAtHit(local);
                if (report.Surface == ContactSurface.Traffic)
                    _world.Cars.AddDamage(report.Car.Slot, point, depth);
                _particles.ChipBurst(point, drift, 3 + (int)(power * 9));
                for (int i = 0; i < 2 + power * 5; i++)
                    _particles.Puff(point + normal * (10 + 22 * i), drift * (0.55f + 0.08f * i), 40 + 42 * power, 0.8f + power * 0.6f, 0.30f + power * 0.22f);
            }
            _particles.SparkBurst(point, drift, normal, 5 + (int)(power * 24), 160 + 320 * power);
            _rig.Kick(0.25 + power * 0.75);
            Vibrate(20 + (int)(power * 130), 0.35f + power * 0.65f);
        }

        /// <summary>Переносит точку контакта на поверхность кузова: за шаг физики на скорости она успевает уйти внутрь на десятки сантиметров.</summary>
        private Float3 Surface(Float3 local, Float3 normal, out Float3 along)
        {
            float width = (float)_world.Car.Spec.WidthCm * 0.5f, length = (float)_world.Car.Spec.LengthCm * 0.5f;
            local.Y = Mathf.Clamp(local.Y, 38, 78);
            if (Mathf.Abs(normal.Z) > Mathf.Abs(normal.X))
            {
                along = Float3.Right;
                return new Float3(Mathf.Clamp(local.X, -width * 0.8f, width * 0.8f), local.Y, Mathf.Sign(local.Z) * length);
            }
            along = Float3.Forward;
            return new Float3(Mathf.Sign(local.X) * width, local.Y, Mathf.Clamp(local.Z, -length * 0.85f, length * 0.85f));
        }

        /// <summary>Длящиеся эффекты: искры вдоль ограждения и дым заблокированных или сорванных шин.</summary>
        public void Update(float dt, SessionPhase phase)
        {
            if (dt <= 0)
                return;
            _vibrated -= dt;
            var car = _world.Car;
            if (_world.Scraping)
            {
                _sparks += dt * Mathf.Clamp((float)Math.Abs(car.Telemetry.SpeedKmh) * 0.35f, 4, 34);
                float side = car.Position.X < 0 ? -1 : 1;
                while (_sparks >= 1)
                {
                    _sparks -= 1;
                    _particles.SparkBurst(car.Position + new Vector3(side * 91, 48, 150 - 60 * (float)_sparks), car.Velocity, new Vector3(-side, 0.3f, 0), 1, 190);
                }
                Vibrate(28, 0.25f);
            }
            var t = car.Telemetry;
            bool slide = t.WheelsOnGround > 0 && Math.Abs(t.SpeedKmh) > 12 && (t.MaxLongitudinalSlip > 0.45 || t.MaxLateralSlip > 0.24);
            if (!slide)
            {
                _smoke = 0;
                return;
            }
            _smoke += dt * 16;
            while (_smoke >= 1)
            {
                _smoke -= 1;
                int wheel = _particles.Alive & 1;
                var at = HeroVisual.RestPosition(2 + wheel);
                at.Y = 8;
                _particles.Puff(_world.Hero.Root.Transform.LocalToWorld(at), car.Velocity * 0.25f, 60, 0.9f, 0.45f);
            }
        }

        /// <inheritdoc />
        public void Dispose() { }

        private void Vibrate(int ms, float strength)
        {
            if (!_settings.Vibration || _vibrated > 0)
                return;
            _vibrated = Math.Max(0.09, ms / 1000.0);
            _device.Vibrate(ms, strength);
        }
    }
}
