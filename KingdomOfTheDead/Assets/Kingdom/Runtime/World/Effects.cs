using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Короткие эффекты: падающее дерево, щепа, крошка, искры, стрелы башни. Всё из общих запасов, без создания на каждый удар.</summary>
    public sealed class Effects
    {
        sealed class Falling { public Transform Body; public Mesh Mesh; public Vector3 Axis, Hinge, Lip, Side; public float Time, Speed, Angle, Rest, Length; public bool Landed; public string Species; }
        sealed class Bolt { public MeshRenderer Skin; public MeshFilter Model; public Transform Host; public Vector3 From, To, At; public float Time, Duration, Arc, Stay, Length; public bool Active; public Quaternion Turn; }
        /// <summary>Стрела никого не нашла и воткнулась.</summary>
        public System.Action<Vector3> Stuck;
        public Trunks Trunks;
        readonly Collider[] _met = new Collider[12];
        readonly List<Transform> _bones = new List<Transform>();
        /// <summary>Куда может войти стрела: туловище, голова, плечи и бёдра.</summary>
        static readonly HashSet<string> Flesh = new HashSet<string> { "Hips", "Spine", "Chest", "UpperChest", "Neck", "Head", "Left_UpperArm", "Right_UpperArm", "Left_UpperLeg", "Right_UpperLeg" };

        readonly Transform _root;
        readonly ParticleSystem _debris, _sparks, _leaves, _blood, _stains, _pools, _mist, _plume, _flame, _breath, _drops, _boots, _hoofs, _ash;
        readonly List<Falling> _falling = new List<Falling>();
        readonly List<Bolt> _bolts = new List<Bolt>();
        /// <summary>Что слышно: имя звука, где, громкость.</summary>
        public System.Action<string, Vector3, float> Heard;
        readonly ModelPart _arrowModel, _boltModel;
        /// <summary>Просьба встряхнуть камеру: сила 0–1.</summary>
        public System.Action<float> Shake;
        /// <summary>Дерево легло: откуда, в какую сторону, какой длины. Кого придавило, решает партия.</summary>
        public System.Action<Vector3, Vector3, float> TreeLanded;

        public static readonly Color Wood = new Color(0.62f, 0.45f, 0.28f), Rock = new Color(0.55f, 0.57f, 0.55f), Dark = new Color(0.32f, 0.12f, 0.1f), Dust = new Color(0.55f, 0.5f, 0.42f), Fire = new Color(1f, 0.62f, 0.25f), Steel = new Color(1f, 0.92f, 0.7f), FreshWood = new Color(0.86f, 0.7f, 0.46f), Rust = new Color(0.62f, 0.34f, 0.2f);
        /// <summary>Кровь живых и почерневшая кровь мертвецов.</summary>
        public static readonly Color Blood = new Color(0.52f, 0.03f, 0.03f), Rotten = new Color(0.3f, 0.03f, 0.035f), Haze = new Color(0.72f, 0.66f, 0.56f, 0.34f);
        /// <summary>На каком угле смыкается зарубка: дальше ствол опирается на край пня.</summary>
        const float Closed = 27.5f;

        public Effects(GameContent content, Transform parent)
        {
            _root = parent.Child("Эффекты").transform;
            if (content.ArrowModel?.Parts != null) _arrowModel = content.ArrowModel.Part("Body");
            if (content.BoltModel?.Parts != null) _boltModel = content.BoltModel.Part("Body");
            _debris = Particles("Щепа", content.Chip, 1.4f, Splinter(), true);
            _leaves = Particles("Листва", content.Chip, 0.13f, Leaf(), false);
            _sparks = Particles("Искры", content.Particle, 0.5f, null, false);
            _blood = Particles("Кровь", content.Chip, 1.7f, Splinter(), true);
            _stains = Particles("Пятна", content.Chip, 0f, Blot(), false);
            var lie = _stains.rotationBySpeed;
            lie.enabled = false;
            var main = _stains.main;
            main.maxParticles = 70;
            // Пятно растекается, лежит и под конец впитывается.
            var spread = _stains.sizeOverLifetime;
            spread.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.05f, 1f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0f)));
            // Лужа под телом набирается не сразу: секунд за пять.
            _pools = Particles("Лужи", content.Chip, 0f, Puddle(), false);
            lie = _pools.rotationBySpeed;
            lie.enabled = false;
            main = _pools.main;
            main.maxParticles = 40;
            spread = _pools.sizeOverLifetime;
            spread.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.12f, 0f, 9f), new Keyframe(0.08f, 0.6f, 4f, 4f), new Keyframe(0.26f, 1f, 0f, 0f), new Keyframe(0.86f, 1f, 0f, 0f), new Keyframe(1f, 0f)));
            var soft = Puff();
            _flame = Particles("Пламя", new Material(content.Mist) { mainTexture = Tongue() }, 0f, null, false);
            // Языки стоят прямо и растут от дров вверх.
            var blaze = _flame.GetComponent<ParticleSystemRenderer>();
            blaze.renderMode = ParticleSystemRenderMode.VerticalBillboard;
            blaze.pivot = new Vector3(0f, 0.42f, 0f);
            // Язык пламени у дров жёлтый и широкий, кверху сужается и краснеет.
            var tongue = _flame.sizeOverLifetime;
            tongue.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.1f)));
            var heat = _flame.colorOverLifetime;
            heat.enabled = true;
            var warm = new Gradient();
            warm.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.86f, 0.42f), 0f), new GradientColorKey(new Color(1f, 0.58f, 0.14f), 0.4f), new GradientColorKey(new Color(0.9f, 0.2f, 0.04f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.12f), new GradientAlphaKey(0.85f, 0.6f), new GradientAlphaKey(0f, 1f) });
            heat.color = warm;
            // Струя дракона: из пасти узкая и светлая, у земли широкая и красная.
            _breath = Particles("Дыхание", new Material(content.Mist) { mainTexture = Inferno() }, 0f, null, false);
            var sheet = _breath.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            _breath.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
            var gush = _breath.sizeOverLifetime;
            gush.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.27f), new Keyframe(0.7f, 0.85f), new Keyframe(1f, 1f)));
            var cools = _breath.colorOverLifetime;
            cools.enabled = true;
            var embers = new Gradient();
            embers.SetKeys(new[] { new GradientColorKey(new Color(1f, 1f, 0.95f), 0f), new GradientColorKey(new Color(1f, 0.88f, 0.7f), 0.45f), new GradientColorKey(new Color(0.95f, 0.55f, 0.35f), 0.82f), new GradientColorKey(new Color(0.16f, 0.11f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(0.2f, 0f), new GradientAlphaKey(0.9f, 0.1f), new GradientAlphaKey(0.75f, 0.75f), new GradientAlphaKey(0f, 1f) });
            cools.color = embers;
            _mist = Particles("Пыль", new Material(content.Mist) { mainTexture = soft }, -0.02f, null, false);
            _plume = Particles("Дым", new Material(content.Mist) { mainTexture = soft }, -0.004f, null, false);
            _plume.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
            main = _plume.main;
            main.maxParticles = 150;
            var rise = _plume.sizeOverLifetime;
            rise.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.18f), new Keyframe(0.35f, 0.55f), new Keyframe(1f, 1f)));
            var thin = _plume.colorOverLifetime;
            thin.enabled = true;
            var pale = new Gradient();
            pale.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.55f, 0.45f), new GradientAlphaKey(0f, 1f) });
            thin.color = pale;
            // Капли, брызги и грязь: мягкие штрихи вдоль полёта.
            var fluid = new Material(content.Mist) { mainTexture = soft };
            _drops = Particles("Брызги", fluid, 1f, null, false);
            var streak = _drops.GetComponent<ParticleSystemRenderer>();
            streak.velocityScale = 0.022f; streak.lengthScale = 1.15f;
            main = _drops.main; main.maxParticles = 160;
            // Следы сапог и копыт: лежат на земле, через полминуты сглаживаются. Старый уступает место новому.
            _boots = Prints("Следы сапог", new Material(content.Mist) { mainTexture = Sole(false) }, 44);
            _hoofs = Prints("Следы копыт", new Material(content.Mist) { mainTexture = Sole(true) }, 44);
            _ash = Particles("Пепел", fluid, -0.012f, null, false);
            _ash.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
            main = _ash.main; main.maxParticles = 40;
            var puff = _mist.GetComponent<ParticleSystemRenderer>();
            puff.renderMode = ParticleSystemRenderMode.Billboard;
            main = _mist.main;
            main.maxParticles = 60;
            var swell = _mist.sizeOverLifetime;
            swell.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.3f, 0.8f), new Keyframe(1f, 1f)));
            var melt = _mist.colorOverLifetime;
            melt.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
            melt.color = fade;
            var drag = _mist.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 0.35f;
            drag.dampen = 0.09f;
        }

        ParticleSystem Prints(string name, Material material, int most)
        {
            var quad = new Mesh { name = name, vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) }, uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right }, triangles = new[] { 0, 1, 2, 0, 2, 3 }, normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up } };
            var ps = Particles(name, material, 0f, quad, false);
            var turn = ps.rotationBySpeed; turn.enabled = false;
            var still = ps.sizeOverLifetime; still.enabled = false;
            var main = ps.main; main.maxParticles = most; main.startSize3D = true;
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            return ps;
        }

        /// <summary>Отпечаток: подошва с каблуком или подкова.</summary>
        static Texture2D Sole(bool hoof)
        {
            const int N = 48;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = hoof ? "Подкова" : "Подошва", wrapMode = TextureWrapMode.Clamp };
            var c = new Color32[N * N];
            float Oval(float x, float y, float cx, float cy, float w, float h) { float a = (x - cx) / w, b = (y - cy) / h; return Mathf.Clamp01((1f - Mathf.Sqrt(a * a + b * b)) * 4f); }
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float a = hoof ? Mathf.Max(Oval(u, v, 0f, 0.05f, 0.82f, 0.86f) * (1f - 0.75f * Oval(u, v, 0f, -0.32f, 0.42f, 0.72f)), 0f)
                        : Mathf.Max(Oval(u, v, 0f, 0.3f, 0.44f, 0.6f), Oval(u, v, 0f, -0.62f, 0.34f, 0.32f));
                    c[y * N + x] = new Color32(255, 255, 255, (byte)(255f * a));
                }
            t.SetPixels32(c);
            t.Apply(true, true);
            return t;
        }

        /// <summary>Мягкое облачко: круг, гаснущий к краю.</summary>
        static Texture2D Puff()
        {
            const int N = 32;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "Облачко", wrapMode = TextureWrapMode.Clamp };
            var c = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float r = Mathf.Clamp01(1f - new Vector2((x + 0.5f) / N * 2f - 1f, (y + 0.5f) / N * 2f - 1f).magnitude);
                    c[y * N + x] = new Color32(255, 255, 255, (byte)(255f * r * r * (3f - 2f * r)));
                }
            t.SetPixels32(c);
            t.Apply(false, true);
            return t;
        }

        /// <summary>Язык пламени: широкий снизу, острый сверху, посередине светлее.</summary>
        static Texture2D Tongue()
        {
            const int W = 32, H = 64;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "Язык пламени", wrapMode = TextureWrapMode.Clamp };
            var c = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = (y + 0.5f) / H, u = (x + 0.5f) / W * 2f - 1f;
                    // Кончик чуть отклонён, иначе все языки были бы одинаковыми каплями.
                    u += Mathf.Sin(v * 5f) * 0.12f * v;
                    float half = v < 0.28f ? Mathf.Sqrt(v / 0.28f) * 0.78f : 0.78f * Mathf.Pow(1f - (v - 0.28f) / 0.72f, 0.85f);
                    float edge = Mathf.Clamp01((half - Mathf.Abs(u)) / 0.2f), heart = Mathf.Clamp01(1f - Mathf.Abs(u) / Mathf.Max(0.01f, half) - v * 0.45f);
                    c[y * W + x] = new Color32(255, (byte)Mathf.Lerp(205f, 255f, heart), (byte)Mathf.Lerp(120f, 255f, heart), (byte)(255f * edge * Mathf.Clamp01(v * 9f)));
                }
            t.SetPixels32(c);
            t.Apply(false, true);
            return t;
        }

        /// <summary>Четыре разных клуба пламени: рваные края, белое ядро, рыжие языки и тёмные провалы между ними.</summary>
        static Texture2D Inferno()
        {
            const int N = 96;
            var t = new Texture2D(N * 2, N * 2, TextureFormat.RGBA32, true) { name = "Пламя дракона", wrapMode = TextureWrapMode.Clamp };
            var c = new Color32[N * N * 4];
            for (int y = 0; y < N * 2; y++)
                for (int x = 0; x < N * 2; x++)
                {
                    float seed = (x / N) * 17.3f + (y / N) * 41.7f, u = (x % N + 0.5f) / N * 2f - 1f, v = (y % N + 0.5f) / N * 2f - 1f, r = Mathf.Sqrt(u * u + v * v);
                    // Шум складывается сам с собой: получаются завитки, а не ровные пятна.
                    float bend = Mathf.PerlinNoise(u * 1.6f + seed, v * 1.6f + 9f) * 1.5f;
                    float n = 0.55f * Mathf.PerlinNoise(u * 2.4f + bend + seed, v * 2.4f + 3f) + 0.3f * Mathf.PerlinNoise(u * 5.3f + seed, v * 5.3f + bend * 2f) + 0.15f * Mathf.PerlinNoise(u * 11f + bend, v * 11f + seed);
                    float body = (1f - r) * 1.35f + (n - 0.5f) * 1.9f;
                    float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((body - 0.12f) / 0.42f)) * Mathf.Clamp01((1f - r) * 5f), heat = Mathf.Clamp01(body * 0.95f - 0.12f + (n - 0.5f) * 0.9f);
                    c[y * N * 2 + x] = new Color32((byte)Mathf.Lerp(190f, 255f, heat * 2.5f), (byte)Mathf.Lerp(38f, 246f, heat), (byte)Mathf.Lerp(6f, 190f, heat * heat), (byte)(255f * alpha));
                }
            t.SetPixels32(c);
            t.Apply(true, true);
            return t;
        }

        /// <summary>Неровное плоское пятно лицом вверх.</summary>
        static Mesh Blot()
        {
            const int N = 11;
            var rim = new Vector3[N];
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N, r = 0.62f + 0.38f * Mathf.Abs(Mathf.Sin(i * 2.4f + 0.7f));
                rim[i] = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            }
            var v = new Vector3[N * 3];
            for (int i = 0; i < N; i++) { v[i * 3] = Vector3.zero; v[i * 3 + 1] = rim[(i + 1) % N]; v[i * 3 + 2] = rim[i]; }
            return Facets("Пятно", v);
        }

        /// <summary>Лужа: гладкий неровный край с затёками, к краю темнее, как подсыхает кровь.</summary>
        static Mesh Puddle()
        {
            const int N = 30;
            float Rim(int i)
            {
                float a = i * Mathf.PI * 2f / N;
                return 0.74f + 0.13f * Mathf.Sin(a * 2f + 0.6f) + 0.09f * Mathf.Sin(a * 3f + 2.1f) + 0.06f * Mathf.Sin(a * 5f + 0.3f);
            }
            var v = new List<Vector3> { Vector3.zero };
            var colors = new List<Color> { Color.white };
            foreach (float r in new[] { 0.86f, 1f })
                for (int i = 0; i < N; i++)
                {
                    float a = i * Mathf.PI * 2f / N;
                    // Край чуть ниже середины: уходит в землю, а не висит ступенькой.
                    v.Add(new Vector3(Mathf.Cos(a) * Rim(i) * r, r < 1f ? 0f : -0.03f, Mathf.Sin(a) * Rim(i) * r));
                    colors.Add(r < 1f ? new Color(0.9f, 0.9f, 0.9f) : new Color(0.5f, 0.5f, 0.5f));
                }
            var t = new List<int>();
            for (int i = 0; i < N; i++)
            {
                int j = (i + 1) % N, a = 1 + i, b = 1 + j;
                t.AddRange(new[] { 0, b, a, a, b, a + N, b, b + N, a + N });
            }
            var mesh = new Mesh { name = "Лужа" };
            mesh.SetVertices(v);
            mesh.SetColors(colors);
            mesh.SetUVs(0, new Vector2[v.Count]);
            mesh.SetTriangles(t, 0);
            var normals = new Vector3[v.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            mesh.SetNormals(normals);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Щепка: плоский клин с гранями, один на дерево, камень и крошку.</summary>
        static Mesh Splinter()
        {
            Vector3 a = new Vector3(-0.8f, 0.05f, -0.34f), b = new Vector3(-0.72f, 0.05f, 0.4f), c = new Vector3(0.8f, 0.02f, 0.22f), d = new Vector3(0.62f, 0.02f, -0.24f);
            Vector3 e = new Vector3(-0.7f, 0.3f, -0.2f), f = new Vector3(-0.6f, 0.24f, 0.26f);
            return Facets("Щепка", a, c, b, a, d, c, e, f, c, e, c, d, a, b, f, a, f, e, b, c, f, a, e, d);
        }

        /// <summary>Лист с двух сторон, чуть сложенный по жилке.</summary>
        static Mesh Leaf()
        {
            Vector3 a = new Vector3(-0.8f, 0f, 0f), b = new Vector3(0.1f, 0.16f, 0.42f), c = new Vector3(0.9f, 0f, 0f), d = new Vector3(0.1f, 0.16f, -0.42f);
            return Facets("Лист", a, b, c, a, c, d, a, c, b, a, d, c);
        }

        /// <summary>Сетка с гранями: у каждого треугольника свои вершины и своя нормаль.</summary>
        static Mesh Facets(string name, params Vector3[] v)
        {
            var normals = new Vector3[v.Length];
            var triangles = new int[v.Length];
            for (int i = 0; i < v.Length; i += 3)
            {
                normals[i] = normals[i + 1] = normals[i + 2] = Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]).normalized;
                for (int k = 0; k < 3; k++) triangles[i + k] = i + k;
            }
            var mesh = new Mesh { name = name, vertices = v, normals = normals, uv = new Vector2[v.Length], triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>lands — кусочки падают на землю, подскакивают и ещё немного лежат.</summary>
        ParticleSystem Particles(string name, Material material, float gravity, Mesh mesh, bool lands)
        {
            var g = _root.Child(name);
            var ps = g.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.startRotation3D = mesh != null;
            main.maxParticles = 220;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var fade = ps.sizeOverLifetime;
            fade.enabled = true;
            fade.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.72f, 1f), new Keyframe(1f, 0f)));
            var r = g.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            if (mesh != null)
            {
                r.renderMode = ParticleSystemRenderMode.Mesh;
                r.mesh = mesh;
                r.alignment = ParticleSystemRenderSpace.World;
                r.enableGPUInstancing = false;
                // Крутится, пока летит, и замирает, когда легла.
                var spin = ps.rotationBySpeed;
                spin.enabled = true;
                spin.separateAxes = true;
                spin.range = new Vector2(0.3f, 4f);
                spin.x = spin.y = spin.z = new ParticleSystem.MinMaxCurve(9f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            }
            else
            {
                // Искра — штрих вдоль полёта.
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.03f;
                r.lengthScale = 1f;
            }
            if (lands)
            {
                var ground = ps.collision;
                ground.enabled = true;
                ground.type = ParticleSystemCollisionType.World;
                ground.quality = ParticleSystemCollisionQuality.High;
                ground.collidesWith = Layers.SolidMask;
                ground.bounce = 0.32f;
                ground.dampen = 0.45f;
                ground.radiusScale = 0.35f;
            }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // Система всё время идёт, но сама ничего не выпускает: частицы даёт только Burst.
            ps.Play();
            return ps;
        }

        void Burst(ParticleSystem ps, Vector3 at, Vector3 push, Color color, int count, float speed, float life, float size)
        {
            for (int i = 0; i < count; i++)
            {
                var e = new ParticleSystem.EmitParams
                {
                    position = at + Random.insideUnitSphere * 0.08f,
                    velocity = push + Random.insideUnitSphere * speed + Vector3.up * speed * 0.6f,
                    startLifetime = life * Random.Range(0.7f, 1.2f),
                    startSize = size * Random.Range(0.55f, 1.35f),
                    rotation3D = new Vector3(Random.value, Random.value, Random.value) * 360f,
                    startColor = Color.Lerp(color, new Color(color.r * 0.66f, color.g * 0.66f, color.b * 0.66f), Random.value)
                };
                ps.Emit(e, 1);
            }
        }

        // A tiny ambient movement pass: shares the existing leaf particle pool, no new emitter/light.
        public void WindLeaf(Vector3 at, string species = null, float autumn = 0f)
        {
            if (_leaves.particleCount > 26) return;
            // Лист летит туда же, куда гнётся трава; осенью он жёлтый или рыжий, хвоя остаётся зелёной.
            var green = species == "Birch" ? new Color(.50f,.52f,.22f) : species == "StreamAlder" ? new Color(.42f,.46f,.20f) : species == "ElderOak" ? new Color(.42f,.40f,.16f) : new Color(.30f,.34f,.19f);
            bool leafy = species == "Birch" || species == "StreamAlder" || species == "ElderOak";
            var dry = Color.Lerp(new Color(.72f,.52f,.14f), new Color(.62f,.28f,.10f), Random.value);
            var push = Gale.Push(at);
            Burst(_leaves, at, push * 1.35f + Vector3.down * .12f, Color.Lerp(green, dry, leafy ? Mathf.Max(autumn, Random.value < .25f ? .6f : 0f) : 0f), 1, .16f, 3.6f, .078f);
        }

        // ---------------------------------------------------------------- вода, грязь, следы

        /// <summary>Капля дождя разбилась о землю: два-три крошечных брызга.</summary>
        public void Drop(Vector3 at)
        {
            for (int i = 0; i < 2; i++)
            {
                var side = Random.insideUnitCircle * 0.5f;
                _drops.Emit(new ParticleSystem.EmitParams { position = at, velocity = new Vector3(side.x, Random.Range(0.7f, 1.3f), side.y), startLifetime = Random.Range(0.14f, 0.24f), startSize = Random.Range(0.014f, 0.024f), startColor = Water * 0.9f }, 1);
            }
        }

        public static readonly Color Water = new Color(0.74f, 0.84f, 0.9f, 0.62f), Mud = new Color(0.21f, 0.16f, 0.11f, 0.95f), Powder = new Color(0.9f, 0.93f, 0.97f, 0.42f);

        /// <summary>Брызги от ноги или копыта. power 0…1: шаг или галоп; light — сколько сейчас света, иначе ночью вода светилась бы.</summary>
        public void Splash(Vector3 at, Vector3 along, float power, Color color, float light)
        {
            var c = new Color(color.r * light, color.g * light, color.b * light, color.a);
            int count = Mathf.RoundToInt(Mathf.Lerp(5f, 18f, power));
            for (int i = 0; i < count; i++)
            {
                float a = Random.value * Mathf.PI * 2f, out1 = Mathf.Lerp(0.5f, 1.7f, power) * Random.Range(0.4f, 1f);
                _drops.Emit(new ParticleSystem.EmitParams
                {
                    position = at + new Vector3(Mathf.Cos(a) * 0.09f, 0.03f, Mathf.Sin(a) * 0.09f), velocity = new Vector3(Mathf.Cos(a) * out1, Mathf.Lerp(1.1f, 2.7f, power) * Random.Range(0.45f, 1f), Mathf.Sin(a) * out1) + along * Mathf.Lerp(0.3f, 1.1f, power),
                    startLifetime = Random.Range(0.3f, 0.55f) * Mathf.Lerp(0.9f, 1.3f, power), startSize = Random.Range(0.02f, 0.05f) * Mathf.Lerp(0.8f, 1.25f, power), startColor = c
                }, 1);
            }
        }

        /// <summary>Пыль или снежная пудра из-под ноги: ложится назад по ходу и сносится ветром.</summary>
        public void Kick(Vector3 at, Vector3 along, float size, Color color)
        {
            var push = Gale.Push(at);
            _mist.Emit(new ParticleSystem.EmitParams
            {
                position = at + Vector3.up * 0.07f - along * 0.1f, velocity = -along * Random.Range(0.25f, 0.6f) + Vector3.up * Random.Range(0.15f, 0.4f) + push * 0.5f + Random.insideUnitSphere * 0.12f,
                startLifetime = Random.Range(0.7f, 1.3f), startSize = size * Random.Range(0.8f, 1.3f), rotation = Random.Range(0f, 360f), startColor = color
            }, 1);
        }

        /// <summary>След на мокрой земле, песке или снегу. depth 0…1 — насколько он заметен.</summary>
        public void Print(Vector3 at, Vector3 along, bool hoof, Color color, float depth)
        {
            if (depth < 0.05f || !Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out var ground, 1.4f, Layers.SolidMask, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.7f || ground.collider.gameObject.layer != Layers.Ground) return;
            color.a = depth;
            float yaw = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
            (hoof ? _hoofs : _boots).Emit(new ParticleSystem.EmitParams
            {
                position = ground.point + ground.normal * 0.018f, velocity = Vector3.zero, startLifetime = 34f, startSize3D = hoof ? new Vector3(0.17f, 1f, 0.18f) : new Vector3(0.30f, 1f, 0.34f),
                rotation3D = (Quaternion.FromToRotation(Vector3.up, ground.normal) * Quaternion.Euler(0f, yaw + Random.Range(-6f, 6f), 0f)).eulerAngles, startColor = color
            }, 1);
        }

        /// <summary>Хлопья пепла над костром: поднимаются с жаром и уходят по ветру.</summary>
        public void Ash(Vector3 at, float light)
        {
            var push = Gale.Push(at);
            float tone = Mathf.Lerp(0.2f, 0.5f, light) * Random.Range(0.8f, 1.2f);
            _ash.Emit(new ParticleSystem.EmitParams { position = at + Random.insideUnitSphere * 0.15f, velocity = push * Random.Range(0.5f, 1.1f) + Vector3.up * Random.Range(0.5f, 1f), startLifetime = Random.Range(2.4f, 4.5f), startSize = Random.Range(0.014f, 0.028f), startColor = new Color(tone, tone, tone, 0.85f) }, 1);
        }

        public void Chips(Vector3 at, Vector3 towards, Color color) => Burst(_debris, at, towards * 1.2f, color, 7, 1.5f, 1.1f, 0.055f);
        public void Hit(Vector3 at, Vector3 away) => Bleed(at, away, Rotten, 0.5f);

        /// <summary>Удар по телу: брызги по ходу клинка и пятна на земле. power 0–1: царапина или смертельная рана.</summary>
        public void Bleed(Vector3 at, Vector3 away, Color color, float power)
        {
            Burst(_blood, at, away * Mathf.Lerp(5f, 9f, power), color, (int)Mathf.Lerp(6f, 22f, power), Mathf.Lerp(1.1f, 2f, power), 0.9f, 0.05f);
            int spots = power > 0.8f ? 4 : 2;
            for (int i = 0; i < spots; i++)
            {
                var side = away * Random.Range(1f, 6f) + new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(-0.4f, 0.4f));
                Stain(at + side, color, Random.Range(0.1f, 0.22f) * (1f + power));
            }
        }

        /// <summary>Лужа под павшим.</summary>
        public void Pool(Vector3 at, Color color, float size) => Stain(at, color * 0.62f, size, _pools);

        void Stain(Vector3 above, Color color, float size, ParticleSystem kind = null)
        {
            if (!Physics.Raycast(above + Vector3.up * 0.4f, Vector3.down, out var ground, 3.2f, Layers.SolidMask, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.5f) return;
            (kind ?? _stains).Emit(new ParticleSystem.EmitParams
            {
                position = ground.point + ground.normal * 0.025f, velocity = Vector3.zero, startLifetime = Random.Range(14f, 20f), startSize = size,
                rotation3D = (Quaternion.FromToRotation(Vector3.up, ground.normal) * Quaternion.Euler(0f, Random.value * 360f, 0f)).eulerAngles,
                startColor = Opaque(Color.Lerp(color, color * 0.7f, Random.value))
            }, 1);
        }

        static Color Opaque(Color c) { c.a = 1f; return c; }

        /// <summary>Облако пыли у земли: упало дерево, рухнула стена, проскакал конь.</summary>
        public void Mist(Vector3 at, float size, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var flat = Random.insideUnitCircle;
                _mist.Emit(new ParticleSystem.EmitParams
                {
                    position = at + new Vector3(flat.x * size * 0.4f, 0.12f + Random.value * size * 0.2f, flat.y * size * 0.4f), velocity = new Vector3(flat.x, 0.25f, flat.y) * size,
                    startLifetime = Random.Range(1f, 1.9f), startSize = size * Random.Range(0.8f, 1.4f), startColor = Haze
                }, 1);
            }
        }
        /// <summary>Один язык пламени костра.</summary>
        public void Flame(Vector3 at, float strength, float size)
        {
            var flat = Random.insideUnitCircle * 0.2f;
            // У середины пламя выше, по краям ниже: вместе выходит костёр, а не столб.
            float high = strength * Mathf.Lerp(1f, 0.55f, flat.magnitude / 0.2f);
            _flame.Emit(new ParticleSystem.EmitParams
            {
                position = at + new Vector3(flat.x, Random.value * 0.05f, flat.y), velocity = new Vector3(-flat.x * 0.5f, Random.Range(0.35f, 0.7f) * high, -flat.y * 0.5f),
                startLifetime = Random.Range(0.4f, 0.7f), startSize = Random.Range(0.42f, 0.72f) * size * Mathf.Lerp(0.6f, 1f, high), startColor = Color.white
            }, 1);
        }

        /// <summary>Язычок факела: узкий и быстрый.</summary>
        public void TorchFlame(Vector3 at, float size)
        {
            var flat = Random.insideUnitCircle * 0.035f;
            _flame.Emit(new ParticleSystem.EmitParams
            {
                position = at + new Vector3(flat.x, Random.value * 0.03f - 0.04f, flat.y), velocity = new Vector3(Random.Range(-0.05f, 0.09f), Random.Range(0.3f, 0.6f), Random.Range(-0.05f, 0.05f)),
                startLifetime = Random.Range(0.3f, 0.5f), startSize = Random.Range(0.24f, 0.4f) * size, startColor = Color.white
            }, 1);
        }

        /// <summary>Клуб пламени из пасти дракона: долетает до земли ровно к концу жизни.</summary>
        public void Breath(Vector3 from, Vector3 to, float size = 1f)
        {
            float life = Random.Range(0.5f, 0.62f);
            _breath.Emit(new ParticleSystem.EmitParams { position = from, velocity = (to + Vector3.up * 0.5f - from) / life, startLifetime = life * 1.12f, startSize = Random.Range(2.1f, 3f) * size, rotation = Random.value * 360f, angularVelocity = Random.Range(-150f, 150f), startColor = Color.white }, 1);
            if (Random.value < 0.08f) Spark(Vector3.Lerp(from, to, Random.Range(0.5f, 1f)));
            _blaze = Vector3.Lerp(from, to, 0.72f) + Vector3.up;
            _hot = 1f;
        }

        Vector3 _blaze;
        float _hot;
        /// <summary>Большой огонь рядом: струя дракона или земля, которая после неё горит. Сила 0…1.</summary>
        public (Vector3 At, float Power) Blaze => (_blaze, _hot);

        /// <summary>Огонёк, который летит вместе с тем, кто его несёт.</summary>
        public void Ember(Vector3 at, Vector3 along) => _breath.Emit(new ParticleSystem.EmitParams
        {
            position = at + Random.insideUnitSphere * 0.08f, velocity = along + Vector3.up * 0.3f, startLifetime = Random.Range(0.22f, 0.34f), startSize = Random.Range(0.55f, 0.85f), rotation = Random.value * 360f, startColor = Color.white
        }, 1);

        readonly List<(Vector3 at, float left)> _burning = new List<(Vector3, float)>();
        float _scorch, _lick;
        /// <summary>Земля, по которой прошло пламя: горит ещё несколько секунд и остаётся чёрной.</summary>
        public void Scorch(Vector3 at, float dt, float lasts = 0f)
        {
            _scorch -= dt;
            if (_scorch > 0f) return;
            _scorch = 0.11f;
            var side = Random.insideUnitCircle * 1.5f;
            if (_burning.Count < 40) _burning.Add((at + new Vector3(side.x, 0.1f, side.y), lasts > 0f ? lasts * Random.Range(0.85f, 1.05f) : Random.Range(2.2f, 4f)));
            Stain(at + new Vector3(side.x, 0.3f, side.y), Soot, Random.Range(0.7f, 1.3f));
            _mist.Emit(new ParticleSystem.EmitParams { position = at + new Vector3(side.x, 1.6f, side.y), velocity = new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(1.6f, 2.6f), Random.Range(-0.3f, 0.3f)), startLifetime = Random.Range(1.8f, 2.8f), startSize = Random.Range(2f, 3.4f), startColor = new Color(0.09f, 0.08f, 0.08f, 0.42f) }, 1);
        }
        static readonly Color Soot = new Color(0.09f, 0.075f, 0.065f);

        void Smoulder(float dt)
        {
            if (_burning.Count == 0) return;
            _lick += dt * 4.5f * _burning.Count;
            for (int i = _burning.Count - 1; i >= 0; i--)
            {
                var b = _burning[i];
                b.left -= dt;
                if (b.left <= 0f) _burning.RemoveAt(i); else _burning[i] = b;
            }
            // Струя кончилась, но земля горит: свет опускается к ней и слабеет вместе с огнём.
            var middle = Vector3.zero;
            foreach (var b in _burning) middle += b.at;
            if (_burning.Count > 0 && _hot < 0.95f)
            {
                _blaze = Vector3.MoveTowards(_blaze, middle / _burning.Count + Vector3.up * 1.4f, 14f * dt);
                _hot = Mathf.Max(_hot, Mathf.Min(0.55f, _burning.Count * 0.03f));
            }
            for (; _lick >= 1f && _burning.Count > 0; _lick--)
            {
                var b = _burning[Random.Range(0, _burning.Count)];
                float strong = Mathf.Clamp01(b.left);
                Flame(b.at, 1.3f * strong, 1.35f * strong);
                if (Random.value < 0.08f) Smoke(b.at + Vector3.up * 0.9f);
                if (Random.value < 0.1f) Spark(b.at + Vector3.up * 0.4f);
            }
        }

        /// <summary>Уголёк, взлетевший над костром.</summary>
        public void Spark(Vector3 at) => Burst(_sparks, at, Vector3.up * 0.8f, Fire, 1, 0.3f, 1f, 0.016f);

        /// <summary>Дымок над костром: редкий и светлый, готовку не закрывает.</summary>
        /// <summary>Дым из трубы: густой у самой трубы, выше расплывается и уходит по ветру.</summary>
        public void Plume(Vector3 at, float wind)
        {
            var drift = Skyfall.Breeze(0.35f + wind);
            _plume.Emit(new ParticleSystem.EmitParams
            {
                position = at + Random.insideUnitSphere * 0.1f, velocity = new Vector3(drift.x * Random.Range(0.5f, 0.9f), Random.Range(0.8f, 1.15f), drift.y * Random.Range(0.5f, 0.9f)),
                startLifetime = Random.Range(4.5f, 6.5f), startSize = Random.Range(1.5f, 2.3f), rotation = Random.Range(0f, 360f), startColor = new Color(0.70f, 0.69f, 0.68f, 0.34f)
            }, 1);
        }

        public void Smoke(Vector3 at) => _mist.Emit(new ParticleSystem.EmitParams
        {
            position = at + Random.insideUnitSphere * 0.08f, velocity = new Vector3(Random.Range(-0.08f, 0.16f), Random.Range(0.55f, 0.8f), Random.Range(-0.08f, 0.08f)),
            startLifetime = Random.Range(2.2f, 3.4f), startSize = Random.Range(0.5f, 0.85f), startColor = new Color(0.62f, 0.62f, 0.64f, 0.2f)
        }, 1);

        public void Clang(Vector3 at) => Burst(_sparks, at, Vector3.zero, Steel, 10, 2.4f, 0.28f, 0.04f);
        public void Crumble(Vector3 at, Color color, float size) => Burst(_debris, at + Vector3.up * size * 0.4f, Vector3.zero, color, 26, 1.6f + size, 1.5f, 0.075f);
        public void Embers(Vector3 at) => Burst(_sparks, at, Vector3.up * 0.7f, Fire, 2, 0.35f, 1.1f, 0.04f);

        /// <summary>Щепа из зарубки: крупная, светлая, летит навстречу удару.</summary>
        public void Woodchips(Vector3 at, Vector3 towards, float count) => Burst(_debris, at, towards * 2.6f, FreshWood, (int)count, 1.25f, 1.9f, 0.085f);
        /// <summary>Удар по камню: крошка, а если в камне жила — и рыжая пыль.</summary>
        public void RockChips(Vector3 at, Vector3 towards, bool ore)
        {
            Mist(at, 0.45f, 1);
            Burst(_debris, at, towards * 2.6f, Rock, 9, 1.4f, 1.6f, 0.06f);
            Burst(_sparks, at, towards * 2f, Steel, 6, 2.2f, 0.24f, 0.035f);
            if (ore) Burst(_debris, at, towards * 2f, Rust, 5, 1.1f, 1.6f, 0.055f);
        }

        /// <summary>С кроны от каждого удара сыплются листья или хвоя.</summary>
        public void Leaves(Vector3 crown, float radius, string species, int count)
        {
            var color = species == "ElderOak" ? new Color(0.42f, 0.4f, 0.16f) : species == "StreamAlder" ? new Color(0.44f, 0.48f, 0.2f) : species == "Birch" ? new Color(0.5f, 0.56f, 0.22f) : new Color(0.2f, 0.31f, 0.19f);
            for (int i = 0; i < count; i++) Burst(_leaves, crown + Vector3.Scale(Random.insideUnitSphere, new Vector3(radius, radius * 0.8f, radius)), Vector3.down * 0.3f, color, 1, 0.45f, 3.4f, 0.11f);
        }

        /// <summary>
        /// Настоящее дерево карты падает в сторону зарубки, пень остаётся на месте. Сперва ствол поворачивается на недорубленной полоске,
        /// а когда зарубка сомкнулась — перекатывается через край пня, как и бывает при валке.
        /// </summary>
        public void Fell(Mesh mesh, Material[] materials, in VhmpRecord tree, Vector3 pivot, Vec2 side, float bark, float ground, in Species species)
        {
            var shape = _root.MeshChild("Падающее дерево", mesh, materials[0], 0);
            shape.sharedMaterials = materials;
            var body = shape.transform;
            var cut = tree.Position.ToWorld(tree.Elevation + pivot.y * tree.Scale);
            body.SetPositionAndRotation(cut, Space3.FromMap(tree.YawDeg));
            body.localScale = Vector3.one * tree.Scale;
            var dir = side.ToWorld(0f);
            Heard?.Invoke("Tree_Crack", cut, 0.95f);
            // Склон: ствол ложится вдоль земли, а не под прямым углом к вертикали.
            float drop = cut.y - ground;
            _falling.Add(new Falling
            {
                Body = body, Mesh = mesh, Axis = Vector3.Cross(Vector3.up, dir), Side = dir, Hinge = cut - dir * (bark * 0.8f), Lip = cut + dir * (bark * 0.96f),
                Rest = 86f + Mathf.Clamp(drop * 2f, -14f, 14f), Speed = 4f, Length = species.Height * tree.Scale, Species = species.Name
            });
        }

        /// <summary>Последняя пущенная стрела: для показа вблизи.</summary>
        public Transform LastArrow { get; private set; }

        public void Arrow(Vector3 from, Vector3 to, float duration = .22f, ItemId weapon = ItemId.None, bool siege = false)
        {
            Bolt bolt = null;
            foreach (var b in _bolts) if (!b.Active && b.Stay <= 0f) { bolt = b; break; }
            // Воткнувшихся стрел немного: новая забирает самую старую.
            if (bolt == null && _bolts.Count >= 40) foreach (var b in _bolts) if (!b.Active && (bolt == null || b.Stay < bolt.Stay)) bolt = b;
            if (bolt == null)
            {
                var skin = _root.MeshChild("Стрела", null, null, 0);
                _bolts.Add(bolt = new Bolt { Skin = skin, Model = skin.GetComponent<MeshFilter>() });
            }
            var part = weapon == ItemId.Crossbow || siege ? _boltModel : _arrowModel;
            var way = to - from;
            LastArrow = bolt.Skin.transform;
            bolt.Active = part != null && way.sqrMagnitude > .001f;
            bolt.Skin.gameObject.SetActive(bolt.Active);
            bolt.Stay = 0f;
            bolt.Host = null;
            if (!bolt.Active) return;
            bolt.From = from;
            bolt.To = to;
            bolt.Time = 0f; bolt.Duration = Mathf.Max(.02f, duration);
            // Летит чуть дугой: издалека видно, что это стрела, а не луч.
            bolt.Arc = Mathf.Min(1.1f, way.magnitude * .022f);
            float size = siege ? 2.6f : 1f;
            bolt.Model.sharedMesh = part.Lod(0);
            bolt.Skin.sharedMaterial = part.Material;
            bolt.Skin.transform.localScale = Vector3.one * size;
            // Начало сетки — пятка стрелы, остриё — впереди неё.
            bolt.Length = bolt.Model.sharedMesh.bounds.max.z * size;
            Fly(bolt);
        }

        /// <summary>Остриё идёт по дуге, древко — следом за ним.</summary>
        static void Fly(Bolt b)
        {
            var head = Along(b, b.Time);
            var next = Along(b, b.Time + .02f) - head;
            var turn = Quaternion.LookRotation(next.sqrMagnitude > 1e-6f ? next : b.To - b.From);
            // Первый миг стрела ещё у лука: дальше своей пятки назад она не торчит.
            float back = Mathf.Min(b.Length, Vector3.Distance(b.From, head) + b.Length * .15f);
            b.Skin.transform.SetPositionAndRotation(head - turn * Vector3.forward * back, turn);
        }

        /// <summary>Долетела: торчит в стене, доске, земле или в том, в кого попала, и ходит вместе с ним.</summary>
        void Lodge(Bolt b)
        {
            b.Active = false;
            Fly(b);
            var t = b.Skin.transform;
            var way = t.forward;
            // Наконечник уходит внутрь, наружу торчит древко с оперением.
            float deep = b.Length * .22f;
            b.Host = Body(b.To);
            if (b.Host != null)
            {
                // Кость внутри тела: остриё ставится к ней ближе, чтобы стрела не висела рядом.
                var core = b.Host.position + Vector3.ClampMagnitude(b.To - b.Host.position, .16f);
                t.position = core - way * (b.Length - deep * .5f);
                b.At = Quaternion.Inverse(b.Host.rotation) * (t.position - b.Host.position);
                b.Turn = Quaternion.Inverse(b.Host.rotation) * t.rotation;
                b.Stay = 12f;
                return;
            }
            if (Physics.Raycast(b.To - way * .8f, way, out var hit, 1.4f, Layers.SolidMask, QueryTriggerInteraction.Ignore)) t.position = hit.point - way * (b.Length - deep);
            else if (Trunks != null && Trunks.Near(b.To - way * 1.2f, b.To + way * .9f, out var bark)) t.position = bark - way * (b.Length - deep);
            else if (Physics.CheckSphere(b.To, .3f, Layers.SolidMask, QueryTriggerInteraction.Ignore)) t.position = b.To - way * (b.Length - deep);
            else { t.gameObject.SetActive(false); return; }
            b.Stay = 14f;
            Stuck?.Invoke(b.To);
        }

        Transform Body(Vector3 at)
        {
            int n = Physics.OverlapSphereNonAlloc(at, .45f, _met, 1 << Layers.Creatures, QueryTriggerInteraction.Collide);
            Transform best = null;
            float near = .85f * .85f;
            for (int i = 0; i < n; i++)
            {
                if (_met[i] is CharacterController) continue;
                _met[i].GetComponentsInChildren(false, _bones);
                foreach (var bone in _bones)
                {
                    if (!Flesh.Contains(bone.name)) continue;
                    float d = (bone.position - at).sqrMagnitude;
                    if (d < near) { near = d; best = bone; }
                }
            }
            return best;
        }

        public void Tick(float dt)
        {
            _hot = Mathf.MoveTowards(_hot, 0f, dt * 1.6f);
            Smoulder(dt);
            for (int i = _falling.Count - 1; i >= 0; i--)
            {
                var f = _falling[i];
                f.Time += dt;
                if (!f.Landed)
                {
                    // Сначала ствол нехотя наклоняется, затем набирает скорость, как настоящий маятник.
                    f.Speed += (12f + 150f * Mathf.Sin(f.Angle * Mathf.Deg2Rad)) * dt;
                    float turn = Mathf.Min(f.Speed * dt, f.Rest - f.Angle);
                    var around = f.Angle < Closed ? f.Hinge : f.Lip;
                    var q = Quaternion.AngleAxis(turn, f.Axis);
                    f.Body.SetPositionAndRotation(around + q * (f.Body.position - around), q * f.Body.rotation);
                    f.Angle += turn;
                    if (f.Angle < f.Rest - 0.01f) continue;
                    f.Landed = true;
                    f.Time = 0f;
                    for (int k = 1; k <= 4; k++) { var along = f.Lip + f.Side * (k * f.Length * 0.18f); Crumble(along, Dust, 0.5f); Mist(along, 1.5f, 3); }
                    Heard?.Invoke("Tree_Land", f.Lip + f.Side * (f.Length * 0.5f), 1f);
                    Leaves(f.Lip + f.Side * (f.Length * 0.62f) + Vector3.up * 0.8f, f.Length * 0.17f, f.Species, 40);
                    Shake?.Invoke(0.5f);
                    TreeLanded?.Invoke(f.Lip, f.Side, f.Length);
                    continue;
                }
                // Полежало — и уходит в землю.
                if (f.Time < 2f) continue;
                f.Body.position += Vector3.down * ((f.Time - 2f) * 3.4f * dt);
                if (f.Time < 3.4f) continue;
                Remove(f);
                _falling.RemoveAt(i);
            }
            foreach (var b in _bolts)
            {
                if (b.Stay > 0f)
                {
                    b.Stay -= dt;
                    bool alone = !ReferenceEquals(b.Host, null) && (b.Host == null || !b.Host.gameObject.activeInHierarchy);
                    if (b.Stay <= 0f || alone) { b.Stay = 0f; b.Host = null; b.Skin.gameObject.SetActive(false); }
                    else if (!ReferenceEquals(b.Host, null)) b.Skin.transform.SetPositionAndRotation(b.Host.position + b.Host.rotation * b.At, b.Host.rotation * b.Turn);
                }
                if (!b.Active) continue;
                b.Time += dt / b.Duration;
                if (b.Time >= 1f) { b.Time = 1f; Lodge(b); }
                else Fly(b);
            }
        }

        static Vector3 Along(Bolt b, float t) => Vector3.LerpUnclamped(b.From, b.To, t) + Vector3.up * (b.Arc * 4f * t * (1f - t));

        /// <summary>Сетка упавшего дерева вырезана для него одного и сама не исчезает.</summary>
        static void Remove(Falling f)
        {
            Object.Destroy(f.Body.gameObject);
            Object.Destroy(f.Mesh);
        }

        public void Clear()
        {
            foreach (var f in _falling) Remove(f);
            _falling.Clear();
            foreach (var b in _bolts) { b.Active = false; b.Stay = 0f; b.Host = null; b.Skin.gameObject.SetActive(false); }
            _debris.Clear();
            _sparks.Clear();
            _leaves.Clear();
            _blood.Clear();
            _stains.Clear();
            _pools.Clear();
            _mist.Clear(); _plume.Clear();
            _drops.Clear(); _boots.Clear(); _hoofs.Clear(); _ash.Clear();
        }
    }
}
