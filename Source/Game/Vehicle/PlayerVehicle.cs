using System;
using FlaxEngine;
using Shashki.Core;
using Object = FlaxEngine.Object;

namespace Shashki.Vehicle
{
    /// <summary>Показания машины после последнего шага. Скорости в км/ч, ускорения в долях g, углы в градусах, ход подвески в см.</summary>
    public struct VehicleTelemetry
    {
        public double SpeedKmh, Rpm, Load, LongitudinalG, LateralG, SteerDeg, YawRateDeg, HeadingDeg, RollDeg, PitchDeg, MaxLongitudinalSlip, MaxLateralSlip;
        public int Gear, WheelsOnGround, ShiftCount;
        public double BrakeInput, ThrottleInput;
        public bool Reversing, AbsActive, Stuck;
    }

    /// <summary>Удар кузова игрока, готовый к оценке игровыми правилами.</summary>
    public struct BodyContact
    {
        public PhysicsColliderActor Other;
        /// <summary>Полный импульс контакта, кг·см/с.</summary>
        public double Impulse;
        /// <summary>Скорость сближения вдоль нормали, см/с.</summary>
        public double Closing;
        public Vector3 Point, Normal;
    }

    /// <summary>
    /// Машина игрока на <see cref="WheeledVehicle"/>. В PhysX включена одна передача, а кривую момента, коробку и торможение двигателем
    /// считает <see cref="Powertrain"/>: нужный момент на колёсах каждый шаг пересчитывается в момент двигателя PhysX (ADR-0004).
    /// </summary>
    public sealed class PlayerVehicle : IDisposable
    {
        private const float PxGear = 16.0f;            // передача 4.0 x главная пара 4.0, не меняются через API Flax
        private const float PxMaxRpm = 45000, PxDamping = 0.15f, PxInertia = 0.004f;
        private const double AbsSlip = 0.16, ReverseTopCms = 420, ReverseHold = 0.35;

        private readonly VehicleSpec _spec;
        private readonly Powertrain _engine;
        private readonly SteeringModel _steering;
        private readonly WheeledVehicle _car;
        private readonly SphereCollider[] _wheels = new SphereCollider[4];
        private readonly WheeledVehicle.WheelState[] _states = new WheeledVehicle.WheelState[4];
        private readonly Vector3[] _wheelRest = new Vector3[4];
        private readonly JsonAsset _surface;
        private readonly double _maxBrakeTorque;
        private readonly BodyContact[] _contacts = new BodyContact[8];
        private WheeledVehicle.EngineSettings _px;
        private Vector3 _previousPosition, _position, _lastVelocity;
        private Quaternion _previousOrientation, _orientation;
        private readonly double[] _abs = { 1, 1 };
        private double _reverseTimer;
        private readonly StuckWatch _stuck = new();
        private readonly float[] _wheelRoll = new float[4], _previousWheelRoll = new float[4], _jounce = new float[4], _previousJounce = new float[4];

