using System;
using FlaxEngine;
using Shashki.Core;

namespace Shashki.Road
{
    /// <summary>
    /// Физика прямой магистрали: одна плита и два ограждения. Они стоят на месте при любом сдвиге начала координат,
    /// потому что прямая дорога совпадает сама с собой, - колёса не чувствуют ни стыков, ни переносов.
    /// </summary>
    public sealed class RoadCollision : IDisposable
    {
        private const float ThicknessCm = 200, BarrierHeightCm = 220, HalfLengthCm = 120000;
        private readonly EmptyActor _root;
        private readonly JsonAsset _asphalt, _steel;

        /// <summary>Создаёт коллизию и физические материалы асфальта и ограждений.</summary>
        public RoadCollision(Actor parent, RoadSpec road, double halfLengthCm = HalfLengthCm)
        {
            _root = new EmptyActor { Name = "Коллизия дороги", Parent = parent };
            _asphalt = GamePhysics.Surface(1.0f, 0.05f, dead: true);
            _steel = GamePhysics.Surface(0.24f, 0.10f, dead: true); // ограждение скользкое: касание ведёт машину вдоль, а не разворачивает
            float left = (float)road.LeftBarrierX, right = (float)road.RightBarrierX, length = (float)halfLengthCm * 2;
            Box("Полотно", GameLayers.Road, new Vector3((left + right) * 0.5f, -ThicknessCm * 0.5f, 0), new Float3(right - left + 2 * ThicknessCm, ThicknessCm, length));
            Box("Ограждение слева", GameLayers.Barrier, new Vector3(left - ThicknessCm * 0.5f, BarrierHeightCm * 0.5f - 20, 0), new Float3(ThicknessCm, BarrierHeightCm, length));
            Box("Ограждение справа", GameLayers.Barrier, new Vector3(right - 9 + ThicknessCm * 0.5f, BarrierHeightCm * 0.5f - 20, 0), new Float3(ThicknessCm, BarrierHeightCm, length));
        }

        private void Box(string name, int layer, Vector3 center, Float3 size)
        {
            new BoxCollider { Name = name, Layer = layer, Parent = _root, LocalPosition = center, Size = size, StaticFlags = StaticFlags.FullyStatic, Material = layer == GameLayers.Road ? _asphalt : _steel };
        }

        /// <summary>Убирает коллизию со сцены.</summary>
        public void Dispose()
        {
            FlaxEngine.Object.Destroy(_root);
            FlaxEngine.Object.Destroy(_asphalt);
            FlaxEngine.Object.Destroy(_steel);
        }
    }
}
