using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine
{
    public enum FilterMode { Point, Bilinear, Trilinear }
    public enum TextureWrapMode { Repeat, Clamp, Mirror, MirrorOnce }
    public enum TextureFormat { Alpha8 = 1, RGB24 = 3, RGBA32 = 4 }
    public enum FogMode { Linear = 1, Exponential, ExponentialSquared }
    public enum LightType { Spot, Directional, Point }
    public enum LightShadows { None, Hard, Soft }
    public enum CameraClearFlags { Skybox = 1, SolidColor, Depth, Nothing }
    public enum SpriteMeshType { FullRect, Tight }
    public enum ColorSpace { Uninitialized = -1, Gamma, Linear }
    [Flags] public enum MaterialGlobalIlluminationFlags { None, RealtimeEmissive, BakedEmissive, EmissiveIsBlack = 4 }
    public enum ParticleSystemSimulationSpace { Local, World, Custom }
    public enum ParticleSystemCullingMode { Automatic, PauseAndCatchup, Pause, AlwaysSimulate }
    public enum ParticleSystemStopBehavior { StopEmittingAndClear, StopEmitting }

    // ---------------------------------------------------------------- сетки

    public sealed class Mesh : Object
    {
        Vector3[] _v = Array.Empty<Vector3>(), _n = Array.Empty<Vector3>();
        Vector4[] _t = Array.Empty<Vector4>();
        Vector2[] _uv = Array.Empty<Vector2>(), _uv2 = Array.Empty<Vector2>();
        Color32[] _c = Array.Empty<Color32>();
        internal List<int[]> Subs = new List<int[]> { Array.Empty<int>() };
        Tree _shape;
        internal bool Closed;
        public bool isReadable => !Closed;
        public Bounds bounds { get; set; }
        public Rendering.IndexFormat indexFormat { get; set; }
        public int vertexCount => _v.Length;
        public int subMeshCount { get => Subs.Count; set { Read(); while (Subs.Count > value) Subs.RemoveAt(Subs.Count - 1); while (Subs.Count < value) Subs.Add(Array.Empty<int>()); _shape = null; } }
        internal int Triangles => Subs.Sum(s => s.Length) / 3;
        /// <summary>Дерево треугольников: строится один раз, пока сетка не изменится.</summary>
        internal Tree Shape { get { Read(); return _shape ??= new Tree(_v, Subs.Count == 1 ? Subs[0] : Subs.SelectMany(s => s).ToArray()); } }

        void Read() { Alive(); if (Closed) throw new InvalidOperationException($"Not allowed to access vertices on mesh '{name}' (isReadable is false; Read/Write must be enabled in import settings)"); }
        T[] Get<T>(T[] a) { Read(); return (T[])a.Clone(); }
        T[] Same<T>(T[] a, string what)
        {
            Read();
            if (a.Length != 0 && a.Length != _v.Length) { Debug.LogError($"Mesh.{what} is out of bounds. The supplied array needs to be the same size as the Mesh.vertices array: {name}, {a.Length} и {_v.Length}"); return Array.Empty<T>(); }
            return (T[])a.Clone();
        }

        public Vector3[] vertices
        {
            get => Get(_v);
            set
            {
                Read();
                foreach (var s in Subs) foreach (int i in s) if (i >= value.Length) { Debug.LogError($"Mesh.vertices is too small. The supplied vertex array has less vertices than are referenced by the triangles array: {name}"); return; }
                _v = (Vector3[])value.Clone();
                _shape = null;
            }
        }
        public Vector3[] normals { get => Get(_n); set => _n = Same(value, "normals"); }
        public Vector4[] tangents { get => Get(_t); set => _t = Same(value, "tangents"); }
        public Vector2[] uv { get => Get(_uv); set => _uv = Same(value, "uv"); }
        public Vector2[] uv2 { get => Get(_uv2); set => _uv2 = Same(value, "uv2"); }
        public Color32[] colors32 { get => Get(_c); set => _c = Same(value, "colors32"); }
        public Color[] colors { set => _c = Same(value, "colors").Select(c => (Color32)c).ToArray(); }
        public int[] triangles { get => Get(Subs.Count == 1 ? Subs[0] : Subs.SelectMany(s => s).ToArray()); set { Subs = new List<int[]> { Array.Empty<int>() }; SetTriangles(new List<int>(value), 0); } }

        public void SetVertices(List<Vector3> v) => vertices = v.ToArray();
        public void SetNormals(List<Vector3> v) => normals = v.ToArray();
        public void SetTangents(List<Vector4> v) => tangents = v.ToArray();
        public void SetColors(List<Color32> v) => colors32 = v.ToArray();
        public void SetUVs(int channel, List<Vector2> v) { if (channel == 0) uv = v.ToArray(); else if (channel == 1) uv2 = v.ToArray(); else throw new NotSupportedException(); }
        public int[] GetTriangles(int sub) => Get(Subs[sub]);
        public void GetTriangles(List<int> into, int sub) => Fill(into, Subs[sub]);
        public void GetVertices(List<Vector3> into) => Fill(into, _v);
        public void GetNormals(List<Vector3> into) => Fill(into, _n);
        public void GetUVs(int channel, List<Vector2> into) => Fill(into, channel == 0 ? _uv : _uv2);
        void Fill<T>(List<T> into, T[] from) { Read(); into.Clear(); into.AddRange(from); }
        public void Clear()
        {
            Read();
            _v = _n = Array.Empty<Vector3>();
            _t = Array.Empty<Vector4>();
            _uv = _uv2 = Array.Empty<Vector2>();
            _c = Array.Empty<Color32>();
            Subs = new List<int[]> { Array.Empty<int>() };
            _shape = null;
            bounds = default;
        }
        public void SetTriangles(List<int> t, int sub)
        {
            Read();
            if (t.Count % 3 != 0) { Debug.LogError("Failed setting triangles. The number of supplied triangle indices must be a multiple of 3."); return; }
            foreach (int i in t) if (i < 0 || i >= _v.Length) { Debug.LogError($"Failed setting triangles. Some indices are referencing out of bounds vertices. {name}"); return; }
            if (_v.Length > 65535 && indexFormat == Rendering.IndexFormat.UInt16) Debug.LogError($"Mesh '{name}': 16-битные индексы при {_v.Length} вершинах");
            Subs[sub] = t.ToArray();
            _shape = null;
            RecalculateBounds();
        }
        public void RecalculateBounds()
        {
            if (_v.Length == 0) { bounds = default; return; }
            Vector3 a = _v[0], b = a;
            foreach (var p in _v) { a = Vector3.Min(a, p); b = Vector3.Max(b, p); }
            var box = new Bounds();
            box.SetMinMax(a, b);
            bounds = box;
        }
        public void Optimize() => Read();
        public void MarkDynamic() { }
        internal void Take(Mesh m) { _v = m._v; _n = m._n; _t = m._t; _uv = m._uv; _uv2 = m._uv2; _c = m._c; Subs = m.Subs; bounds = m.bounds; indexFormat = m.indexFormat; _shape = null; }
    }

    public sealed class MeshFilter : Component { public Mesh sharedMesh { get; set; } }

    // ---------------------------------------------------------------- материалы и картинки

    public sealed class Shader : Object
    {
        static readonly Dictionary<string, Shader> All = new Dictionary<string, Shader>();
        static readonly List<string> Ids = new List<string>();
        public static Shader Find(string name) { if (!All.TryGetValue(name, out var s)) All[name] = s = new Shader { name = name }; return s; }
        public static int PropertyToID(string name) { int i = Ids.IndexOf(name); if (i < 0) { i = Ids.Count; Ids.Add(name); } return i; }
        internal static string Name(int id) => Ids[id];
    }

    public sealed class Material : Object
    {
        internal Dictionary<string, object> Values = new Dictionary<string, object>();
        internal HashSet<string> Keywords = new HashSet<string>();
        public Shader shader { get; private set; }
        public bool enableInstancing { get; set; }
        public bool doubleSidedGI { get; set; }
        public int renderQueue { get; set; } = -1;
        public MaterialGlobalIlluminationFlags globalIlluminationFlags { get; set; }
        public Material(Shader s) { if (s == null) throw new ArgumentNullException(nameof(s)); shader = s; }
        public Material(Material m) { if (m == null) throw new ArgumentNullException(nameof(m)); Take(m); name = m.name; }
        internal void Take(Material m) { shader = m.shader; Values = new Dictionary<string, object>(m.Values); Keywords = new HashSet<string>(m.Keywords); enableInstancing = m.enableInstancing; renderQueue = m.renderQueue; doubleSidedGI = m.doubleSidedGI; }
        /// <summary>Шейдеров URP здесь нет, поэтому имена свойств прогон не проверяет.</summary>
        public bool HasProperty(string name) => true;
        void Set(string name, object v) { Alive(); Values[name] = v; }
        public void SetColor(string name, Color c) => Set(name, c);
        public void SetColor(int id, Color c) => Set(Shader.Name(id), c);
        public void SetFloat(string name, float v) => Set(name, v);
        public void SetFloat(int id, float v) => Set(Shader.Name(id), v);
        public void SetTexture(string name, Texture t) => Set(name, t);
        public void EnableKeyword(string k) => Keywords.Add(k);
        public void DisableKeyword(string k) => Keywords.Remove(k);
        public void SetOverrideTag(string tag, string value) { }
        public void SetShaderPassEnabled(string pass, bool on) { }
    }

    public sealed class MaterialPropertyBlock { public void SetColor(int id, Color c) => Shader.Name(id); }

    public class Texture : Object
    {
        public int width { get; internal set; }
        public int height { get; internal set; }
        public FilterMode filterMode { get; set; }
        public TextureWrapMode wrapMode { get; set; }
    }

    public sealed class Texture2D : Texture
    {
        internal byte[] Raw;
        internal string File;
        readonly TextureFormat _format;
        bool _closed;
        internal Texture2D() { }
        public Texture2D(int width, int height, TextureFormat format, bool mips) { if (width <= 0 || height <= 0) throw new UnityException("Failed to create texture because of invalid parameters."); this.width = width; this.height = height; _format = format; Raw = new byte[width * height * Bytes]; }
        int Bytes => _format == TextureFormat.Alpha8 ? 1 : _format == TextureFormat.RGB24 ? 3 : 4;
        void Open() { Alive(); if (_closed) throw new UnityException($"Texture '{name}' is not readable"); }
        public void LoadRawTextureData(byte[] data) { Open(); if (data.Length < Raw.Length) throw new UnityException("LoadRawTextureData: not enough data provided (will result in overread)."); Array.Copy(data, Raw, Raw.Length); }
        public void SetPixels32(Color32[] c)
        {
            Open();
            if (c.Length != width * height) throw new UnityException("SetPixels32: invalid length");
            if (_format != TextureFormat.RGBA32) return;
            for (int i = 0; i < c.Length; i++) { Raw[i * 4] = c[i].r; Raw[i * 4 + 1] = c[i].g; Raw[i * 4 + 2] = c[i].b; Raw[i * 4 + 3] = c[i].a; }
        }
        public void Apply(bool mips) => Apply(mips, false);
        public void Apply(bool mips, bool close) { Open(); _closed = close; }
    }

    public sealed class UnityException : Exception { public UnityException(string text) : base(text) { } }

    public static class ImageConversion { public static byte[] EncodeToPNG(this Texture2D t) => Array.Empty<byte>(); }
    public static class ScreenCapture { public static Texture2D CaptureScreenshotAsTexture() { Engine.Shots++; return new Texture2D(4, 4, TextureFormat.RGB24, false); } }

    public sealed class Sprite : Object
    {
        public Texture2D texture { get; private set; }
        public Rect rect { get; private set; }
        public Vector4 border { get; private set; }
        public static Sprite Create(Texture2D t, Rect r, Vector2 pivot, float ppu, uint extrude, SpriteMeshType type, Vector4 border)
        {
            if (t == null) return null;
            if (r.width <= 0f || r.height <= 0f || r.xMin < 0f || r.yMin < 0f || r.xMax > t.width || r.yMax > t.height)
                throw new ArgumentException($"Could not create sprite ({r.x}, {r.y}, {r.width}, {r.height}) from a {t.width}x{t.height} texture.");
            return new Sprite { texture = t, rect = r, border = border };
        }
    }

    // ---------------------------------------------------------------- рендереры

    public class Renderer : Component
    {
        bool _enabled = true;
        public bool enabled { get { Alive(); return _enabled; } set { Alive(); _enabled = value; } }
        Material[] _materials = new Material[1];
        public Material sharedMaterial { get => _materials.Length > 0 ? _materials[0] : null; set => _materials = new[] { value }; }
        public Material[] sharedMaterials { get => (Material[])_materials.Clone(); set { foreach (var m in value) if (m == null) Debug.LogError("Renderer.sharedMaterials: пустой материал"); _materials = (Material[])value.Clone(); } }
        public Rendering.ShadowCastingMode shadowCastingMode { get; set; } = Rendering.ShadowCastingMode.On;
        public bool receiveShadows { get; set; } = true;
        public Rendering.LightProbeUsage lightProbeUsage { get; set; }
        public Rendering.ReflectionProbeUsage reflectionProbeUsage { get; set; }
        public void SetPropertyBlock(MaterialPropertyBlock b) => Alive();
        internal bool Seen => !Dead && _enabled && Owner.activeInHierarchy;
        internal override void Attached() => Rendered.All.Add(this);
        internal override void Gone() => Rendered.All.Remove(this);
        internal virtual Mesh Body => Owner.GetComponent<MeshFilter>() is { } f && f != null ? f.sharedMesh : null;
    }
    public sealed class MeshRenderer : Renderer { }
    public sealed class SkinnedMeshRenderer : Renderer
    {
        public Mesh sharedMesh { get; set; }
        internal override Mesh Body => sharedMesh;
    }
    public sealed class LineRenderer : Renderer
    {
        public int positionCount { get; set; } = 2;
        public float startWidth { get; set; }
        public float endWidth { get; set; }
        public Color startColor { get; set; }
        public Color endColor { get; set; }
        public void SetPosition(int i, Vector3 p) { Alive(); if (i < 0 || i >= positionCount) Debug.LogError("LineRenderer.SetPosition index out of bounds!"); if (!p.Finite) Debug.LogError("LineRenderer.SetPosition: не число"); }
        internal override Mesh Body => null;
    }
    public enum ParticleSystemRenderMode { Billboard = 0, Stretch = 1, HorizontalBillboard = 2, VerticalBillboard = 3, Mesh = 4, None = 5 }
    public enum ParticleSystemRenderSpace { View, World, Local, Facing, Velocity }
    public enum ParticleSystemCollisionType { Planes, World }
    public enum ParticleSystemCollisionQuality { High, Medium, Low }
    public sealed class ParticleSystemRenderer : Renderer
    {
        internal override Mesh Body => null;
        public ParticleSystemRenderMode renderMode { get; set; }
        public ParticleSystemRenderSpace alignment { get; set; }
        public Mesh mesh { get; set; }
        public bool enableGPUInstancing { get; set; } = true;
        public float velocityScale { get; set; }
        public float lengthScale { get; set; }
    }

    [RequireComponent(typeof(ParticleSystemRenderer))]
    public sealed class ParticleSystem : Component
    {
        public struct MinMaxCurve { public MinMaxCurve(float k, AnimationCurve c) { } public static implicit operator MinMaxCurve(float v) => default; }
        public struct EmitParams { public Vector3 position { get; set; } public Vector3 velocity { get; set; } public float startLifetime { get; set; } public float startSize { get; set; } public Vector3 rotation3D { get; set; } public Color32 startColor { get; set; } }
        public struct MainModule
        {
            internal ParticleSystem Of;
            public bool playOnAwake { set { } }
            public bool loop { set { } }
            public ParticleSystemCullingMode cullingMode { set { } }
            public ParticleSystemSimulationSpace simulationSpace { set { } }
            public MinMaxCurve gravityModifier { set { } }
            public MinMaxCurve startSize { set { } }
            public bool startRotation3D { set { } }
            public int maxParticles { set => Of.Limit = value; }
        }
        public struct EmissionModule { public bool enabled { set { } } }
        public struct ShapeModule { public bool enabled { set { } } }
        public struct SizeOverLifetimeModule { public bool enabled { set { } } public MinMaxCurve size { set { } } }
        public struct RotationBySpeedModule { public bool enabled { set { } } public bool separateAxes { set { } } public Vector2 range { set { } } public MinMaxCurve x { set { } } public MinMaxCurve y { set { } } public MinMaxCurve z { get => default; set { } } }
        public struct CollisionModule
        {
            public bool enabled { set { } }
            public ParticleSystemCollisionType type { set { } }
            public ParticleSystemCollisionQuality quality { set { } }
            public int collidesWith { set { } }
            public MinMaxCurve bounce { set { } }
            public MinMaxCurve dampen { set { } }
            public float radiusScale { set { } }
        }
        internal int Limit = 1000, Emitted;
        bool _playing;
        public MainModule main { get { Alive(); return new MainModule { Of = this }; } }
        public EmissionModule emission => default;
        public ShapeModule shape => default;
        public SizeOverLifetimeModule sizeOverLifetime => default;
        public RotationBySpeedModule rotationBySpeed => default;
        public CollisionModule collision => default;
        public void Play() { Alive(); _playing = true; }
        public void Stop(bool children, ParticleSystemStopBehavior b) { Alive(); _playing = false; }
        public void Clear() => Alive();
        public void Emit(EmitParams p, int count)
        {
            Alive();
            if (!p.position.Finite || !p.velocity.Finite) Debug.LogError("ParticleSystem.Emit: не число");
            if (!_playing) Debug.LogWarning("Частицы выпущены из остановленной системы: они не двигаются");
            Emitted += count;
        }
    }

    public sealed class Light : Behaviour
    {
        public LightType type { get; set; }
        public Color color { get; set; }
        public float intensity { get; set; } = 1f;
        public float range { get; set; } = 10f;
        public LightShadows shadows { get; set; }
        public float shadowStrength { get; set; } = 1f;
        public float shadowBias { get; set; }
        public float shadowNormalBias { get; set; }
    }
    public sealed class AudioListener : Behaviour { }

    public sealed class Camera : Behaviour
    {
        public float nearClipPlane { get; set; } = 0.3f;
        public float farClipPlane { get; set; } = 1000f;
        public float fieldOfView { get; set; } = 60f;
        public CameraClearFlags clearFlags { get; set; } = CameraClearFlags.Skybox;
        public Color backgroundColor { get; set; }
        public bool allowHDR { get; set; }
        float Tan => MathF.Tan(fieldOfView * Mathf.Deg2Rad * 0.5f);
        static float Aspect => Screen.width / (float)Screen.height;
        public Vector3 WorldToScreenPoint(Vector3 p)
        {
            var q = Quaternion.Inverse(transform.rotation) * (p - transform.position);
            float z = MathF.Abs(q.z) < 1e-6f ? 1e-6f : q.z;
            return new Vector3((q.x / (z * Tan * Aspect) + 1f) * 0.5f * Screen.width, (q.y / (z * Tan) + 1f) * 0.5f * Screen.height, q.z);
        }
        public Ray ViewportPointToRay(Vector3 v)
        {
            var d = transform.rotation * new Vector3((v.x * 2f - 1f) * Tan * Aspect, (v.y * 2f - 1f) * Tan, 1f);
            return new Ray(transform.position + d * nearClipPlane, d);
        }
        internal void Frustum(Plane[] planes)
        {
            var r = transform.rotation;
            var p = transform.position;
            float t = Tan, a = t * Aspect;
            planes[0] = new Plane(r * new Vector3(1f, 0f, a), p);
            planes[1] = new Plane(r * new Vector3(-1f, 0f, a), p);
            planes[2] = new Plane(r * new Vector3(0f, 1f, t), p);
            planes[3] = new Plane(r * new Vector3(0f, -1f, t), p);
            planes[4] = new Plane(r * Vector3.forward, p + r * Vector3.forward * nearClipPlane);
            planes[5] = new Plane(r * Vector3.back, p + r * Vector3.forward * farClipPlane);
        }
    }

    public static class GeometryUtility
    {
        public static void CalculateFrustumPlanes(Camera c, Plane[] planes) { if (planes.Length != 6) throw new ArgumentException("Planes array must be of length 6."); c.Frustum(planes); }
        internal static bool Sees(Plane[] planes, Bounds b)
        {
            foreach (var p in planes) if (p.GetDistanceToPoint(b.center) < -(MathF.Abs(p.normal.x) * b.extents.x + MathF.Abs(p.normal.y) * b.extents.y + MathF.Abs(p.normal.z) * b.extents.z)) return false;
            return true;
        }
    }

    public struct RenderParams
    {
        internal Material Material;
        public RenderParams(Material m) : this() { Material = m; }
        public Bounds worldBounds { get; set; }
        public bool receiveShadows { get; set; }
        public Rendering.ShadowCastingMode shadowCastingMode { get; set; }
        public Rendering.LightProbeUsage lightProbeUsage { get; set; }
        public Rendering.ReflectionProbeUsage reflectionProbeUsage { get; set; }
    }

    public static class Graphics
    {
        public static void RenderMeshInstanced<T>(in RenderParams rp, Mesh mesh, int sub, T[] data, int count, int start) where T : struct
        {
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            if (rp.Material == null) throw new ArgumentNullException("rparams.material");
            if (!rp.Material.enableInstancing) throw new InvalidOperationException("Instancing needs to be enabled on the Material in order for RenderMeshInstanced to work: " + rp.Material.name);
            if (count > 1023) throw new ArgumentOutOfRangeException(nameof(count));
            if (start < 0 || count < 0 || start + count > data.Length) throw new ArgumentOutOfRangeException(nameof(start));
            Rendered.Instanced(mesh, count, rp.shadowCastingMode != Rendering.ShadowCastingMode.Off);
            if (data is Matrix4x4[] m) for (int i = start; i < start + count; i += 97) if (!m[i].Finite) Debug.LogError($"Матрица {i} сетки {mesh.name}: не число");
        }
    }

    /// <summary>Сколько всего уходит на экран: главное, что можно узнать о нагрузке без видеокарты.</summary>
    static class Rendered
    {
        public static readonly HashSet<Renderer> All = new HashSet<Renderer>();
        public static int Triangles, Calls, MaxTriangles, MaxCalls;
        public static string MaxAt = "";
        static readonly Plane[] Planes = new Plane[6];
        public static void Instanced(Mesh m, int count, bool shadows) { Triangles += m.Triangles * count; Calls++; }

        public static void Frame(Camera camera, Func<string> where)
        {
            camera.Frustum(Planes);
            foreach (var r in All)
            {
                if (!r.Seen || r.Body is not { } mesh || mesh == null) continue;
                if (r.sharedMaterial == null) { Debug.LogError($"У {r.name} нет материала: он был бы розовым"); r.enabled = false; continue; }
                if (!GeometryUtility.Sees(Planes, Physics.Transform(r.transform.localToWorldMatrix, mesh.bounds))) continue;
                Triangles += mesh.Triangles;
                Calls++;
            }
            if (Triangles > MaxTriangles) { MaxTriangles = Triangles; MaxAt = where(); }
            MaxCalls = Math.Max(MaxCalls, Calls);
        }
        public static void Reset() => Triangles = Calls = 0;
    }

    public static class RenderSettings
    {
        public static Material skybox { get; set; }
        public static Light sun { get; set; }
        public static bool fog { get; set; }
        public static FogMode fogMode { get; set; }
        public static Color fogColor { get; set; }
        public static float fogStartDistance { get; set; }
        public static float fogEndDistance { get; set; }
        public static Rendering.AmbientMode ambientMode { get; set; }
        public static Color ambientSkyColor { get; set; }
        public static Color ambientEquatorColor { get; set; }
        public static Color ambientGroundColor { get; set; }
        public static Rendering.DefaultReflectionMode defaultReflectionMode { get; set; }
    }
    public static class DynamicGI { public static void UpdateEnvironment() { } }

    public static class QualitySettings
    {
        internal static string[] Levels = { "Low", "Medium", "High" };
        internal static Rendering.RenderPipelineAsset[] Pipelines = new Rendering.RenderPipelineAsset[3];
        static int _level = 2;
        public static string[] names => Levels;
        public static int vSyncCount { get; set; }
        public static Rendering.RenderPipelineAsset renderPipeline { get => Pipelines[_level]; set => Pipelines[_level] = value; }
        public static void SetQualityLevel(int i, bool expensive) { if (i < 0 || i >= Levels.Length) throw new ArgumentOutOfRangeException(nameof(i)); _level = i; }
    }
}

