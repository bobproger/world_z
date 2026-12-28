using System;
using System.Collections.Generic;
using FlaxEngine;
using Object = FlaxEngine.Object;

namespace Shashki.Vehicle
{
    /// <summary>Координаты деталей героя в сантиметрах от точки на земле под центром кузова. Совпадают с ArtSource/kit/cabin.py и cars.py.</summary>
    public static class HeroLayout
    {
        public const float AxleFront = 141, AxleRear = -129, HalfTrack = 79, WheelRadius = 32;
        public static readonly Float3 SteeringCenter = new(-37.0f, 81.5f, 33.0f);
        public const float SteeringTilt = 24;
        public static readonly Float3 ClusterCenter = new(-37.0f, 94.6f, 58.5f);
        public const float ClusterTilt = 20, ClusterWidth = 33, ClusterHeight = 14;
        public static readonly Float3 DriverEye = new(-37.0f, 113.0f, -10.0f);
        /// <summary>Смещение центров шкал от центра щитка вдоль его ширины и высоты.</summary>
        public const float SpeedDialX = (248f / 1024f - 0.5f) * ClusterWidth, TachDialX = (776f / 1024f - 0.5f) * ClusterWidth;
        /// <summary>Конец шкалы спидометра, км/ч, и тахометра, об/мин.</summary>
        public const float SpeedMax = 240, RpmMax = 8000;
    }

    /// <summary>
    /// Видимая машина игрока: кузов, салон, руль, приборы, колёса с суппортами. Физики не знает: положение колёс и показания
    /// задаёт владелец. Экземпляры материалов создаются здесь и здесь же уничтожаются.
    /// </summary>
    public sealed class HeroVisual : IDisposable
    {
        private readonly Actor _root;
        private readonly StaticModel _body, _cabin, _steering, _speedNeedle, _tachNeedle;
        private readonly StaticModel[] _wheels = new StaticModel[4], _calipers = new StaticModel[4];
        private readonly MaterialInstance _paint, _parts, _mirror;
        private readonly DamageSkin _damage = new();
        private readonly StaticModel _contact;
        private CarLamps _lamps;
        private bool _damaged;
        private bool _cabinView;

        /// <summary>Собирает машину под корневым актёром.</summary>
        public HeroVisual(Actor parent, int layer)
        {
            _root = new EmptyActor { Name = "Вид", Parent = parent, Layer = layer, LocalTransform = Transform.Identity };
            _paint = GameAssets.Instance("Paint");
            _parts = GameAssets.Instance("Parts");
            _mirror = GameAssets.Instance("Mirror");
            _body = Add("Кузов", "hero_body", _root);
            _cabin = Add("Салон", "hero_cabin", _root);
            NoShadow(_cabin); // тень салона полностью лежит внутри тени кузова
            _steering = Add("Руль", "hero_steering", _root);
            _speedNeedle = Add("Стрелка скорости", "hero_needle", _root);
            _tachNeedle = Add("Стрелка оборотов", "hero_needle", _root);
            foreach (var small in new[] { _steering, _speedNeedle, _tachNeedle })
                NoShadow(small);
            for (int i = 0; i < 4; i++)
            {
                _wheels[i] = Add("Колесо " + i, "hero_wheel", _root);
                _calipers[i] = Add("Суппорт " + i, "hero_caliper", _root);
                SetWheel(i, RestPosition(i), 0, 0);
            }
            _contact = Add("Тень под днищем", "car_contact", _root);
            _contact.LocalTransform = new Transform(new Vector3(0, 2.5f, 0), Quaternion.Identity, new Float3(2.3f, 1, 5.1f));
            NoShadow(_contact);
            _lamps = CarLamps.Day;
            _lamps.Apply(_parts);
            SetGauges(0, 850);
            SetSteering(0);
            SetCabinView(false);
        }

        /// <summary>Корень видимых частей.</summary>
        public Actor Root => _root;

        /// <summary>Экземпляр краски, чтобы менять цвет.</summary>
        public MaterialInstance Paint => _paint;

        /// <summary>Экземпляр материала салонного зеркала.</summary>
        public MaterialInstance Mirror => _mirror;

        /// <summary>Центр колеса в статике. Порядок: переднее левое, переднее правое, заднее левое, заднее правое.</summary>
        public static Float3 RestPosition(int i) => new((i & 1) == 0 ? -HeroLayout.HalfTrack : HeroLayout.HalfTrack, HeroLayout.WheelRadius, i < 2 ? HeroLayout.AxleFront : HeroLayout.AxleRear);

        /// <summary>Ставит колесо: центр относительно кузова, угол поворота и угол качения в градусах.</summary>
        public void SetWheel(int i, Float3 center, float steerDeg, float rollDeg)
        {
            bool left = (i & 1) == 0;
            var steer = Quaternion.Euler(0, steerDeg, 0);
            // Модель смотрит лицом вправо; для левой стороны её разворачивают, поэтому вращение меняет знак
            var face = left ? Quaternion.Euler(0, 180, 0) : Quaternion.Identity;
            _wheels[i].LocalTransform = new Transform(center, steer * face * Quaternion.Euler(left ? -rollDeg : rollDeg, 0, 0));
            _calipers[i].LocalTransform = new Transform(center + Float3.Transform(new Float3(left ? -0.5f : 0.5f, 0, 0), steer), steer * face * Quaternion.Euler(i < 2 ? 20 : -20, 0, 0));
        }

