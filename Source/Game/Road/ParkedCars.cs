using System;
using FlaxEngine;
using Shashki.Core;
using Shashki.Traffic;
using Shashki.Vehicle;
using Object = FlaxEngine.Object;

namespace Shashki.Road
{
    /// <summary>Машины в парковочном кармане. Каждая - отдельный объект со своим уровнем детализации; в физике и потоке не участвуют.</summary>
    public sealed class ParkedCars : IDisposable
    {
        private const int PerRow = 10;
        private const float Half = 3750, Lane = 335, Smallest = 0.011f;

        /// <summary>Ряд вдоль половины сегмента.</summary>
        public sealed class Row
        {
            internal readonly StaticModel[] Cars = new StaticModel[PerRow];
        }

        private readonly Model[] _models = new Model[TrafficCatalog.Looks.Length];
        private readonly MaterialInstance[] _paints = new MaterialInstance[TrafficCatalog.Paints.Length], _plates = new MaterialInstance[4];
        private readonly MaterialInstance _parts;

        /// <summary>Загружает модели и готовит общие материалы.</summary>
        public ParkedCars()
        {
            for (int i = 0; i < _models.Length; i++)
            {
                _models[i] = GameAssets.Load<Model>("Game/Cars/parked_" + TrafficCatalog.Looks[i].Name);
                _models[i].MinScreenSize = Smallest; // дальше 400 м машину закрывает ограждение
            }
            for (int i = 0; i < _paints.Length; i++)
            {
                var finish = TrafficCatalog.Paints[i].Finish;
                finish.X = Mathf.Min(1, finish.X * 1.6f); // стоящие машины пыльнее
                _paints[i] = GameAssets.Instance("Paint");
                _paints[i].SetParameterValue("Color", TrafficCatalog.Paints[i].Color);
                _paints[i].SetParameterValue("Finish", finish);
            }
            for (int i = 0; i < _plates.Length; i++)
            {
                _plates[i] = GameAssets.Instance("Plate");
                _plates[i].SetParameterValue("Plate", (float)(i * 4 + 1));
            }
            _parts = GameAssets.Instance("Parts");
            new CarLamps().Apply(_parts);
        }

        /// <summary>Создаёт ряд под обочиной; машины появятся после <see cref="Place"/>.</summary>
        public Row Create(Actor parent)
        {
            var row = new Row();
            for (int i = 0; i < PerRow; i++)
                row.Cars[i] = new StaticModel { Name = "Стоит " + i, Parent = parent, IsActive = false };
            return row;
        }

        /// <summary>Расставляет ряд заново.</summary>
        /// <param name="stop">Посередине остановка: карман перед ней пуст.</param>
        public void Place(Row row, DeterministicRandom random, bool stop)
        {
            int used = 0;
            for (float z = -Half + 320; z < Half - 300 && used < PerRow; z += 610 + 150 * Next(random))
            {
                if (Next(random) > 0.74f || (stop && Math.Abs(z) < 1150))
                    continue;
                float pick = Next(random);
                int type = pick < 0.32f ? 0 : pick < 0.66f ? 1 : pick < 0.90f ? 2 : 3;
                var car = row.Cars[used++];
                car.Model = _models[type];
                float yaw = (Next(random) - 0.5f) * 3 + (Next(random) < 0.9f ? 0 : 180);
                car.LocalTransform = new Transform(new Vector3(Lane + (Next(random) - 0.5f) * 28, 0, z), Quaternion.Euler(0, yaw, 0));
                var paint = _paints[Math.Min((int)(Next(random) * Next(random) * _paints.Length * 1.25f), _paints.Length - 2)];
                var plate = _plates[(int)(Next(random) * _plates.Length) % _plates.Length];
                var slots = car.Model.MaterialSlots;
                for (int i = 0; i < slots.Length; i++)
                    car.SetMaterial(i, slots[i].Name switch { "Paint" => paint, "Parts" => _parts, "Plate" => plate, _ => null });
                car.IsActive = true;
            }
            for (int i = used; i < PerRow; i++)
                row.Cars[i].IsActive = false;
        }

        private static float Next(DeterministicRandom random) => (float)random.NextDouble();

        /// <inheritdoc />
        public void Dispose()
        {
            foreach (var m in _paints)
                Object.Destroy(m);
            foreach (var m in _plates)
                Object.Destroy(m);
            Object.Destroy(_parts);
        }
    }
}