namespace UnityEngine.Rendering
{
    public enum GraphicsDeviceType { Null = 4, OpenGLCore = 17, Vulkan = 21 }
    public static class OnDemandRendering { public static int renderFrameInterval { get; set; } = 1; }
    public enum IndexFormat { UInt16, UInt32 }
    public enum ShadowCastingMode { Off, On, TwoSided, ShadowsOnly }
    public enum LightProbeUsage { Off, BlendProbes, UseProxyVolume, CustomProvided = 4 }
    public enum ReflectionProbeUsage { Off, BlendProbes, BlendProbesAndSkybox, Simple }
    public enum AmbientMode { Skybox, Trilight, Flat = 3, Custom }
    public enum DefaultReflectionMode { Skybox, Custom }
    public enum BlendMode { Zero, One, DstColor, SrcColor, OneMinusDstColor, SrcAlpha, OneMinusSrcColor, DstAlpha, OneMinusDstAlpha, SrcAlphaSaturate, OneMinusSrcAlpha }
    public enum CullMode { Off, Front, Back }
    public enum RenderQueue { Background = 1000, Geometry = 2000, AlphaTest = 2450, Transparent = 3000, Overlay = 4000 }
    public abstract class RenderPipeline { }
    public abstract class RenderPipelineAsset : ScriptableObject { public abstract RenderPipeline CreatePipeline(); }
    public static class RenderPipelineManager { }
    public static class GraphicsSettings { public static RenderPipelineAsset defaultRenderPipeline { get; set; } }
}