        /// <summary>Создаёт физическую машину под родителем и сразу ставит её на колёса.</summary>
        public PlayerVehicle(Actor parent, VehicleSpec spec)
        {
            _spec = spec.Validate();
            _engine = new Powertrain(spec);
            _steering = new SteeringModel(spec);
            _surface = GamePhysics.Surface(0.10f, 0.50f); // с кузовом потока среднее 0,3: бампер пружинит, и после лёгкого удара остаётся зазор для объезда
            _px = new WheeledVehicle.EngineSettings { MOI = PxInertia, MaxTorque = 0, MaxRotationSpeed = PxMaxRpm };
            double radius = spec.WheelRadiusCm / 100, total = spec.MassKg * spec.MaxDecelerationG * 9.81 * radius;
            _maxBrakeTorque = total;
            _car = new WheeledVehicle
            {
                Name = "Машина игрока", Layer = GameLayers.Player, OverrideMass = true, Mass = (float)spec.MassKg, UseCCD = true,
                LinearDamping = 0, AngularDamping = 0.05f, StartAwake = true, MaxAngularVelocity = 12,
                UseReverseAsBrake = false, UseAnalogSteering = true, DriveType = WheeledVehicle.DriveTypes.Drive4W,
                Engine = _px,
                Gearbox = new WheeledVehicle.GearboxSettings { AutoGear = false, ForwardGearsRatios = 1, SwitchTime = 0, ClutchStrength = 60 },
                Differential = new WheeledVehicle.DifferentialSettings
                {
                    Type = WheeledVehicle.DifferentialTypes.LimitedSlip4W, FrontRearSplit = 0.40f, FrontLeftRightSplit = 0.5f, RearLeftRightSplit = 0.5f,
                    CentreBias = 1.3f, FrontBias = 1.3f, RearBias = 1.3f,
                },
                DriveControl = InstantControls(),
            };
            new MeshCollider { Name = "Оболочка кузова", Layer = GameLayers.Player, Parent = _car, CollisionData = GameAssets.Load<CollisionData>("Game/Cars/hull_hero"), Material = _surface };
            var wheels = new WheeledVehicle.Wheel[4];
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                var rest = HeroVisual.RestPosition(i);
                // Движок сортирует колёса по Z быстрой сортировкой: крошечный сдвиг левых сохраняет порядок «левое, правое»
                rest.Z += (i & 1) == 0 ? 0.05f : 0;
                _wheels[i] = new SphereCollider { Name = "Колесо " + i, Layer = GameLayers.Wheels, Parent = _car, Radius = (float)spec.WheelRadiusCm, LocalPosition = rest };
                _wheelRest[i] = rest;
                wheels[i] = new WheeledVehicle.Wheel
                {
                    Mass = (float)spec.WheelMassKg, Radius = (float)spec.WheelRadiusCm, Width = (float)spec.WheelWidthCm, Collider = _wheels[i],
                    MaxSteerAngle = front ? (float)spec.MaxSteerDeg : 0, DampingRate = 0.05f,
                    // Два независимых контура: передний через тормоз, задний через ручник PhysX - иначе АБС ослабляла бы обе оси сразу
                    MaxBrakeTorque = front ? (float)(total * spec.FrontBrakeShare * 0.5) : 0, MaxHandBrakeTorque = front ? 0 : (float)(total * (1 - spec.FrontBrakeShare) * 0.5),
                    SprungMassMultiplier = SuspensionMultiplier(spec), SuspensionDampingRate = (float)spec.DampingRatio,
                    SuspensionMaxRaise = (float)spec.SuspensionTravelUpCm, SuspensionMaxDrop = (float)spec.SuspensionTravelDownCm, SuspensionForceOffset = -28,
                    TireLateralStiffness = 19, TireLateralMax = 2, TireLongitudinalStiffness = 5000, TireFrictionScale = front ? 1.20f : 1.28f,
                };
            }
            _car.Wheels = wheels;
            _car.AntiRollBars = new[]
            {
                new WheeledVehicle.AntiRollBar { Axle = 0, Stiffness = 26000 },
                new WheeledVehicle.AntiRollBar { Axle = 1, Stiffness = 20000 },
            };
            _car.CollisionEnter += OnCollisionEnter;
            _car.CollisionExit += OnCollisionExit;
            _car.Parent = parent;
            Physics.FlushRequests();
            _car.CenterOfMassOffset = new Float3(0, (float)spec.CenterOfMassHeightCm, CenterOfMassZ(spec)) - (Float3)_car.CenterOfMass;
            Reset(0, 0, 0);
        }

        /// <summary>Паспорт машины.</summary>
        public VehicleSpec Spec => _spec;
        /// <summary>Физическое тело.</summary>
        public RigidBody Body => _car;
        /// <summary>Настройки руления: чувствительность и помощь.</summary>
        public SteeringModel Steering => _steering;
        /// <summary>Скорость чужого тела до текущего шага: по ней считается сближение при ударе.</summary>
        public Func<PhysicsColliderActor, Vector3> VelocityBeforeStep;
        /// <summary>Показания после последнего шага.</summary>
        public VehicleTelemetry Telemetry;
        /// <summary>Контакты с ограждением, которые ещё не закончились.</summary>
        public int BarrierContacts { get; private set; }
        /// <summary>Удары последнего шага.</summary>
        public int ContactCount { get; private set; }
        /// <summary>Удар по номеру, действителен до следующего шага.</summary>
        public ref readonly BodyContact Contact(int i) => ref _contacts[i];
        /// <summary>Положение после последнего шага, без интерполяции.</summary>
        public Vector3 Position => _position;
        /// <summary>Скорость тела, см/с.</summary>
        public Vector3 Velocity => _lastVelocity;

