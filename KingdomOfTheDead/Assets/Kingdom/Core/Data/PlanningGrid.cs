using System;

namespace Kotd.Core
{
    /// <summary>
    /// Планировочная сетка Вейрхольма 2 м: высоты и признаки. Не сетка строительства: пятно постройки проверяется
    /// в непрерывных координатах, а точная высота в игре берётся с коллайдера рельефа.
    /// </summary>
    public sealed class PlanningGrid
    {
        /// <summary>Старый остров занимает первые 1281 столбец, восточнее — новые земли.</summary>
        public const int Width = 2561, Height = 961;
        public const float Step = 2f, OriginEast = -1280f, OriginNorth = -960f, SpanEast = (Width - 1) * Step, SpanNorth = (Height - 1) * Step;
        public const byte Route = 1, Buildable = 2, Clear = 4, Water = 8;

        readonly short[] _cm = new short[Width * Height];
        readonly byte[] _flags;

        public PlanningGrid(byte[] heightBytes, byte[] flagBytes)
        {
            if (heightBytes.Length != Width * Height * 2) throw new FormatException("Высоты: неверный размер " + heightBytes.Length);
            if (flagBytes.Length != Width * Height) throw new FormatException("Признаки: неверный размер " + flagBytes.Length);
            for (int i = 0; i < _cm.Length; i++) _cm[i] = (short)(heightBytes[i * 2] | heightBytes[i * 2 + 1] << 8);
            _flags = flagBytes;
        }

        public static bool InBounds(Vec2 p) => p.X > OriginEast + 4 && p.X < OriginEast + SpanEast - 4 && p.Z > OriginNorth + 4 && p.Z < OriginNorth + SpanNorth - 4;

        /// <summary>Высота рельефа с билинейной интерполяцией, м над уровнем моря.</summary>
        public float Elevation(Vec2 p)
        {
            float fx = Num.Clamp((p.X - OriginEast) / Step, 0, Width - 1.001f), fz = Num.Clamp((p.Z - OriginNorth) / Step, 0, Height - 1.001f);
            int x = (int)fx, z = (int)fz;
            float u = fx - x, v = fz - z;
            int i = z * Width + x;
            float a = _cm[i] + (_cm[i + 1] - _cm[i]) * u, b = _cm[i + Width] + (_cm[i + Width + 1] - _cm[i + Width]) * u;
            return (a + (b - a) * v) * 0.01f;
        }

        public byte FlagsAt(Vec2 p)
        {
            int x = (int)MathF.Round((p.X - OriginEast) / Step), z = (int)MathF.Round((p.Z - OriginNorth) / Step);
            return x < 0 || z < 0 || x >= Width || z >= Height ? Water : _flags[z * Width + x];
        }

        public bool IsWater(Vec2 p) => (FlagsAt(p) & Water) != 0;
        public bool IsRoute(Vec2 p) => (FlagsAt(p) & Route) != 0;

        /// <summary>Есть ли вода в любом из четырёх узлов вокруг точки: берег не должен стать стройплощадкой из-за одного сухого узла.</summary>
        public bool NearWater(Vec2 p)
        {
            int x = (int)MathF.Floor((p.X - OriginEast) / Step), z = (int)MathF.Floor((p.Z - OriginNorth) / Step);
            for (int dz = 0; dz <= 1; dz++)
                for (int dx = 0; dx <= 1; dx++)
                {
                    int i = x + dx, k = z + dz;
                    if (i < 0 || k < 0 || i >= Width || k >= Height || (_flags[k * Width + i] & Water) != 0) return true;
                }
            return false;
        }

        /// <summary>Уклон в градусах по перепаду высот на 2 м.</summary>
        public float SlopeDegrees(Vec2 p)
        {
            float dx = Elevation(new Vec2(p.X + 1, p.Z)) - Elevation(new Vec2(p.X - 1, p.Z));
            float dz = Elevation(new Vec2(p.X, p.Z + 1)) - Elevation(new Vec2(p.X, p.Z - 1));
            return MathF.Atan(MathF.Sqrt(dx * dx + dz * dz) / 2f) * Angles.Rad2Deg;
        }
    }
}
