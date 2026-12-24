using System;
using System.Collections.Generic;
using System.IO;
using Kotd.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Переводит сетки комплекта в игровые оси: X — восток, Y — вверх, Z — север. Поворот не вписан числом, а измерен
    /// по контрольному файлу Coordinate_Check.fbx, как просит документация карты. В игре поправок на импорт FBX уже нет.
    /// </summary>
    sealed class MeshBaker
    {
        /// <summary>Узел FBX с сеткой. Matrix переводит его вершины в игровые оси, Origin — точка опоры узла.</summary>
        public sealed class Node
        {
            public string Name, File;
            public Mesh Mesh;
            public Matrix4x4 Matrix;
            public Vector3 Origin => Matrix.MultiplyPoint3x4(Vector3.zero);
        }

        readonly Matrix4x4 _toGame;
        readonly Report _report;
        readonly HashSet<string> _written = new HashSet<string>();
        /// <summary>У каких моделей пришлось развернуть вывернутые куски.</summary>
        public readonly List<string> Turned = new List<string>();

        MeshBaker(Matrix4x4 toGame, Report report) { _toGame = toGame; _report = report; }

        /// <summary>Измеряет, куда импорт повернул восток, север и высоту. null — калибровка не прошла.</summary>
        public static MeshBaker Create(Report report)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Paths.Calibration);
            if (root == null) { report.Fail("Нет файла калибровки " + Paths.Calibration); return null; }
            Vector3? At(string name) { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t.position; return null; }
            Vector3? origin = At("VH_ORIGIN_0_0_0"), east = At("VH_EAST_100"), north = At("VH_NORTH_100"), up = At("VH_ELEVATION_100");
            if (origin == null || east == null || north == null || up == null) { report.Fail("В файле калибровки нет контрольных точек"); return null; }

            var axes = Matrix4x4.identity;
            axes.SetColumn(0, (east.Value - origin.Value) / 100f);
            axes.SetColumn(1, (up.Value - origin.Value) / 100f);
            axes.SetColumn(2, (north.Value - origin.Value) / 100f);
            float volume = axes.determinant;
            // Единица — это метр без зеркала. Минус означал бы, что восток и запад поменялись местами.
            if (Mathf.Abs(volume - 1f) > 0.001f) { report.Fail($"Импорт исказил масштаб или отразил карту: определитель {volume:0.###} вместо 1"); return null; }
            report.Line($"калибровка: восток {Axis(axes.GetColumn(0))}, высота {Axis(axes.GetColumn(1))}, север {Axis(axes.GetColumn(2))} в осях импорта");
            return new MeshBaker(axes.inverse, report);
        }

        // Imported geometry and raw prefab hierarchies must use the same calibrated basis.
        // Create rejects reflected/scaled coordinate fixtures. HallAnchor validation below also rejects a warped import.
        public Quaternion HierarchyRotation => Quaternion.LookRotation(_toGame.MultiplyVector(Vector3.forward), _toGame.MultiplyVector(Vector3.up));

        static string Axis(Vector4 v) => $"({v.x:0.##}; {v.y:0.##}; {v.z:0.##})";

        /// <summary>Все сетки файла. Имена без хвоста «.001», который Blender дописывает второму уровню детализации.</summary>
        public List<Node> Read(string file)
        {
            var nodes = new List<Node>();
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(file);
            if (root == null) { _report.Fail("Нет модели " + file); return nodes; }
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null) continue;
                string name = f.name;
                int dot = name.LastIndexOf('.');
                if (dot > 0 && int.TryParse(name.Substring(dot + 1), out _)) name = name.Substring(0, dot);
                nodes.Add(new Node { Name = name, File = file, Mesh = f.sharedMesh, Matrix = _toGame * f.transform.localToWorldMatrix });
            }
            if (nodes.Count == 0) _report.Fail("В файле нет сеток: " + file);
            return nodes;
        }

        /// <summary>
        /// Склеивает узлы в одну сетку относительно pivot и записывает её в проект.
        /// keepAll сохраняет цвета вершин, вторую развёртку и касательные: они нужны только земле, воде и дорогам.
        /// </summary>
        public Mesh Bake(string name, Vector3 pivot, bool keepAll, params Node[] nodes) => Bake(name, pivot, keepAll, null, nodes);

        /// <summary>atlas — картинка постройки: по ней на доски и камни ложится фактура.</summary>
        public Mesh Bake(string name, Vector3 pivot, bool keepAll, string atlas, params Node[] nodes)
        {
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var colors = new List<Color32>();
            var uv = new List<Vector2>();
            var uv2 = new List<Vector2>();
            var triangles = new List<int>();
            foreach (var node in nodes)
            {
                var mesh = node.Mesh;
                int start = positions.Count, count = mesh.vertexCount;
                foreach (var v in mesh.vertices) positions.Add(node.Matrix.MultiplyPoint3x4(v) - pivot);
                Append(normals, mesh.normals, count, n => node.Matrix.MultiplyVector(n).normalized);
                Append(uv, mesh.uv, count, v => v);
                if (keepAll)
                {
                    Append(tangents, mesh.tangents, count, t => { var d = node.Matrix.MultiplyVector(t).normalized; return new Vector4(d.x, d.y, d.z, t.w); });
                    Append(colors, mesh.colors32, count, c => c);
                    Append(uv2, mesh.uv2, count, v => v);
                }
                for (int s = 0; s < mesh.subMeshCount; s++) foreach (int i in mesh.GetTriangles(s)) triangles.Add(start + i);
            }
            if (!keepAll && !name.Contains("_Whole_") && !name.Contains("_Fell_")) TurnInsideOut(name, positions, normals, triangles);

            var baked = new Mesh { name = name, indexFormat = positions.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            baked.SetVertices(positions);
            baked.SetNormals(normals);
            var cloth = !keepAll && atlas == "Veyrholm_BuiltHeritage" && name.StartsWith("KD_Camp_") ? Cloth(uv, triangles) : null;
            baked.SetUVs(0, uv);
            if (keepAll)
            {
                if (Any(tangents, new Vector4(0, 0, 0, 0))) baked.SetTangents(tangents);
                if (Any(colors, new Color32(0, 0, 0, 0))) baked.SetColors(colors);
                if (Any(uv2, Vector2.zero)) baked.SetUVs(1, uv2);
            }
            // Static architecture only. The UV1 lane stores a short-range, editor-baked
            // ambient-occlusion amount. Terrain UVs, animated doors/sails, people and LOD topology stay untouched.
            var shade = new Vector2[positions.Count];
            bool shaded = !keepAll && (RealmAmbientBake.Applies(name) || atlas != null && name.Contains("_Body_LOD")), grained = !keepAll && SurfaceGrain.Knows(atlas);
            if (shaded)
            {
                var xyz = new float[positions.Count * 3];
                var nrm = new float[xyz.Length];
                for (int i = 0; i < positions.Count; i++)
                {
                    var p = positions[i]; var n = normals[i]; int k = i * 3;
                    xyz[k] = p.x; xyz[k + 1] = p.y; xyz[k + 2] = p.z;
                    nrm[k] = n.x; nrm[k + 1] = n.y; nrm[k + 2] = n.z;
                }
                var occ = RealmAmbientBake.Remembered(xyz, nrm, triangles.ToArray());
                for (int i = 0; i < occ.Length; i++) shade[i].x = occ[i] / 255f;
            }
            if (grained)
            {
                SurfaceGrain.Lay(atlas, positions, uv, triangles, out var mark, out var place);
                for (int i = 0; i < mark.Length; i++) shade[i].y = cloth != null && cloth[i] ? 0f : mark[i];
                baked.SetUVs(2, place);
            }
            if (shaded || grained) baked.SetUVs(1, shade);
            baked.SetTriangles(triangles, 0);
            baked.RecalculateBounds();
            baked.Optimize();
            // В файле сетка занимает вдвое меньше; земле нельзя: края соседних кусков обязаны сходиться точно.
            if (!keepAll) MeshUtility.SetMeshCompression(baked, ModelImporterMeshCompression.Low);
            if (!_written.Add(name)) _report.Fail("Две сетки с одним именем: " + name);
            return Assets.Save(baked, Paths.Meshes + name + ".asset");
        }

        /// <summary>Знамёна и полосы шатра покрашены клеткой красной черепицы: берём одну плитку, чтобы на ткани не было кладки.</summary>
        static bool[] Cloth(List<Vector2> uv, List<int> triangles)
        {
            var cloth = new bool[uv.Count];
            for (int i = 0; i < triangles.Count; i += 3)
            {
                var c = (uv[triangles[i]] + uv[triangles[i + 1]] + uv[triangles[i + 2]]) / 3f;
                if (c.x < 0.25f && c.y > 0.5f && c.y < 0.75f) cloth[triangles[i]] = cloth[triangles[i + 1]] = cloth[triangles[i + 2]] = true;
            }
            for (int i = 0; i < uv.Count; i++) if (cloth[i]) uv[i] = new Vector2(0.0975f + (uv[i].x - 0.125f) * 0.14f, 0.71f + (uv[i].y - 0.625f) * 0.16f);
            return cloth;
        }

        static void Append<T>(List<T> to, T[] from, int count, Func<T, T> convert)
        {
            for (int i = 0; i < count; i++) to.Add(i < from.Length ? convert(from[i]) : default);
        }

        static bool Any<T>(List<T> list, T empty) { foreach (var v in list) if (!v.Equals(empty)) return true; return false; }

        void TurnInsideOut(string name, List<Vector3> positions, List<Vector3> normals, List<int> triangles)
        {
            var flat = new float[positions.Count * 3];
            for (int i = 0; i < positions.Count; i++) { flat[i * 3] = positions[i].x; flat[i * 3 + 1] = positions[i].y; flat[i * 3 + 2] = positions[i].z; }
            var turned = MeshIslands.Inverted(flat, triangles.ToArray());
            if (turned.Count == 0) return;
            var vertices = new HashSet<int>();
            foreach (int t in turned)
            {
                (triangles[t * 3 + 1], triangles[t * 3 + 2]) = (triangles[t * 3 + 2], triangles[t * 3 + 1]);
                for (int k = 0; k < 3; k++) vertices.Add(triangles[t * 3 + k]);
            }
            foreach (int v in vertices) normals[v] = -normals[v];
            Turned.Add(name);
        }
    }

    /// <summary>Запись собранных ассетов: файл обновляется на месте, поэтому ссылки на него не рвутся.</summary>
    static class Assets
    {
        public static T Save<T>(T asset, string path) where T : Object
        {
            Folder(Path.GetDirectoryName(path));
            asset.name = Path.GetFileNameWithoutExtension(path);
            var old = AssetDatabase.LoadAssetAtPath<T>(path);
            if (old == null) { AssetDatabase.CreateAsset(asset, path); return asset; }
            EditorUtility.CopySerialized(asset, old);
            EditorUtility.SetDirty(old);
            Object.DestroyImmediate(asset);
            return old;
        }

        public static void Folder(string path)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path);
            Folder(parent);
            AssetDatabase.CreateFolder(parent.Replace('\\', '/'), Path.GetFileName(path));
        }

        /// <summary>Самая высокая поверхность сетки под точкой, не выше ceiling. NaN — пусто.</summary>
        public static float FloorAt(Mesh mesh, float x, float z, float ceiling)
        {
            var v = mesh.vertices;
            var t = mesh.triangles;
            float best = float.NaN;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                float area = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(area) < 1e-7f) continue;
                float p = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / area, q = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / area;
                if (p < 0f || q < 0f || p + q > 1f) continue;
                float y = p * a.y + q * b.y + (1f - p - q) * c.y;
                if (y <= ceiling && !(y <= best)) best = y;
            }
            return best;
        }

        /// <summary>Пути файлов папки с нужным окончанием, по алфавиту.</summary>
        public static List<string> Files(string folder, string ending)
        {
            var list = new List<string>();
            foreach (string f in Directory.GetFiles(folder, "*" + ending, SearchOption.AllDirectories)) list.Add(f.Replace('\\', '/'));
            list.Sort(StringComparer.Ordinal);
            return list;
        }
    }
}