        /// <summary>Ставит машину на дорогу неподвижно или с начальной скоростью вдоль дороги.</summary>
        public void Reset(double x, double z, double speedCms)
        {
            ContactCount = 0;
            BarrierContacts = 0;
            _abs[0] = _abs[1] = 1;
            _reverseTimer = 0;
            _stuck.Reset();
            _car.Position = new Vector3((float)x, 0.5f, (float)z);
            _car.Orientation = Quaternion.Identity;
            _car.LinearVelocity = new Vector3(0, 0, (float)speedCms);
            _car.AngularVelocity = Vector3.Zero;
            _car.ClearInput();
            // Движок двигает коллайдеры колёс вместе с подвеской, а Setup берёт их место за исходное: без возврата клиренс уплывал бы с каждым заездом
            for (int i = 0; i < 4; i++)
            {
                _wheels[i].LocalPosition = _wheelRest[i];
                _wheels[i].LocalOrientation = Quaternion.Identity;
            }
            _car.Setup(); // пересоздаёт состояние колёс и двигателя PhysX: после аварии ничего не тянется в новый заезд
            _car.CurrentGear = 1;
            _car.SetThrottle(1);
            _car.WakeUp();
            _engine.Reset();
            _engine.SnapToSpeed(speedCms / _spec.WheelRadiusCm);
            _steering.Reset();
            _lastVelocity = _car.LinearVelocity;
            Telemetry = default;
            Telemetry.Rpm = _engine.Rpm;
            Telemetry.Gear = _engine.Gear;
            ReadPose();
            Array.Clear(_wheelRoll, 0, 4);
            Array.Clear(_jounce, 0, 4);
            SnapInterpolation();
        }

        /// <summary>Сдвиг начала координат: переносит тело и историю интерполяции на одинаковое расстояние.</summary>
        public void ShiftOrigin(double dz)
        {
            var shift = new Vector3(0, 0, (float)dz);
            _car.Position += shift;
            _position += shift;
            _previousPosition += shift;
        }

        /// <summary>Перед шагом физики: педали и руль превращаются в моменты.</summary>
        public void BeforeStep(double h, in DriverInput raw)
        {
            var input = raw.Clamped();
            ContactCount = 0;
            var velocity = _car.LinearVelocity;
            var forward = _car.Transform.Forward;
            double speed = Vector3.Dot(velocity, forward);
            double heading = Math.Atan2(forward.X, forward.Z), yaw = _car.AngularVelocity.Y;

            // Стоя с нажатым тормозом, машина после паузы сдаёт назад: из угла у ограждения можно выехать без перезапуска
            if (input.Brake > 0.5 && input.Throttle < 0.05 && speed < 60)
                _reverseTimer += h;
            else if (input.Brake < 0.05 || input.Throttle >= 0.05)
                _reverseTimer = 0;
            bool reverse = _reverseTimer > ReverseHold;
            if (reverse != Telemetry.Reversing)
            {
                Telemetry.Reversing = reverse;
                _car.CurrentGear = reverse ? -1 : 1;
            }

            double angle = _steering.Step(h, input.Steer, speed, heading, yaw);
            _car.SetSteering((float)(angle / _spec.MaxSteerDeg));

            double wheelRad = Math.Max(0, speed) / _spec.WheelRadiusCm;
            _engine.Step(h, reverse ? 0 : input.Throttle, wheelRad);

            double wanted, brake, pedal = 0;
            if (reverse)
            {
                wanted = speed > -ReverseTopCms ? _spec.TorqueAt(1800) * 0.5 * _spec.GearRatios[0] * _spec.FinalDrive : 0;
                brake = 0;
            }
            else
            {
                wanted = _engine.DriveTorqueNm;
                brake = _engine.EngineBrakeTorqueNm / _maxBrakeTorque;
                pedal = input.Brake;
                // Ниже пешеходной скорости без газа двигатель машину не тянет, держит тормоз
                if (input.Throttle < 0.01 && speed < 40)
                    brake = Math.Max(brake, 0.2);
            }
            DrivePhysX(wanted, reverse ? PxGear * 0.25f : PxGear);
            Telemetry.AbsActive = false;
            _car.SetBrake((float)Math.Clamp(brake + pedal * AbsFactor(h, 0, pedal, speed), 0, 1));
            _car.SetHandbrake((float)Math.Clamp(brake + pedal * AbsFactor(h, 1, pedal, speed), 0, 1));

            // Аэродинамика ½ρCdA·v² и качение; Н -> кг·см/с²
            double v = velocity.Length / 100.0;
            double drag = 0.5 * 1.2 * _spec.DragAreaM2 * v * v + (v > 0.3 ? _spec.RollingResistance * _spec.MassKg * 9.81 : 0);
            if (v > 0.05)
                _car.AddForce(velocity / velocity.Length * (float)(-drag * 100));

            Telemetry.Stuck = _stuck.Step(h, input.Throttle, Units.CmsToKmh(speed));
            Telemetry.SteerDeg = angle;
            Telemetry.BrakeInput = input.Brake;
            Telemetry.ThrottleInput = input.Throttle;
        }

