using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    public struct CutVertex
    {
        public float X, Y, Z, NX, NY, NZ, U, V;
        /// <summary>Лежит на свежем срезе, а не на коре или старой поверхности камня.</summary>
        public bool Fresh;

        public static CutVertex Lerp(in CutVertex a, in CutVertex b, float t)
        {
            var c = new CutVertex
            {
                X = a.X + (b.X - a.X) * t, Y = a.Y + (b.Y - a.Y) * t, Z = a.Z + (b.Z - a.Z) * t,
                NX = a.NX + (b.NX - a.NX) * t, NY = a.NY + (b.NY - a.NY) * t, NZ = a.NZ + (b.NZ - a.NZ) * t,
                U = a.U + (b.U - a.U) * t, V = a.V + (b.V - a.V) * t, Fresh = a.Fresh && b.Fresh
            };
            float n = MathF.Sqrt(c.NX * c.NX + c.NY * c.NY + c.NZ * c.NZ);
            if (n > 1e-6f) { c.NX /= n; c.NY /= n; c.NZ /= n; }
            return c;
        }
    }

    /// <summary>Сетка без движка: вершины и тройки номеров, лицевая сторона по часовой стрелке, как в Unity.</summary>
    public sealed class CutMesh
    {
        public readonly List<CutVertex> Vertices = new List<CutVertex>();
        public readonly List<int> Triangles = new List<int>();
        public void Clear() { Vertices.Clear(); Triangles.Clear(); }
        public bool IsEmpty => Triangles.Count == 0;

        public void Copy(CutMesh from)
        {
            Clear();
            Vertices.AddRange(from.Vertices);
            Triangles.AddRange(from.Triangles);
        }
    }

    /// <summary>Плоскость X·x + Y·y + Z·z = D. Нормаль единичная и смотрит в сторону того, что откалывается.</summary>
    public struct CutPlane
    {
        public float X, Y, Z, D;
        public CutPlane(float x, float y, float z, float d)
        {
            float n = MathF.Sqrt(x * x + y * y + z * z);
            X = x / n; Y = y / n; Z = z / n; D = d;
        }
        public float Distance(in CutVertex v) => X * v.X + Y * v.Y + Z * v.Z - D;
    }

    /// <summary>
    /// Зарубка в стволе: пол горизонтальный на высоте реза, сверху — наклонная грань. Стороны света — в осях модели.
    /// Apex — координата дна вдоль направления зарубки: у коры равна радиусу, за серединой ствола отрицательна.
    /// </summary>
    public struct WoodNotch
    {
        public float DirX, DirZ, Apex, Floor, Slope, Radius;
        /// <summary>Пол надо закрыть новой гранью. У целого дерева он уже есть: это верх будущего пня.</summary>
        public bool Open;
    }

    /// <summary>Чем закрашен свежий срез: точка атласа и сколько его приходится на радиус (0 — ровный цвет).</summary>
    public struct CutPaint
    {
        public float U, V, Span;
        /// <summary>Вторая краска, пятнами: железная жила в камне. Доля от 0 до 1.</summary>
        public float OreU, OreV, Ore;
    }

    /// <summary>
    /// Режет настоящую сетку дерева и камня: каждый удар выбирает клин из ствола или откалывает кусок валуна, а срез закрывается новой гранью.
    /// Движка не касается, поэтому объёмы и замкнутость проверяются тестами.
    /// </summary>
    public static class MeshCut
    {
        const float Seam = 0.002f;

        // ---------------------------------------------------------------- клин в стволе

        /// <summary>Выбирает клин. Кроны и ветви дальше полутора радиусов от оси не задевает.</summary>
        public static void Notch(CutMesh from, in WoodNotch n, in CutPaint paint, CutMesh to)
        {
            to.Clear();
            var map = new int[from.Vertices.Count];
            for (int i = 0; i < map.Length; i++) map[i] = -1;
            var poly = new CutVertex[8];
            var above = new CutVertex[8];
            var below = new CutVertex[8];
            var keep = new CutVertex[8];
            var gone = new CutVertex[8];
            var rim = new List<CutVertex>();
            var sill = n.Open ? new List<CutVertex>() : null;
            float limit = n.Radius * 1.75f, limitSqr = limit * limit;
            for (int t = 0; t < from.Triangles.Count; t += 3)
            {
                int ia = from.Triangles[t], ib = from.Triangles[t + 1], ic = from.Triangles[t + 2];
                CutVertex a = from.Vertices[ia], b = from.Vertices[ib], c = from.Vertices[ic];
                if (!Touches(a, b, c, n, limitSqr)) { Copy(from, ia, ib, ic, map, to); continue; }
                poly[0] = a; poly[1] = b; poly[2] = c;
                bool flat = MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) < n.Floor + Seam;
                int up;
                if (flat) { up = 3; Array.Copy(poly, above, 3); }
                else
                {
                    up = 0;
                    int down = 0;
                    Divide(poly, 3, n.Floor, above, ref up, below, ref down, sill);
                    Emit(to, below, down);
                }
                if (up < 3) continue;
                int kept = 0, cut = 0;
                ClipSlope(above, up, n, gone, ref cut, keep, ref kept, flat ? null : rim);
                Emit(to, keep, kept);
            }
            Ceiling(to, rim, n, paint);
            if (sill != null) Sill(to, sill, n, paint);
        }

        static bool Touches(in CutVertex a, in CutVertex b, in CutVertex c, in WoodNotch n, float limitSqr)
        {
            float top = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
            if (top < n.Floor + Seam)
            {
                // На самом срезе лежат две крышки: верх пня остаётся, низ ствола смотрит вниз и уходит вместе с клином.
                float bottom = MathF.Min(a.Y, MathF.Min(b.Y, c.Y));
                if (bottom < n.Floor - Seam || a.NY > -0.5f) return false;
            }
            if (Far(a) && Far(b) && Far(c)) return false;
            return Under(a, n) > 0f || Under(b, n) > 0f || Under(c, n) > 0f;
            bool Far(in CutVertex v) => v.X * v.X + v.Z * v.Z > limitSqr;
        }

        /// <summary>Насколько точка ниже наклонной грани зарубки; больше нуля — внутри клина.</summary>
        static float Under(in CutVertex v, in WoodNotch n) => n.Floor + n.Slope * (v.X * n.DirX + v.Z * n.DirZ - n.Apex) - v.Y;

        static void ClipSlope(CutVertex[] poly, int count, in WoodNotch n, CutVertex[] inside, ref int ni, CutVertex[] outside, ref int no, List<CutVertex> rim)
        {
            for (int i = 0; i < count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % count];
                float da = Under(a, n), db = Under(b, n);
                if (da > 0f) inside[ni++] = a; else outside[no++] = a;
                if (da > 0f == db > 0f) continue;
                var m = CutVertex.Lerp(a, b, da / (da - db));
                inside[ni++] = m;
                outside[no++] = m;
                rim?.Add(m);
            }
            if (rim != null && rim.Count % 2 != 0) rim.RemoveAt(rim.Count - 1);
        }

        /// <summary>Делит многоугольник горизонталью: выше и ниже высоты floor.</summary>
        static void Divide(CutVertex[] poly, int count, float floor, CutVertex[] above, ref int na, CutVertex[] below, ref int nb, List<CutVertex> sill)
        {
            for (int i = 0; i < count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % count];
                float da = a.Y - floor, db = b.Y - floor;
                if (da >= -Seam) above[na++] = a; else below[nb++] = a;
                if (da >= -Seam == db >= -Seam) continue;
                var m = CutVertex.Lerp(a, b, Num.Clamp01(da / (da - db)));
                above[na++] = m;
                below[nb++] = m;
                sill?.Add(m);
            }
        }

        /// <summary>Наклонная грань зарубки: веер от середины её дна к краю ствола.</summary>
        static void Ceiling(CutMesh to, List<CutVertex> rim, in WoodNotch n, in CutPaint paint)
        {
            float k = 1f / MathF.Sqrt(1f + n.Slope * n.Slope);
            var center = Cap(n.DirX * n.Apex, n.Floor, n.DirZ * n.Apex, n, paint, k);
            for (int i = 0; i + 1 < rim.Count; i += 2)
            {
                var p = Cap(rim[i].X, rim[i].Y, rim[i].Z, n, paint, k);
                var q = Cap(rim[i + 1].X, rim[i + 1].Y, rim[i + 1].Z, n, paint, k);
                Face(to, center, p, q);
            }
        }

        /// <summary>Пол зарубки там, где под ней цельное дерево: веер от той же середины дна, только по ту сторону, где клин выбран.</summary>
        static void Sill(CutMesh to, List<CutVertex> sill, in WoodNotch n, in CutPaint paint)
        {
            float px = n.DirX * n.Apex, pz = n.DirZ * n.Apex;
            for (int i = 0; i + 1 < sill.Count; i += 2)
            {
                CutVertex a = sill[i], b = sill[i + 1];
                float da = a.X * n.DirX + a.Z * n.DirZ - n.Apex, db = b.X * n.DirX + b.Z * n.DirZ - n.Apex;
                if (da <= 0f && db <= 0f) continue;
                if (da < 0f) a = CutVertex.Lerp(a, b, da / (da - db));
                else if (db < 0f) b = CutVertex.Lerp(a, b, da / (da - db));
                Face(to, Flat(px, pz, n, paint), Flat(a.X, a.Z, n, paint), Flat(b.X, b.Z, n, paint));
            }
        }

        static CutVertex Flat(float x, float z, in WoodNotch n, in CutPaint paint) => new CutVertex
        {
            X = x, Y = n.Floor, Z = z, NY = 1f, Fresh = true,
            U = paint.U + paint.Span * Num.Clamp((x * -n.DirZ + z * n.DirX) / n.Radius, -1f, 1f), V = paint.V + paint.Span * Num.Clamp((x * n.DirX + z * n.DirZ) / n.Radius, -1f, 1f)
        };

        static CutVertex Cap(float x, float y, float z, in WoodNotch n, in CutPaint paint, float k)
        {
            float along = (x * n.DirX + z * n.DirZ) / n.Radius, across = (x * -n.DirZ + z * n.DirX) / n.Radius;
            return new CutVertex
            {
                X = x, Y = y, Z = z, NX = n.Slope * n.DirX * k, NY = -k, NZ = n.Slope * n.DirZ * k, Fresh = true,
                U = paint.U + paint.Span * Num.Clamp(across, -1f, 1f), V = paint.V + paint.Span * Num.Clamp(along, -1f, 1f)
            };
        }

        // ---------------------------------------------------------------- кусок камня

        /// <summary>Раскалывает сетку плоскостью: front — то, что отвалилось по направлению нормали, back — то, что осталось. Обе части замкнуты.</summary>
        public static void Split(CutMesh from, in CutPlane plane, in CutPaint paint, CutMesh front, CutMesh back)
        {
            front.Clear();
            back.Clear();
            var mapFront = new int[from.Vertices.Count];
            var mapBack = new int[from.Vertices.Count];
            for (int i = 0; i < mapFront.Length; i++) mapFront[i] = mapBack[i] = -1;
            var poly = new CutVertex[3];
            var f = new CutVertex[8];
            var b = new CutVertex[8];
            var rim = new List<CutVertex>();
            for (int t = 0; t < from.Triangles.Count; t += 3)
            {
                int i0 = from.Triangles[t], i1 = from.Triangles[t + 1], i2 = from.Triangles[t + 2];
                poly[0] = from.Vertices[i0]; poly[1] = from.Vertices[i1]; poly[2] = from.Vertices[i2];
                float d0 = plane.Distance(poly[0]), d1 = plane.Distance(poly[1]), d2 = plane.Distance(poly[2]);
                if (d0 > 0f && d1 > 0f && d2 > 0f) { Copy(from, i0, i1, i2, mapFront, front); continue; }
                if (d0 <= 0f && d1 <= 0f && d2 <= 0f) { Copy(from, i0, i1, i2, mapBack, back); continue; }
                int nf = 0, nb = 0;
                for (int i = 0; i < 3; i++)
                {
                    var p = poly[i];
                    var q = poly[(i + 1) % 3];
                    float dp = plane.Distance(p), dq = plane.Distance(q);
                    if (dp > 0f) f[nf++] = p; else b[nb++] = p;
                    if (dp > 0f == dq > 0f) continue;
                    var m = CutVertex.Lerp(p, q, dp / (dp - dq));
                    f[nf++] = m;
                    b[nb++] = m;
                    rim.Add(m);
                }
                Emit(front, f, nf);
                Emit(back, b, nb);
            }
            if (rim.Count < 4) return;
            float cx = 0, cy = 0, cz = 0;
            foreach (var r in rim) { cx += r.X; cy += r.Y; cz += r.Z; }
            cx /= rim.Count; cy /= rim.Count; cz /= rim.Count;
            float nx = plane.X, ny = plane.Y, nz = plane.Z;
            for (int i = 0; i + 1 < rim.Count; i += 2)
            {
                // Осколок к осколку краска чуть разная, а жила идёт пятнами: по номеру грани, поэтому после перерисовки узор тот же.
                uint h = (uint)(i / 2 + 1) * 2654435761u;
                bool ore = (h >> 8 & 0xFF) < paint.Ore * 256f;
                float u = ore ? paint.OreU : paint.U, v = (ore ? paint.OreV : paint.V) + paint.Span * ((h >> 20 & 0xFF) / 255f - 0.5f);
                CutVertex At(float x, float y, float z, float side) => new CutVertex { X = x, Y = y, Z = z, NX = nx * side, NY = ny * side, NZ = nz * side, U = u, V = v, Fresh = true };
                CutVertex p = rim[i], q = rim[i + 1];
                Face(back, At(cx, cy, cz, 1f), At(p.X, p.Y, p.Z, 1f), At(q.X, q.Y, q.Z, 1f));
                Face(front, At(cx, cy, cz, -1f), At(p.X, p.Y, p.Z, -1f), At(q.X, q.Y, q.Z, -1f));
            }
        }

        // ---------------------------------------------------------------- замеры

        /// <summary>Самое близкое пересечение луча с сеткой; отрицательное — мимо. Направление единичное.</summary>
        public static float Cast(CutMesh mesh, float ox, float oy, float oz, float dx, float dy, float dz) => Cast(mesh, ox, oy, oz, dx, dy, dz, out _);

        /// <summary>То же с нормалью грани, в которую попал луч: в NX, NY, NZ точки at.</summary>
        public static float Cast(CutMesh mesh, float ox, float oy, float oz, float dx, float dy, float dz, out CutVertex at)
        {
            float best = -1f;
            at = default;
            for (int t = 0; t < mesh.Triangles.Count; t += 3)
            {
                CutVertex a = mesh.Vertices[mesh.Triangles[t]], b = mesh.Vertices[mesh.Triangles[t + 1]], c = mesh.Vertices[mesh.Triangles[t + 2]];
                float e1x = b.X - a.X, e1y = b.Y - a.Y, e1z = b.Z - a.Z, e2x = c.X - a.X, e2y = c.Y - a.Y, e2z = c.Z - a.Z;
                float px = dy * e2z - dz * e2y, py = dz * e2x - dx * e2z, pz = dx * e2y - dy * e2x, det = e1x * px + e1y * py + e1z * pz;
                if (MathF.Abs(det) < 1e-9f) continue;
                float inv = 1f / det, sx = ox - a.X, sy = oy - a.Y, sz = oz - a.Z, u = (sx * px + sy * py + sz * pz) * inv;
                if (u < 0f || u > 1f) continue;
                float qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x, v = (dx * qx + dy * qy + dz * qz) * inv;
                if (v < 0f || u + v > 1f) continue;
                float d = (e2x * qx + e2y * qy + e2z * qz) * inv;
                if (d <= 0f || best >= 0f && d >= best) continue;
                best = d;
                Cross(a, b, c, out float nx, out float ny, out float nz);
                float n = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
                at = new CutVertex { X = ox + dx * d, Y = oy + dy * d, Z = oz + dz * d, NX = nx / n, NY = ny / n, NZ = nz / n };
            }
            return best;
        }

        /// <summary>Границы сетки вдоль направления.</summary>
        public static void Extent(CutMesh mesh, float x, float y, float z, out float min, out float max)
        {
            min = float.MaxValue;
            max = float.MinValue;
            foreach (var v in mesh.Vertices)
            {
                float d = v.X * x + v.Y * y + v.Z * z;
                if (d < min) min = d;
                if (d > max) max = d;
            }
        }

        /// <summary>Объём замкнутой сетки: по нему проверяется, что срез закрыт без дыр.</summary>
        public static float Volume(CutMesh mesh)
        {
            double sum = 0;
            for (int t = 0; t < mesh.Triangles.Count; t += 3)
            {
                CutVertex a = mesh.Vertices[mesh.Triangles[t]], b = mesh.Vertices[mesh.Triangles[t + 1]], c = mesh.Vertices[mesh.Triangles[t + 2]];
                sum += a.X * (double)(b.Y * c.Z - b.Z * c.Y) - a.Y * (double)(b.X * c.Z - b.Z * c.X) + a.Z * (double)(b.X * c.Y - b.Y * c.X);
            }
            return (float)(sum / 6.0);
        }

        /// <summary>Центр тяжести замкнутой сетки: вокруг него вертится отлетевший кусок.</summary>
        public static CutVertex Center(CutMesh mesh)
        {
            double x = 0, y = 0, z = 0, sum = 0;
            for (int t = 0; t < mesh.Triangles.Count; t += 3)
            {
                CutVertex a = mesh.Vertices[mesh.Triangles[t]], b = mesh.Vertices[mesh.Triangles[t + 1]], c = mesh.Vertices[mesh.Triangles[t + 2]];
                double v = a.X * (double)(b.Y * c.Z - b.Z * c.Y) - a.Y * (double)(b.X * c.Z - b.Z * c.X) + a.Z * (double)(b.X * c.Y - b.Y * c.X);
                sum += v;
                x += v * (a.X + b.X + c.X); y += v * (a.Y + b.Y + c.Y); z += v * (a.Z + b.Z + c.Z);
            }
            if (Math.Abs(sum) > 1e-9) return new CutVertex { X = (float)(x / (4 * sum)), Y = (float)(y / (4 * sum)), Z = (float)(z / (4 * sum)) };
            var mid = new CutVertex();
            foreach (var p in mesh.Vertices) { mid.X += p.X; mid.Y += p.Y; mid.Z += p.Z; }
            int n = Math.Max(1, mesh.Vertices.Count);
            mid.X /= n; mid.Y /= n; mid.Z /= n;
            return mid;
        }

        // ---------------------------------------------------------------- сборка

        static void Copy(CutMesh from, int a, int b, int c, int[] map, CutMesh to)
        {
            to.Triangles.Add(Move(from, a, map, to));
            to.Triangles.Add(Move(from, b, map, to));
            to.Triangles.Add(Move(from, c, map, to));
        }

        static int Move(CutMesh from, int i, int[] map, CutMesh to)
        {
            if (map[i] >= 0) return map[i];
            to.Vertices.Add(from.Vertices[i]);
            return map[i] = to.Vertices.Count - 1;
        }

        static void Emit(CutMesh to, CutVertex[] poly, int count)
        {
            if (count < 3) return;
            int start = to.Vertices.Count;
            for (int i = 0; i < count; i++) to.Vertices.Add(poly[i]);
            for (int i = 1; i + 1 < count; i++)
            {
                if (Area(poly[0], poly[i], poly[i + 1]) < 1e-10f) continue;
                to.Triangles.Add(start);
                to.Triangles.Add(start + i);
                to.Triangles.Add(start + i + 1);
            }
        }

        static float Area(in CutVertex a, in CutVertex b, in CutVertex c)
        {
            Cross(a, b, c, out float x, out float y, out float z);
            return x * x + y * y + z * z;
        }

        static void Cross(in CutVertex a, in CutVertex b, in CutVertex c, out float x, out float y, out float z)
        {
            float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
            x = uy * vz - uz * vy;
            y = uz * vx - ux * vz;
            z = ux * vy - uy * vx;
        }

        /// <summary>Новая грань, повёрнутая лицом по своей нормали.</summary>
        static void Face(CutMesh to, in CutVertex a, in CutVertex b, in CutVertex c)
        {
            Cross(a, b, c, out float x, out float y, out float z);
            if (x * x + y * y + z * z < 1e-12f) return;
            bool turned = x * a.NX + y * a.NY + z * a.NZ < 0f;
            int start = to.Vertices.Count;
            to.Vertices.Add(a);
            to.Vertices.Add(turned ? c : b);
            to.Vertices.Add(turned ? b : c);
            to.Triangles.Add(start);
            to.Triangles.Add(start + 1);
            to.Triangles.Add(start + 2);
        }
    }
}
