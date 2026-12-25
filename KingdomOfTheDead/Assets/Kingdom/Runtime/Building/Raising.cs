using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Стройка по брёвнышку: готовая модель разбирается на свои доски, столбы и камни, и они встают снизу вверх, как их ставил бы плотник.
    /// Порядок считается один раз на модель, дальше меняется только число показанных треугольников.
    /// </summary>
    sealed class Raising
    {
        sealed class Plan { public int[] Order; public List<int> Steps; }
        sealed class Piece { public Mesh Mesh; public Plan Plan; public int Shown = -1; public Renderer Renderer; }
        static readonly Dictionary<Mesh, Plan> Known = new Dictionary<Mesh, Plan>();
        readonly List<Piece> _pieces = new List<Piece>();

        public Raising(ModelEntry entry, Transform root)
        {
            foreach (var part in entry.Parts)
            {
                var source = part.Lods[0];
                if (!Known.TryGetValue(source, out var plan)) Known[source] = plan = Sort(source);
                var mesh = Object.Instantiate(source);
                mesh.subMeshCount = 1;
                mesh.SetTriangles(plan.Order, 0);
                var r = root.MeshChild(part.Role, mesh, part.Material, Layers.Ghost);
                r.transform.localPosition = part.Pivot;
                if (part.Role == "Door") r.transform.localRotation = Quaternion.Euler(0f, part.Shut, 0f);
                _pieces.Add(new Piece { Mesh = mesh, Plan = plan, Renderer = r });
            }
            Show(0f);
        }

        public void Show(float share)
        {
            foreach (var p in _pieces)
            {
                int want = Mathf.RoundToInt(Mathf.Clamp01(share) * p.Plan.Order.Length), end = 0;
                foreach (int step in p.Plan.Steps) { if (step > want) break; end = step; }
                if (end == p.Shown) continue;
                p.Shown = end;
                p.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, end), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            }
        }

        public void Visible(bool yes) { foreach (var p in _pieces) p.Renderer.enabled = yes; }

        /// <summary>Копии сеток сами не исчезают.</summary>
        public void Free() { foreach (var p in _pieces) Object.Destroy(p.Mesh); }

        static Plan Sort(Mesh mesh)
        {
            var points = mesh.vertices; var tris = mesh.triangles; int count = tris.Length / 3;
            // Одна деталь — всё, что связано общими точками; швы картинки деталь не рвут.
            var spot = new Dictionary<Vector3Int, int>(); var root = new int[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var key = Vector3Int.RoundToInt(points[i] * 500f);
                if (!spot.TryGetValue(key, out int first)) spot[key] = first = i;
                root[i] = first;
            }
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int t = 0; t < count; t++) for (int k = 1; k < 3; k++) { int a = Find(tris[t * 3]), b = Find(tris[t * 3 + k]); if (a != b) root[b] = a; }
            var size = new Dictionary<int, int>(); var low = new Dictionary<int, float>(); var side = new Dictionary<int, float>();
            for (int t = 0; t < count; t++)
            {
                int id = Find(tris[t * 3]);
                size.TryGetValue(id, out int n); size[id] = n + 1;
                for (int k = 0; k < 3; k++)
                {
                    var p = points[tris[t * 3 + k]];
                    low[id] = low.TryGetValue(id, out float y) ? Mathf.Min(y, p.y) : p.y;
                    side[id] = side.TryGetValue(id, out float x) ? Mathf.Min(x, p.x + p.z) : p.x + p.z;
                }
            }
            var row = new (float Key, int Id, int At)[count];
            for (int t = 0; t < count; t++)
            {
                int id = Find(tris[t * 3]);
                // Слитная стена или крыша поднимается полосами, отдельные доски — целиком, слева направо.
                bool whole = size[id] <= Mathf.Max(24, count / 4);
                float middle = (points[tris[t * 3]].y + points[tris[t * 3 + 1]].y + points[tris[t * 3 + 2]].y) / 3f;
                row[t] = whole ? (low[id] + side[id] * 0.02f, id, t) : (middle, id, t);
            }
            System.Array.Sort(row, (a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Id != b.Id ? a.Id.CompareTo(b.Id) : a.At.CompareTo(b.At));
            var plan = new Plan { Order = new int[count * 3], Steps = new List<int>() };
            for (int i = 0; i < count; i++)
            {
                for (int k = 0; k < 3; k++) plan.Order[i * 3 + k] = tris[row[i].At * 3 + k];
                if (i + 1 == count || row[i + 1].Id != row[i].Id || row[i + 1].Key != row[i].Key) plan.Steps.Add((i + 1) * 3);
            }
            return plan;
        }
    }
}
