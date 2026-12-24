using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Раскладывает фактуру по постройке при сборке: волокно идёт вдоль каждой доски и бревна, у каждой свой сдвиг и оттенок,
    /// на камне зерно, на штукатурке потёки сверху вниз. Вершин не прибавляется: во вторую развёртку пишется, что это и какого тона,
    /// в третью — где брать фактуру. Все переводы линейные, поэтому швов на углах нет.
    /// </summary>
    static class SurfaceGrain
    {
        /// <summary>Какой краской атласа что нарисовано. Строки — сверху вниз: W дерево и солома, S камень и черепица, P штукатурка и земля, точка — без фактуры.</summary>
        static readonly Dictionary<string, string[]> Maps = new Dictionary<string, string[]>
        {
            ["Settlement_Palette"] = new[] { "........", "WWWW....", "....SSSS", "....WWWW", "SSSS....", "SSSSSSSS", "WWWWSSSS", "WWWWWWWW" },
            ["Veyrholm_BuiltHeritage"] = new[] { "WWW.", "SSS.", "PPSS", "WWWP" },
            ["KD_DevelopmentAtlas"] = new[] { "WW.P", "S...", "PW..", "....", "..W.", "PP.W", "SSSS", "WWWW" },
            ["VH_Settlement_Atlas"] = new[] { "WWWWWWWW", ".S.WWWSS", "SSS---S-", "--------" },
            ["VH_Indoor_Atlas"] = new[] { "WWWW", "W..W", "S..S", "PWW." },
            ["Nature_Atlas"] = new[] { "WW..", "..SS", "..W.", "S.WS" },
            ["North_Atlas"] = new[] { "SSSW", "WWS.", ".PWW", "S..S" },
            ["Gold_Atlas"] = new[] { "PSSS", "WWW.", "..P.", "...." },
            ["Player_Atlas"] = new[] { "WWSS", "PSS.", "...W", ".S.." },
            ["Carts_Atlas"] = new[] { "WWWW", "WS..", "....", "...." },
            ["KD_CityLiving_Atlas"] = Living, ["KD_TR_FieldTales_Atlas"] = Living, ["KD_OF_Aftermath_Atlas"] = Living,
            ["Veyrholm_WeatheredAtlas"] = new[] { "WW", "PW", ".W", "..", "S.", "SS", "WS", "WW" }
        };
        static string[] Living => new[] { "SW.PS..W", "S.SP..WS", "WS.W....", "....WW.W", "....P...", "...W....", "SPSSWSS.", "WWWSWWW." };

        // Метров фактуры на одну картинку: волокно вытянуто втрое.
        const float Along = 2.6f, Across = 0.95f, Stone = 1.7f, Drip = 2.3f, Wide = 1.9f;

        public static bool Knows(string atlas) => atlas != null && Maps.ContainsKey(atlas);

        /// <summary>1 дерево, 2 камень, 3 штукатурка, 0 — без фактуры.</summary>
        public static int Kind(string atlas, Vector2 uv)
        {
            if (!Maps.TryGetValue(atlas, out var rows)) return 0;
            int row = Mathf.Clamp((int)((1f - Mathf.Repeat(uv.y, 1f)) * rows.Length), 0, rows.Length - 1);
            string cells = rows[row];
            char c = cells[Mathf.Clamp((int)(Mathf.Repeat(uv.x, 1f) * cells.Length), 0, cells.Length - 1)];
            return c == 'W' ? 1 : c == 'S' ? 2 : c == 'P' ? 3 : 0;
        }

        /// <summary>mark: вид и тон вершины, place: откуда брать фактуру.</summary>
        public static void Lay(string atlas, List<Vector3> at, List<Vector2> uv, List<int> triangles, out float[] mark, out Vector2[] place)
        {
            int count = at.Count;
            mark = new float[count]; place = new Vector2[count];
            var kind = new int[count];
            for (int i = 0; i < triangles.Count; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2], k = Kind(atlas, (uv[a] + uv[b] + uv[c]) / 3f);
                if (k > 0) kind[a] = kind[b] = kind[c] = k;
            }
            float yaw = Yaw(at, triangles) * Mathf.Deg2Rad;
            Vector3 east = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)), north = new Vector3(-east.z, 0f, east.x);

            // Доски и брёвна — отдельные куски сетки: грани одного куска сходятся в одних и тех же точках.
            var root = new int[count];
            var seen = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < count; i++)
            {
                var key = Vector3Int.RoundToInt(at[i] * 2000f);
                if (seen.TryGetValue(key, out int same)) root[i] = same; else { seen[key] = i; root[i] = i; }
            }
            int Find(int i) { while (root[i] != i) { root[i] = root[root[i]]; i = root[i]; } return i; }
            for (int i = 0; i < triangles.Count; i += 3) { int a = Find(triangles[i]); root[Find(triangles[i + 1])] = a; root[Find(triangles[i + 2])] = a; }
            var parts = new Dictionary<int, List<int>>();
            for (int i = 0; i < count; i++) { int r = Find(i); if (!parts.TryGetValue(r, out var list)) parts[r] = list = new List<int>(); list.Add(i); }

            foreach (var part in parts.Values)
            {
                var middle = Vector3.zero;
                foreach (int i in part) middle += at[i] / part.Count;
                // Число куска из его места: у соседних досок разные рисунок и тон, у дальней сетки они те же.
                float Chance(float x) { x = Mathf.Sin(x) * 43758.547f; return x - Mathf.Floor(x); }
                float seed = Mathf.Round(middle.x * 8f) * 12.99f + Mathf.Round(middle.y * 8f) * 78.23f + Mathf.Round(middle.z * 8f) * 37.72f;
                float tone = Chance(seed), shiftU = Chance(seed + 1.7f), shiftV = Chance(seed + 4.1f);
                var grain = Longest(at, part, middle);
                var one = Vector3.Cross(grain, Mathf.Abs(grain.y) < 0.8f ? Vector3.up : east).normalized; var two = Vector3.Cross(grain, one);
                foreach (int i in part)
                {
                    if (kind[i] == 0) continue;
                    var p = at[i];
                    mark[i] = kind[i] + 0.06f + 0.88f * tone;
                    if (kind[i] == 1) { p -= middle; place[i] = new Vector2(Vector3.Dot(p, grain) / Along + shiftU, (Vector3.Dot(p, one) + 1.3f * Vector3.Dot(p, two)) / Across + shiftV); }
                    // Камень — взгляд с угла куба: на всех трёх сторонах зерно почти без искажения.
                    else if (kind[i] == 2) { float x = Vector3.Dot(p, east), z = Vector3.Dot(p, north); place[i] = new Vector2((x - z * 0.77f) / Stone + shiftU, (p.y - 0.36f * x - 0.28f * z) / Stone + shiftV); }
                    else place[i] = new Vector2(p.y / Drip + shiftU, (Vector3.Dot(p, east) + 1.3f * Vector3.Dot(p, north)) / Wide + shiftV);
                }
            }
        }

        /// <summary>Как повёрнуты стены вокруг вертикали: по площади граней, с шагом в четверть оборота.</summary>
        static float Yaw(List<Vector3> at, List<int> triangles)
        {
            float sin = 0f, cos = 0f;
            for (int i = 0; i < triangles.Count; i += 3)
            {
                var n = Vector3.Cross(at[triangles[i + 1]] - at[triangles[i]], at[triangles[i + 2]] - at[triangles[i]]);
                float flat = Mathf.Sqrt(n.x * n.x + n.z * n.z);
                if (flat < 1e-6f) continue;
                float turn = Mathf.Atan2(n.z, n.x) * 4f;
                sin += Mathf.Sin(turn) * flat; cos += Mathf.Cos(turn) * flat;
            }
            return Mathf.Atan2(sin, cos) * 0.25f * Mathf.Rad2Deg;
        }

        /// <summary>Куда вытянут кусок: главная ось его точек, найденная повторным умножением.</summary>
        static Vector3 Longest(List<Vector3> at, List<int> part, Vector3 middle)
        {
            float xx = 0f, xy = 0f, xz = 0f, yy = 0f, yz = 0f, zz = 0f;
            foreach (int i in part) { var p = at[i] - middle; xx += p.x * p.x; xy += p.x * p.y; xz += p.x * p.z; yy += p.y * p.y; yz += p.y * p.z; zz += p.z * p.z; }
            var v = new Vector3(xx >= yy && xx >= zz ? 1f : 0.2f, yy > xx && yy >= zz ? 1f : 0.2f, zz > xx && zz > yy ? 1f : 0.2f);
            for (int k = 0; k < 24; k++)
            {
                v = new Vector3(xx * v.x + xy * v.y + xz * v.z, xy * v.x + yy * v.y + yz * v.z, xz * v.x + yz * v.y + zz * v.z);
                if (v.sqrMagnitude < 1e-20f) return Vector3.up;
                v.Normalize();
            }
            return v;
        }
    }
}
