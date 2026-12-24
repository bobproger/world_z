using System.Collections.Generic;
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
            Animator = host.GetComponent<Animator>();
            if (Animator == null) Animator = host.gameObject.AddComponent<Animator>();
            Animator.applyRootMotion = false;
            Animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            foreach (var r in Model.GetComponentsInChildren<Renderer>(true))
            {
                r.gameObject.layer = Layers.Creatures;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                int i = System.Array.IndexOf(entry.MeshNames, r.name);
                if (i >= 0) r.sharedMaterial = entry.MeshMaterials[i];
                Renderers.Add(r);
            }
            if (entry.Far == null) return;
            var far = Graft(entry.Far, _ => entry.MeshMaterials[0]);
            if (far.Count == 0 || Renderers.Count == 0) return;
            _near = Renderers[0];
            _far = far[0];
            _far.enabled = false;
        }

        readonly Renderer _near, _far;

        /// <summary>Ближнее тело или то же самое попроще: виден только один из двух.</summary>
        public void Lod(bool shown, bool distant)
        {
            if (_far == null) return;
            _near.enabled = shown && !distant;
            _far.enabled = shown && distant;
            _far.shadowCastingMode = _near.shadowCastingMode;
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

        /// <summary>Короткая вспышка при попадании.</summary>
        public void Flash() { _flash = 1f; }

        public void Tick(float dt)
        {
            if (_flash <= 0f) return;
            _flash = Mathf.Max(0f, _flash - dt * 6f);
            _block ??= new MaterialPropertyBlock();
            foreach (var r in Renderers)
            {
                var hot = Color.Lerp(Color.white, new Color(2.2f, 1.1f, 0.9f), _flash);
                if (_paint.TryGetValue(r, out var p)) { p.Block.SetColor(BaseColor, p.Tint * hot); r.SetPropertyBlock(p.Block); }
                else if (_flash > 0f) { _block.SetColor(BaseColor, hot); r.SetPropertyBlock(_block); }
                else r.SetPropertyBlock(null);
            }
        }
    }
}
