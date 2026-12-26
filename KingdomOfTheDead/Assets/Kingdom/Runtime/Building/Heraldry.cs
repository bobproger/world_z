using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Убранство поселения: стяги со львом, флаги на древках и факелы. Чем выше уровень постройки, тем оно богаче.
    /// Всё снаружи стен и без коллайдеров: проходы, двери и места под постройками остаются прежними.
    /// </summary>
    sealed class Heraldry
    {
        /// <summary>Полотно: место верхнего края, поворот наружу и размер. У флага место — верх полотна у древка.</summary>
        public struct Cloth { public Vector3 At; public float Turn, Width, Height; public bool Flag; }

        /// <summary>Что навешано на постройку: древки и кованые скобы одной сеткой, полотна и огни.</summary>
        public sealed class Set
        {
            public Mesh Frame;
            public readonly List<Cloth> Cloths = new List<Cloth>();
            /// <summary>Где горит пламя и куда от стены смотрит факел, в осях модели.</summary>
            public readonly List<(Vector3 At, Vector3 Out)> Torches = new List<(Vector3, Vector3)>();
        }

        const int Variants = 3, Columns = 4, Rows = 6, Length = 7, Breadth = 2;
        // Краски общей палитры построек: светлое дерево, тёмное дерево и железо.
        const int Wood = 4, Iron = 24, Pitch = 27;
        /// <summary>Знамя занимает верх картинки, флаг — нижнюю четверть.</summary>
        const float Split = 0.25f;

        readonly Dictionary<int, Set> _sets = new Dictionary<int, Set>();
        readonly SettlementTrim _trim;
        readonly Mesh[] _banners = new Mesh[Variants], _flags = new Mesh[Variants];
        readonly Vector3[] _cloth = new Vector3[2 * (Columns + 1) * (Rows + 1)], _pennant = new Vector3[2 * (Length + 1) * (Breadth + 1)];
        readonly List<(Vector3 At, Vector3 Size, int Tile)> _boxes = new List<(Vector3, Vector3, int)>();
        float _wait, _gust = 0.5f;

        public Heraldry(SettlementTrim trim)
        {
            _trim = trim;
            for (int i = 0; i < Variants; i++)
            {
                _banners[i] = Sheet("Стяг", Columns, Rows, Split, 1f);
                _flags[i] = Sheet("Флаг", Length, Breadth, 0f, Split);
            }
            Wave(0f);
        }

        /// <summary>Полотно с двумя сторонами: у каждой свои нормали, иначе изнанка светилась бы как лицо.</summary>
        static Mesh Sheet(string name, int across, int down, float low, float high)
        {
            int side = (across + 1) * (down + 1), n = 0;
            var uv = new Vector2[side * 2];
            var triangles = new int[across * down * 12];
            for (int y = 0; y <= down; y++)
                for (int x = 0; x <= across; x++)
                    uv[y * (across + 1) + x] = uv[side + y * (across + 1) + x] = new Vector2(x / (float)across, Mathf.Lerp(high - 0.004f, low + 0.004f, y / (float)down));
            for (int y = 0; y < down; y++)
                for (int x = 0; x < across; x++)
                {
                    int a = y * (across + 1) + x, b = a + 1, c = a + across + 2, d = a + across + 1;
                    triangles[n++] = a; triangles[n++] = b; triangles[n++] = c;
                    triangles[n++] = a; triangles[n++] = c; triangles[n++] = d;
                    triangles[n++] = side + a; triangles[n++] = side + c; triangles[n++] = side + b;
                    triangles[n++] = side + a; triangles[n++] = side + d; triangles[n++] = side + c;
                }
            var mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            mesh.vertices = new Vector3[side * 2];
            mesh.uv = uv;
            mesh.triangles = triangles;
            // Края качаются, поэтому границы берутся с запасом и больше не пересчитываются.
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(2.4f, 2.6f, 1.2f));
            return mesh;
        }

        public Mesh Banner(int id) => _banners[Mathf.Abs(id) % Variants];
        public Mesh Flag(int id) => _flags[Mathf.Abs(id) % Variants];

        /// <summary>Одна волна на все полотна: сеток всего шесть, сколько бы стягов ни висело.</summary>
        public void Tick(float dt, float time, Vector3 at)
        {
            if ((_wait -= dt) > 0f) return;
            _wait = 1f / 30f;
            // Полотна поднимает тот же порыв, что кладёт траву у стен.
            _gust = Gale.At(at);
            Wave(time);
        }

        void Wave(float time)
        {
            for (int i = 0; i < Variants; i++)
            {
                float phase = i * 2.1f, gust = (0.45f + 0.55f * Mathf.Clamp01(Gale.Force)) * (0.65f + 0.35f * Mathf.Sin(time * 0.6f + phase)) * (0.7f + 0.6f * _gust);
                for (int y = 0; y <= Rows; y++)
                    for (int x = 0; x <= Columns; x++)
                    {
                        float u = x / (float)Columns, v = y / (float)Rows;
                        // Верх держит перекладина, поэтому качается низ; к стене полотно не заходит.
                        float swing = v * v * (0.045f + 0.045f * Mathf.Sin(time * 1.5f + phase)) * gust;
                        float fold = v * 0.028f * (1f + Mathf.Sin(u * 7.5f + time * 2.1f + phase + v * 2.4f));
                        float notch = y == Rows ? 0.13f * (1f - Mathf.Abs(u * 2f - 1f)) : 0f;
                        Both(_cloth, y * (Columns + 1) + x, new Vector3(u - 0.5f, notch - v, -swing - fold));
                    }
                Lay(_banners[i], _cloth);
                for (int y = 0; y <= Breadth; y++)
                    for (int x = 0; x <= Length; x++)
                    {
                        float u = x / (float)Length, v = y / (float)Breadth, narrow = Mathf.Lerp(1f, 0.62f, u);
                        float wave = Mathf.Sin(u * 7f - time * 5.2f + phase) * 0.11f * Mathf.Sqrt(u) * gust;
                        // Флаг двухвостый, свободный край чуть провисает.
                        float end = x == Length && y == Breadth / 2 ? 0.16f : 0f;
                        Both(_pennant, y * (Length + 1) + x, new Vector3(u - end, (0.5f - v) * narrow - 0.5f - u * 0.16f + wave * 0.25f, wave));
                    }
                Lay(_flags[i], _pennant);
            }
        }

        static void Both(Vector3[] points, int i, Vector3 at) => points[i] = points[points.Length / 2 + i] = at;

        static void Lay(Mesh mesh, Vector3[] points)
        {
            var bounds = mesh.bounds;
            mesh.vertices = points;
            mesh.RecalculateNormals();
            mesh.bounds = bounds;
        }

        // ---------------------------------------------------------------- что где висит

        public Set For(Building b)
        {
            // Стены стоят сплошной цепью: стяги и факелы висят через звено-другое.
            int pick = b.Def.Type == BuildingType.Palisade || b.Def.Type == BuildingType.StoneWall ? b.Id % 4 : 0;
            int key = (int)b.Def.Type * 64 + b.Level * 4 + pick;
            if (_sets.TryGetValue(key, out var set)) return set;
            set = new Set();
            _boxes.Clear();
            Fill(set, b.Def, b.Level, pick);
            if (_boxes.Count > 0) set.Frame = _trim.Boxes($"{b.Def.Type} убранство {b.Level}", _boxes);
            if (set.Frame == null && set.Cloths.Count == 0) set = null;
            _sets[key] = set;
            return set;
        }

        void Fill(Set set, BuildingDef def, int level, int pick)
        {
            float w = def.Width * 0.5f, d = def.Depth * 0.5f;
            switch (def.Type)
            {
                case BuildingType.Heart:
                    // Сперва одно знамя за сердцем, потом два, а у крепости — четыре по углам с факелами.
                    if (level == 1) { Pole(set, 1.28f, 0f, 1.28f, 4.1f, 1.15f, 0.6f); break; }
                    float high = level >= 3 ? 3.5f : 3.2f;
                    for (int x = -1; x <= 1; x += 2)
                    {
                        Standard(set, x * (w - 0.21f), d - 0.21f, high, level >= 4 ? 0.95f : 0.8f, level >= 3 ? 180f : 0f);
                        if (level < 3) continue;
                        Standard(set, x * (w - 0.21f), 0.21f - d, high, level >= 4 ? 0.95f : 0.8f, 0f);
                        Torch(set, x * (w + 0.12f), 1.05f, 0.21f - d, x, 0f);
                        if (level >= 4) Torch(set, x * (w + 0.12f), 1.05f, d - 0.21f, x, 0f);
                    }
                    break;
                case BuildingType.Tower:
                    Pole(set, 0f, 6.5f, 0f, 8.9f, level >= 3 ? 1.5f : 1.2f, level >= 3 ? 0.75f : 0.6f);
                    if (level < 2) break;
                    Hang(set, new Vector3(0f, 4.62f, 1.44f), 180f, 0.95f, 1.75f);
                    if (level >= 3) foreach (int x in new[] { -1, 1 }) Hang(set, new Vector3(x * 1.45f, 4.3f, 0f), x > 0 ? 270f : 90f, 0.95f, 1.75f);
                    foreach (int x in new[] { -1, 1 }) Torch(set, x * 0.95f, 2.15f, level >= 3 ? -1.36f : -1.3f, 0f, -1f);
                    break;
                case BuildingType.Gate:
                    foreach (int x in new[] { -1, 1 })
                    {
                        if (level >= 2) Pole(set, x * (w - 0.13f), 2.2f, 0f, level >= 3 ? 4.5f : 4.1f, 0.85f, 0.45f);
                        // Каменные столбы второго уровня толще брёвен.
                        Torch(set, x * (w - 0.13f), 1.45f, -d - (level >= 2 ? 0.14f : 0.04f), 0f, -1f);
                        if (level >= 3) Torch(set, x * (w - 0.13f), 1.45f, d + 0.14f, 0f, 1f);
                    }
                    break;
                case BuildingType.StoneWall:
                    level += 3;
                    goto case BuildingType.Palisade;
                case BuildingType.Palisade:
                    foreach (int z in new[] { -1, 1 })
                    {
                        if (level >= 4 && pick == 2) Hang(set, new Vector3(0f, 2.05f, z * (d + 0.07f)), z < 0 ? 0f : 180f, 0.75f, 1.35f);
                        if (level >= 3 && pick == 0) Torch(set, 0f, 1.35f, z * (d + 0.14f), 0f, z);
                    }
                    break;
                case BuildingType.Hut:
                    Torch(set, -0.85f, 1.55f, -2.8f, 0f, -1f);
                    break;
                case BuildingType.Storage:
                    foreach (int x in new[] { -1, 1 }) Torch(set, x * 1.2f, 1.75f, -4.27f, 0f, -1f);
                    break;
                case BuildingType.Mine:
                    if (level >= 2) foreach (int x in new[] { -1, 1 }) Torch(set, x * (w - 0.18f), 0.7f, -d * 0.25f - 0.36f, 0f, -1f);
                    break;
            }
        }

        void Box(float x, float y, float z, float a, float h, float c, int tile) => _boxes.Add((new Vector3(x, y, z), new Vector3(a, h, c), tile));

        /// <summary>Древко с флагом: тонкое, сверху кованое навершие.</summary>
        void Pole(Set set, float x, float from, float z, float top, float length, float breadth)
        {
            Box(x, (from + top) * 0.5f, z, 0.075f, top - from, 0.075f, Wood);
            Box(x, top + 0.05f, z, 0.13f, 0.1f, 0.13f, Iron);
            set.Cloths.Add(new Cloth { At = new Vector3(x, top - 0.08f, z), Width = length, Height = breadth, Flag = true });
        }

        /// <summary>Хоругвь: древко с перекладиной, на ней стяг.</summary>
        void Standard(Set set, float x, float z, float top, float width, float turn)
        {
            float front = turn == 0f ? -1f : 1f;
            Box(x, top * 0.5f, z, 0.08f, top, 0.08f, Wood);
            Box(x, top + 0.06f, z, 0.14f, 0.12f, 0.14f, Iron);
            Hang(set, new Vector3(x, top - 0.14f, z + front * 0.07f), turn, width, width * 1.8f);
        }

        /// <summary>Стяг на перекладине. Полотно висит по местной −Z и качается только от стены.</summary>
        void Hang(Set set, Vector3 at, float turn, float width, float height)
        {
            bool side = Mathf.Abs(Mathf.DeltaAngle(turn, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(turn, 270f)) < 1f;
            Box(at.x, at.y + 0.02f, at.z, side ? 0.055f : width + 0.16f, 0.055f, side ? width + 0.16f : 0.055f, Iron);
            set.Cloths.Add(new Cloth { At = at + Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 0f, -0.035f), Turn = turn, Width = width, Height = height });
        }

        /// <summary>Факел в кованой скобе. out — куда от стены смотрит скоба.</summary>
        void Torch(Set set, float x, float y, float z, float outX, float outZ)
        {
            Box(x - outX * 0.1f, y + 0.1f, z - outZ * 0.1f, outX != 0f ? 0.24f : 0.05f, 0.05f, outZ != 0f ? 0.24f : 0.05f, Iron);
            Box(x, y + 0.14f, z, 0.055f, 0.46f, 0.055f, Wood);
            Box(x, y + 0.36f, z, 0.12f, 0.05f, 0.12f, Iron);
            Box(x, y + 0.43f, z, 0.095f, 0.12f, 0.095f, Pitch);
            set.Torches.Add((new Vector3(x, y + 0.48f, z), new Vector3(outX, 0f, outZ)));
        }
    }
}
