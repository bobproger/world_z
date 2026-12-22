using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace UnityEngine
{
    /// <summary>
    /// Читает настоящие FBX проекта так, как это делает Unity: x меняет знак, обход граней разворачивается,
    /// единицы переводятся в метры, у файла есть свой корень (preserveHierarchy).
    /// </summary>
    sealed class Fbx
    {
        sealed class Node
        {
            public string Name;
            public List<object> P = new List<object>();
            public List<Node> Kids = new List<Node>();
            public Node this[string name] => Kids.Find(k => k.Name == name);
            public IEnumerable<Node> All(string name) => Kids.Where(k => k.Name == name);
            public long Id => (long)P[0];
            public string Label => ((string)P[1]).Split('\0')[0];
            public double[] Doubles(string name) => this[name]?.P[0] switch { double[] d => d, float[] f => Array.ConvertAll(f, v => (double)v), _ => null };
            public int[] Ints(string name) => this[name]?.P[0] as int[];
            /// <summary>Значения свойства из Properties70, начиная с пятого столбца.</summary>
            public object[] Value(string name) => this["Properties70"]?.All("P").FirstOrDefault(p => (string)p.P[0] == name)?.P.Skip(4).ToArray();
            public Vector3 Vector(string name, float fallback) { var v = Value(name); return v == null ? new Vector3(fallback, fallback, fallback) : new Vector3((float)(double)v[0], (float)(double)v[1], (float)(double)v[2]); }
        }

        public sealed class Take { public string Name; public float Start, Stop; public string[] Paths; }

        readonly Dictionary<long, Node> _objects = new Dictionary<long, Node>();
        readonly Dictionary<long, long> _parent = new Dictionary<long, long>();
        readonly List<(string Kind, long From, long To)> _links = new List<(string, long, long)>();
        readonly Dictionary<long, Transform> _placed = new Dictionary<long, Transform>();
        readonly float _scale;
        public readonly GameObject Root;
        public readonly List<Mesh> Meshes = new List<Mesh>();
        public readonly List<Take> Takes = new List<Take>();

        public Fbx(string path)
        {
            var top = Read(File.ReadAllBytes(path));
            var settings = top["GlobalSettings"];
            int Axis(string n) => (int)settings.Value(n)[0];
            if (Axis("UpAxis") != 1 || Axis("UpAxisSign") != 1 || Axis("CoordAxis") != 0 || Axis("CoordAxisSign") != 1) throw new NotSupportedException("Другие оси FBX: " + path);
            _scale = (float)((double)settings.Value("UnitScaleFactor")[0] / 100.0);
            foreach (var o in top["Objects"].Kids) _objects[o.Id] = o;
            foreach (var c in top["Connections"].Kids) _links.Add(((string)c.P[0], (long)c.P[1], (long)c.P[2]));

            bool Is(long id, string kind) => _objects.TryGetValue(id, out var o) && o.Name == kind;
            foreach (var l in _links) if (l.Kind == "OO" && Is(l.From, "Model") && Is(l.To, "Model")) _parent[l.From] = l.To;
            Root = new GameObject(Path.GetFileNameWithoutExtension(path));
            foreach (var o in top["Objects"].All("Model")) Place(o.Id);
            foreach (var l in _links)
            {
                if (l.Kind != "OO" || !Is(l.From, "Geometry") || !Is(l.To, "Model") || (string)_objects[l.From].P[2] != "Mesh") continue;
                var node = _objects[l.To];
                if (node.Value("GeometricTranslation") != null || node.Value("GeometricRotation") != null) throw new NotSupportedException("Геометрический сдвиг узла: " + path);
                var mesh = Build(_objects[l.From], node.Label);
                Meshes.Add(mesh);
                var g = _placed[l.To].gameObject;
                bool skinned = _links.Any(s => s.Kind == "OO" && s.To == l.From && Is(s.From, "Deformer") && (string)_objects[s.From].P[2] == "Skin");
                if (skinned) g.AddComponent<SkinnedMeshRenderer>().sharedMesh = mesh;
                else { g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>(); }
            }
            foreach (var stack in top["Objects"].All("AnimationStack"))
            {
                double Seconds(string n) => stack.Value(n) is { } v ? (long)v[0] / 46186158000.0 : 0;
                var layers = _links.Where(l => l.To == stack.Id && Is(l.From, "AnimationLayer")).Select(l => l.From).ToHashSet();
                var curves = _links.Where(l => layers.Contains(l.To) && Is(l.From, "AnimationCurveNode")).Select(l => l.From).ToHashSet();
                var models = _links.Where(l => l.Kind == "OP" && curves.Contains(l.From) && Is(l.To, "Model")).Select(l => l.To).Distinct();
                Takes.Add(new Take { Name = stack.Label, Start = (float)Seconds("LocalStart"), Stop = (float)Seconds("LocalStop"), Paths = models.Select(m => PathOf(_placed[m])).ToArray() });
            }
        }

        string PathOf(Transform t) { string s = t.name; for (t = t.parent; t != Root.transform; t = t.parent) s = t.name + "/" + s; return s; }

        Transform Place(long id)
        {
            if (_placed.TryGetValue(id, out var t)) return t;
            var node = _objects[id];
            var parent = _parent.TryGetValue(id, out long up) ? Place(up) : Root.transform;
            t = _placed[id] = new GameObject(node.Label).transform;
            t.SetParent(parent, false);
            foreach (string odd in new[] { "RotationPivot", "ScalingPivot", "RotationOffset", "ScalingOffset" }) if (node.Value(odd) != null && node.Vector(odd, 0f).sqrMagnitude > 1e-10f) throw new NotSupportedException($"{node.Label}: {odd}");
            Vector3 at = node.Vector("Lcl Translation", 0f), turn = node.Vector("Lcl Rotation", 0f);
            t.localPosition = new Vector3(-at.x, at.y, at.z) * _scale;
            t.localRotation = Mirror(Turn(node.Vector("PreRotation", 0f)) * Turn(turn) * Quaternion.Inverse(Turn(node.Vector("PostRotation", 0f))));
            t.localScale = node.Vector("Lcl Scaling", 1f);
            return t;
        }

        /// <summary>Порядок FBX по умолчанию: сначала X, потом Y, потом Z.</summary>
        static Quaternion Turn(Vector3 e) => Quaternion.AngleAxis(e.z, Vector3.forward) * Quaternion.AngleAxis(e.y, Vector3.up) * Quaternion.AngleAxis(e.x, Vector3.right);
        static Quaternion Mirror(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);

        // ---------------------------------------------------------------- сетка

        sealed class Layer
        {
            readonly double[] _values;
            readonly int[] _index;
            readonly bool _byVertex;
            readonly int _size;
            public Layer(Node n, string values, string index, int size)
            {
                _values = n.Doubles(values);
                _index = (string)n["ReferenceInformationType"].P[0] == "Direct" ? null : n.Ints(index);
                string map = (string)n["MappingInformationType"].P[0];
                _byVertex = map.StartsWith("ByVert");
                if (!_byVertex && map != "ByPolygonVertex") throw new NotSupportedException(n.Name + " " + map);
                _size = size;
            }
            public int At(int corner, int vertex) { int i = _byVertex ? vertex : corner; return (_index != null ? _index[i] : i) * _size; }
            public float this[int at] => (float)_values[at];
        }

        Mesh Build(Node g, string name)
        {
            var points = g.Doubles("Vertices");
            var polygon = g.Ints("PolygonVertexIndex");
            Layer Get(string layer, int k, string values, string index, int size) { var n = g.All(layer).Skip(k).FirstOrDefault(); return n == null ? null : new Layer(n, values, index, size); }
            Layer normal = Get("LayerElementNormal", 0, "Normals", "NormalsIndex", 3), uv = Get("LayerElementUV", 0, "UV", "UVIndex", 2), uv2 = Get("LayerElementUV", 1, "UV", "UVIndex", 2), color = Get("LayerElementColor", 0, "Colors", "ColorIndex", 4);
            var v = new List<Vector3>(); var n3 = new List<Vector3>(); var u1 = new List<Vector2>(); var u2 = new List<Vector2>(); var c = new List<Color32>(); var tris = new List<int>();
            var known = new Dictionary<(int, Vector3, Vector2, Vector2, int), int>();
            var face = new List<int>();
            for (int i = 0; i < polygon.Length; i++)
            {
                bool last = polygon[i] < 0;
                int p = last ? ~polygon[i] : polygon[i];
                Vector3 nn = default; Vector2 a = default, b = default; Color32 cc = default;
                if (normal != null) { int k = normal.At(i, p); nn = new Vector3(-normal[k], normal[k + 1], normal[k + 2]); }
                if (uv != null) { int k = uv.At(i, p); a = new Vector2(uv[k], uv[k + 1]); }
                if (uv2 != null) { int k = uv2.At(i, p); b = new Vector2(uv2[k], uv2[k + 1]); }
                if (color != null) { int k = color.At(i, p); cc = new Color(color[k], color[k + 1], color[k + 2], color[k + 3]); }
                var key = (p, nn, a, b, cc.r << 24 | cc.g << 16 | cc.b << 8 | cc.a);
                if (!known.TryGetValue(key, out int at))
                {
                    known[key] = at = v.Count;
                    v.Add(new Vector3(-(float)points[p * 3], (float)points[p * 3 + 1], (float)points[p * 3 + 2]) * _scale);
                    n3.Add(nn); u1.Add(a); u2.Add(b); c.Add(cc);
                }
                face.Add(at);
                if (!last) continue;
                for (int k = 1; k + 1 < face.Count; k++) { tris.Add(face[0]); tris.Add(face[k + 1]); tris.Add(face[k]); }
                face.Clear();
            }
            var m = new Mesh { name = name, indexFormat = v.Count > 65535 ? Rendering.IndexFormat.UInt32 : Rendering.IndexFormat.UInt16 };
            m.SetVertices(v);
            if (normal != null) m.SetNormals(n3);
            if (uv != null) m.SetUVs(0, u1);
            if (uv2 != null) m.SetUVs(1, u2);
            if (color != null) m.SetColors(c);
            m.SetTriangles(tris, 0);
            return m;
        }

        // ---------------------------------------------------------------- двоичный формат

        static Node Read(byte[] d)
        {
            if (Encoding.ASCII.GetString(d, 0, 18) != "Kaydara FBX Binary") throw new InvalidDataException("Не двоичный FBX");
            if (BitConverter.ToInt32(d, 23) >= 7500) throw new NotSupportedException("FBX 7.5");
            var top = new Node { Name = "" };
            int p = 27;
            while (p < d.Length - 13 && One(d, ref p) is { } n) top.Kids.Add(n);
            return top;
        }

        static Node One(byte[] d, ref int p)
        {
            int end = BitConverter.ToInt32(d, p), count = BitConverter.ToInt32(d, p + 4), size = d[p + 12];
            if (end == 0) { p += 13; return null; }
            var n = new Node { Name = Encoding.ASCII.GetString(d, p + 13, size) };
            p += 13 + size;
            for (int i = 0; i < count; i++) n.P.Add(Property(d, ref p));
            while (p < end) { var kid = One(d, ref p); if (kid == null) break; n.Kids.Add(kid); }
            p = end;
            return n;
        }

        static object Property(byte[] d, ref int p)
        {
            char t = (char)d[p++];
            object v;
            switch (t)
            {
                case 'Y': v = (int)BitConverter.ToInt16(d, p); p += 2; return v;
                case 'C': return d[p++] != 0;
                case 'I': v = BitConverter.ToInt32(d, p); p += 4; return v;
                case 'F': v = (double)BitConverter.ToSingle(d, p); p += 4; return v;
                case 'D': v = BitConverter.ToDouble(d, p); p += 8; return v;
                case 'L': v = BitConverter.ToInt64(d, p); p += 8; return v;
                case 'S': case 'R':
                    int length = BitConverter.ToInt32(d, p);
                    v = t == 'S' ? Encoding.UTF8.GetString(d, p + 4, length) : (object)d.AsSpan(p + 4, length).ToArray();
                    p += 4 + length;
                    return v;
            }
            int n = BitConverter.ToInt32(d, p), packed = BitConverter.ToInt32(d, p + 4), bytes = BitConverter.ToInt32(d, p + 8);
            p += 12;
            Stream s = new MemoryStream(d, p, bytes);
            if (packed == 1) s = new ZLibStream(s, CompressionMode.Decompress);
            Array a = t switch { 'd' => new double[n], 'f' => new float[n], 'i' => new int[n], 'l' => new long[n], 'b' => new byte[n], _ => throw new NotSupportedException("Тип " + t) };
            var raw = new byte[Buffer.ByteLength(a)];
            s.ReadExactly(raw);
            Buffer.BlockCopy(raw, 0, a, 0, raw.Length);
            p += bytes;
            return a;
        }
    }
}
