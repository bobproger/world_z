using System;

namespace Kotd.Core
{
    /// <summary>
    /// Где на карте луг, а где лес, крупной сеткой 4 м: по байту на каждое. Берётся с той же раскраски вершин земли, по которой её рисует шейдер,
    /// поэтому трава стоит ровно там, где нарисован луг. Чистое украшение: ни проходов, ни добычи, ни сети оно не касается.
    /// </summary>
    public sealed class GroundCover
    {
        public const float Cell = 4f;
        public const int Columns = (int)(PlanningGrid.SpanEast / Cell) + 1, Rows = (int)(PlanningGrid.SpanNorth / Cell) + 1;
        public const int Bytes = Columns * Rows * 2;
        /// <summary>Клетки лоскутов 2 м, по которым идёт дорога: по биту на клетку.</summary>
        public const int RoadColumns = (int)(PlanningGrid.SpanEast / MeadowPatch.Size), RoadRows = (int)(PlanningGrid.SpanNorth / MeadowPatch.Size), RoadBytes = (RoadColumns * RoadRows + 7) / 8;
        const int FirstColumn = (int)(PlanningGrid.OriginEast / MeadowPatch.Size), FirstRow = (int)(PlanningGrid.OriginNorth / MeadowPatch.Size);
        readonly byte[] _data, _roads;
        public GroundCover(byte[] data, byte[] roads = null) { _data = data != null && data.Length == Bytes ? data : null; _roads = roads != null && roads.Length == RoadBytes ? roads : null; }

        /// <summary>Номер бита клетки или −1 за краем карты.</summary>
        public static int RoadBit(int column, int row)
        {
            int c = column - FirstColumn, r = row - FirstRow;
            return c < 0 || r < 0 || c >= RoadColumns || r >= RoadRows ? -1 : r * RoadColumns + c;
        }

        public bool Road(int column, int row)
        {
            int bit = _roads == null ? -1 : RoadBit(column, row);
            return bit >= 0 && (_roads[bit >> 3] & 1 << (bit & 7)) != 0;
        }
        public bool Known => _data != null;

        public static int Index(int column, int row) => (row * Columns + column) * 2;

        /// <summary>Доли луга и лесной подстилки в точке, 0–1.</summary>
        public void At(Vec2 p, out float meadow, out float wood)
        {
            meadow = wood = 0f;
            float x = (p.X - PlanningGrid.OriginEast) / Cell, z = (p.Z - PlanningGrid.OriginNorth) / Cell;
            if (_data == null || x < 0f || z < 0f || x >= Columns - 1 || z >= Rows - 1) return;
            int c = (int)x, r = (int)z;
            float u = x - c, v = z - r;
            int a = Index(c, r), b = Index(c, r + 1);
            meadow = Mix(a, b, u, v); wood = Mix(a + 1, b + 1, u, v);
        }

        /// <summary>Сколько в лесу мха, 0–1. То же поле рисует KingdomGround.shader: зелень стоит на зелёной земле, на палом листе её мало.</summary>
        public static float Moss(Vec2 p)
        {
            float x = p.X, z = p.Z;
            float swell = MathF.Sin(x * 0.43f + 2.1f * MathF.Sin(z * 0.19f)) * MathF.Sin(z * 0.39f + 1.8f * MathF.Sin(x * 0.23f))
                        + 0.45f * MathF.Sin(x * 1.13f + 1.7f * MathF.Sin(z * 0.71f)) * MathF.Sin(z * 1.07f + 1.3f * MathF.Sin(x * 0.83f));
            return Num.SmoothStep(-0.1f, 0.75f, swell);
        }

        float Mix(int a, int b, float u, float v)
        {
            float low = _data[a] + (_data[a + 2] - _data[a]) * u, high = _data[b] + (_data[b + 2] - _data[b]) * u;
            return (low + (high - low) * v) / 255f;
        }
    }

    /// <summary>Лоскут живого покрова 2×2 м: какой, как повёрнут и насколько пышный. Один и тот же в одном и том же месте.</summary>
    public struct MeadowPatch
    {
        public const float Size = 2f;
        public int Column, Row;
        /// <summary>0–2 — луг, 3–4 — лес, −1 — пусто.</summary>
        public sbyte Kind;
        public float X, Y, Z, Cos, Sin, Height, SlopeX, SlopeZ, Chance;

        static uint Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)a * 0x8DA6B343u ^ (uint)b * 0xD8163841u;
                h ^= h >> 13; h *= 0x5BD1E995u; h ^= h >> 15;
                return h;
            }
        }

        /// <summary>busy — занято ли место: дом, постройка, мостовая, дорога.</summary>
        public static MeadowPatch At(int column, int row, GroundCover cover, PlanningGrid grid, Func<Vec2, float> busy)
        {
            uint h = Hash(column, row);
            var m = new MeadowPatch { Column = column, Row = row, Kind = -1 };
            var p = new Vec2((column + 0.5f) * Size + ((h & 255) / 255f - 0.5f) * 0.5f, (row + 0.5f) * Size + ((h >> 8 & 255) / 255f - 0.5f) * 0.5f);
            cover.At(p, out float meadow, out float wood);
            if (meadow + wood < 0.2f || cover.Road(column, row) || grid.NearWater(p)) return m;
            float free = 1f - busy(p);
            if (free < 0.15f) return m;
            m.Chance = (h >> 16 & 255) / 255f;
            // Луг то гуще, то реже: у края и на вытоптанном лоскуты пропадают через один.
            float rough = 0.5f + 0.5f * MathF.Sin(p.X * 0.071f + 1.7f * MathF.Sin(p.Z * 0.043f)) * MathF.Cos(p.Z * 0.083f - 1.1f * MathF.Sin(p.X * 0.037f));
            float dice = (h >> 24) / 255f;
            if (meadow >= wood)
            {
                if (dice > (meadow - 0.1f) * 1.5f * free) return m;
                m.Kind = (sbyte)(rough > 0.62f ? 1 : rough < 0.28f ? 2 : 0);
                m.Height = (0.72f + 0.5f * rough) * (0.6f + 0.4f * free);
            }
            else
            {
                float moss = GroundCover.Moss(p);
                if (dice > (0.16f + 0.24f * rough + 0.60f * moss) * free) return m;
                m.Kind = (sbyte)((h & 1) == 0 ? 3 : 4);
                m.Height = 0.62f + 0.33f * rough + 0.35f * moss;
            }
            float turn = (h >> 4 & 1023) / 1023f * MathF.PI * 2f;
            m.X = p.X; m.Z = p.Z; m.Cos = MathF.Cos(turn); m.Sin = MathF.Sin(turn);
            m.Y = grid.Elevation(p);
            // Лоскут лежит по склону: наклоняется земля, а травинки растут вверх.
            m.SlopeX = (grid.Elevation(p + new Vec2(1f, 0f)) - grid.Elevation(p - new Vec2(1f, 0f))) * 0.5f;
            m.SlopeZ = (grid.Elevation(p + new Vec2(0f, 1f)) - grid.Elevation(p - new Vec2(0f, 1f))) * 0.5f;
            if (m.SlopeX * m.SlopeX + m.SlopeZ * m.SlopeZ > 0.7f) m.Kind = -1;
            return m;
        }
    }
}
