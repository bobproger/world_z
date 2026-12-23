using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Опора под ногами героя, коня, жителей и зомби: что под ступнёй, куда нельзя по воде и как идти там, где NavMesh нет или на нём застряли.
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

        /// <summary>Не пускает на глубину и за край карты: вдоль берега скользят, а не упираются.</summary>
        public static Vec2 Dry(GameMap map, Vec2 at, Vec2 step, float limit)
        {
            if (step.SqrLength < 1e-9f || Passable(map, at, at + step, limit)) return step;
            var x = new Vec2(step.X, 0f);
            if (Passable(map, at, at + x, limit)) return x;
            var z = new Vec2(0f, step.Z);
            return Passable(map, at, at + z, limit) ? z : new Vec2(0f, 0f);
        }

        /// <summary>Высота ног там, где вода уже держит на плаву, иначе null. sinks — насколько тело погружено.</summary>
        public static float? Afloat(GameMap map, Vec2 at, float sinks)
        {
            if (!map.Grid.NearWater(at)) return null;
            float depth = map.WaterDepth(at);
            return depth > sinks ? map.Elevation(at) + depth - sinks : (float?)null;
        }

        static bool Passable(GameMap map, Vec2 at, Vec2 p, float limit)
        {
            if (!PlanningGrid.InBounds(p)) return false;
            if (!map.Grid.NearWater(p)) return true;
            float depth = map.WaterDepth(p);
            return depth <= limit || depth <= map.WaterDepth(at) - 1e-4f;
        }

        /// <summary>Сколько воды вокруг ног, м. y — высота ступней: на мостках и камнях мельче, чем рядом.</summary>
        public static float Wet(GameMap map, Vec2 at, float y) => map.Grid.NearWater(at) ? Mathf.Clamp(map.WaterDepth(at) - Mathf.Max(0f, y - map.Elevation(at)), 0f, 2f) : 0f;

        /// <summary>Высота настоящей поверхности под ногами: пол дома, крыльцо, фундамент или земля.</summary>
        public static bool Under(Vector3 at, float above, float below, out float y)
        {
            bool found = Physics.Raycast(at + Vector3.up * above, Vector3.down, out var hit, above + below, Layers.SolidMask, QueryTriggerInteraction.Ignore);
            y = found ? hit.point.y : at.y;
            return found;
        }
    }
}
