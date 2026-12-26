using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Что рисует поле объектов карты: у каждого класса своя дальность.</summary>
    public enum FieldClass : byte { Tree, Grass, Fern, Reed, Bush, Rock, Shrub, SmallProp, LargeProp, Interior, Stain }

    /// <summary>
    /// Дальности показа для Low / Medium / High. Low и Medium — профили mobile и balanced из Frame_Budget комплекта,
    /// High дальше для сильных телефонов.
    /// </summary>
    public sealed class LodProfile
    {
        public string Name;
        /// <summary>Границы LOD по классам; последняя граница — дальность исчезновения.</summary>
        public float[][] Ranges;
        public float Land, BuildingLod, BuildingFar, ShadowDistance, RenderScale;
        public int ShadowMap, FieldTriangleBudget;
        public float RefreshSeconds, RefreshTranslation, RefreshAngle;

        public static readonly LodProfile Low = new LodProfile
        {
            Name = "Низкое", Land = 280, BuildingLod = 18, BuildingFar = 155, ShadowDistance = 28, RenderScale = 0.7f, ShadowMap = 1024, FieldTriangleBudget = 93000, RefreshSeconds = .09f, RefreshTranslation = .40f, RefreshAngle = 1.3f,
            Ranges = new[] { new[] { 12f, 38f, 135f }, new[] { 22f }, new[] { 35f }, new[] { 28f }, new[] { 55f }, new[] { 80f }, new[] { 8f, 21f, 48f }, new[] { 15f,35f }, new[] { 20f,60f }, new[] { 25f }, new[] { 25f } }
        };
        public static readonly LodProfile Medium = new LodProfile
        {
            Name = "Среднее", Land = 300, BuildingLod = 24, BuildingFar = 175, ShadowDistance = 40, RenderScale = 0.8f, ShadowMap = 1024, FieldTriangleBudget = 125000, RefreshSeconds = .065f, RefreshTranslation = .33f, RefreshAngle = 1.1f,
            Ranges = new[] { new[] { 16f, 48f, 155f }, new[] { 26f }, new[] { 42f }, new[] { 34f }, new[] { 65f }, new[] { 90f }, new[] { 10f, 26f, 58f }, new[] { 18f,40f }, new[] { 24f,72f }, new[] { 28f }, new[] { 28f } }
        };
        public static readonly LodProfile High = new LodProfile
        {
            Name = "Высокое", Land = 420, BuildingLod = 34, BuildingFar = 240, ShadowDistance = 55, RenderScale = 1f, ShadowMap = 2048, FieldTriangleBudget = 165000, RefreshSeconds = .05f, RefreshTranslation = .25f, RefreshAngle = .85f,
            Ranges = new[] { new[] { 17f, 47f, 182f }, new[] { 34f }, new[] { 54f }, new[] { 44f }, new[] { 85f }, new[] { 120f }, new[] { 14f, 36f, 80f }, new[] { 24f,52f }, new[] { 32f,95f }, new[] { 32f }, new[] { 32f } }
        };
        /// <summary>Для самых сильных телефонов: дальше лес и тени, гуще трава, лучи и отражения. Правила игры те же.</summary>
        public static readonly LodProfile Ultra = new LodProfile
        {
            Name = "Максимум", Land = 460, BuildingLod = 44, BuildingFar = 280, ShadowDistance = 70, RenderScale = 1f, ShadowMap = 4096, FieldTriangleBudget = 215000, RefreshSeconds = .04f, RefreshTranslation = .2f, RefreshAngle = .7f,
            Ranges = new[] { new[] { 24f, 62f, 210f }, new[] { 42f }, new[] { 66f }, new[] { 54f }, new[] { 100f }, new[] { 140f }, new[] { 18f, 44f, 96f }, new[] { 30f,64f }, new[] { 40f,110f }, new[] { 40f }, new[] { 40f } }
        };
        public static readonly LodProfile[] All = { Low, Medium, High, Ultra };
        /// <summary>0 — низкое, 1 — среднее, 2 — высокое, 3 — максимальное.</summary>
        public int Level => Array.IndexOf(All, this);

        /// <summary>Докуда тень у людей, коней и мертвецов: в большую ночь это половина всех треугольников кадра.</summary>
        public float BodyShadow => Level == 0 ? 13f : Level == 1 ? 18f : Level == 2 ? 28f : 45f;

        public float Range(FieldClass c) { var r = Ranges[(int)c]; return r[r.Length - 1]; }
        public float MaxRange { get { float m = 0; foreach (var r in Ranges) if (r[r.Length - 1] > m) m = r[r.Length - 1]; return m; } }
    }

    public sealed class FieldModel
    {
        public readonly string Name;
        public readonly FieldClass Class;
        /// <summary>Габариты при масштабе 1: высота над основанием и радиус описанного цилиндра.</summary>
        public readonly float Height, Radius;
        public FieldModel(string name, FieldClass c, float height, float radius) { Name = name; Class = c; Height = height; Radius = radius; }
    }

    /// <summary>Один объект карты в поле. Cos и Sin уже умножены на масштаб: матрица собирается без тригонометрии.</summary>
    public struct FieldItem
    {
        public const byte Normal = 0, Changed = 1, Hidden = 2;
        public float X, Y, Z, Scale, Cos, Sin;
        public ushort Model;
        /// <summary>Changed — срубленное дерево (остался пень) или открытая крышка; Hidden — объекта больше нет.</summary>
        public byte State;
        /// <summary>Накрыт постройкой игрока: трава не должна торчать сквозь пол.</summary>
        public bool Covered, StaticCovered;
        /// <summary>Ключ EntityId у природы, номер в таблице у предметов.</summary>
        public ulong Key;

        /// <summary>yawDeg — угол комплекта (против часовой стрелки, если смотреть сверху); в мире Unity это поворот на −yaw вокруг Y.</summary>
        public static FieldItem Place(ushort model, float east, float north, float elevation, float yawDeg, float scale, ulong key)
        {
            float r = -yawDeg * Angles.Deg2Rad;
            return new FieldItem { Model = model, X = east, Y = elevation, Z = north, Scale = scale, Cos = System.MathF.Cos(r) * scale, Sin = System.MathF.Sin(r) * scale, Key = key };
        }
        public Vec2 Position => new Vec2(X, Z);
    }

    public sealed class FieldCell
    {
        public readonly int Column, Row;
        public readonly List<FieldItem>[] Classes = new List<FieldItem>[11];
        public float MinY = float.MaxValue, MaxY = float.MinValue;
        public float MinX = float.MaxValue, MaxX = float.MinValue, MinZ = float.MaxValue, MaxZ = float.MinValue;
        public FieldCell(int column, int row) { Column = column; Row = row; }
        public float X0 => PlanningGrid.OriginEast + Column * Field.CellSize;
        public float Z0 => PlanningGrid.OriginNorth + Row * Field.CellSize;
    }

    /// <summary>Плоскость отсечения: внутри, если nx·x + ny·y + nz·z + d ≥ 0.</summary>
    public struct ClipPlane { public float X, Y, Z, D; }

    public struct FieldView
    {
        public float X, Y, Z;
        public ClipPlane[] Planes;
        /// <summary>Ближе этого деревья остаются, даже если камера на них не смотрит: их тени видны.</summary>
        public float KeepRadius;
        /// <summary>0 = default 1; only aesthetic foliage may have a reduced range, never trees, loot or stones.</summary>
        public float DetailScale;
    }

    /// <summary>Adaptive vegetation quality based on actual submitted triangle counts.
    /// Hysteresis and a hard floor prevent oscillation and never affect nearby vegetation or gameplay objects.</summary>
    public sealed class FieldDetailGovernor
    {
        public float Scale { get; private set; } = 1f;
        public const float Minimum = .58f;
        public void Reset() => Scale = 1f;
        public void Observe(int triangles, int budget, float seconds)
        {
            if (budget <= 0 || seconds <= 0f) return;
            if (triangles > budget)
                Scale = Num.Clamp(Scale - Num.Clamp((triangles/(float)budget - 1f) * seconds * 1.0f, .015f, .09f), Minimum, 1f);
            else if (triangles < budget * .78f)
                Scale = Num.Clamp(Scale + seconds * .08f, Minimum, 1f);
        }
    }

    public interface IFieldSink
    {
        /// <summary>fade — множитель размера у границы видимости: объект вырастает, а не возникает.</summary>
        void Draw(in FieldItem item, FieldModel model, int lod, float fade, float distance);
    }

    /// <summary>
    /// Объекты карты по клеткам 32 м. Каждый кадр выбирает видимое и уровень детализации.
    /// Без движка: по этой же выборке тест считает бюджет треугольников на настоящей карте.
    /// </summary>
    public sealed class Field
    {
        public const float CellSize = 32f;
        const int CellsPerChunk = 8;
        public readonly List<FieldModel> Models;
        readonly Dictionary<int, FieldCell> _cells = new Dictionary<int, FieldCell>();
        readonly Dictionary<ulong, long> _where = new Dictionary<ulong, long>();
        readonly List<Obb> _coverCandidates = new List<Obb>();

        public Field(List<FieldModel> models) { Models = models; }
        public int Count => _where.Count;
        public uint Revision { get; private set; }

        static int Key(int column, int row) => row << 12 | column;
        static int Column(float x) => Num.Clamp((int)((x - PlanningGrid.OriginEast) / CellSize), 0, (int)(PlanningGrid.SpanEast / CellSize) - 1);
        static int Row(float z) => Num.Clamp((int)((z - PlanningGrid.OriginNorth) / CellSize), 0, (int)(PlanningGrid.SpanNorth / CellSize) - 1);

        public void Add(in FieldItem item)
        {
            int c = Column(item.X), r = Row(item.Z), key = Key(c, r);
            if (!_cells.TryGetValue(key, out var cell)) _cells[key] = cell = new FieldCell(c, r);
            var model = Models[item.Model];
            var list = cell.Classes[(int)model.Class] ??= new List<FieldItem>();
            // Адрес: клетка, класс, номер в списке. Из списков ничего не удаляется по одному, поэтому адрес постоянен.
            _where[item.Key] = (long)key << 32 | (long)(byte)model.Class << 24 | (uint)list.Count;
            list.Add(item);
            Revision++;
            float extent=model.Radius * item.Scale;
            cell.MinX=System.MathF.Min(cell.MinX,item.X-extent); cell.MaxX=System.MathF.Max(cell.MaxX,item.X+extent);
            cell.MinZ=System.MathF.Min(cell.MinZ,item.Z-extent); cell.MaxZ=System.MathF.Max(cell.MaxZ,item.Z+extent);
            if (item.Y - .25f*item.Scale < cell.MinY) cell.MinY = item.Y - .25f*item.Scale;
            float top = item.Y + model.Height * item.Scale;
            if (top > cell.MaxY) cell.MaxY = top;
        }

        /// <summary>Убирает все клетки чанка 256 м.</summary>
        public void RemoveChunk(int east, int north)
        {
            for (int r = 0; r < CellsPerChunk; r++)
                for (int c = 0; c < CellsPerChunk; c++)
                {
                    int key = Key(east * CellsPerChunk + c, north * CellsPerChunk + r);
                    if (!_cells.TryGetValue(key, out var cell)) continue;
                    foreach (var list in cell.Classes) if (list != null) foreach (var i in list) _where.Remove(i.Key);
                    _cells.Remove(key); Revision++;
                }
        }

        public bool TryGet(ulong key, out FieldItem item)
        {
            if (_where.TryGetValue(key, out long at)) { item = _cells[(int)(at >> 32)].Classes[(int)(at >> 24 & 0xFF)][(int)(at & 0xFFFFFF)]; return true; }
            item = default;
            return false;
        }

        public void SetState(ulong key, byte state)
        {
            if (!_where.TryGetValue(key, out long at)) return;
            var list = _cells[(int)(at >> 32)].Classes[(int)(at >> 24 & 0xFF)];
            var item = list[(int)(at & 0xFFFFFF)];
            if(item.State == state) return;
            item.State = state;
            list[(int)(at & 0xFFFFFF)] = item; Revision++;
        }

        /// <summary>Дерево подросло: тот же объект, другой масштаб.</summary>
        public bool Resize(ulong key, float times)
        {
            if (!_where.TryGetValue(key, out long at)) return false;
            var list = _cells[(int)(at >> 32)].Classes[(int)(at >> 24 & 0xFF)];
            var item = list[(int)(at & 0xFFFFFF)];
            item.Scale *= times; item.Cos *= times; item.Sin *= times;
            list[(int)(at & 0xFFFFFF)] = item; Revision++;
            return true;
        }

        const float Clear = 1.2f;
        /// <summary>На сколько метров вокруг постройки расчищают место: куст шире травинки, его убирают дальше от стены.</summary>
        public static float Gap(FieldClass kind) => kind == FieldClass.Bush || kind == FieldClass.Shrub ? Clear : kind == FieldClass.Fern || kind == FieldClass.Reed ? 0.8f : kind == FieldClass.Grass ? 0.55f : 0.25f;

        /// <summary>Прячет мелкую растительность под постройками. Деревья и камни не трогает: стройка на них и так запрещена.</summary>
        public void Cover(Vec2 center, float radius, IReadOnlyList<Building> buildings)
        {
            for (int r = Row(center.Z - radius); r <= Row(center.Z + radius); r++)
                for (int c = Column(center.X - radius); c <= Column(center.X + radius); c++)
                {
                    if (!_cells.TryGetValue(Key(c, r), out var cell)) continue;
                    // Один расчёт повёрнутого пятна на здание/клетку, а не на каждую травинку.
                    // Отбрасываем только заведомо далёкие пятна. Min/Max включают фактические позиции,
                    // даже когда элемент у края карты был отнесён в крайнюю клетку.
                    _coverCandidates.Clear();
                    for (int j = 0; j < buildings.Count; j++)
                    {
                        var b = buildings[j];
                        if (!b.IsAlive) continue;
                        Obb footprint = b.Footprint;
                        const float margin = Clear + .001f; // самый широкий зазор + запас для округления
                        float x = System.MathF.Abs(footprint.Right.X) * footprint.HalfWidth + System.MathF.Abs(footprint.Forward.X) * footprint.HalfDepth + margin;
                        float z = System.MathF.Abs(footprint.Right.Z) * footprint.HalfWidth + System.MathF.Abs(footprint.Forward.Z) * footprint.HalfDepth + margin;
                        var p = footprint.Center;
                        if (p.X + x < cell.MinX || p.X - x > cell.MaxX || p.Z + z < cell.MinZ || p.Z - z > cell.MaxZ) continue;
                        _coverCandidates.Add(footprint);
                    }
                    for (int k = (int)FieldClass.Grass; k <= (int)FieldClass.SmallProp; k++)
                    {
                        if (k == (int)FieldClass.Rock || cell.Classes[k] == null) continue;
                        var list = cell.Classes[k];
                        float gap = Gap((FieldClass)k);
                        for (int i = 0; i < list.Count; i++)
                        {
                            var item = list[i];
                            bool covered = false;
                            // Точный исходный предикат сохраняется для всех кандидатов.
                            foreach (var footprint in _coverCandidates) if (footprint.Distance(item.Position) < gap) { covered = true; break; }
                            if (covered == item.Covered) continue;
                            item.Covered = covered;
                            list[i] = item; Revision++;
                        }
                    }
                }
        }

        public void ResetCoverage()
        {
            foreach(var c in _cells.Values)foreach(var list in c.Classes) if(list!=null)
                for(int i=0;i<list.Count;i++)
                {
                    var item=list[i];if(!item.Covered)continue;
                    item.Covered=false;list[i]=item;Revision++;
                }
        }

        public void Visit(in FieldView v, LodProfile profile, IFieldSink sink)
        {
            float max = profile.MaxRange;
            for (int r = Row(v.Z - max); r <= Row(v.Z + max); r++)
                for (int c = Column(v.X - max); c <= Column(v.X + max); c++)
                {
                    if (!_cells.TryGetValue(Key(c, r), out var cell)) continue;
                    float x0 = cell.X0, z0 = cell.Z0;
                    float dx = v.X < x0 ? x0 - v.X : v.X > x0 + CellSize ? v.X - x0 - CellSize : 0f;
                    float dz = v.Z < z0 ? z0 - v.Z : v.Z > z0 + CellSize ? v.Z - z0 - CellSize : 0f;
                    float near = System.MathF.Sqrt(dx * dx + dz * dz);
                    if (near > max) continue;
                    // Кроны и кусты выходят за край клетки, поэтому её коробка чуть шире.
                    int side = Classify(v.Planes, cell.MinX - .1f, cell.MinY - .1f, cell.MinZ - .1f, cell.MaxX + .1f, cell.MaxY + .1f, cell.MaxZ + .1f);
                    if (side < 0 && near > v.KeepRadius) continue;
                    for (int k = 0; k < cell.Classes.Length; k++)
                        if (cell.Classes[k] != null && near < profile.Range((FieldClass)k)) Items(v, profile.Ranges[k], cell.Classes[k], (FieldClass)k, side, sink);
                }
        }

        void Items(in FieldView v, float[] ranges, List<FieldItem> list, FieldClass kind, int side, IFieldSink sink)
        {
            float far = ranges[ranges.Length - 1];
            float scale = v.DetailScale > 0f ? Num.Clamp(v.DetailScale,FieldDetailGovernor.Minimum,1f) : 1f;
            if (kind == FieldClass.Grass || kind == FieldClass.Fern || kind == FieldClass.Reed || kind == FieldClass.Bush || kind == FieldClass.Shrub)
                far = System.MathF.Max(System.MathF.Min(10f,far), far * scale);
            float farSqr = far * far, fadeFrom = far * 0.88f;
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (item.State == FieldItem.Hidden || item.Covered || item.StaticCovered) continue;
                float dx = item.X - v.X, dy = item.Y - v.Y, dz = item.Z - v.Z, sqr = dx * dx + dy * dy + dz * dz;
                if (sqr >= farSqr) continue;
                var model = Models[item.Model];
                float d = System.MathF.Sqrt(sqr);
                bool keep = model.Class == FieldClass.Tree && d < v.KeepRadius;
                if (!keep && side < 1)
                {
                    float h = model.Height * item.Scale * 0.5f, width = model.Radius * item.Scale, radius = System.MathF.Sqrt(h*h+width*width);
                    if (side < 0 || !Inside(v.Planes, item.X, item.Y + h, item.Z, radius)) continue;
                }
                int lod = 0;
                while (lod < ranges.Length - 1 && d >= ranges[lod]) lod++;
                float fade = d <= fadeFrom ? 1f : (far - d) / (far - fadeFrom);
                sink.Draw(item, model, lod, fade, d);
            }
        }

        static bool Inside(ClipPlane[] planes, float x, float y, float z, float radius)
        {
            foreach (var p in planes) if (p.X * x + p.Y * y + p.Z * z + p.D < -radius) return false;
            return true;
        }

        /// <summary>−1 — коробка снаружи, 1 — целиком внутри, 0 — пересекает границу.</summary>
        static int Classify(ClipPlane[] planes, float x0, float y0, float z0, float x1, float y1, float z1)
        {
            int result = 1;
            foreach (var p in planes)
            {
                float far = p.X * (p.X > 0 ? x1 : x0) + p.Y * (p.Y > 0 ? y1 : y0) + p.Z * (p.Z > 0 ? z1 : z0) + p.D;
                if (far < 0f) return -1;
                float near = p.X * (p.X > 0 ? x0 : x1) + p.Y * (p.Y > 0 ? y0 : y1) + p.Z * (p.Z > 0 ? z0 : z1) + p.D;
                if (near < 0f) result = 0;
            }
            return result;
        }

        public static FieldClass ClassOf(string category, string model)
        {
            switch (category)
            {
                case "Grass": return FieldClass.Grass;
                case "Fern": return FieldClass.Fern;
                case "Reed": return FieldClass.Reed;
                case "Bush": return FieldClass.Bush;
                case "Rock": return FieldClass.Rock;
                case "tree": return FieldClass.Tree;
                case "shrub": return FieldClass.Shrub;
                case "stain": return FieldClass.Stain;
                case "interior": return FieldClass.Interior;
                default: return MapData.SolidRadius(model) >= 0.5f ? FieldClass.LargeProp : FieldClass.SmallProp;
            }
        }
    }
}
