using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Пятно тёплого света на земле вокруг огня. Рельеф комплекта освещается по вершинам, а между ними около десяти метров,
    /// поэтому сам по себе огонь землю почти не осветил бы. Сетка повторяет форму земли и гаснет к краю.
    /// </summary>
    public sealed class GroundGlow
    {
        const int Rings = 7, Sides = 20;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        readonly GameMap _map;
        readonly MeshRenderer _renderer;
        readonly Material _material;
        readonly Mesh _mesh;
        readonly Vector3[] _points = new Vector3[1 + Rings * Sides];
        readonly float _radius;
        Vector3 _at = new Vector3(0f, -10000f, 0f);

        public GroundGlow(GameMap map, Material material, Transform parent, string name, float radius)
        {
            _map = map;
            _radius = radius;
            _material = new Material(material);
            _mesh = new Mesh { name = name };
            _mesh.MarkDynamic();
            var colors = new Color[_points.Length];
            var triangles = new int[Sides * 3 + (Rings - 1) * Sides * 6];
            colors[0] = Color.white;
            int n = 0;
            for (int r = 0; r < Rings; r++)
                for (int s = 0; s < Sides; s++)
                {
                    float t = (r + 1f) / Rings, fade = (1f - t * t) * (1f - t * t);
                    int here = 1 + r * Sides + s, next = 1 + r * Sides + (s + 1) % Sides;
                    colors[here] = new Color(fade, fade, fade, 1f);
                    if (r == 0) { triangles[n++] = 0; triangles[n++] = here; triangles[n++] = next; continue; }
                    int below = here - Sides, belowNext = next - Sides;
                    triangles[n++] = below; triangles[n++] = here; triangles[n++] = next;
                    triangles[n++] = below; triangles[n++] = next; triangles[n++] = belowNext;
                }
            _mesh.vertices = _points;
            _mesh.colors = colors;
            _mesh.uv = new Vector2[_points.Length];
            _mesh.triangles = triangles;
            _renderer = parent.MeshChild(name, _mesh, _material, 0);
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
        }

        public void Hide() => _renderer.enabled = false;

        public void Show(Vector3 fire, Color color)
        {
            if ((fire - _at).sqrMagnitude > 0.04f) Lay(fire);
            _renderer.enabled = true;
            _material.SetColor(BaseColor, color);
        }

        void Lay(Vector3 fire)
        {
            _at = fire;
            var center = fire.ToMap();
            float y = _map.Elevation(center);
            for (int r = 0; r < Rings; r++)
                for (int s = 0; s < Sides; s++)
                {
                    // Чуть повёрнутые кольца: иначе складки сетки сложились бы в видимые лучи. Обход по часовой стрелке сверху — лицом вверх.
                    var d = Vec2.FromYaw((s + r * 0.5f) * 360f / Sides) * (_radius * (r + 1f) / Rings);
                    _points[1 + r * Sides + s] = new Vector3(d.X, _map.Elevation(center + d) - y + 0.07f, d.Z);
                }
            _points[0] = new Vector3(0f, 0.07f, 0f);
            _mesh.vertices = _points;
            _mesh.RecalculateBounds();
            _renderer.transform.position = new Vector3(fire.x, y, fire.z);
        }
    }
}
