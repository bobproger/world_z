using System;
using FlaxEngine;
using Shashki.Core;
using Shashki.Vehicle;
using Object = FlaxEngine.Object;

namespace Shashki.Traffic
{
    /// <summary>
    /// Видимые машины потока. На каждый слот симуляции - один набор актёров, при новом появлении меняются только модель, краска, номер и огни.
    /// Материалы общие: восемь состояний ламп, палитра краски и шестнадцать номеров, поэтому видеокарта рисует одинаковые части пачками.
    /// </summary>
    public sealed class TrafficView : IDisposable
    {
        private const double WheelDistance = 16500, ContactShadowDistance = 14000;
        private const float BlinkHz = 1.5f;

        private sealed class Slot
        {
            public EmptyActor Root;
            public StaticModel Body, Contact;
            public readonly StaticModel[] Wheels = new StaticModel[4];
            public int Type = -1, Lamps = -1, PartsSlot = -1;
            public bool WheelsShown, ContactShown;
            public DamageSkin Skin;
            public double S, X, PreviousS, PreviousX;
            public float Yaw, PreviousYaw, Pitch, Roll, Phase;
        }

        private readonly EmptyActor _root;
        private readonly TrafficSimulation _sim;
        private readonly TrafficBodies _bodies;
        private readonly Slot[] _slots;
        private readonly Model[] _models, _wheelModels;
        private readonly MaterialInstance[] _paints, _lamps = new MaterialInstance[8], _plates = new MaterialInstance[16];
        private readonly DamageSkin[] _skins = new DamageSkin[4];
        private int _nextSkin;
        private double _origin;
        private float _clock;

        /// <summary>Создаёт актёров под все слоты сразу: во время заезда новых объектов не появляется.</summary>
        public TrafficView(Actor parent, TrafficSimulation sim, TrafficBodies bodies, int capacity)
        {
            _sim = sim;
            _bodies = bodies;
            _root = new EmptyActor { Name = "Поток", Parent = parent };
            int types = TrafficCatalog.Looks.Length;
            _models = new Model[types];
            _wheelModels = new Model[types];
            for (int i = 0; i < types; i++)
            {
                _models[i] = GameAssets.Load<Model>("Game/Cars/car_" + TrafficCatalog.Looks[i].Name);
                _wheelModels[i] = GameAssets.Load<Model>("Game/Cars/wheel_" + TrafficCatalog.Looks[i].Name);
            }
            _paints = new MaterialInstance[TrafficCatalog.Paints.Length];
            for (int i = 0; i < _paints.Length; i++)
            {
                _paints[i] = GameAssets.Instance("Paint");
                _paints[i].SetParameterValue("Color", TrafficCatalog.Paints[i].Color);
                _paints[i].SetParameterValue("Finish", TrafficCatalog.Paints[i].Finish);
            }
            for (int i = 0; i < _lamps.Length; i++)
            {
                _lamps[i] = GameAssets.Instance("Parts");
                new CarLamps { Daytime = 1, Tail = 0.15f, Brake = i & 1, Left = (i >> 1) & 1, Right = (i >> 2) & 1 }.Apply(_lamps[i]);
            }
            for (int i = 0; i < _plates.Length; i++)
            {
                _plates[i] = GameAssets.Instance("Plate");
                _plates[i].SetParameterValue("Plate", (float)i);
            }
            var contact = GameAssets.Load<Model>("Game/Cars/car_contact");
            _slots = new Slot[capacity];
            for (int i = 0; i < capacity; i++)
            {
                var root = new EmptyActor { Name = "Машина " + i, Parent = _root, IsActive = false };
                var s = new Slot { Root = root, Body = new StaticModel { Name = "Кузов", Parent = root }, Contact = new StaticModel { Name = "Тень под днищем", Model = contact, Parent = root, IsActive = false }, Phase = i * 0.37f % 1 };
                for (int w = 0; w < 4; w++)
                    s.Wheels[w] = new StaticModel { Name = "Колесо " + w, Parent = root, IsActive = false };
                _slots[i] = s;
            }
            for (int i = 0; i < _skins.Length; i++)
                _skins[i] = new DamageSkin();
            sim.Spawned += OnSpawned;
            sim.Despawned += OnDespawned;
        }

        /// <summary>Положение начала координат на дороге, см.</summary>
        public void SetOrigin(double originS) => _origin = originS;

