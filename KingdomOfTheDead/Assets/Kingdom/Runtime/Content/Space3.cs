using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Связь карты и мира Unity: восток = X, север = Z, высота = Y. Подробности в Docs/COORDINATES_RU.md.</summary>
    public static class Space3
    {
        public static Vector3 ToWorld(this Vec2 p, float y) => new Vector3(p.X, y, p.Z);
        public static Vec2 ToMap(this Vector3 v) => new Vec2(v.x, v.z);
        /// <summary>Поворот объекта карты: в комплекте угол растёт против часовой стрелки, в Unity — по часовой.</summary>
        public static Quaternion FromMap(float yawDeg) => Quaternion.Euler(0f, -yawDeg, 0f);
        /// <summary>Постройка: yaw — куда смотрит фасад, а у моделей он обращён к −Z.</summary>
        public static Quaternion Facade(float yaw) => Quaternion.Euler(0f, yaw + 180f, 0f);

        public static GameObject Child(this Transform parent, string name)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            return g;
        }

        public static MeshRenderer MeshChild(this Transform parent, string name, Mesh mesh, Material material, int layer)
        {
            var g = parent.Child(name);
            g.layer = layer;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return r;
        }
    }

    /// <summary>Слои по номерам: имена им даёт сборщик проекта, но игра от имён не зависит.</summary>
    public static class Layers
    {
        public const int Ground = 8, Static = 9, Buildings = 10, Creatures = 11, Nature = 12;
        /// <summary>Конь под седлом: мертвецы ему не стена, поэтому с существами он не сталкивается. Кого он сбил и кто его держит, решают правила.</summary>
        public const int Rider = 13;
        /// <summary>Прозрачное и ненастоящее: лучи его не видят (встроенный слой Ignore Raycast).</summary>
        public const int Ghost = 2;
        public const int GroundMask = 1 << Ground;
        /// <summary>Сквозь это не проходит камера и взгляд героя.</summary>
        public const int CameraDecor = 14;
        public const int CameraBlockMask = SolidMask | (1 << CameraDecor);
        public const int SolidMask = 1 << Ground | 1 << Static | 1 << Buildings;
        /// <summary>Во что упираются грудью: стены, ограды, стволы, камни, но не склон.</summary>
        public const int BarrierMask = 1 << Static | 1 << Buildings | 1 << Nature;
    }

    /// <summary>Карта с точной высотой: луч в коллайдер рельефа вместо планировочной сетки 2 м.</summary>
    public sealed class GameMap : MapData
    {
        /// <summary>Коллайдеры рельефа уже созданы.</summary>
        public bool HasGround;
        public GameMap(IMapFiles files) : base(files) { }

        /// <summary>Подключает партию: вырубленное и взятое больше не мешает стройке и проходу.</summary>
        public void Bind(GameSession session)
        {
            Harvest = session.Harvest;
            var pickups = new System.Collections.Generic.HashSet<string>();
            foreach (var p in Props) if (p.HasLoot && KindOf(p) == PropKind.Pickup) pickups.Add(p.Id);
            IsPropTaken = id => pickups.Contains(id) && session.Loot.IsEmptied(id);
        }

        public override float Elevation(Vec2 p) =>
            HasGround && Physics.Raycast(new Vector3(p.X, 300f, p.Z), Vector3.down, out var hit, 600f, Layers.GroundMask, QueryTriggerInteraction.Ignore) ? Over(p, hit.point.y) : base.Elevation(p);
    }
}
