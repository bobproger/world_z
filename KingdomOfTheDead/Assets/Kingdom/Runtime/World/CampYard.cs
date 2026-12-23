using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Площадка военного лагеря: одни и те же палатка, чучела, щиты и ограда для коллайдеров и для сетки путей. По самой площадке ходят,
    /// вход с фасада и по бокам от него. Размеры сняты с KD_Camp, места снарядов — из CampRules.
    /// </summary>
    public static class CampYard
    {
        const float X = 4.36f, Z = 3.66f, Front = 1.2f, Half = 4.43f, Deep = 3.73f, Soil = 0.04f;

        public static IEnumerable<(Vector3 Center, Quaternion Turn, Vector3 Size)> Solids(Building b)
        {
            var turn = Quaternion.Euler(0f, b.Yaw, 0f);
            float under = b.Def.MaxDrop + 0.2f;
            (Vector3, Quaternion, Vector3) Piece(float x, float z, float w, float d, float high, float deep = 0.1f) =>
                (CampRules.Place(b, new Vec2(x, z)).ToWorld(b.Elevation + (high - deep) * 0.5f), turn, new Vector3(w, high + deep, d));
            yield return Piece(CampRules.TentAt.X, CampRules.TentAt.Z, CampRules.TentSize.X, CampRules.TentSize.Z, 2.6f);
            foreach (var p in CampRules.Dummies) yield return Piece(p.X, p.Z, 0.42f, 0.42f, 1.7f);
            foreach (var p in CampRules.Butts) yield return Piece(p.X, p.Z, 1f, 0.5f, 1.7f);
            // Стойка с оружием, бочка со стрелами и столбы стягов.
            yield return Piece(1.35f, 1.4f, 0.55f, 1.85f, 1.2f);
            yield return Piece(4.05f, 1.3f, 0.45f, 0.45f, 0.7f);
            float post = b.Level >= 4 ? 0.62f : 0.16f, tall = b.Level >= 4 ? 1.6f : 2.6f;
            foreach (int side in new[] { -1, 1 }) yield return Piece(side * 4.08f, 3.38f, post, post, tall, under);
            float fence = b.Level > 1 ? 1.15f : 0.95f;
            foreach (int side in new[] { -1, 1 }) yield return Piece(side * X, (Front - Z) * 0.5f, 0.2f, Front + Z, fence, under);
            yield return Piece(0f, -Z, X * 2f, 0.2f, fence, under);
        }

        public static (Vector3 Center, Quaternion Turn, Vector3 Size) Floor(Building b)
        {
            float deep = b.Def.MaxDrop + 0.2f;
            return (b.Position.ToWorld(b.Elevation + Soil - deep * 0.5f), Quaternion.Euler(0f, b.Yaw, 0f), new Vector3(Half * 2f, deep, Deep * 2f));
        }

        /// <summary>Скаты на склоне: широкий с фасада и по одному сбоку от ограды.</summary>
        public static IEnumerable<(Vector3 Center, Quaternion Turn, Vector3 Size)> Ramps(GameMap map, Building b)
        {
            float level = b.Elevation + Soil;
            if (Doorstep.Shape(map, CampRules.Place(b, new Vec2(0f, Deep)), b.Footprint.Forward, level, 7.4f, out var center, out var turn, out var size)) yield return (center, turn, size);
            foreach (int side in new[] { -1, 1 })
                if (Doorstep.Shape(map, CampRules.Place(b, new Vec2(side * Half, 2.2f)), b.Footprint.Right * side, level, 1.7f, out center, out turn, out size)) yield return (center, turn, size);
        }
    }
}
