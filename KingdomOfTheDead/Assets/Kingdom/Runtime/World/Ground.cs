using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>Рельеф, вода, дороги и фундаменты деревни: готовые куски карты на своих местах, без перецентровки.</summary>
    public sealed class Ground
    {
        sealed class Piece { public GroundKind Kind; public Mesh Mesh; public MeshRenderer Renderer; public Bounds Bounds; }

        readonly List<Piece> _pieces = new List<Piece>();
        Vector3 _seenFrom = new Vector3(0f, -10000f, 0f);
        float _seenRange;

        /// <summary>По несколько кусков за кадр: приготовление коллайдеров растянуто по загрузке.</summary>
        public IEnumerator Build(GameContent content, Transform parent, Action<float> progress)
        {
            var root = parent.Child("Рельеф").transform;
            for (int i = 0; i < content.Ground.Length; i++)
            {
                var g = content.Ground[i];
                int layer = g.Kind == GroundKind.Land ? Layers.Ground : g.Kind == GroundKind.Foundation ? Layers.Static : 0;
                var r = root.MeshChild(g.Name, g.Mesh, g.Material, layer);
                r.shadowCastingMode = ShadowCastingMode.Off;
                if (layer != 0) r.gameObject.AddComponent<MeshCollider>().sharedMesh = g.Mesh;
                _pieces.Add(new Piece { Kind = g.Kind, Mesh = g.Mesh, Renderer = r, Bounds = g.Mesh.bounds });
                if (i % 6 != 5) continue;
                progress((i + 1f) / content.Ground.Length);
                yield return null;
            }
        }

        /// <summary>Скрывает куски за границей видимости. Море остаётся: оно одно и видно до горизонта.</summary>
        public void Cull(Vector3 camera, float landRange, float roadRange)
        {
            if ((camera - _seenFrom).sqrMagnitude < 16f && _seenRange == landRange) return;
            _seenFrom = camera;
            _seenRange = landRange;
            foreach (var p in _pieces)
            {
                float range = p.Kind == GroundKind.Road || p.Kind == GroundKind.Foundation ? roadRange : landRange;
                p.Renderer.enabled = p.Kind == GroundKind.Ocean || p.Bounds.SqrDistance(camera) < range * range;
            }
        }

        public void AddNavSources(List<NavMeshBuildSource> sources, Bounds area)
        {
            foreach (var p in _pieces)
                if ((p.Kind == GroundKind.Land || p.Kind == GroundKind.Foundation) && p.Bounds.Intersects(area))
                    sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = p.Mesh, transform = Matrix4x4.identity, area = 0 });
        }
    }
}
