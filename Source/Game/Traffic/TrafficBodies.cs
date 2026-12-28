using System;
using System.Collections.Generic;
using FlaxEngine;
using Shashki.Core;
using Object = FlaxEngine.Object;

namespace Shashki.Traffic
{
    /// <summary>
    /// Физические тела попутных машин. Рядом с игроком тело есть у каждой, но пока удара не было, оно следует за симуляцией потока скоростью,
    /// а не переносом: масса участвует в ударе, и импульс считает PhysX. После удара машина отдаётся физике целиком.
    /// </summary>
    public sealed class TrafficBodies : IDisposable
    {
        private const double NearAhead = 12000, NearBehind = 6000, Hysteresis = 1500;
        private const float SkidRadius = 20, Hover = 0.6f;

        private sealed class Slot
        {
            public RigidBody Body;
            public MeshCollider Hull;
            public readonly SphereCollider[] Skids = new SphereCollider[4];
            public int Type = -1;
            public bool Live;
            public double Wrecked;
            public Vector3 Velocity, PreviousPosition, Position;
            public Quaternion PreviousOrientation, Orientation;
        }

        private readonly EmptyActor _root;
        private readonly TrafficSimulation _sim;
        private readonly Slot[] _slots;
        private readonly CollisionData[] _hulls;
        private readonly Dictionary<PhysicsColliderActor, int> _owners = new();
        private readonly JsonAsset _shell, _skid;
        private readonly bool[] _crashQueue;
        private double _origin;

        /// <summary>Создаёт тела для всех слотов потока; в сцене физики живут только ближние.</summary>
        public TrafficBodies(Actor parent, TrafficSimulation sim, int capacity)
        {
            _sim = sim;
            _root = new EmptyActor { Name = "Тела потока", Parent = parent };
            _shell = GamePhysics.Surface(0.10f, 0.10f); // бампер по бамперу скользит и не тянет машину за собой; по асфальту среднее около 0,55
            _skid = GamePhysics.Surface(0.02f, 0.02f, true); // опоры только держат вес, сцепление колёс считает WreckGrip
            _hulls = new CollisionData[TrafficCatalog.Looks.Length];
            for (int i = 0; i < _hulls.Length; i++)
                _hulls[i] = GameAssets.Load<CollisionData>("Game/Cars/hull_" + TrafficCatalog.Looks[i].Name);
            _slots = new Slot[capacity];
            _crashQueue = new bool[capacity];
            for (int i = 0; i < capacity; i++)
                _slots[i] = Create(i);
            sim.Spawned += OnSpawned;
            sim.Despawned += OnDespawned;
        }

        /// <summary>Сколько тел сейчас участвует в физике.</summary>
        public int LiveCount { get; private set; }

        /// <summary>Номер слота по коллайдеру или -1.</summary>
        public int SlotOf(PhysicsColliderActor collider) => collider && _owners.TryGetValue(collider, out int slot) ? slot : -1;

        /// <summary>Скорость тела до текущего шага физики.</summary>
        public Vector3 VelocityBeforeStep(PhysicsColliderActor collider)
        {
            int slot = SlotOf(collider);
            return slot < 0 ? Vector3.Zero : _slots[slot].Velocity;
        }

        /// <summary>Управляет ли машиной физика.</summary>
        public bool IsPhysical(int slot) => _slots[slot].Live && _sim.Car(slot).State == TrafficState.Crashed;

        /// <summary>Поза разбитой машины между шагами.</summary>
        public void Pose(int slot, float alpha, out Vector3 position, out Quaternion orientation)
        {
            var s = _slots[slot];
            position = Vector3.Lerp(s.PreviousPosition, s.Position, alpha);
            orientation = Quaternion.Slerp(s.PreviousOrientation, s.Orientation, alpha);
        }

        /// <summary>Задаёт положение начала координат на дороге, см.</summary>
        public void SetOrigin(double originS) => _origin = originS;

