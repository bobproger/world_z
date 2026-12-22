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

            // Земля у подножия своя у каждой двери, поэтому длина уточняется несколько раз.
            var side = new Vec2(outward.Z, -outward.X) * (width * 0.5f);
            float length = 0.5f, ground = 0f;
            for (int i = 0; i < 4; i++)
            {
                var at = door + outward * (edge + length);
                ground = Mathf.Min(map.Elevation(at), Mathf.Min(map.Elevation(at + side), map.Elevation(at - side)));
                length = Mathf.Clamp((floor - ground) / Slope, 0.3f, 3f);
            }
            if (floor - ground < 0.12f) return null;

            Vector3 top = (door + outward * edge).ToWorld(floor), foot = (door + outward * (edge + length)).ToWorld(ground);
            var up = (top - foot).normalized;
            foot -= up * 0.3f; // подножие уходит под землю
            var turn = Quaternion.LookRotation(up);
            var g = parent.Child(name);
            g.layer = layer;
            g.transform.SetPositionAndRotation((top + foot) * 0.5f - turn * Vector3.up * (Thick * 0.5f), turn);
            var box = g.AddComponent<BoxCollider>();
            box.size = new Vector3(width, Thick, Vector3.Distance(top, foot));
            return box;
        }

        /// <summary>Ширина ската с запасом по бокам от створки.</summary>
        public static float Width(ModelPart leaf, float scale)
        {
            var size = leaf.Lods[0].bounds.size;
            return Mathf.Max(size.x, size.z) * scale + 0.6f;
        }
    }
}
