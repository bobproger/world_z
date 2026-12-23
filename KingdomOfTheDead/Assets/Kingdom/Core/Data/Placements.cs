using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Дом Старого Брода.</summary>
    public sealed class SettlementBuilding
    {
        public string Id, Model, Role;
        public Vec2 Position, Entry;
        public float Elevation, YawDeg, Scale, CoreWidth, CoreDepth;
        /// <summary>Пятно дома: угол Unity = 180 − yaw (см. Docs/COORDINATES_RU.md).</summary>
        public Obb Footprint => new Obb(Position, CoreWidth * Scale, CoreDepth * Scale, 180f - YawDeg);
        /// <summary>Сама дверь: плоскость фасада на 0,13 м глубже края пятна (замер по моделям). Точка входа лежит снаружи перед ней.</summary>
        public Vec2 Door => Position + Outward * ((CoreDepth * 0.5f - 0.13f) * Scale);
        /// <summary>Из двери наружу.</summary>
        public Vec2 Outward => (Entry - Position).Normalized;

        public static List<SettlementBuilding> Parse(string csv)
        {
            var t = new Csv(csv);
            var list = new List<SettlementBuilding>(t.Rows.Count);
            for (int i = 0; i < t.Rows.Count; i++)
                list.Add(new SettlementBuilding
                {
                    Id = t.Str(i, "id"), Model = t.Str(i, "model"), Role = t.Str(i, "role"),
                    Position = new Vec2(t.Float(i, "east_m"), t.Float(i, "north_m")), Elevation = t.Float(i, "elevation_m"),
                    YawDeg = t.Float(i, "yaw_deg"), Scale = t.Float(i, "scale"), CoreWidth = t.Float(i, "core_width_m"), CoreDepth = t.Float(i, "core_depth_m"),
                    Entry = new Vec2(t.Float(i, "entry_east_m"), t.Float(i, "entry_north_m"))
                });
            return list;
        }
    }

    /// <summary>Реквизит, мебель или след: общий формат Settlement_Props / Interior_Placements / Horror_Stains.</summary>
    public sealed class PropPlacement
    {
        public string Id, Model, Role, ParentBuildingId, LootTable;
        public Vec2 Position;
        public float Elevation, YawDeg, Scale;
        public bool Interactive;
        public bool HasLoot => Interactive && LootTable.Length > 0;

        public static List<PropPlacement> Parse(string csv)
        {
            var t = new Csv(csv);
            var list = new List<PropPlacement>(t.Rows.Count);
            for (int i = 0; i < t.Rows.Count; i++)
                list.Add(new PropPlacement
                {
                    Id = t.Str(i, "id"), Model = t.Str(i, "model"), Role = t.Str(i, "role"), ParentBuildingId = t.Str(i, "parent_building_id"),
                    LootTable = t.Str(i, "loot_table"), Interactive = t.Bool(i, "interactive_candidate"),
                    Position = new Vec2(t.Float(i, "east_m"), t.Float(i, "north_m")), Elevation = t.Float(i, "elevation_m"),
                    YawDeg = t.Float(i, "yaw_deg"), Scale = t.Float(i, "scale")
                });
            return list;
        }
    }

    /// <summary>Куст V7 из ShrubChunks (без коллайдера и взаимодействия).</summary>
    public readonly struct ShrubPlacement
    {
        public readonly string Model;
        public readonly float East, North, Elevation, YawDeg, Scale;
        ShrubPlacement(string model, float e, float n, float h, float yaw, float scale) { Model = model; East = e; North = n; Elevation = h; YawDeg = yaw; Scale = scale; }

        public static List<ShrubPlacement> Parse(string csv)
        {
            var t = new Csv(csv);
            var list = new List<ShrubPlacement>(t.Rows.Count);
            for (int i = 0; i < t.Rows.Count; i++)
                list.Add(new ShrubPlacement(t.Str(i, "model"), t.Float(i, "east_m"), t.Float(i, "north_m"), t.Float(i, "elevation_m"), t.Float(i, "yaw_deg"), t.Float(i, "scale")));
            return list;
        }
    }

    /// <summary>Именованная точка: лагерь-кандидат, доступ к воде, старт героя.</summary>
    public readonly struct MapPoint
    {
        public readonly string Id, Name, Description;
        public readonly Vec2 Position;
        public readonly float Elevation;
        public MapPoint(string id, string name, Vec2 position, float elevation, string description = "") { Id = id; Name = name; Description = description; Position = position; Elevation = elevation; }

        public static List<MapPoint> Parse(string csv)
        {
            var t = new Csv(csv);
            var list = new List<MapPoint>(t.Rows.Count);
            for (int i = 0; i < t.Rows.Count; i++)
                list.Add(new MapPoint(t.Str(i, "id"), t.Has("name_ru") ? t.Str(i, "name_ru") : t.Str(i, "id"),
                    new Vec2(t.Float(i, "east_m"), t.Float(i, "north_m")), t.Float(i, "elevation_m"), t.Has("description") ? t.Str(i,"description") : ""));
            return list;
        }
    }
}
