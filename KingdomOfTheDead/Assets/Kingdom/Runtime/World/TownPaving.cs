using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Мостовая города: площадь, главная улица от ворот до замка и переулки, которыми ходят жители. Вокруг домов — вытоптанная земля
    /// и тропка от двери к улице. Всё лежит плёнкой на ровной земле города: две сетки, два вызова отрисовки, ни одной преграды.
    /// </summary>
    static class TownPaving
    {
        const float Half = 62f, Step = 1f, Lift = 0.02f;

        /// <summary>Возвращает, где земля вытоптана или вымощена: там не растёт трава.</summary>
        public static System.Func<Vec2, float> Lay(Town town, GameMap map, Transform root, Material stone, Material earth)
        {
            if (stone == null || earth == null) return _ => 0f;
            var inward = Vec2.FromYaw(town.GateYaw + 180f);
            var right = Vec2.FromYaw(town.GateYaw - 90f);
            Vec2 World(float u, float v) => town.Center + right * u + inward * v;

            var lanes = new List<(Vec2 A, Vec2 B, float Half)> { (World(0f, -72f), World(0f, 23f), 2.7f) };
            foreach (var man in town.People)
            {
                if (man.Role != ResidentRole.Folk || !man.Walks) continue;
                var way = man.Street;
                // Переулок начинается у площади, а не посреди лужайки.
                if (Vec2.Distance(way[0], town.Square) < 40f && Vec2.Distance(way[0], World(0f, Vec2.Dot(way[0] - town.Center, inward))) > 4f)
                    lanes.Add((World(0f, Vec2.Dot(way[0] - town.Center, inward)), way[0], 1.5f));
                for (int i = 1; i < way.Count; i++) lanes.Add((way[i - 1], way[i], 1.5f));
            }
            var paths = new List<(Vec2 A, Vec2 B)>();
            var yards = new List<(Obb Box, float Wide)>();
            foreach (var p in town.Pieces)
            {
                bool house = p.Model.StartsWith("House") || p.Model == "Trade" || p.Model == "Works";
                if (house)
                {
                    float deep = p.Model == "Works" ? 4f : 3.5f;
                    var door = p.At + Vec2.FromYaw(p.Yaw) * deep;
                    float best = float.MaxValue; var to = door;
                    foreach (var lane in lanes) { var q = Closest(lane.A, lane.B, door); float d = Vec2.Distance(q, door); if (d < best) { best = d; to = q; } }
                    paths.Add((door, to));
                    yards.Add((new Obb(p.At, 8.6f, 7.6f, p.Yaw), 2.6f));
                }
                else if (TownYards.Name(p) is string item)
                    foreach (var box in p.Solid) yards.Add((box, TownYards.IsTree(item) ? 1.9f : 1.2f));
                else if (p.Id != null || p.Model == "Stall")
                    foreach (var box in p.Solid) yards.Add((box, 1.7f));
            }

            float Stone(Vec2 at, float rough)
            {
                float square = 1f - Num.SmoothStep(10.6f, 13.2f, Vec2.Distance(at, town.Square) + rough * 1.2f);
                foreach (var lane in lanes)
                {
                    float d = Vec2.Distance(Closest(lane.A, lane.B, at), at) + rough * 0.7f;
                    square = Mathf.Max(square, 1f - Num.SmoothStep(lane.Half - 0.5f, lane.Half + 1.1f, d));
                }
                return square;
            }
            float Earth(Vec2 at, float rough)
            {
                float worn = 0f;
                foreach (var y in yards) { if (Vec2.SqrDistance(y.Box.Center, at) > 81f) continue; float d = y.Box.Distance(at); if (d < 5f) worn = Mathf.Max(worn, 0.8f * (1f - Num.SmoothStep(0.3f, y.Wide, d + rough * 0.8f))); }
                foreach (var way in paths) worn = Mathf.Max(worn, 0.85f * (1f - Num.SmoothStep(0.3f, 1.5f, Vec2.Distance(Closest(way.A, way.B, at), at) + rough * 0.5f)));
                // У кромки мостовой трава вытоптана.
                foreach (var lane in lanes) worn = Mathf.Max(worn, 0.55f * (1f - Num.SmoothStep(lane.Half, lane.Half + 2.4f, Vec2.Distance(Closest(lane.A, lane.B, at), at) + rough)));
                worn = Mathf.Max(worn, 0.7f * (1f - Num.SmoothStep(12f, 17f, Vec2.Distance(at, town.Square) + rough * 2f)));
                return worn;
            }

            var warm = town.Key == "Gold" ? new Color(0.40f, 0.29f, 0.17f) : new Color(0.30f, 0.235f, 0.165f);
            var a = Film(town, map, World, Earth, at => { float n = Rough(at, 0.09f, 7f); return warm * (0.95f + 0.16f * n); }, 0.28f);
            var b = Film(town, map, World, Stone, at => { float n = Rough(at, 0.07f, 31f); return new Color(0.92f + 0.12f * n, 0.92f + 0.10f * n, 0.92f + 0.07f * n); }, 0.25f);
            Show(root, "Вытоптанная земля", a, earth);
            Show(root, "Мостовая", b, stone);
            // В тронном зале трава не растёт.
            var seat = town.Pieces.Find(p => p.Model == "Keep");
            var keep = new Obb(seat.At, 22f, 20f, seat.Yaw);
            return at =>
            {
                float far = Vec2.Distance(at, town.Center);
                if (far > 74f) return 0f;
                if (keep.Distance(at) < 1f) return 1f;
                if (far > 58f && far < 67f) return 1f;
                foreach (var p in town.Pieces) if (Vec2.SqrDistance(p.At, at) < 500f) foreach (var box in p.Solid) if (box.Distance(at) < 0.9f) return 1f;
                return Mathf.Max(Stone(at, Rough(at, 0.33f, 13f)) * 1.6f, Earth(at, Rough(at, 0.33f, 13f)) * 1.25f);
            };
        }

        static void Show(Transform root, string name, Mesh mesh, Material material)
        {
            var r = root.MeshChild(name, mesh, material, Layers.Static);
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static Vec2 Closest(Vec2 a, Vec2 b, Vec2 p)
        {
            var d = b - a;
            float l = d.SqrLength;
            return l < 0.0001f ? a : a + d * Num.Clamp01(Vec2.Dot(p - a, d) / l);
        }

        static float Rough(Vec2 p, float scale, float shift) => Mathf.PerlinNoise(p.X * scale + shift + 100f, p.Z * scale - shift + 100f) * 2f - 1f;

        static Mesh Film(Town town, GameMap map, System.Func<float, float, Vec2> world, System.Func<Vec2, float, float> cover, System.Func<Vec2, Color> tint, float perMetre)
        {
            int n = Mathf.RoundToInt(Half * 2f / Step) + 1, deep = n + 10;
            var alpha = new float[n * deep];
            for (int j = 0; j < deep; j++)
                for (int i = 0; i < n; i++)
                {
                    var at = world(i * Step - Half, j * Step - Half - 10f);
                    float far = Vec2.Distance(at, town.Center);
                    // За стеной мостовая есть только перед воротами.
                    if (far > Half && Mathf.Abs(i * Step - Half) > 5f) continue;
                    alpha[j * n + i] = cover(at, Rough(at, 0.33f, 13f)) * (1f - Num.SmoothStep(66f, 72f, far));
                }
            var index = new int[n * deep];
            var points = new List<Vector3>(); var ups = new List<Vector3>(); var colors = new List<Color>(); var uvs = new List<Vector2>(); var faces = new List<int>();
            int At(int i, int j)
            {
                int k = j * n + i;
                if (index[k] != 0) return index[k] - 1;
                var p = world(i * Step - Half, j * Step - Half - 10f);
                var c = tint(p); c.a = alpha[k];
                points.Add(p.ToWorld(map.Elevation(p) + Lift)); ups.Add(Vector3.up); colors.Add(c);
                uvs.Add(new Vector2((i * Step - Half) * perMetre, (j * Step) * perMetre));
                index[k] = points.Count;
                return points.Count - 1;
            }
            for (int j = 0; j + 1 < deep; j++)
                for (int i = 0; i + 1 < n; i++)
                {
                    int k = j * n + i;
                    if (alpha[k] + alpha[k + 1] + alpha[k + n] + alpha[k + n + 1] <= 0.02f) continue;
                    int p = At(i, j), q = At(i + 1, j), r = At(i, j + 1), s = At(i + 1, j + 1);
                    // u — вправо от входа, v — вглубь: сверху такой обход идёт по часовой стрелке.
                    faces.Add(p); faces.Add(r); faces.Add(q); faces.Add(q); faces.Add(r); faces.Add(s);
                }
            var mesh = new Mesh { name = "Мостовая " + town.Key };
            mesh.SetVertices(points); mesh.SetNormals(ups); mesh.SetColors(colors); mesh.SetUVs(0, uvs); mesh.SetTriangles(faces, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
