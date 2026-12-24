using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Локальные объёмы осадков под известной крышей. Только изображение дождя/снега.
    /// Никогда не участвуют в Skies.Covered (урон), правилах поселения, сохранении или сетевых данных.
    /// </summary>
    public readonly struct WeatherRoofVolume
    {
        // Максимальная капля rain billboard: .4м вдоль падения, до .1м поперёк XZ.
        // Малый запас скрывает целую каплю, если она пересекает границу, без растянутого треугольника.
        public const float CardMarginXZ = .12f, CardMarginY = .42f;
        public readonly Obb Footprint;
        public readonly float Bottom, Top;
        internal WeatherRoofVolume(Obb footprint, float bottom, float top)
        {
            Footprint = footprint.Grow(CardMarginXZ);
            Bottom = bottom - CardMarginY;
            Top = top + CardMarginY;
        }

        public bool HidesCenter(Vec2 at, float elevation) => elevation >= Bottom && elevation <= Top && Footprint.Contains(at);

        /// <summary>Объём может пересечь прохладное поле осадков вокруг камеры (радиус 13 м, высота 15 м).</summary>
        public bool NearCamera(Vec2 eye, float height)
        {
            const float radius = 13.5f, halfHeight = 8f;
            return height + halfHeight >= Bottom && height - halfHeight <= Top && Footprint.Distance(eye) <= radius;
        }
    }

    public static class KeepWeatherRoof
    {
        /// <summary>
        /// Два небольших объёма на каждый существующий Keep: полезный зал и крытый вход.
        /// Размеры проверены по исходным Body FBX, e5aff74. Маски не распространяются на весь город.
        /// Для других крытых построек прежнее поведение сохраняется.
        /// </summary>
        public static void Append(Town town, List<WeatherRoofVolume> result)
        {
            bool north = town.Key == "North";
            if (!north && town.Key != "Gold") return;
            foreach (var piece in town.Pieces)
            {
                if (piece.Model != "Keep") continue;
                // Space3.Facade(yaw): +180°. Фасад исходной модели смотрит вдоль её локального -Z.
                float yaw = piece.Yaw + 180f;
                var forward = Vec2.FromYaw(yaw);
                void Local(float halfWidth, float z0, float z1, float roof)
                {
                    var centre = piece.At + forward * ((z0 + z1) * .5f);
                    result.Add(new WeatherRoofVolume(new Obb(centre, halfWidth * 2f, z1 - z0, yaw), town.Elevation, town.Elevation + roof));
                }
                if (north)
                {
                    Local(5.64f, -3.91f, 7.33f, 5.39f); // основной зал; потолок 5.388 м
                    Local(1.90f, -9.32f, -3.65f, 4.984f); // крытый портик/дверной проход
                }
                else
                {
                    Local(8.03f, -6.285f, 6.285f, 8.85f); // основной зал
                    Local(2.15f, -7.40f, -6.05f, 6.31f); // крытый узкий вход, не широкая открытая площадка
                }
            }
        }
    }
}