        /// <summary>После шага физики: снимает показания и готовит позы для интерполяции.</summary>
        public void AfterStep(double h)
        {
            _previousPosition = _position;
            _previousOrientation = _orientation;
            Array.Copy(_wheelRoll, _previousWheelRoll, 4);
            Array.Copy(_jounce, _previousJounce, 4);
            ReadPose();

            var velocity = _car.LinearVelocity;
            var acceleration = (velocity - _lastVelocity) / (float)h;
            _lastVelocity = velocity;
            var transform = _car.Transform;
            double speed = Vector3.Dot(velocity, transform.Forward);
            Telemetry.SpeedKmh = Units.CmsToKmh(speed);
            Telemetry.LongitudinalG = Vector3.Dot(acceleration, transform.Forward) / Units.GravityCm;
            Telemetry.LateralG = Vector3.Dot(acceleration, transform.Right) / Units.GravityCm;
            Telemetry.Rpm = _engine.Rpm;
            Telemetry.Load = _engine.Load;
            Telemetry.Gear = Telemetry.Reversing ? -1 : _engine.Gear;
            Telemetry.ShiftCount = _engine.ShiftCount;
            Telemetry.YawRateDeg = _car.AngularVelocity.Y * Mathf.RadiansToDegrees;
            Telemetry.HeadingDeg = Math.Atan2(transform.Forward.X, transform.Forward.Z) * Mathf.RadiansToDegrees;
            Telemetry.PitchDeg = Math.Asin(Mathf.Clamp(transform.Forward.Y, -1, 1)) * Mathf.RadiansToDegrees;
            Telemetry.RollDeg = Math.Asin(Mathf.Clamp(transform.Right.Y, -1, 1)) * Mathf.RadiansToDegrees;

            double maxLong = 0, maxLat = 0;
            int ground = 0;
            for (int i = 0; i < 4; i++)
            {
                _car.GetWheelState(i, out _states[i]);
                ref readonly var s = ref _states[i];
                if (!s.IsInAir)
                    ground++;
                maxLong = Math.Max(maxLong, Math.Abs(s.LongitudinalSlip));
                maxLat = Math.Max(maxLat, Math.Abs(s.LateralSlip));
                _jounce[i] = s.IsInAir ? Mathf.Lerp(_jounce[i], -(float)_spec.SuspensionTravelDownCm, 0.3f) : Mathf.Clamp(s.SuspensionOffset, -(float)_spec.SuspensionTravelDownCm, (float)_spec.SuspensionTravelUpCm);
                _wheelRoll[i] = s.RotationAngle;
            }
            Telemetry.WheelsOnGround = ground;
            Telemetry.MaxLongitudinalSlip = maxLong;
            Telemetry.MaxLateralSlip = maxLat;
        }

        /// <summary>Переносит видимую машину в промежуточное положение между двумя шагами.</summary>
        /// <param name="alpha">Доля текущего шага, 0..1.</param>
        public void Present(HeroVisual visual, float alpha)
        {
            Interpolate(alpha, out var position, out var orientation);
            visual.Root.Transform = new Transform(position, orientation);
            float steer = (float)Telemetry.SteerDeg;
            for (int i = 0; i < 4; i++)
            {
                var center = HeroVisual.RestPosition(i);
                center.Y += Mathf.Lerp(_previousJounce[i], _jounce[i], alpha);
                float roll = _previousWheelRoll[i] + Mathf.UnwindDegrees(_wheelRoll[i] - _previousWheelRoll[i]) * alpha;
                visual.SetWheel(i, center, i < 2 ? _states[i].SteerAngle : 0, -roll);
            }
            visual.SetSteering((float)(steer / _spec.MaxSteerDeg * 420));
            visual.SetGauges((float)Math.Abs(Telemetry.SpeedKmh), (float)Telemetry.Rpm);
            visual.FollowDamage();
        }

        /// <summary>Поза между двумя последними шагами.</summary>
        public void Interpolate(float alpha, out Vector3 position, out Quaternion orientation)
        {
            position = Vector3.Lerp(_previousPosition, _position, alpha);
            orientation = Quaternion.Slerp(_previousOrientation, _orientation, alpha);
        }