        /// <summary>Поворачивает рулевое колесо.</summary>
        public void SetSteering(float degrees) =>
            _steering.LocalTransform = new Transform(HeroLayout.SteeringCenter, Quaternion.Euler(HeroLayout.SteeringTilt, 0, 0) * Quaternion.Euler(0, 0, -degrees));

        /// <summary>Показания стрелок берутся из физики каждый кадр.</summary>
        public void SetGauges(float speedKmh, float rpm)
        {
            PlaceNeedle(_speedNeedle, HeroLayout.SpeedDialX, speedKmh / HeroLayout.SpeedMax);
            PlaceNeedle(_tachNeedle, HeroLayout.TachDialX, rpm / HeroLayout.RpmMax);
        }

        /// <summary>Яркости ламп. Материал трогается только при заметном изменении.</summary>
        public void SetLamps(in CarLamps lamps)
        {
            if (_lamps.Near(lamps))
                return;
            _lamps = lamps;
            _lamps.Apply(_damaged ? _damage.Parts : _parts);
        }

        /// <summary>Цвет кузова. Меняется в меню.</summary>
        public void SetPaint(Color color, Float4 finish)
        {
            _paint.SetParameterValue("Color", color);
            _paint.SetParameterValue("Finish", finish);
        }

        /// <summary>Оставляет след удара.</summary>
        /// <param name="local">Точка в осях кузова, см. Считать её нужно от позы тела на том же шаге физики, а не от показанной на экране.</param>
        /// <param name="depth">Глубина вмятины, см.</param>
        public void AddDamage(Float3 local, float depth)
        {
            if (!_damaged)
            {
                _damaged = true;
                _damage.Begin((Color)_paint.GetParameterValue("Color"), (Float4)_paint.GetParameterValue("Finish"), 0);
                _damage.Wear(_body);
                _lamps.Apply(_damage.Parts);
            }
            _damage.Add(local, depth);
        }

        /// <summary>Возвращает целый кузов перед новым заездом.</summary>
        public void Repair()
        {
            if (!_damaged)
                return;
            _damaged = false;
            Dress(_body);
            _lamps.Apply(_parts);
        }

        /// <summary>Вызывается после установки позы: следы ударов едут вместе с кузовом.</summary>
        public void FollowDamage()
        {
            if (_damaged)
                _damage.Follow(_root.Transform);
        }

        /// <summary>Вид из салона: подробный салон и приборы видны, при внешней камере рисуется только упрощённый.</summary>
        public void SetCabinView(bool on)
        {
            _cabinView = on;
            _cabin.ForcedLOD = on ? 0 : 1;
            _steering.IsActive = on || _body.ForcedLOD == 0;
            _speedNeedle.IsActive = _tachNeedle.IsActive = on;
        }

        /// <summary>Подробный кузов нужен в меню, на капоте и после аварии; в погоне с шести метров хватает среднего уровня.</summary>
        public void SetClose(bool on)
        {
            int lod = on ? 0 : 1;
            if (_body.ForcedLOD == lod)
                return;
            _body.ForcedLOD = lod;
            _steering.IsActive = on || _cabinView;
        }

        /// <summary>Включён ли вид из салона.</summary>
        public bool CabinView => _cabinView;

        /// <inheritdoc />
        public void Dispose()
        {
            Object.Destroy(_root);
            Object.Destroy(_paint);
            Object.Destroy(_parts);
            Object.Destroy(_mirror);
            _damage.Dispose();
        }

        private static void PlaceNeedle(StaticModel needle, float x, float fraction)
        {
            var tilt = Quaternion.Euler(HeroLayout.ClusterTilt, 0, 0);
            float angle = Mathf.Lerp(-135, 135, Mathf.Saturate(fraction));
            needle.LocalTransform = new Transform(HeroLayout.ClusterCenter + Float3.Transform(new Float3(x, 0, -0.1f), tilt), tilt * Quaternion.Euler(0, 0, -angle));
        }

        private static void NoShadow(StaticModel model)
        {
            var entries = model.Entries;
            for (int i = 0; i < entries.Length; i++)
                entries[i].ShadowsMode = ShadowsCastingMode.None;
            model.Entries = entries;
        }

        private StaticModel Add(string name, string model, Actor parent)
        {
            var actor = new StaticModel { Name = name, Model = GameAssets.Load<Model>("Game/Cars/" + model), Parent = parent, Layer = parent.Layer, LocalTransform = Transform.Identity };
            Dress(actor);
            return actor;
        }

        private void Dress(StaticModel actor)
        {
            var slots = actor.Model.MaterialSlots;
            for (int i = 0; i < slots.Length; i++)
                actor.SetMaterial(i, slots[i].Name switch { "Paint" => _paint, "Parts" => _parts, "Mirror" => _mirror, _ => null });
        }
    }
}
