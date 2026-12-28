using System;
using FlaxEngine;
using Shashki.Core;

namespace Shashki.Road
{
    /// <summary>
    /// Видимая улица: кольцо сегментов по 150 м. Число объектов постоянно, у переехавшего вперёд сегмента меняются только модели.
    /// Физики здесь нет: прямая дорога одинакова на всём протяжении, её коллизию держит <see cref="RoadCollision"/>.
    /// </summary>
    public sealed class RoadView : IDisposable
    {
        /// <summary>Районы города в порядке смены.</summary>
        public static readonly string[] Districts = { "new", "old", "biz" };

        private const int CityVariants = 4, DetailVariants = 4, RoadVariants = 3, DressVariants = 6, BlockLength = 9;
        private const int LeftDress = 2, SkylineAheadCm = 118000;

        // Обочины района: какие варианты половин сегмента ему подходят - остановки и щиты чаще в новостройках, берёзы - в сквере
        private static readonly int[][] DressByDistrict = { new[] { 0, 1, 3, 4, 5 }, new[] { 0, 2, 4, 1, 5 }, new[] { 2, 4, 5, 1, 0 } };

        private sealed class Slot
        {
            public EmptyActor Root;
            public StaticModel Road, Detail, CityRight, CityLeft;
            public readonly StaticModel[] Dress = new StaticModel[4];
            /// <summary>Те же дома и деревья грубым уровнем: рисуются только в карту теней.</summary>
            public StaticModel CityRightShadow, CityLeftShadow;
            public readonly StaticModel[] DressShadow = new StaticModel[4];
            public readonly ParkedCars.Row[] Parked = new ParkedCars.Row[4];
        }

        private readonly RoadSpec _road;
        private readonly DistrictPlanner _planner;
        private readonly SegmentRing _ring;
        private readonly Slot[] _slots;
        private readonly Model[,] _city = new Model[Districts.Length, CityVariants];
        private readonly Model[] _roads = new Model[RoadVariants], _details = new Model[DetailVariants], _dress = new Model[DressVariants], _parks = new Model[2];
        private readonly EmptyActor _root;
        private readonly StaticModel _skyline;
        private readonly ParkedCars _parked = new();
        private readonly ulong _seed;
        private double _originS;

        /// <summary>Создаёт кольцо и загружает все варианты моделей: во время заезда чтения с диска нет.</summary>
        public RoadView(Actor parent, RoadSpec road, ulong seed, int ahead, int behind)
        {
            _road = road;
            _seed = seed;
            _planner = new DistrictPlanner(seed, Districts.Length, CityVariants, DetailVariants, BlockLength);
            for (int d = 0; d < Districts.Length; d++)
                for (int v = 0; v < CityVariants; v++)
                    _city[d, v] = GameAssets.Load<Model>("Game/City/city_" + Districts[d] + v);
            for (int i = 0; i < _parks.Length; i++)
                _parks[i] = GameAssets.Load<Model>("Game/City/city_park" + i);
            Fill(_roads, "street_road");
            Fill(_details, "street_detail");
            Fill(_dress, "street_dress");

            _root = new EmptyActor { Name = "Улица", Parent = parent };
            _ring = new SegmentRing(road.SegmentLengthCm, ahead, behind);
            _ring.Placed += OnPlaced;
            _slots = new Slot[_ring.Count];
            var side = GameAssets.Load<Model>("Game/Street/street_side");
            var guard = GameAssets.Load<Model>("Game/Street/street_guard");
            var wall = GameAssets.Load<Model>("Game/Street/street_wall");
            float half = (float)road.SegmentLengthCm * 0.25f;
            for (int i = 0; i < _slots.Length; i++)
            {
                var slot = _slots[i] = new Slot { Root = new EmptyActor { Name = "Сегмент " + i, Parent = _root } };
                slot.Road = Add(slot, _roads[0], 0, 0, false);
                slot.Detail = Add(slot, _details[0], 0, 0, false);
                Flat(Add(slot, side, RightX, 0, false));
                Flat(Add(slot, side, LeftX, 0, true));
                Add(slot, guard, RightX, 0, false);
                Add(slot, wall, LeftX, 0, false);
                slot.CityRight = Add(slot, _city[0, 0], RightX, 0, false);
                slot.CityLeft = Add(slot, _city[0, 0], LeftX, 0, true);
                for (int k = 0; k < slot.Dress.Length; k++)
                {
                    float x = k < LeftDress ? RightX : LeftX, z = k % 2 == 0 ? -half : half;
                    slot.Dress[k] = Lit(Add(slot, _dress[0], x, z, k >= LeftDress));
                    slot.DressShadow[k] = Caster(Add(slot, _dress[0], x, z, k >= LeftDress), 1);
                    slot.Parked[k] = _parked.Create(slot.Dress[k]);
                }
                Lit(slot.CityRight);
                Lit(slot.CityLeft);
                slot.CityRightShadow = Caster(Add(slot, _city[0, 0], RightX, 0, false), 2);
                slot.CityLeftShadow = Caster(Add(slot, _city[0, 0], LeftX, 0, true), 2);
            }
            _skyline = new StaticModel { Name = "Горизонт", Model = GameAssets.Load<Model>("Game/Street/street_skyline"), Parent = _root };
            Flat(_skyline);
        }