        /// <summary>Сдвигает тела вместе с началом координат.</summary>
        public void ShiftOrigin(double dz, double originS)
        {
            _origin = originS;
            var shift = new Vector3(0, 0, (float)dz);
            foreach (var s in _slots)
            {
                if (!s.Live)
                    continue;
                s.Body.Position += shift;
                s.Position += shift;
                s.PreviousPosition += shift;
            }
        }

        /// <summary>Перед шагом физики: включает ближние тела и задаёт им скорость, ведущую в точку симуляции.</summary>
        public void BeforeStep(double h, double playerS)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var car = _sim.Car(i);
                var s = _slots[i];
                if (!car.Active)
                    continue;
                double d = car.S - playerS, extra = s.Live ? Hysteresis : 0;
                bool near = d < NearAhead + extra && d > -NearBehind - extra;
                if (near != s.Live && (near || car.State != TrafficState.Crashed || d < -NearBehind - extra))
                    SetLive(s, car, near);
                if (!s.Live)
                    continue;
                if (car.State == TrafficState.Crashed)
                {
                    Roll(s, h);
                    continue;
                }
                float inv = (float)(1 / h);
                var target = new Vector3((float)car.X, Hover, (float)(car.S - _origin));
                s.Velocity = (target - s.Body.Position) * inv;
                s.Body.LinearVelocity = s.Velocity;
                float yaw = (float)Heading(car), now = Mathf.Atan2(s.Body.Transform.Forward.X, s.Body.Transform.Forward.Z);
                s.Body.AngularVelocity = new Vector3(0, Mathf.Clamp((yaw - now) * inv, -6, 6), 0);
            }
        }

        /// <summary>После шага: разбитые машины сообщают потоку своё настоящее положение, вторичные удары превращают соседей в разбитые.</summary>
        public void AfterStep()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_crashQueue[i])
                {
                    _crashQueue[i] = false;
                    Crash(i);
                }
                var s = _slots[i];
                if (!s.Live)
                    continue;
                s.PreviousPosition = s.Position;
                s.PreviousOrientation = s.Orientation;
                s.Position = s.Body.Position;
                s.Orientation = s.Body.Orientation;
                var car = _sim.Car(i);
                if (car.State != TrafficState.Crashed)
                    continue;
                s.Velocity = s.Body.LinearVelocity;
                _sim.SetPhysicalState(car, _origin + s.Position.Z, s.Position.X, s.Velocity.Z, s.Velocity.X);
            }
        }

        /// <summary>Отдаёт машину физике. Скорость и вращение от удара уже посчитаны решателем и не меняются.</summary>
        public void Crash(int slot)
        {
            var car = _sim.Car(slot);
            var s = _slots[slot];
            if (!car.Active || car.State == TrafficState.Crashed || !s.Live)
                return;
            _sim.MarkCrashed(car);
            s.Wrecked = 0;
            s.Body.EnableGravity = true;
            s.Body.AngularDamping = 0.4f;
            s.Velocity = s.Body.LinearVelocity;
        }

        /// <summary>Колёса разбитой машины: держат вбок и тормозят. На боку и в воздухе не действуют.</summary>
        private void Roll(Slot s, double h)
        {
            s.Wrecked += h;
            var pose = s.Body.Transform;
            if (pose.Up.Y < 0.75f || pose.Translation.Y > 14)
                return;
            var look = TrafficCatalog.Looks[s.Type];
            Vector3 velocity = s.Body.LinearVelocity, spin = s.Body.AngularVelocity, along = pose.Forward, across = pose.Right;
            if (velocity.LengthSquared + spin.LengthSquared * 1e4 < 1)
                return; // стоит: пусть физика её усыпит
            var local = s.Body.CenterOfMass;
            var center = pose.LocalToWorld(local);
            double brake = WreckGrip.Brake(s.Wrecked), share = s.Body.Mass * 0.5;
            for (int axle = 0; axle < 2; axle++)
            {
                var arm = along * ((axle == 0 ? look.AxleFront : look.AxleRear) - (float)local.Z);
                var v = velocity + Vector3.Cross(spin, arm);
                var force = WreckGrip.Axle(Vector3.Dot(v, along), Vector3.Dot(v, across), share, brake, h);
                s.Body.AddForceAtPosition(along * (float)force.Along + across * (float)force.Across, center + arm);
            }
        }

        /// <summary>Курс машины потока, рад: направление скорости с учётом перестроения.</summary>
        public static double Heading(TrafficCar car) => Math.Atan2(car.LateralSpeed, Math.Max(car.Speed, 300));

        /// <inheritdoc />
        public void Dispose()
        {
            _sim.Spawned -= OnSpawned;
            _sim.Despawned -= OnDespawned;
            Object.Destroy(_root);
            Object.Destroy(_shell);
            Object.Destroy(_skid);
        }

        private Slot Create(int index)
        {
            var body = new RigidBody
            {
                Name = "Тело " + index, Layer = GameLayers.Traffic, OverrideMass = true, Mass = 1400, EnableGravity = false, StartAwake = true, UseCCD = false,
                LinearDamping = 0, AngularDamping = 0.05f, MaxAngularVelocity = 12, IsActive = false, Parent = _root,
            };
            var s = new Slot { Body = body, Hull = new MeshCollider { Name = "Кузов", Layer = GameLayers.Traffic, Parent = body, Material = _shell, CollisionData = _hulls[0] } };
            _owners[s.Hull] = index;
            for (int i = 0; i < 4; i++)
            {
                s.Skids[i] = new SphereCollider { Name = "Опора " + i, Layer = GameLayers.Traffic, Parent = body, Radius = SkidRadius, Material = _skid };
                _owners[s.Skids[i]] = index;
            }
            // Подписка живёт столько же, сколько тело: слот известен заранее, на каждый удар память не выделяется
            body.CollisionEnter += c => OnCollision(index, c);
            return s;
        }

        private void OnCollision(int slot, Collision c)
        {
            var other = c.OtherActor;
            if (!other || other.Layer != GameLayers.Traffic)
                return; // удары с игроком оценивает сессия: она решает, выбит ли автомобиль из потока
            int second = SlotOf(other);
            if (second < 0 || c.Impulse.Length < 1400 * 60)
                return;
            bool a = _sim.Car(slot).State == TrafficState.Crashed, b = _sim.Car(second).State == TrafficState.Crashed;
            if (a != b)
                _crashQueue[a ? second : slot] = true;
        }

        private void OnSpawned(TrafficCar car)
        {
            var s = _slots[car.Slot];
            if (s.Live)
                SetLive(s, car, false);
            if (s.Type == car.TypeIndex)
                return;
            s.Type = car.TypeIndex;
            var look = TrafficCatalog.Looks[car.TypeIndex];
            s.Hull.CollisionData = _hulls[car.TypeIndex];
            s.Body.Mass = (float)car.MassKg;
            for (int i = 0; i < 4; i++)
                s.Skids[i].LocalPosition = new Vector3(((i & 1) == 0 ? -1 : 1) * (look.Track * 0.5f - 12), SkidRadius, i < 2 ? look.AxleFront : look.AxleRear);
        }

        private void OnDespawned(TrafficCar car)
        {
            _crashQueue[car.Slot] = false;
            if (_slots[car.Slot].Live)
                SetLive(_slots[car.Slot], car, false);
        }

        private void SetLive(Slot s, TrafficCar car, bool live)
        {
            s.Live = live;
            LiveCount += live ? 1 : -1;
            if (live)
            {
                s.Body.EnableGravity = false;
                s.Body.AngularDamping = 0.05f;
                s.Position = s.PreviousPosition = new Vector3((float)car.X, Hover, (float)(car.S - _origin));
                s.Orientation = s.PreviousOrientation = Quaternion.Euler(0, (float)Heading(car) * Mathf.RadiansToDegrees, 0);
                s.Body.Position = s.Position;
                s.Body.Orientation = s.Orientation;
            }
            s.Body.IsActive = live;
            if (!live)
                return;
            s.Body.LinearVelocity = new Vector3((float)car.LateralSpeed, 0, (float)car.Speed);
            s.Body.AngularVelocity = Vector3.Zero;
        }
    }
}
