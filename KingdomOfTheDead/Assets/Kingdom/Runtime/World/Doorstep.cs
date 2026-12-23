using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Невидимый пологий скат от земли к порогу. Полы домов выше земли на 0,4 м и больше: такой уступ герой едва берёт,
    /// а для NavMesh это стена, и зомби не вошли бы даже в открытую дверь.
    /// </summary>
    public static class Doorstep
    {
        /// <summary>Уклон около 32°: проходим и для героя, и для сетки, и совпадает со ступенями крыльца.</summary>
        const float Slope = 0.62f, Thick = 0.24f;

        /// <summary>door — середина проёма, outward — из двери наружу, layer — слой, на котором стоят стены и пол дома. null — порог вровень с землёй.</summary>
        public static BoxCollider Create(Transform parent, string name, GameMap map, Vec2 door, Vec2 outward, float width, int layer)
        {
            float level = map.Elevation(door) + 2f;
            bool Floor(float distance, out float y)
            {
                bool any = Physics.Raycast((door + outward * distance).ToWorld(level), Vector3.down, out var hit, 4f, 1 << layer, QueryTriggerInteraction.Ignore);
                y = any ? hit.point.y : 0f;
                return any;
            }
            if (!Floor(-0.5f, out float floor)) return null;
            // Порог кончается там, где пол обрывается.
            float edge = -0.5f;
            while (edge < 0.8f && Floor(edge + 0.05f, out float y) && floor - y < 0.1f) edge += 0.05f;

            if (!Shape(map, door + outward * edge, outward, floor, width, out var center, out var turn, out var size)) return null;
            var g = parent.Child(name);
            g.layer = layer;
            g.transform.SetPositionAndRotation(center, turn);
            var box = g.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        /// <summary>Плита ската от кромки edge на высоте floor до земли. false — пол почти вровень с землёй.</summary>
        public static bool Shape(GameMap map, Vec2 edge, Vec2 outward, float floor, float width, out Vector3 center, out Quaternion turn, out Vector3 size)
        {
            center = size = default;
            turn = Quaternion.identity;
            // Земля у подножия своя у каждой двери, поэтому длина уточняется несколько раз.
            var side = new Vec2(outward.Z, -outward.X) * (width * 0.5f);
            float length = 0.5f, ground = 0f;
            for (int i = 0; i < 4; i++)
            {
                var at = edge + outward * length;
                ground = Mathf.Min(map.Elevation(at), Mathf.Min(map.Elevation(at + side), map.Elevation(at - side)));
                length = Mathf.Clamp((floor - ground) / Slope, 0.3f, 3f);
            }
            if (floor - ground < 0.12f) return false;

            Vector3 top = edge.ToWorld(floor), foot = (edge + outward * length).ToWorld(ground);
            var up = (top - foot).normalized;
            foot -= up * 0.3f; // подножие уходит под землю
            turn = Quaternion.LookRotation(up);
            center = (top + foot) * 0.5f - turn * Vector3.up * (Thick * 0.5f);
            size = new Vector3(width, Thick, Vector3.Distance(top, foot));
            return true;
        }

        /// <summary>Ширина ската с запасом по бокам от створки.</summary>
        public static float Width(ModelPart leaf, float scale)
        {
            var size = leaf.Lods[0].bounds.size;
            return Mathf.Max(size.x, size.z) * scale + 0.6f;
        }
    }
}