        private float RightX => (float)_road.RightBarrierX;
        private float LeftX => (float)_road.LeftBarrierX;

        /// <summary>Дистанция, на которую улица построена впереди игрока, см.</summary>
        public double AheadCm => (_ring.Count - 2) * _road.SegmentLengthCm;

        /// <summary>Переставляет не больше <paramref name="maxPlacements"/> сегментов за кадр и ведёт горизонт за игроком.</summary>
        public void Update(double s, int maxPlacements)
        {
            _ring.Update(s, maxPlacements);
            _skyline.LocalPosition = new Vector3(0, 0, (float)(s - _originS) + SkylineAheadCm);
        }

        /// <summary>Сообщает новое начало координат: все сегменты пересчитываются от абсолютной дистанции, ошибка не копится.</summary>
        public void SetOrigin(double originS)
        {
            _originS = originS;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_ring.IndexAt(i) != long.MinValue)
                    Position(i);
            }
        }

        /// <summary>Начинает улицу заново.</summary>
        public void Reset(double s)
        {
            _ring.Reset();
            Update(s, int.MaxValue);
        }

        /// <summary>Убирает улицу со сцены.</summary>
        public void Dispose()
        {
            _ring.Placed -= OnPlaced;
            FlaxEngine.Object.Destroy(_root);
            _parked.Dispose();
        }

        private void OnPlaced(int index, long segment)
        {
            var plan = _planner.Plan(segment);
            var slot = _slots[index];
            Position(index);
            slot.Road.Model = _roads[Pick(segment, 11, RoadVariants)];
            slot.Detail.Model = _details[plan.RoadDetail];
            Flat(slot.Road);
            // Смена района идёт через сквер: сначала с правой стороны, через сегмент - с левой
            slot.CityRight.Model = plan.Transition ? _parks[plan.District == 2 || plan.LeftDistrict == 2 ? 1 : 0] : _city[plan.District, plan.RightVariant];
            var before = _planner.Plan(segment - 1);
            slot.CityLeft.Model = before.Transition ? _parks[before.District == 2 || before.LeftDistrict == 2 ? 1 : 0] : _city[plan.LeftDistrict, plan.LeftVariant];
            slot.CityRightShadow.Model = slot.CityRight.Model;
            slot.CityLeftShadow.Model = slot.CityLeft.Model;
            for (int k = 0; k < slot.Dress.Length; k++)
            {
                var set = DressByDistrict[k < LeftDress ? plan.District : plan.LeftDistrict];
                bool park = k < LeftDress ? plan.Transition : before.Transition;
                slot.Dress[k].Model = _dress[park ? 3 : set[(Pick(segment, 20 + k / 2, set.Length) + k % 2 * 2) % set.Length]];
                slot.DressShadow[k].Model = slot.Dress[k].Model;
                // У варианта 1 посередине автобусная остановка
                _parked.Place(slot.Parked[k], new DeterministicRandom(DeterministicRandom.Hash(_seed + 401 + (ulong)k, segment)), slot.Dress[k].Model == _dress[1]);
            }
        }

        private int Pick(long segment, int channel, int count) => (int)(DeterministicRandom.Hash(_seed + (ulong)channel * 7919, segment) % (uint)count);

        private void Position(int index)
        {
            double center = (_ring.IndexAt(index) + 0.5) * _road.SegmentLengthCm;
            _slots[index].Root.LocalPosition = new Vector3(0, 0, (float)(center - _originS));
        }

        private static StaticModel Add(Slot slot, Model model, float x, float z, bool turned)
        {
            return new StaticModel { Model = model, Parent = slot.Root, LocalPosition = new Vector3(x, 0, z), LocalOrientation = turned ? Quaternion.Euler(0, 180, 0) : Quaternion.Identity };
        }

        private static StaticModel Lit(StaticModel actor)
        {
            actor.DrawModes = DrawPass.Default & ~DrawPass.Depth;
            return actor;
        }

        private static StaticModel Caster(StaticModel actor, int lod)
        {
            actor.DrawModes = DrawPass.Depth;
            actor.ForcedLOD = lod;
            return actor;
        }

        /// <summary>Плоские поверхности тень не отбрасывают - незачем рисовать их в каскадах.</summary>
        private static void Flat(StaticModel actor)
        {
            var entries = actor.Entries;
            for (int i = 0; i < entries.Length; i++)
                entries[i].ShadowsMode = ShadowsCastingMode.None;
            actor.Entries = entries;
        }

        private static void Fill(Model[] target, string prefix)
        {
            for (int i = 0; i < target.Length; i++)
                target[i] = GameAssets.Load<Model>("Game/Street/" + prefix + i);
        }
    }
}