        /// <summary>Запоминает состояние после шага симуляции для интерполяции.</summary>
        public void AfterStep()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var car = _sim.Car(i);
                if (!car.Active)
                    continue;
                var s = _slots[i];
                s.PreviousS = s.S;
                s.PreviousX = s.X;
                s.PreviousYaw = s.Yaw;
                s.S = car.S;
                s.X = car.X;
                if (car.State != TrafficState.Crashed)
                    s.Yaw = (float)TrafficBodies.Heading(car) * Mathf.RadiansToDegrees;
            }
        }

        /// <summary>Расставляет видимые машины между двумя шагами симуляции.</summary>
        /// <param name="alpha">Доля шага, 0..1.</param>
        /// <param name="dt">Время кадра в симуляции, с.</param>
        /// <param name="eyeS">Положение камеры вдоль дороги, см.</param>
        public void Present(float alpha, float dt, double eyeS)
        {
            _clock += dt;
            for (int i = 0; i < _slots.Length; i++)
            {
                var car = _sim.Car(i);
                if (!car.Active)
                    continue;
                var s = _slots[i];
                bool physical = _bodies.IsPhysical(i);
                if (physical)
                {
                    _bodies.Pose(i, alpha, out var position, out var orientation);
                    s.Root.Transform = new Transform(position, orientation);
                    s.Yaw = orientation.EulerAngles.Y;
                }
                else
                {
                    double z = s.PreviousS + (s.S - s.PreviousS) * alpha - _origin;
                    double x = s.PreviousX + (s.X - s.PreviousX) * alpha;
                    s.Root.Transform = new Transform(new Vector3((float)x, 0, (float)z), Quaternion.Euler(0, Mathf.Lerp(s.PreviousYaw, s.Yaw, alpha), 0));
                }
                double distance = Math.Abs(car.S - eyeS);
                Show(s, distance);

                // Кивок кузова: у машин потока нет физической подвески, поэтому он считается из ускорения один раз
                float pitch = physical ? 0 : Mathf.Clamp((float)(-car.Accel / Units.GravityCm) * 1.7f, -1.4f, 1.4f);
                s.Pitch = Mathf.Lerp(s.Pitch, pitch, 1 - Mathf.Exp(-dt / 0.22f));
                if (distance < WheelDistance)
                    s.Body.LocalOrientation = Quaternion.Euler(s.Pitch, 0, 0);
                if (s.WheelsShown)
                    TurnWheels(s, car, dt, physical);
                SetLamps(s, car);
                s.Skin?.Follow(s.Root.Transform);
            }
        }

        /// <summary>Оставляет след удара на машине потока. Битых оболочек четыре: новая авария забирает самую старую.</summary>
        public void AddDamage(int slot, Vector3 point, float depth)
        {
            var s = _slots[slot];
            if (s.Skin == null)
            {
                var skin = _skins[_nextSkin];
                _nextSkin = (_nextSkin + 1) % _skins.Length;
                if (skin.Owner >= 0 && _slots[skin.Owner].Skin == skin)
                    Undress(_slots[skin.Owner], _sim.Car(skin.Owner));
                skin.Owner = slot;
                var paint = TrafficCatalog.Paints[_sim.Car(slot).ColorIndex];
                skin.Begin(paint.Color, paint.Finish, Plate(_sim.Car(slot)));
                s.Skin = skin;
                skin.Wear(s.Body);
                s.Lamps = -1;
            }
            _bodies.Pose(slot, 1, out var position, out var orientation); // поза того же шага физики, на экране машина ещё позади
            var local = (Float3)new Transform(position, orientation).WorldToLocal(point);
            var spec = _sim.Car(slot);
            // Контакт за шаг уходит внутрь кузова: ближняя грань - та, до которой точке осталось меньше
            float width = (float)spec.Width * 0.5f, length = (float)spec.Length * 0.5f;
            if (length - Mathf.Abs(local.Z) < width - Mathf.Abs(local.X) + 40)
                local.Z = Mathf.Sign(local.Z) * length;
            else
                local.X = Mathf.Sign(local.X) * width;
            local.Y = Mathf.Clamp(local.Y, 38, 85);
            s.Skin.Add(local, depth);
        }

        private static int Plate(TrafficCar car) => (car.Generation * 7 + car.Slot * 3) & 15;

        private void Undress(Slot s, TrafficCar car)
        {
            s.Skin.Owner = -1;
            s.Skin = null;
            Dress(s, car);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _sim.Spawned -= OnSpawned;
            _sim.Despawned -= OnDespawned;
            Object.Destroy(_root);
            foreach (var skin in _skins)
                skin.Dispose();
            foreach (var set in new[] { _paints, _lamps, _plates })
                foreach (var material in set)
                    Object.Destroy(material);
        }

        private static void Show(Slot s, double distance)
        {
            bool wheels = distance < WheelDistance, contact = distance < ContactShadowDistance;
            if (wheels != s.WheelsShown)
            {
                s.WheelsShown = wheels;
                foreach (var w in s.Wheels)
                    w.IsActive = wheels;
            }
            if (contact != s.ContactShown)
            {
                s.ContactShown = contact;
                s.Contact.IsActive = contact;
            }
        }

        private static void TurnWheels(Slot s, TrafficCar car, float dt, bool physical)
        {
            var look = TrafficCatalog.Looks[s.Type];
            if (!physical)
                s.Roll = (s.Roll + (float)(car.Speed * dt / look.WheelRadius) * Mathf.RadiansToDegrees) % 360;
            for (int i = 0; i < 4; i++)
            {
                bool left = (i & 1) == 0;
                s.Wheels[i].LocalTransform = new Transform(
                    new Vector3((left ? -0.5f : 0.5f) * look.Track, look.WheelRadius, i < 2 ? look.AxleFront : look.AxleRear),
                    (left ? Quaternion.Euler(0, 180, 0) : Quaternion.Identity) * Quaternion.Euler(left ? -s.Roll : s.Roll, 0, 0));
            }
        }

        private void SetLamps(Slot s, TrafficCar car)
        {
            bool lit = (_clock * BlinkHz + s.Phase) % 1 < 0.52f;
            int state = (car.BrakeLight ? 1 : 0) | (lit && (car.Signal == -1 || car.Signal == 2) ? 2 : 0) | (lit && (car.Signal == 1 || car.Signal == 2) ? 4 : 0);
            if (state == s.Lamps)
                return;
            s.Lamps = state;
            if (s.Skin != null)
                new CarLamps { Daytime = 1, Tail = 0.15f, Brake = state & 1, Left = (state >> 1) & 1, Right = (state >> 2) & 1 }.Apply(s.Skin.Parts);
            else if (s.PartsSlot >= 0)
                s.Body.SetMaterial(s.PartsSlot, _lamps[state]);
        }

        private void OnSpawned(TrafficCar car)
        {
            var s = _slots[car.Slot];
            if (s.Type != car.TypeIndex)
            {
                s.Type = car.TypeIndex;
                s.Body.Model = _models[car.TypeIndex];
                foreach (var w in s.Wheels)
                    w.Model = _wheelModels[car.TypeIndex];
                var look = TrafficCatalog.Looks[car.TypeIndex];
                s.Contact.LocalScale = new Float3((float)car.Width / 100 * 1.25f, 1, (float)car.Length / 100 * 1.14f);
                s.Contact.LocalPosition = new Vector3(0, 2.5f, (look.AxleFront + look.AxleRear) * 0.2f);
            }
            if (s.Skin != null)
                s.Skin.Owner = -1;
            s.Skin = null;
            Dress(s, car);
            s.S = s.PreviousS = car.S;
            s.X = s.PreviousX = car.X;
            s.Yaw = s.PreviousYaw = s.Pitch = 0;
            s.Roll = car.Slot * 47 % 360;
            SetLamps(s, car);
            s.Root.Transform = new Transform(new Vector3((float)car.X, 0, (float)(car.S - _origin)));
            s.Root.IsActive = true;
        }

        private void Dress(Slot s, TrafficCar car)
        {
            s.PartsSlot = -1;
            s.Lamps = -1;
            var slots = s.Body.Model.MaterialSlots;
            for (int i = 0; i < slots.Length; i++)
            {
                switch (slots[i].Name)
                {
                case "Glass": s.Body.SetMaterial(i, null); break;
                case "Paint": s.Body.SetMaterial(i, _paints[car.ColorIndex]); break;
                case "Plate": s.Body.SetMaterial(i, _plates[Plate(car)]); break;
                case "Parts": s.PartsSlot = i; break;
                }
            }
        }

        private void OnDespawned(TrafficCar car) => _slots[car.Slot].Root.IsActive = false;
    }
}
