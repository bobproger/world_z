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
                        + 0.45f * MathF.Sin(x * 1.13f + z * 0.71f) * MathF.Sin(z * 1.07f - x * 0.63f);
            return Num.SmoothStep(-0.1f, 0.75f, swell);
        }

        float Mix(int a, int b, float u, float v)
        {
            float low = _data[a] + (_data[a + 2] - _data[a]) * u, high = _data[b] + (_data[b + 2] - _data[b]) * u;
            return (low + (high - low) * v) / 255f;
        }
    }

    /// <summary>Валежник, пни и грибы в лесу: по одному предмету на клетку, всегда на том же месте. Низкие, ходить не мешают.</summary>
    public struct ForestLitter
    {
        public const float Size = 5f;
        public const int Kinds = 5;
        public int Column, Row;
        /// <summary>0 — бревно во мху, 1 — трухлявый пень, 2 — боровики, 3 — сухие ветки, 4 — опята; −1 — пусто.</summary>
        public sbyte Kind;
        public Vec2 Place;
        public float Yaw, Scale;

        public static ForestLitter At(int column, int row, GroundCover cover, PlanningGrid grid, Func<Vec2, float> busy)
        {
            uint h = MeadowPatch.Hash(column + 5113, row - 2741), g = MeadowPatch.Hash(row + 977, column + 31337);
            var m = new ForestLitter { Column = column, Row = row, Kind = -1 };
            var p = new Vec2((column + 0.2f + 0.6f * (h & 255) / 255f) * Size, (row + 0.2f + 0.6f * (h >> 8 & 255) / 255f) * Size);
            cover.At(p, out float meadow, out float wood);
            if (wood < 0.45f || wood < meadow || grid.NearWater(p) || busy(p) > 0.05f) return m;
            if (cover.Road((int)MathF.Floor(p.X / MeadowPatch.Size), (int)MathF.Floor(p.Z / MeadowPatch.Size))) return m;
            float moss = GroundCover.Moss(p), dice = (h >> 16 & 255) / 255f, kind = (h >> 24) / 255f;
            if (dice > 0.34f + 0.34f * moss) return m;
            // Грибы любят мох, сухие ветки — палый лист.
            m.Kind = (sbyte)(kind < 0.26f ? 0 : kind < 0.44f ? 1 : kind < 0.66f ? moss > 0.35f ? 2 : 3 : kind < 0.84f ? 3 : 4);
            float ex = grid.Elevation(p + new Vec2(1f, 0f)) - grid.Elevation(p - new Vec2(1f, 0f)), ez = grid.Elevation(p + new Vec2(0f, 1f)) - grid.Elevation(p - new Vec2(0f, 1f));
            if (ex * ex + ez * ez > 1.4f) { m.Kind = -1; return m; }
            m.Place = p; m.Yaw = (g & 1023) / 1023f * 360f; m.Scale = 0.8f + 0.45f * (g >> 10 & 255) / 255f;
            return m;
        }
    }

    /// <summary>Лоскут живого покрова 2×2 м: какой, как повёрнут и насколько пышный. Один и тот же в одном и том же месте.</summary>
    public struct MeadowPatch
    {
        public const float Size = 2f;
        public int Column, Row;
        /// <summary>Низкая трава между лоскутами: на слабом телефоне её нет.</summary>
        public bool Low;
        /// <summary>0–2 — луг, 3–4 — лес, −1 — пусто.</summary>
        public sbyte Kind;
        public float X, Y, Z, Cos, Sin, Height, SlopeX, SlopeZ, Chance;

        internal static uint Hash(int a, int b)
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
            // Лоскут шириной 2 м: у самой кромки его карточки стояли бы на голом песке ровными рядами.
            if (free < 0.82f) return m;
            m.Chance = (h >> 16 & 255) / 255f;
            // Луг то гуще, то реже: у края и на вытоптанном лоскуты пропадают через один.
            float rough = 0.5f + 0.5f * MathF.Sin(p.X * 0.071f + 1.7f * MathF.Sin(p.Z * 0.043f)) * MathF.Cos(p.Z * 0.083f - 1.1f * MathF.Sin(p.X * 0.037f));
            float dice = (h >> 24) / 255f;
            if (meadow >= wood)
            {
                float full = (meadow - 0.1f) * 1.5f * free;
                // Между высокими лоскутами — низкая трава: голых кругов с ровным краем на лугу нет.
                if (dice > full) { if (meadow < 0.42f || free < 0.95f) return m; m.Low = true; }
                m.Kind = (sbyte)(rough > 0.62f ? 1 : rough < 0.28f ? 2 : 0);
                // У края луга трава ниже и реже: ровной кромки нет.
                m.Height = (0.72f + 0.5f * rough) * (0.2f + 0.8f * free) * (0.55f + 0.45f * Num.SmoothStep(0.25f, 0.75f, meadow));
            }
            else
            {
                float moss = GroundCover.Moss(p);
                if (dice > (0.16f + 0.24f * rough + 0.60f * moss) * free) return m;
                m.Kind = (sbyte)((h & 1) == 0 ? 3 : 4);
                m.Height = (0.62f + 0.33f * rough + 0.35f * moss) * (0.2f + 0.8f * free);
            }
            float turn = (h >> 4 & 1023) / 1023f * MathF.PI * 2f;
            // Лоскуты разной ширины и высоты: одинаковых кочек рядами не выходит. В тесноте шире 2 м нельзя.
            float wide = 0.80f + (free > 0.97f ? 0.44f : 0.2f) * ((h >> 10 & 255) / 255f);
            // На голой земле — отдельные кустики травы, а не лоскуты.
            if (m.Kind < 3) wide *= 0.52f + 0.48f * Num.SmoothStep(0.3f, 0.8f, meadow);
            if (m.Low) { m.Height *= 0.5f; wide *= 0.72f; }
            m.Height *= 0.84f + 0.34f * ((h >> 18 & 127) / 127f);
            m.X = p.X; m.Z = p.Z; m.Cos = MathF.Cos(turn) * wide; m.Sin = MathF.Sin(turn) * wide;
            m.Y = grid.Elevation(p);
            // Лоскут лежит по склону: наклоняется земля, а травинки растут вверх.
            m.SlopeX = (grid.Elevation(p + new Vec2(1f, 0f)) - grid.Elevation(p - new Vec2(1f, 0f))) * 0.5f;
            m.SlopeZ = (grid.Elevation(p + new Vec2(0f, 1f)) - grid.Elevation(p - new Vec2(0f, 1f))) * 0.5f;
            if (m.SlopeX * m.SlopeX + m.SlopeZ * m.SlopeZ > 0.7f) m.Kind = -1;
            return m;
        }
    }
}
