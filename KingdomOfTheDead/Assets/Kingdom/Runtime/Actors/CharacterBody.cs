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
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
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
            Animator = Model.GetComponent<Animator>();
            if (Animator == null) Animator = Model.gameObject.AddComponent<Animator>();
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
        }

        public Renderer Find(string name) { foreach (var r in Renderers) if (r.name == name) return r; return null; }

        public Transform Bone(string name)
        {
            foreach (var t in Model.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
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
                if (_flash > 0f) { _block.SetColor(BaseColor, Color.Lerp(Color.white, new Color(2.2f, 1.1f, 0.9f), _flash)); r.SetPropertyBlock(_block); }
                else r.SetPropertyBlock(null);
            }
        }
    }
}
