using System;

namespace Kotd.Core
{
    /// <summary>Как выглядит начатая работа: где дно зарубки при такой доле и какой кусок камня откалывает удар. Движка не касается.</summary>
    public static class Carving
    {
        /// <summary>Какая часть поперечника прорублена, когда дерево падает: остаток ломается сам.</summary>
        public const float Through = 0.86f;
        /// <summary>Наклон верхней грани зарубки: подъём на метр глубины.</summary>
        public const float Slope = 0.55f;
        /// <summary>Какая часть камня уходит осколками до последнего удара. Последний разваливает остаток.</summary>
        public const float Crumbs = 0.78f;

        /// <summary>Дно зарубки вдоль её направления: у коры bark, за серединой ствола отрицательно.</summary>
        public static float Apex(float bark, float share) => bark * (1f - 2f * Through * Num.Clamp01(share));

        /// <summary>
        /// Точка на поверхности со стороны (dx, dz) на высоте y: луч идёт к середине того, что осталось. Если на этой высоте уже пусто,
        /// удар приходится ближе к середине.
        /// </summary>
        public static bool Face(CutMesh mesh, float dx, float dz, float y, out CutVertex at)
        {
            var mid = MeshCut.Center(mesh);
            MeshCut.Extent(mesh, dx, 0f, dz, out _, out float far);
            float start = far - (mid.X * dx + mid.Z * dz) + 1f;
            for (int i = 0; i < 6; i++)
            {
                if (MeshCut.Cast(mesh, mid.X + dx * start, y, mid.Z + dz * start, -dx, 0f, -dz, out at) > 0f) return true;
                y += (mid.Y - y) * 0.5f;
            }
            at = default;
            return false;
        }

        /// <summary>
        /// Откалывает от сетки кусок объёмом около target в точке at. Скол идёт примерно по поверхности в этой точке и чуть навстречу
        /// удару (tx, ty, tz), каждый раз под немного другим углом. false — откалывать уже нечего.
        /// </summary>
        public static bool Chip(CutMesh from, in CutVertex at, float tx, float ty, float tz, float target, ref Rng rng, in CutPaint paint, CutMesh shard, CutMesh rest)
        {
            const float jitter = 0.2f;
            float x = at.NX * 0.55f + tx * 0.45f + rng.Range(-jitter, jitter), y = at.NY * 0.55f + ty * 0.45f + rng.Range(-jitter, jitter), z = at.NZ * 0.55f + tz * 0.45f + rng.Range(-jitter, jitter);
            if (x * tx + y * ty + z * tz < 0.15f) { x = tx; y = ty; z = tz; }
            float depth = 0.45f * MathF.Pow(MathF.Max(target, 1e-6f), 1f / 3f);
            for (int i = 0; i < 8; i++)
            {
                var plane = new CutPlane(x, y, z, 0f);
                plane.D = plane.Distance(at) - depth;
                MeshCut.Split(from, plane, paint, shard, rest);
                float volume = shard.IsEmpty ? 0f : MeshCut.Volume(shard);
                if (volume <= 1e-7f) { depth *= 2.4f; continue; }
                float ratio = target / volume;
                if (ratio > 0.62f && ratio < 1.6f) break;
                depth *= Num.Clamp(MathF.Sqrt(ratio), 0.35f, 2.4f);
            }
            return !shard.IsEmpty && !rest.IsEmpty;
        }
    }
}
