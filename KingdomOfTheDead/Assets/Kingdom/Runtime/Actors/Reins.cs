using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Повод: два ремня от колец удил вдоль шеи к руке всадника, а без него — к передней луке седла.
    /// Рука и голова коня движутся порознь, поэтому ремень строится заново каждый кадр: 64 треугольника.
    /// </summary>
    sealed class Reins
    {
        const int Steps = 8;
        const float HalfWidth = 0.010f;
        /// <summary>Клетка ремня в палитре жителей: та же кожа, что у подпруги.</summary>
        static readonly Vector2 Leather = new Vector2(0.406f, 0.340f);

        readonly Transform _space, _bitLeft, _bitRight, _neckLeft, _neckRight, _rest;
        readonly Mesh _mesh;
        readonly Vector3[] _vertices = new Vector3[2 * (Steps + 1) * 4], _normals = new Vector3[2 * (Steps + 1) * 4];
        public readonly MeshRenderer Renderer;

        public Reins(Transform space, Material material, Transform bitLeft, Transform bitRight, Transform neckLeft, Transform neckRight, Transform rest)
        {
            _space = space;
            _bitLeft = bitLeft; _bitRight = bitRight; _neckLeft = neckLeft; _neckRight = neckRight; _rest = rest;
            _mesh = new Mesh { name = "Повод" };
            _mesh.MarkDynamic();
            var uv = new Vector2[_vertices.Length];
            for (int i = 0; i < uv.Length; i++) uv[i] = Leather;
            var triangles = new int[2 * Steps * 12];
            int n = 0;
            for (int strap = 0; strap < 2; strap++)
                for (int i = 0; i < Steps; i++)
                {
                    int a = (strap * (Steps + 1) + i) * 4, b = a + 4;
                    // Лицо и изнанка: ремень виден с обеих сторон.
                    foreach (int k in new[] { a, a + 1, b, b, a + 1, b + 1, a + 3, a + 2, b + 2, a + 3, b + 2, b + 3 }) triangles[n++] = k;
                }
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.uv = uv;
            _mesh.triangles = triangles;
            // Повод не выходит за пределы коня: пересчитывать границы не нужно.
            _mesh.bounds = new Bounds(new Vector3(0f, 1.3f, 0.6f), new Vector3(2f, 2.4f, 2.6f));
            Renderer = space.MeshChild("Повод", _mesh, material, Layers.Creatures);
        }

        /// <summary>held — насколько повод уже в руке: 0 — лежит на луке, 1 — в ладони hand.</summary>
        public void Show(Vector3 hand, float held)
        {
            if (!Renderer.enabled) return;
            var end = Vector3.Lerp(_rest.position, hand, held);
            Strap(0, _bitLeft.position, _neckLeft.position, end);
            Strap(1, _bitRight.position, _neckRight.position, end);
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
        }

        void Strap(int strap, Vector3 bit, Vector3 neck, Vector3 end)
        {
            bit = _space.InverseTransformPoint(bit);
            neck = _space.InverseTransformPoint(neck);
            end = _space.InverseTransformPoint(end);
            // Плавная дуга через точку у шеи: касательная в ней параллельна линии от удил к руке.
            var through = (end - bit) * 0.5f;
            var outward = strap == 0 ? Vector3.left : Vector3.right;
            Vector3 from = bit, before = Vector3.zero;
            for (int i = 0; i <= Steps; i++)
            {
                float t = i * 2f / Steps;
                var p = t <= 1f ? Curve(bit, neck, neck - bit, through, t) : Curve(neck, end, through, end - neck, t - 1f);
                var along = i == 0 ? neck - bit : p - from;
                if (along.sqrMagnitude < 1e-8f) along = before;
                before = along;
                from = p;
                var across = Vector3.Cross(outward, along).normalized * HalfWidth;
                if (across.y < 0f) across = -across;
                var face = Vector3.Cross(across, along).normalized;
                if (Vector3.Dot(face, outward) < 0f) face = -face;
                int a = (strap * (Steps + 1) + i) * 4;
                _vertices[a] = _vertices[a + 2] = p - across;
                _vertices[a + 1] = _vertices[a + 3] = p + across;
                _normals[a] = _normals[a + 1] = face;
                _normals[a + 2] = _normals[a + 3] = -face;
            }
        }

        static Vector3 Curve(Vector3 a, Vector3 b, Vector3 startSlope, Vector3 endSlope, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return a * (2f * t3 - 3f * t2 + 1f) + startSlope * (t3 - 2f * t2 + t) + b * (3f * t2 - 2f * t3) + endSlope * (t3 - t2);
        }
    }
}
