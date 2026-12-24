using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Каменный цоколь под постройкой: стоит по верхней точке земли, а кладка доходит до самой нижней.
    /// Поэтому на склоне под домом нет щели. Сетка своя у каждого места, на ровном не строится совсем.
    /// Камень берётся из того же атласа, что и у домов.
    /// </summary>
    public static class Plinth
    {
        /// <summary>Клетки атласа Veyrholm_BuiltHeritage: столбец, строка сверху.</summary>
        static readonly Vector2 Masonry = new Vector2(2, 1), Slab = new Vector2(1, 2);
        const float Skin = 0.05f, Batter = 0.1f, Dig = 0.18f, Course = 1.5f, Wall = 0.24f, Lift = 0.015f;

        static readonly List<Vector3> _vertices = new List<Vector3>();
        static readonly List<Vector2> _uv = new List<Vector2>();
        static readonly List<int> _triangles = new List<int>();
        /// <summary>Каменное зерно, как у домов: вид куска с тоном и место на фактуре.</summary>
        static readonly List<Vector2> _mark = new List<Vector2>(), _grain = new List<Vector2>();

        /// <summary>Насколько земля под краем основания ниже постройки в самом глубоком месте.</summary>
        static float Gap(GameMap map, Building b, Rect r)
        {
            float low = 0f;
            for (int i = 0; i <= 4; i++)
                for (int k = 0; k <= 4; k++)
                    low = Mathf.Max(low, Below(map, b, new Vector2(Mathf.Lerp(r.xMin, r.xMax, i / 4f), Mathf.Lerp(r.yMin, r.yMax, k / 4f))));
            return low;
        }

        /// <summary>Глубина земли под точкой модели: x вправо, y назад.</summary>
        static float Below(GameMap map, Building b, Vector2 p) => b.Elevation - map.Elevation((Space3.Facade(b.Yaw) * new Vector3(p.x, 0f, p.y)).ToMap() + b.Position);

        public static void Create(Transform parent, GameMap map, Building b, ModelEntry entry, Material stone)
        {
            var type = b.Def.Type;
            // Забор и ограда идут по склону сами, мебель стоит на полу.
            if (stone == null || b.Host != null || b.Def.Furniture || type == BuildingType.Fence) return;
            if (type == BuildingType.Gate)
            {
                // В проёме ворот ступеньки быть не должно: кладка только под столбами.
                foreach (int side in new[] { -1, 1 }) Block(parent, map, b, new Rect(side * 1.32f - 0.3f, -b.Def.Depth * 0.5f, 0.6f, b.Def.Depth), entry, stone, true);
                return;
            }
            // В стойло конь заходит с земли: кладка закрывает низ стен, а пола у неё нет.
            foreach (var rect in entry.Base) Block(parent, map, b, rect, entry, stone, type != BuildingType.Stable);
        }

        static void Block(Transform parent, GameMap map, Building b, Rect rect, ModelEntry entry, Material stone, bool filled)
        {
            float gap = Gap(map, b, rect);
            // Брёвна частокола и сваи сами уходят в землю: им цоколь нужен, только если земля ещё ниже.
            if (gap < Mathf.Max(0.05f, -entry.Bounds.min.y - 0.12f)) return;
            _vertices.Clear(); _uv.Clear(); _triangles.Clear(); _mark.Clear(); _grain.Clear();
            var r = new Rect(rect.xMin - Skin, rect.yMin - Skin, rect.width + Skin * 2f, rect.height + Skin * 2f);
            var corners = new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax) };
            var rng = new Rng((ulong)(uint)b.Id * 7919 + 13);
            for (int i = 0; i < 4; i++)
            {
                if (!filled && i == 0) continue; // перёд стойла открыт
                Side(map, b, corners[i], corners[(i + 1) % 4], ref rng);
                if (filled) continue;
                Vector2 from = corners[i], to = corners[(i + 1) % 4], inward = new Vector2(from.y - to.y, to.x - from.x).normalized * Wall;
                Side(map, b, to, from, ref rng, Wall);
                Quad(Flat(from + inward), Flat(to + inward), Flat(to), Flat(from), Cell(Slab, 0.05f, 0.2f), Cell(Slab, 0.95f, 0.2f), Cell(Slab, 0.95f, 0.05f), Cell(Slab, 0.05f, 0.05f));
            }
            if (filled) Top(r, ref rng);
            var mesh = new Mesh { name = "Цоколь" };
            mesh.SetVertices(_vertices); mesh.SetUVs(0, _uv); mesh.SetUVs(1, _mark); mesh.SetUVs(2, _grain); mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.RecalculateTangents();
            var view = parent.MeshChild("Цоколь", mesh, stone, Layers.Buildings);
            var own = view.gameObject.AddComponent<PlinthMesh>();
            own.Mesh = mesh;
            own.View = view;
            if (!filled) return;
            var box = view.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(r.center.x, -gap * 0.5f - 0.1f, r.center.y);
            box.size = new Vector3(r.width, gap + 0.2f, r.height);
        }

        /// <summary>Одна сторона: кладка по клеткам, книзу чуть шире, низ повторяет землю.</summary>
        static void Side(GameMap map, Building b, Vector2 from, Vector2 to, ref Rng rng, float inset = 0f)
        {
            var along = (to - from).normalized;
            var outward = new Vector2(along.y, -along.x);
            float length = Vector2.Distance(from, to);
            int parts = Mathf.Max(1, Mathf.CeilToInt(length / Course));
            float shift = rng.Range(0f, 0.3f);
            for (int i = 0; i < parts; i++)
            {
                Vector2 a = Vector2.Lerp(from, to, i / (float)parts) + outward * inset, c = Vector2.Lerp(from, to, (i + 1f) / parts) + outward * inset;
                float da = Mathf.Max(0.02f, Below(map, b, a) + Dig), dc = Mathf.Max(0.02f, Below(map, b, c) + Dig);
                Vector2 fa = a + outward * (Batter * Mathf.Min(1f, da)), fc = c + outward * (Batter * Mathf.Min(1f, dc));
                // Углы соседних сторон сходятся: у крайних клеток низ раздаётся и вдоль стены.
                if (i == 0) fa -= along * (Batter * Mathf.Min(1f, da));
                if (i == parts - 1) fc += along * (Batter * Mathf.Min(1f, dc));
                float u0 = shift, u1 = shift + 0.66f * Mathf.Min(1f, length / parts / Course);
                Quad(Flat(a), Flat(c), new Vector3(fc.x, -dc, fc.y), new Vector3(fa.x, -da, fa.y),
                    Cell(Masonry, u0, 0.97f), Cell(Masonry, u1, 0.97f), Cell(Masonry, u1, 0.97f - 0.66f * Mathf.Min(1.4f, dc) / Course), Cell(Masonry, u0, 0.97f - 0.66f * Mathf.Min(1.4f, da) / Course));
            }
        }

        static Vector3 Flat(Vector2 p) => new Vector3(p.x, Lift, p.y);

        static void Top(Rect r, ref Rng rng)
        {
            int nx = Mathf.Max(1, Mathf.CeilToInt(r.width / Course)), nz = Mathf.Max(1, Mathf.CeilToInt(r.height / Course));
            for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                {
                    float x0 = Mathf.Lerp(r.xMin, r.xMax, i / (float)nx), x1 = Mathf.Lerp(r.xMin, r.xMax, (i + 1f) / nx);
                    float z0 = Mathf.Lerp(r.yMin, r.yMax, k / (float)nz), z1 = Mathf.Lerp(r.yMin, r.yMax, (k + 1f) / nz);
                    float u = rng.Range(0.03f, 0.3f), w = rng.Range(0.03f, 0.3f);
                    Quad(new Vector3(x0, Lift, z1), new Vector3(x1, Lift, z1), new Vector3(x1, Lift, z0), new Vector3(x0, Lift, z0), Cell(Slab, u, w + 0.66f), Cell(Slab, u + 0.66f, w + 0.66f), Cell(Slab, u + 0.66f, w), Cell(Slab, u, w));
                }
        }

        static Vector2 Cell(Vector2 cell, float u, float v) => new Vector2((cell.x + u) * 0.25f, 1f - (cell.y + 1f - Mathf.Clamp(v, 0.03f, 0.97f)) * 0.25f);

        /// <summary>Вершины по часовой стрелке, если смотреть снаружи: так Unity рисует лицевую сторону.</summary>
        static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int n = _vertices.Count;
            _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
            _uv.Add(ua); _uv.Add(ub); _uv.Add(uc); _uv.Add(ud);
            float tone = Mathf.Repeat(Mathf.Sin(a.x * 12.99f + a.z * 37.72f + c.x * 4.7f) * 43758.547f, 1f);
            for (int i = n; i < n + 4; i++)
            {
                var p = _vertices[i];
                _mark.Add(new Vector2(0f, 2.06f + 0.88f * tone));
                _grain.Add(new Vector2((p.x - p.z * 0.77f) / 1.7f, (p.y - 0.36f * p.x - 0.28f * p.z) / 1.7f));
            }
            _triangles.Add(n); _triangles.Add(n + 1); _triangles.Add(n + 2);
            _triangles.Add(n); _triangles.Add(n + 2); _triangles.Add(n + 3);
        }
    }

    /// <summary>Сетка принадлежит одному месту и уходит вместе с постройкой.</summary>
    sealed class PlinthMesh : MonoBehaviour
    {
        public Mesh Mesh;
        public MeshRenderer View;
        void OnDestroy() { if (Mesh != null) Destroy(Mesh); }
    }
}
