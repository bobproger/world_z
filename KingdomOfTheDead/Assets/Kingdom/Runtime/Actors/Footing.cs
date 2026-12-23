using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Ходьба без NavMesh: пока сетки под ногами нет или на ней застряли. По рельефу, но никогда не сквозь постройки, стволы и глубокую воду.
    /// </summary>
    static class Footing
    {
        static readonly float[] Sides = { 0f, 35f, -35f, 80f, -80f };

        /// <summary>Шаг к цели в обход твёрдого. false — шагнуть некуда или до цели ближе near.</summary>
        public static bool Step(GameMap map, GameSession s, Transform body, Vec2 goal, float distance, float radius, bool gates, float near = 0.3f)
        {
            var self = body.position.ToMap();
            var to = goal - self;
            if (to.Length < near) return false;
            distance = Mathf.Min(distance, to.Length);
            foreach (float side in Sides)
            {
                var next = self + Vec2.FromYaw(to.Yaw + side) * distance;
                if (!Free(map, s, next, radius, gates)) continue;
                body.position = next.ToWorld(map.Elevation(next));
                return true;
            }
            return false;
        }

        static bool Free(GameMap map, GameSession s, Vec2 p, float radius, bool gates)
        {
            if (!PlanningGrid.InBounds(p) || map.WaterDepth(p) > MapData.WadeDepth) return false;
            foreach (var b in s.Buildings) if (b.BlocksPath && !(gates && b.Def.Type == BuildingType.Gate) && b.Footprint.Distance(p) < radius) return false;
            return !Physics.CheckSphere(p.ToWorld(map.Elevation(p) + 1f), radius, 1 << Layers.Static | 1 << Layers.Nature, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Высота настоящей поверхности под ногами: пол дома, крыльцо, фундамент или земля.</summary>
        public static bool Under(Vector3 at, float above, float below, out float y)
        {
            bool found = Physics.Raycast(at + Vector3.up * above, Vector3.down, out var hit, above + below, Layers.SolidMask, QueryTriggerInteraction.Ignore);
            y = found ? hit.point.y : at.y;
            return found;
        }
    }
}
