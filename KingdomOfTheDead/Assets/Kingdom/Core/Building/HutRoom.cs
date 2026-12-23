using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Комната хижины: где в ней пол, стены, очаг и проход, что куда встаёт. Размеры сняты с трёх моделей хижины
    /// и у всех одинаковы; у первой справа от задней стены стоит каменный очаг.
    /// Координаты комнаты: x — вправо, z — к двери.
    /// </summary>
    public static class HutRoom
    {
        const float Side = 2.84f, Back = -2.2f, Front = 2.26f;
        /// <summary>Место на полу для того, кому кровати не досталось.</summary>
        static readonly Vec2[] Places = { new Vec2(-1.3f, 0.5f), new Vec2(1.3f, 0.5f), new Vec2(0.4f, -0.4f), new Vec2(-1.3f, -0.9f), new Vec2(-0.3f, -1.8f) };

        /// <summary>Как жители обставляют дом сами: вдоль стен, проход от двери свободен.</summary>
        static readonly (BuildingType Type, float X, float Z, float Turn)[] Layout =
        {
            (BuildingType.Bed, -2.38f, -1.18f, 0f), (BuildingType.Table, 0.88f, -0.46f, 0f), (BuildingType.Bed, 2.38f, 0.76f, 0f), (BuildingType.Rug, -0.35f, 0.62f, 90f),
            (BuildingType.Bed, -2.38f, 0.84f, 0f), (BuildingType.Shelf, -1.35f, 2.03f, 180f), (BuildingType.Bed, -0.62f, -1.76f, 90f), (BuildingType.Chest, 1.42f, 1.86f, 180f),
            (BuildingType.Bed, 2.38f, -1.24f, 0f)
        };

        public static float Floor(Building hut) => hut.Elevation + (hut.Level > 1 ? 0.34f : 0.17f);
        public static Vec2 Place(Building hut, Vec2 p) { var f = hut.Footprint; return hut.Position + f.Right * p.X + f.Forward * p.Z; }
        static Vec2 Local(Building hut, Vec2 p) { var f = hut.Footprint; var d = p - hut.Position; return new Vec2(Vec2.Dot(d, f.Right), Vec2.Dot(d, f.Forward)); }

        /// <summary>Хижина, в комнате которой лежит точка. null — под открытым небом.</summary>
        public static Building Around(Vec2 p, IReadOnlyList<Building> buildings)
        {
            foreach (var b in buildings)
            {
                if (!b.IsAlive || b.Def.Type != BuildingType.Hut) continue;
                var at = Local(b, p);
                if (MathF.Abs(at.X) < Side && at.Z > Back && at.Z < Front) return b;
            }
            return null;
        }

        /// <summary>Встанет ли вещь в эту комнату на это место.</summary>
        public static PlacementResult Check(BuildingDef def, Vec2 position, float yaw, Building hut, IReadOnlyList<Building> buildings)
        {
            float floor = Floor(hut);
            var foot = new Obb(position, def.Width, def.Depth, yaw);
            for (int i = 0; i < 4; i++)
            {
                var p = Local(hut, foot.Corner(i));
                if (MathF.Abs(p.X) > Side + 0.03f || p.Z < Back - 0.03f || p.Z > Front + 0.03f) return new PlacementResult(PlacementError.Building, floor, "Мешает стена");
            }
            if (def.Blocks)
            {
                if (hut.Level == 1 && foot.Overlaps(new Obb(Place(hut, new Vec2(1.86f, -1.68f)), 1.9f, 1.1f, hut.Yaw))) return new PlacementResult(PlacementError.Building, floor, "Мешает очаг");
                if (foot.Overlaps(new Obb(Place(hut, new Vec2(0f, 1.62f)), 1.0f, 1.5f, hut.Yaw))) return new PlacementResult(PlacementError.Building, floor, "Оставь проход у двери");
            }
            foreach (var b in buildings)
                if (b.IsAlive && b.Def.FitsIndoors && b.Host == hut && b.Def.Blocks == def.Blocks && foot.Overlaps(b.Footprint.Grow(-0.02f)))
                    return new PlacementResult(PlacementError.Building, floor, "Мешает " + b.Def.Name.ToLowerInvariant());
            return new PlacementResult(PlacementError.None, floor);
        }

        /// <summary>Что жителям смастерить следующим. people — сколько человек здесь ночует.</summary>
        internal static bool Next(Building hut, int people, IReadOnlyList<Building> buildings, out BuildingDef def, out Vec2 at, out float yaw)
        {
            int beds = 0;
            foreach (var b in buildings) if (b.IsAlive && b.Host == hut && b.Def.Type == BuildingType.Bed) beds++;
            foreach (var l in Layout)
            {
                def = BuildingDef.Get(l.Type);
                at = Place(hut, new Vec2(l.X, l.Z));
                yaw = hut.Yaw + l.Turn;
                if (l.Type == BuildingType.Bed ? beds >= people : Has(hut, l.Type, buildings)) continue;
                if (Check(def, at, yaw, hut, buildings).Ok) return true;
            }
            def = null; at = default; yaw = 0f;
            return false;
        }

        static bool Has(Building hut, BuildingType type, IReadOnlyList<Building> buildings)
        {
            foreach (var b in buildings) if (b.IsAlive && b.Host == hut && b.Def.Type == type) return true;
            return false;
        }

        /// <summary>Уют 0…5: сколько разных вещей в доме.</summary>
        public static int Comfort(Building hut, IReadOnlyList<Building> buildings)
        {
            int n = 0;
            foreach (var t in new[] { BuildingType.Bed, BuildingType.Table, BuildingType.Shelf, BuildingType.Rug, BuildingType.Chest }) if (Has(hut, t, buildings)) n++;
            return n;
        }

        /// <summary>Свободная кровать этого дома для жителя; null — все заняты или их нет.</summary>
        internal static Building Bed(Building hut, Villager v, GameSession s)
        {
            foreach (var b in s.Buildings)
            {
                if (!b.IsAlive || b.Host != hut || b.Def.Type != BuildingType.Bed) continue;
                bool taken = false;
                foreach (var o in s.Folk.People) if (o != v && o.Inside == hut && o.Bunk == b) { taken = true; break; }
                if (!taken) return b;
            }
            return null;
        }

        /// <summary>Место на полу, где не стоит мебель и никто не сидит.</summary>
        internal static Vec2 Spot(Building hut, Villager v, GameSession s)
        {
            for (int i = 0; i < Places.Length; i++)
            {
                var p = Place(hut, Places[(i + v.Def.Id) % Places.Length]);
                bool free = true;
                foreach (var b in s.Buildings) if (b.IsAlive && b.Host == hut && b.Def.Blocks && b.Footprint.Distance(p) < 0.28f) { free = false; break; }
                foreach (var o in s.Folk.People) if (free && o != v && o.Inside == hut && Vec2.Distance(o.Rest, p) < 0.5f) free = false;
                if (free) return p;
            }
            return Place(hut, new Vec2(0f, 0.6f));
        }
    }
}
