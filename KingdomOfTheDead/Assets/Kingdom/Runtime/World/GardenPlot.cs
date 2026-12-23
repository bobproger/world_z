using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Размеры огорода: одни и те же плетень, пол и скаты у калиток для коллайдеров и для сетки путей. Сняты с KD_Farm.</summary>
    public static class GardenPlot
    {
        const float X = 2.32f, Z = 1.82f, Gap = 0.6f, High = 1f, Thick = 0.16f, Soil = 0.05f;

        /// <summary>Шесть кусков плетня: сплошные бока, спереди и сзади по калитке посередине.</summary>
        public static IEnumerable<(Vector3 Center, Quaternion Turn, Vector3 Size)> Fence(Building b)
        {
            var turn = Quaternion.Euler(0f, b.Yaw, 0f);
            float under = b.Def.MaxDrop + 0.2f, height = High + under, middle = b.Elevation + (High - under) * 0.5f;
            Vector3 At(float x, float z) => (b.Position + b.Footprint.Right * x + b.Footprint.Forward * z).ToWorld(middle);
            foreach (int side in new[] { -1, 1 })
            {
                yield return (At(side * X, 0f), turn, new Vector3(Thick, height, Z * 2f + Thick));
                foreach (int end in new[] { -1, 1 }) yield return (At(side * (X + Gap) * 0.5f, end * Z), turn, new Vector3(X - Gap, height, Thick));
            }
        }

        public static (Vector3 Center, Quaternion Turn, Vector3 Size) Floor(Building b)
        {
            float deep = b.Def.MaxDrop + 0.2f;
            return (b.Position.ToWorld(b.Elevation + Soil - deep * 0.5f), Quaternion.Euler(0f, b.Yaw, 0f), new Vector3(X * 2f, deep, Z * 2f + 0.1f));
        }

        public static bool Ramp(GameMap map, Building b, int end, out Vector3 center, out Quaternion turn, out Vector3 size) =>
            Doorstep.Shape(map, b.Position + b.Footprint.Forward * (end * (Z + 0.05f)), b.Footprint.Forward * end, b.Elevation + Soil, Gap * 2f - 0.1f, out center, out turn, out size);
    }
}
