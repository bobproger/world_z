using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    public enum PlacementError
    {
        None, Locked, OutOfMap, Water, TooSteep, OldVillage, Tree, Rock, Prop, Building, NeedsHeart, HeartExists, TooFarFromHeart, Creature, NoResources
    }

    public readonly struct PlacementResult
    {
        public readonly PlacementError Error;
        /// <summary>Высота, на которую встанет постройка.</summary>
        public readonly float Elevation;
        public readonly string Detail;
        public PlacementResult(PlacementError error, float elevation, string detail=null) { Error = error; Elevation = elevation; Detail=detail; }
        public bool Ok => Error == PlacementError.None;

        public string Message
        {
            get
            {
                if (Detail != null) return Detail;
                switch (Error)
                {
                    case PlacementError.None: return "Можно строить";
                    case PlacementError.Locked: return "Пока недоступно";
                    case PlacementError.OutOfMap: return "Край карты";
                    case PlacementError.Water: return "Слишком близко к воде";
                    case PlacementError.TooSteep: return "Слишком крутой склон";
                    case PlacementError.OldVillage: return "Старый Брод: здесь строить нельзя";
                    case PlacementError.Tree: return "Мешает дерево или пень";
                    case PlacementError.Rock: return "Мешает камень";
                    case PlacementError.Prop: return "Мешает предмет";
                    case PlacementError.Building: return "Мешает другая постройка";
                    case PlacementError.NeedsHeart: return "Сначала поставь сердце поселения";
                    case PlacementError.HeartExists: return "Сердце уже стоит";
                    case PlacementError.TooFarFromHeart: return "Слишком далеко от сердца";
                    case PlacementError.Creature: return "Здесь кто-то стоит";
                    case PlacementError.NoResources: return "Не хватает ресурсов";
                    default: return "Нельзя строить";
                }
            }
        }
    }

    /// <summary>Круглое препятствие карты: ствол, пень, валун, крупный предмет.</summary>
    public readonly struct Obstacle
    {
        public readonly Vec2 Position;
        public readonly float Radius;
        public readonly PlacementError Kind;
        public Obstacle(Vec2 position, float radius, PlacementError kind) { Position = position; Radius = radius; Kind = kind; }
    }

    /// <summary>То, что проверка знает о мире. В игре высоты даёт коллайдер рельефа, в тестах — сетка 2 м.</summary>
    public interface IPlacementWorld
    {
        float Elevation(Vec2 p);
        bool IsWater(Vec2 p);
        void Obstacles(Vec2 center, float radius, List<Obstacle> result);
        /// <summary>Охраняемая зона старой деревни: здесь стройка запрещена.</summary>
        bool InVillage(Vec2 p);
    }

    public static class PlacementRules
    {
        /// <summary>Мешает подойти: через площадку лагеря ходят, но её палатка и ограда стоят вплотную к краю.</summary>
        static bool Crowds(BuildingDef def) => def.Blocks || def.Type == BuildingType.Camp;

        public const float HeartRadius = 60f, ShoreRadius = 260f, MinSampleStep = 0.5f;

        /// <summary>
        /// Полная проверка пятна застройки в непрерывных координатах: уклон, вода, деревня, деревья, камни, предметы, другие постройки.
        /// Ресурсы и существа проверяет вызывающий код: они меняются каждый кадр.
        /// </summary>
        public static PlacementResult Check(BuildingDef def, Vec2 position, float yaw, IPlacementWorld world, IReadOnlyList<Building> buildings, List<Obstacle> scratch)
        {
            var foot = new Obb(position, def.Width, def.Depth, yaw);
            float ground = world.Elevation(position);
            if (def.Locked != null) return new PlacementResult(PlacementError.Locked, ground);

            // Внутри хижины свои правила: пол вместо земли, стены вместо деревьев.
            if (def.FitsIndoors)
            {
                var hut = HutRoom.Around(position, buildings);
                if (hut != null) return HutRoom.Check(def, position, yaw, hut, buildings);
                if (def.Furniture) return new PlacementResult(PlacementError.Locked, ground, "Мебель ставят в хижине: зайди внутрь");
            }

            for (int i = 0; i < 4; i++) if (!PlanningGrid.InBounds(foot.Corner(i))) return new PlacementResult(PlacementError.OutOfMap, ground);
            for (int i = 0; i < 4; i++) if (world.InVillage(foot.Corner(i))) return new PlacementResult(PlacementError.OldVillage, ground);

            if (world is MapData map && map.OverlapsExploration(foot)) return new PlacementResult(PlacementError.OldVillage, ground);

            // Пятно целиком на фундаменте стоит на его площадке, рельеф под ним уже не важен.
            Building platform = null;
            Building heart = null;
            foreach (var b in buildings)
            {
                if (!b.IsAlive) continue;
                if (b.Def.Type == BuildingType.Heart) heart = b;
                if (def.Type != BuildingType.Foundation && b.Def.Type == BuildingType.Foundation && b.Footprint.Grow(0.05f).ContainsFully(foot)) platform = b;
            }

            float min = float.MaxValue, max = float.MinValue;
            int nu = Math.Max(2, (int)MathF.Ceiling(def.Width / MinSampleStep)), nv = Math.Max(2, (int)MathF.Ceiling(def.Depth / MinSampleStep));
            for (int iu = 0; iu <= nu; iu++)
                for (int iv = 0; iv <= nv; iv++)
                {
                    var p = foot.Point(-1f + 2f * iu / nu, -1f + 2f * iv / nv);
                    if (def.Shore ? world is MapData shore && shore.WaterDepth(p) > 0.25f : world.IsWater(p)) return new PlacementResult(PlacementError.Water, ground);
                    float h = world.Elevation(p);
                    if (h < min) min = h;
                    if (h > max) max = h;
                }
            // Постройка стоит по верхней точке, а перепад под ней закрывает каменный цоколь.
            float elevation = platform != null ? platform.Elevation + platform.Def.Height : def.IsWall ? (min + max) * 0.5f : max;
            if (platform == null && max - min > def.MaxDrop) return new PlacementResult(PlacementError.TooSteep, elevation);

            scratch.Clear();
            world.Obstacles(position, foot.Radius + 1.5f, scratch);
            foreach (var o in scratch)
                if (foot.Distance(o.Position) < o.Radius) return new PlacementResult(o.Kind, elevation);
            bool station = SiegeRules.Station(def.Type);
            var entry = station ? SiegeRules.Entry(def.Type, position, yaw) : default;
            if (station) foreach (var o in scratch)
                if (Vec2.Distance(entry, o.Position) < o.Radius + SiegeRules.Doorway) return new PlacementResult(o.Kind, elevation, "Вход перекрыт: поверни или отодвинь");

            foreach (var b in buildings)
            {
                // Мебель стоит внутри чужого пятна: мешает сама хижина, а не её стол.
                if (!b.IsAlive || b == platform || b.Host != null) continue;
                var other = b.Footprint;
                // К лестнице башни должен оставаться подход, иначе на неё никто не поднимется.
                if (station && Crowds(b.Def) && other.Distance(entry) < SiegeRules.Doorway) return new PlacementResult(PlacementError.Building, elevation, "Вход перекрыт: поверни или отодвинь");
                if (Crowds(def) && SiegeRules.Station(b) && foot.Distance(SiegeRules.Entry(b.Def.Type, b.Position, b.Yaw)) < SiegeRules.Doorway) return new PlacementResult(PlacementError.Building, elevation, "Здесь закроет вход: " + b.Name);
                // Соседние секции стен стыкуются и под углом: разрешено касание концов на 0,35 м.
                if (def.IsWall && b.Def.IsWall)
                {
                    if (new Obb(position, def.Width - 0.7f, def.Depth, yaw).Overlaps(new Obb(b.Position, b.Def.Width - 0.7f, b.Def.Depth, b.Yaw))
                        || Vec2.Distance(position, b.Position) < 0.9f)
                        return new PlacementResult(PlacementError.Building, elevation);
                    continue;
                }
                if (foot.Overlaps(other.Grow(-0.02f))) return new PlacementResult(PlacementError.Building, elevation);
            }

            if (def.Type == BuildingType.Heart)
            {
                if (heart != null) return new PlacementResult(PlacementError.HeartExists, elevation);
            }
            else
            {
                if (heart == null) return new PlacementResult(PlacementError.NeedsHeart, elevation);
                // Вода не везде у сердца, поэтому верше позволено стоять дальше остального.
                if (Vec2.Distance(position, heart.Position) > (def.Shore ? ShoreRadius : HeartRadius)) return new PlacementResult(PlacementError.TooFarFromHeart, elevation);
            }
            return new PlacementResult(PlacementError.None, elevation);
        }

        /// <summary>Прилипание секции стены к свободному концу соседней. Сетки нет: работает только рядом с другой стеной.</summary>
        public static bool SnapWall(BuildingDef def, ref Vec2 position, float yaw, IReadOnlyList<Building> buildings, float maxDistance = 0.9f)
        {
            if (!def.IsWall) return false;
            var right = new Obb(position, 1, 1, yaw).Right;
            float best = maxDistance;
            bool found = false;
            Vec2 result = position;
            foreach (var b in buildings)
            {
                if (!b.IsAlive || !b.Def.IsWall) continue;
                var other = b.Footprint;
                for (int s = -1; s <= 1; s += 2)
                {
                    var end = other.Center + other.Right * (s * other.HalfWidth);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        var candidate = end + right * (k * def.Width * 0.5f);
                        float d = Vec2.Distance(candidate, position);
                        // Не складывать секцию поверх той, к которой прилипаем.
                        if (d >= best || Vec2.Dot((candidate - end).Normalized, other.Center - end) > 0.3f * other.HalfWidth) continue;
                        best = d; result = candidate; found = true;
                    }
                }
            }
            if (found) position = result;
            return found;
        }
    }
}
