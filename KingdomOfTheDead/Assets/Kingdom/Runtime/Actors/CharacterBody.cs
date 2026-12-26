using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Видимое тело персонажа: экземпляр FBX, приведённый к росту и направлению игры, с назначенными материалами.</summary>
    public sealed class CharacterBody
    {
        public readonly Transform Pivot, Model;
        public readonly Animator Animator;
        public readonly List<Renderer> Renderers = new List<Renderer>();
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), BaseMap = Shader.PropertyToID("_BaseMap"), MetalMap = Shader.PropertyToID("_MetallicGlossMap");
        sealed class Paint { public MaterialPropertyBlock Block; public Color Tint; }
        readonly Dictionary<Renderer, Paint> _paint = new Dictionary<Renderer, Paint>();
        MaterialPropertyBlock _block;
        float _flash;

        public CharacterBody(CharacterEntry entry, Transform parent)
        {
            Pivot = parent.Child("Visual").transform;
            if (entry.ApprovedArt != null) Pivot.localScale = Vector3.one * entry.ApprovedArt.OuterScale;
            Model = Object.Instantiate(entry.Model, Pivot).transform;
            Model.name = entry.Model.name;
            Model.localPosition = Vector3.zero;
            // Корень FBX может нести собственный поворот импорта, поэтому доворот умножается, а не заменяет его.
            Model.localRotation = Quaternion.Euler(0f, entry.Yaw, 0f) * entry.Model.transform.localRotation;
            Model.localScale = entry.Model.transform.localScale * entry.Scale;
            // У людей королевств между корнем файла и скелетом стоит узел с ростом: клипы жителей считают пути от него.
            var host = Model.Find("GameSpace");
            if (host == null) host = Model;
            else if (Model.TryGetComponent<Animator>(out var idle)) idle.enabled = false;
            if (host != Model && host.Find("Armature") is { } rig)
            {
                // Движения жителей кладут скелет на −90° по X, а здесь этот поворот уже внутри узла: переносим его на скелет, иначе человек ляжет.
                var laid = Quaternion.Euler(-90f, 0f, 0f);
                host.localRotation = host.localRotation * rig.localRotation * Quaternion.Inverse(laid);
                rig.localRotation = laid;
            }
            Animator = host.GetComponent<Animator>();
            if (Animator == null) Animator = host.gameObject.AddComponent<Animator>();
            Animator.applyRootMotion = false;
            // Сетки людей королевств лежат рядом со скелетом, а не под ним: Unity сочла бы такое тело невидимым и не двигала бы его.
            Animator.cullingMode = host == Model ? AnimatorCullingMode.CullUpdateTransforms : AnimatorCullingMode.AlwaysAnimate;
            foreach (var r in Model.GetComponentsInChildren<Renderer>(true))
            {
                r.gameObject.layer = Layers.Creatures;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                int i = System.Array.IndexOf(entry.MeshNames, r.name);
                if (entry.ApprovedArt == null && i >= 0) r.sharedMaterial = entry.MeshMaterials[i];
                Renderers.Add(r);
            }
            if (entry.ApprovedArt != null) { BindApproved(entry.ApprovedArt, entry.ArtLook); return; }
            if (entry.Far == null) return;
            // Дальняя сетка зовётся как ближняя с припиской LOD, поэтому и краска у неё та же.
            var far = Graft(entry.Far, name => entry.MeshMaterials[Mathf.Max(0, System.Array.FindIndex(entry.MeshNames, near => name.StartsWith(near)))]);
            if (far.Count == 0 || Renderers.Count == 0) return;
            _near = Renderers.ToArray();
            _far = far.ToArray();
            foreach (var r in _far) r.enabled = false;
        }

        readonly Renderer[] _near, _far;

        /// <summary>Ближнее тело или то же самое попроще: виден только один из двух.</summary>
        public void Lod(bool shown, bool distant)
        {
            if (_far == null) return;
            foreach (var r in _near) r.enabled = shown && !distant;
            foreach (var r in _far) { r.enabled = shown && distant; r.shadowCastingMode = _near[0].shadowCastingMode; }
        }

        sealed class ArtPose
        {
            public Mesh Mesh;
            public Transform[] Bones;
            public Transform Root;
            public Bounds Bounds;
            public Material[] Slots;
        }
        ArtPose[] _poses;
        SkinnedMeshRenderer _artRenderer;
        int _artLod = -1;
        bool _horseArt;

        void BindApproved(ApprovedActorVisual art, int look)
        {
            // Сетки каждого LOD используют тот же bind pose и координаты; редактор проверяет это
            // при сборке GameContent. Копия скелета и второй Animator не создаются.
            _horseArt = art.Horse;
            _artRenderer = Model.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var mine = new Dictionary<string, Transform>();
            foreach (var t in Model.GetComponentsInChildren<Transform>(true)) mine[t.name] = t;
            _poses = new ArtPose[art.Lods.Length];
            for (int i = 0; i < _poses.Length; i++)
            {
                var lod = art.Lods[i];
                var source = lod.Source.GetComponentInChildren<SkinnedMeshRenderer>(true);
                var bones = new Transform[source.bones.Length];
                for (int j = 0; j < bones.Length; j++) bones[j] = mine[source.bones[j].name];
                _poses[i] = new ArtPose
                {
                    Mesh = source.sharedMesh, Bones = bones, Root = source.rootBone != null ? mine[source.rootBone.name] : null,
                    Bounds = source.localBounds, Slots = lod.Looks[look].Shared
                };
            }
            ApplyArtLod(0);
        }

        void ApplyArtLod(int lod)
        {
            if (_artLod == lod) return;
            var p = _poses[lod];
            _artRenderer.sharedMesh = p.Mesh;
            _artRenderer.bones = p.Bones;
            _artRenderer.rootBone = p.Root;
            _artRenderer.localBounds = p.Bounds;
            _artRenderer.sharedMaterials = p.Slots;
            _artLod = lod;
        }

        /// <summary>True — новый opt-in визуал; false — вызывающий сохраняет старое LOD-поведение.</summary>
        public bool ArtLod(bool shown, float distance, LodProfile profile, bool mounted = false)
        {
            if (_poses == null) return false;
            float near = profile == LodProfile.Low ? 3.5f : profile == LodProfile.Medium ? 6f : profile == LodProfile.High ? 8f : 10f, far = profile == LodProfile.Low ? 14f : profile == LodProfile.Medium ? 17f : profile == LodProfile.High ? 19f : 26f;
            if (_horseArt) { near = profile == LodProfile.Low ? 9f : 16f; far = profile == LodProfile.Low ? 26f : 38f; }
            ApplyArtLod(mounted ? 0 : ApprovedActorPolicy.ChooseLod(distance, _artLod, near, far));
            if (_artRenderer.enabled != shown) _artRenderer.enabled = shown;
            return true;
        }

        /// <summary>Переодеть прежнее тело жителя в новое: кости те же, поэтому движения и вещи в руках не меняются.</summary>
        public void Wear(Renderer near, Renderer far, FolkLook look)
        {
            if (look == null || near == null || far == null) return;
            var bones = new Dictionary<string, Transform>();
            foreach (var t in Model.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
            Put((SkinnedMeshRenderer)near, look.Near, look.NearPaint);
            Put((SkinnedMeshRenderer)far, look.Far, look.FarPaint);
            void Put(SkinnedMeshRenderer r, FolkSkin skin, Material[] paint)
            {
                r.sharedMesh = skin.Mesh;
                r.bones = System.Array.ConvertAll(skin.Bones, n => bones[n]);
                r.rootBone = bones.TryGetValue(skin.Root, out var root) ? root : r.rootBone;
                r.localBounds = skin.Bounds;
                r.sharedMaterials = paint;
            }
        }

        /// <summary>Сетки другого файла на том же скелете надеваются на кости этого тела.</summary>
        public List<Renderer> Graft(GameObject model, System.Func<string, Material> material)
        {
            var bones = new Dictionary<string, Transform>();
            foreach (var t in Model.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
            var list = new List<Renderer>();
            foreach (var source in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var g = Model.Child(source.name);
                g.layer = Layers.Creatures;
                g.transform.localRotation = source.transform.localRotation;
                var r = g.AddComponent<SkinnedMeshRenderer>();
                var mine = new Transform[source.bones.Length];
                for (int i = 0; i < mine.Length; i++) if (!bones.TryGetValue(source.bones[i].name, out mine[i])) mine[i] = Model;
                r.sharedMesh = source.sharedMesh;
                r.bones = mine;
                r.rootBone = source.rootBone != null && bones.TryGetValue(source.rootBone.name, out var root) ? root : mine[0];
                r.localBounds = source.localBounds;
                r.sharedMaterial = material(source.name);
                r.quality = SkinQuality.Bone2;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                list.Add(r);
            }
            return list;
        }

        Transform[] _limbs;
        static readonly string[] Limbs = { "Hips", "Left_UpperLeg", "Left_LowerLeg", "Left_Foot", "Right_UpperLeg", "Right_LowerLeg", "Right_Foot", "Left_UpperArm", "Left_LowerArm", "Left_Hand", "Right_UpperArm", "Right_LowerArm", "Right_Hand" };

        /// <summary>
        /// Посадить стоящее тело на скамью: таз на сиденье, голени вниз, руки на вожжах или на коленях. Делается каждый кадр после анимации,
        /// поэтому дыхание и поворот головы остаются живыми.
        /// </summary>
        public void Bench(Transform root, Vector3 seat, Quaternion facing, bool reins)
        {
            if (_limbs == null) { _limbs = new Transform[Limbs.Length]; for (int i = 0; i < _limbs.Length; i++) _limbs[i] = Bone(Limbs[i]); }
            root.SetPositionAndRotation(seat, facing);
            if (_limbs[0] == null) return;
            var hips = _limbs[0].position - root.position;
            root.position = seat + Vector3.up * (0.1f - hips.y);
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -1f : 1f;
                int leg = 1 + side * 3, arm = 7 + side * 3;
                var foot = _limbs[leg + 2].rotation;
                Aim(_limbs[leg], _limbs[leg + 1], facing * new Vector3(0.14f * x, -0.12f, 1f));
                Aim(_limbs[leg + 1], _limbs[leg + 2], facing * new Vector3(0f, -1f, 0.1f));
                _limbs[leg + 2].rotation = foot;
                Aim(_limbs[arm], _limbs[arm + 1], facing * new Vector3(0.16f * x, -1f, reins ? 0.38f : 0.2f));
                Aim(_limbs[arm + 1], _limbs[arm + 2], facing * (reins ? new Vector3(-0.3f * x, -0.12f, 1f) : new Vector3(-0.22f * x, -0.62f, 0.8f)));
            }
        }

        static void Aim(Transform bone, Transform child, Vector3 way) => bone.rotation = Quaternion.FromToRotation(child.position - bone.position, way) * bone.rotation;

        public Renderer Find(string name) { foreach (var r in Renderers) if (r.name == name) return r; return null; }

        public Transform Bone(string name)
        {
            foreach (var t in Model.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>Надетая вещь: та же сетка с другой раскраской. Без картинки и с белым цветом — как была.</summary>
        public void Dress(Renderer r, Color tint, Texture map = null, Texture metal = null)
        {
            if (r == null) return;
            if (map == null && tint == Color.white) { _paint.Remove(r); r.SetPropertyBlock(null); return; }
            var p = _paint[r] = new Paint { Block = new MaterialPropertyBlock(), Tint = tint };
            if (map != null) p.Block.SetTexture(BaseMap, map);
            if (metal != null) p.Block.SetTexture(MetalMap, metal);
            p.Block.SetColor(BaseColor, tint);
            r.SetPropertyBlock(p.Block);
        }

        /// <summary>Едва заметный отблеск при попадании: тело вздрагивает и кровит само, красить его целиком незачем.</summary>
        public void Flash() { _flash = 1f; }

        public void Tick(float dt)
        {
            if (_flash <= 0f) return;
            _flash = Mathf.Max(0f, _flash - dt * 6f);
            _block ??= new MaterialPropertyBlock();
            foreach (var r in Renderers)
            {
                var hot = Color.Lerp(Color.white, new Color(1.32f, 1.04f, 0.98f), _flash);
                if (_paint.TryGetValue(r, out var p)) { p.Block.SetColor(BaseColor, p.Tint * hot); r.SetPropertyBlock(p.Block); }
                else if (_flash > 0f) { _block.SetColor(BaseColor, hot); r.SetPropertyBlock(_block); }
                else r.SetPropertyBlock(null);
            }
        }
    }
}
