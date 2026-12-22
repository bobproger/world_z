using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Ищет в сетке замкнутые куски, вывернутые наизнанку: у крышки сундука и доски указателя в комплекте грани смотрят внутрь,
    /// и с обычным односторонним материалом они были бы невидимы. Нужен только сборщику проекта.
    /// </summary>
    public static class MeshIslands
    {
        /// <summary>positions — x,y,z подряд, triangles — тройки номеров вершин. Возвращает номера треугольников, которые надо развернуть.</summary>
        public static List<int> Inverted(float[] positions, int[] triangles)
        {
            int vertices = positions.Length / 3, count = triangles.Length / 3;
            // Вершины с одинаковым местом — одна точка: по швам развёртки сетка разрезана, но кусок остаётся целым.
            var points = new Dictionary<(int, int, int), int>(vertices);
            var point = new int[vertices];
            for (int i = 0; i < vertices; i++)
            {
                var key = (Cell(positions[i * 3]), Cell(positions[i * 3 + 1]), Cell(positions[i * 3 + 2]));
                if (!points.TryGetValue(key, out point[i])) points[key] = point[i] = points.Count;
            }

            var parent = new int[points.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Root(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
            for (int t = 0; t < count; t++)
            {
                int a = Root(point[triangles[t * 3]]);
                parent[Root(point[triangles[t * 3 + 1]])] = a;
                parent[Root(point[triangles[t * 3 + 2]])] = Root(a);
            }

            var volume = new Dictionary<int, double>();
            var edges = new Dictionary<(int, int), int>();
            var islands = new int[count];
            for (int t = 0; t < count; t++)
            {
                int a = triangles[t * 3], b = triangles[t * 3 + 1], c = triangles[t * 3 + 2], root = islands[t] = Root(point[a]);
                volume.TryGetValue(root, out double v);
                volume[root] = v + Tetrahedron(positions, a, b, c);
                Edge(edges, point[a], point[b]);
                Edge(edges, point[b], point[c]);
                Edge(edges, point[c], point[a]);
            }
            // У открытого листа нет «внутри»: судить о нём по объёму нельзя.
            var open = new HashSet<int>();
            foreach (var e in edges) if (e.Value < 2) open.Add(Root(e.Key.Item1));

            var result = new List<int>();
            for (int t = 0; t < count; t++) if (!open.Contains(islands[t]) && volume[islands[t]] < -1e-7) result.Add(t);
            return result;
        }

        static int Cell(float v) => (int)MathF.Round(v * 10000f);

        static void Edge(Dictionary<(int, int), int> edges, int a, int b)
        {
            if (a == b) return;
            var key = a < b ? (a, b) : (b, a);
            edges.TryGetValue(key, out int n);
            edges[key] = n + 1;
        }

        /// <summary>Шестая часть смешанного произведения: в сумме по замкнутой поверхности даёт объём, со знаком минус у вывернутой.</summary>
        static double Tetrahedron(float[] p, int a, int b, int c)
        {
            double ax = p[a * 3], ay = p[a * 3 + 1], az = p[a * 3 + 2], bx = p[b * 3], by = p[b * 3 + 1], bz = p[b * 3 + 2], cx = p[c * 3], cy = p[c * 3 + 1], cz = p[c * 3 + 2];
            return (ax * (by * cz - bz * cy) + ay * (bz * cx - bx * cz) + az * (bx * cy - by * cx)) / 6.0;
        }
    }
}