        /// <summary>Убирает машину со сцены.</summary>
        public void Dispose()
        {
            _car.CollisionEnter -= OnCollisionEnter;
            _car.CollisionExit -= OnCollisionExit;
            Object.Destroy(_car);
            Object.Destroy(_surface);
        }

        /// <summary>
        /// Момент двигателя PhysX, дающий нужный момент на колёсах. Газ PhysX всегда полный, иначе включается его собственное
        /// торможение; внутренние потери 0.15·ω и встроенная кривая 0.8–1.0–0.8 компенсируются.
        /// </summary>
        private void DrivePhysX(double wheelTorqueNm, float gear)
        {
            double omega = Math.Max(0, _car.EngineRotationSpeed) * Math.PI / 30, share = Math.Min(1, omega / (PxMaxRpm * Math.PI / 30));
            double curve = share < 0.33 ? 0.8 + 0.2 * share / 0.33 : 1.0 - 0.2 * (share - 0.33) / 0.67;
            _px.MaxTorque = (float)((wheelTorqueNm / gear + PxDamping * omega) / curve);
            _car.Engine = _px;
        }

        /// <summary>Антиблокировка оси: держит проскальзывание около заданного, чтобы колёса сохраняли и торможение, и боковую силу.</summary>
        private double AbsFactor(double h, int axle, double pedal, double speed)
        {
            double slip = -Math.Min(_states[axle * 2].LongitudinalSlip, _states[axle * 2 + 1].LongitudinalSlip);
            bool working = pedal > 0.05 && speed > 250;
            double rate = working && slip > AbsSlip ? Math.Max(-14, (AbsSlip - slip) * 60) : 5;
            _abs[axle] = Math.Clamp(_abs[axle] + rate * h, 0.35, 1);
            Telemetry.AbsActive |= working && _abs[axle] < 0.98;
            return _abs[axle];
        }

        private void OnCollisionEnter(Collision c)
        {
            if (c.OtherActor && c.OtherActor.Layer == GameLayers.Barrier)
                BarrierContacts++;
            if (ContactCount == _contacts.Length)
                return;
            var normal = c.Impulse.Length > 0.001f ? Vector3.Normalize(c.Impulse) : Vector3.Up;
            // Скорости в событии Flax уже после решения удара, поэтому сближение считается по скоростям до шага
            var other = c.OtherActor && VelocityBeforeStep != null ? VelocityBeforeStep(c.OtherActor) : Vector3.Zero;
            _contacts[ContactCount++] = new BodyContact
            {
                Other = c.OtherActor, Impulse = c.Impulse.Length, Closing = Math.Abs(Vector3.Dot(_lastVelocity - other, normal)), Normal = normal,
                Point = c.ContactsCount > 0 ? c.Contacts[0].Point : _car.Position,
            };
        }

        private void OnCollisionExit(Collision c)
        {
            if (c.OtherActor && c.OtherActor.Layer == GameLayers.Barrier)
                BarrierContacts = Math.Max(0, BarrierContacts - 1);
        }

        private void ReadPose()
        {
            _position = _car.Position;
            _orientation = _car.Orientation;
        }

        private void SnapInterpolation()
        {
            _previousPosition = _position;
            _previousOrientation = _orientation;
            Array.Copy(_wheelRoll, _previousWheelRoll, 4);
            Array.Copy(_jounce, _previousJounce, 4);
        }

        private static float CenterOfMassZ(VehicleSpec spec)
            => HeroLayout.AxleRear + (HeroLayout.AxleFront - HeroLayout.AxleRear) * (float)spec.FrontWeightShare;

        /// <summary>Flax считает жёсткость как 49·m: нужная частота получается множителем подрессоренной массы.</summary>
        private static float SuspensionMultiplier(VehicleSpec spec)
        {
            double w = 2 * Math.PI * spec.SuspensionHz;
            return (float)(w * w / 49.0);
        }

        private static WheeledVehicle.DriveControlSettings InstantControls()
        {
            // Сглаживание ввода делает Shashki.Core: здесь оно отключено большими скоростями нарастания
            const float fast = 1000;
            return new WheeledVehicle.DriveControlSettings
            {
                RiseRateAcceleration = fast, FallRateAcceleration = fast, RiseRateBrake = fast, FallRateBrake = fast, RiseRateHandBrake = fast, FallRateHandBrake = fast,
                RiseRateSteer = fast, FallRateSteer = fast, SteerVsSpeed = new[] { new WheeledVehicle.SteerControl { Speed = 1000, Steer = 1 } },
            };
        }
    }
}
