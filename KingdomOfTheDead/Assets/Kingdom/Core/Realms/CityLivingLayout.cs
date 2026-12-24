using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Gate-local static town dressing generated from CityLivingPlacements/Solids/Manifest.json v1.0.
    /// No economy, resources, quests, or changes to existing town citizens. Same data in client/host and editor.</summary>
    public sealed class CityLivingLayout
    {
        public readonly struct Spot
        {
            public readonly Town Town;
            public readonly string Id, Action;
            public readonly Vec2 Approach;
            public readonly bool Player;
            public Spot(Town town, string id, string action, Vec2 approach, bool player)
            { Town = town; Id = id; Action = action; Approach = approach; Player = player; }
        }

        readonly struct Hull
        {
            public readonly float X, Y, Width, Depth, Height;
            public Hull(float x, float y, float w, float d, float h) { X = x; Y = y; Width = w; Depth = d; Height = h; }
        }
        readonly struct Marker
        {
            public readonly string Action;
            public readonly float X, Y;
            public readonly bool Player;
            public Marker(string action, float x, float y, bool player) { Action = action; X = x; Y = y; Player = player; }
        }
        sealed class Module
        {
            public readonly Hull[] Hulls;
            public readonly Marker[] Markers;
            public Module(Hull[] hulls, Marker[] markers) { Hulls = hulls; Markers = markers; }
        }
        readonly struct Placement
        {
            public readonly string Id, Asset;
            public readonly float U, V, Heading;
            public Placement(string id, string asset, float u, float v, float heading)
            { Id = id; Asset = asset; U = u; V = v; Heading = heading; }
        }

        static readonly Dictionary<string, Module> Modules = new Dictionary<string, Module>
        {
            ["KD_CL_ApothecaryBed"] = new Module(new Hull[] { new Hull(0f, 0f, 2.3f, 0.96f, 0.91f) }, new Marker[] { new Marker("At_HerbPlot", 0f, -0.95f, true) }),
            ["KD_CL_CourtRowan"] = new Module(new Hull[] { new Hull(0f, 0f, 1.65f, 1.65f, 2.3f) }, new Marker[] {  }),
            ["KD_CL_GoldBakeCourt"] = new Module(new Hull[] { new Hull(-0.45f, 0f, 2.67f, 2.18f, 2.7f), new Hull(1.92f, 0.6f, 1.85f, 0.75f, 1.05f), new Hull(1.42f, -0.51f, 0.59f, 0.58f, 0.7f), new Hull(2.37f, -0.53f, 0.85f, 0.75f, 0.78f), new Hull(1f, -1.01f, 0.17f, 0.22f, 2.5f), new Hull(1f, 0.91f, 0.17f, 0.22f, 2.5f), new Hull(2.81f, -1.01f, 0.17f, 0.22f, 2.5f), new Hull(2.81f, 0.91f, 0.17f, 0.22f, 2.5f) }, new Marker[] { new Marker("At_Baker", 1.91f, -1.78f, false), new Marker("At_BreadOven", -0.38f, -1.68f, true) }),
            ["KD_CL_GoldClothDyer"] = new Module(new Hull[] { new Hull(-2.37f, -1.15f, 0.2f, 0.22f, 2.8f), new Hull(-2.37f, 1.15f, 0.2f, 0.22f, 2.8f), new Hull(2.37f, -1.15f, 0.2f, 0.22f, 2.8f), new Hull(2.37f, 1.15f, 0.2f, 0.22f, 2.8f), new Hull(-0.91f, -0.43f, 2.33f, 1.02f, 1.12f), new Hull(1.5f, -0.28f, 1.7f, 0.96f, 1.2f), new Hull(0.75f, 0.81f, 2.05f, 0.23f, 1.2f), new Hull(-1.18f, 0.77f, 0.96f, 0.65f, 1.1f) }, new Marker[] { new Marker("At_Dyer", -0.8f, -1.58f, false), new Marker("At_TradeTextile", 0f, -2.2f, true) }),
            ["KD_CL_GoldGuildArch"] = new Module(new Hull[] { new Hull(-1.96f, 0f, 0.47f, 0.49f, 3f), new Hull(1.96f, 0f, 0.47f, 0.49f, 3f) }, new Marker[] { new Marker("At_DistrictEntry", 0f, -1.3f, false) }),
            ["KD_CL_GuildNotice"] = new Module(new Hull[] { new Hull(0f, 0f, 1.69f, 0.32f, 2.1f) }, new Marker[] { new Marker("At_ReadNotice", 0f, -0.9f, true) }),
            ["KD_CL_MarketCargo"] = new Module(new Hull[] { new Hull(-0.05f, -0.05f, 1.7f, 0.91f, 0.83f) }, new Marker[] { new Marker("At_Cargo", 0f, -1.3f, true) }),
            ["KD_CL_MarketHandbarrow"] = new Module(new Hull[] { new Hull(0f, -0.07f, 1.03f, 1.61f, 0.94f), new Hull(0f, -0.88f, 0.91f, 0.52f, 0.94f) }, new Marker[] { new Marker("At_LoadBarrow", 0f, -1.95f, true) }),
            ["KD_CL_NorthGuildArch"] = new Module(new Hull[] { new Hull(-1.96f, 0f, 0.47f, 0.49f, 3f), new Hull(1.96f, 0f, 0.47f, 0.49f, 3f) }, new Marker[] { new Marker("At_DistrictEntry", 0f, -1.3f, false) }),
            ["KD_CL_NorthTimberRick"] = new Module(new Hull[] { new Hull(0f, 0.01f, 4.82f, 2.2f, 2.2f) }, new Marker[] { new Marker("At_TimberDispatch", 0f, -1.91f, true) }),
            ["KD_CL_NorthWheelwright"] = new Module(new Hull[] { new Hull(-2.37f, -1.15f, 0.2f, 0.22f, 2.8f), new Hull(-2.37f, 1.15f, 0.2f, 0.22f, 2.8f), new Hull(2.37f, -1.15f, 0.2f, 0.22f, 2.8f), new Hull(2.37f, 1.15f, 0.2f, 0.22f, 2.8f), new Hull(-0.75f, -0.14f, 2.95f, 1.03f, 1.32f), new Hull(1.37f, 0f, 1.19f, 1.03f, 1.32f), new Hull(-0.5f, 0.94f, 3.31f, 0.44f, 1.3f), new Hull(1.82f, 0.72f, 0.82f, 0.74f, 1.1f) }, new Marker[] { new Marker("At_Repair", 1.23f, -1.8f, true), new Marker("At_Wheelwright", -0.72f, -1.34f, false) }),
            ["KD_CL_StreetSettle"] = new Module(new Hull[] { new Hull(0f, 0.025f, 1.91f, 0.59f, 0.88f) }, new Marker[] { new Marker("At_Sit", 0f, -0.96f, true) }),
            ["KD_CL_WaterCourtWell"] = new Module(new Hull[] { new Hull(0f, 0f, 1.9f, 1.75f, 1.12f) }, new Marker[] { new Marker("At_DrawWater", -1.7f, -0.5f, true) }),
            ["KD_CL_WattleBoundary"] = new Module(new Hull[] { new Hull(0f, 0f, 2.82f, 0.2f, 0.95f) }, new Marker[] {  }),
            ["KD_CL_WornPaving"] = new Module(new Hull[] {  }, new Marker[] {  }),
        };

        static readonly Placement[] North =
        {
            new Placement("north.guild", "KD_CL_NorthWheelwright", 23f, 3.9f, -25f),
            new Placement("north.guild.goods", "KD_CL_MarketCargo", 26.15f, 3.1f, 25f),
            new Placement("north.guild.handbarrow", "KD_CL_MarketHandbarrow", 19f, 3.6f, 18f),
            new Placement("north.guild.notice", "KD_CL_GuildNotice", 16.7f, -0.8f, -44f),
            new Placement("north.guild.arch", "KD_CL_NorthGuildArch", 15.3f, 4.9f, -86f),
            new Placement("north.guild.seat", "KD_CL_StreetSettle", 26.9f, 6.7f, -25f),
            new Placement("north.guild.fence0", "KD_CL_WattleBoundary", 24.1f, 7.2f, -8f),
            new Placement("north.guild.fence1", "KD_CL_WattleBoundary", 21.12f, 7.62f, -8f),
            new Placement("north.guild.setts.0", "KD_CL_WornPaving", 21.8f, 0.2f, 0f),
            new Placement("north.guild.setts.1", "KD_CL_WornPaving", 24.7f, -0.8f, 0f),
            new Placement("north.guild.setts.2", "KD_CL_WornPaving", 19.4f, -1.6f, 0f),
            new Placement("north.well", "KD_CL_WaterCourtWell", -18.5f, 4.4f, 22f),
            new Placement("north.well.seat", "KD_CL_StreetSettle", -21.5f, 7.9f, -12f),
            new Placement("north.well.herbs1", "KD_CL_ApothecaryBed", -16.1f, 8.65f, 8f),
            new Placement("north.well.herbs2", "KD_CL_ApothecaryBed", -22.5f, 4.25f, -54f),
            new Placement("north.well.setts.0", "KD_CL_WornPaving", -17.1f, 1.7f, 0f),
            new Placement("north.well.setts.1", "KD_CL_WornPaving", -20f, 0.4f, 0f),
            new Placement("north.guild.supplyYard", "KD_CL_NorthTimberRick", 30.5f, 10.5f, -37f),
            new Placement("north.guild.rowan", "KD_CL_CourtRowan", 33.4f, 5.6f, 18f),
            new Placement("north.well.rowan", "KD_CL_CourtRowan", -26.4f, 11.2f, 87f),
            new Placement("north.guild.dispatch", "KD_CL_MarketCargo", 29.4f, 7.6f, 20f),
            new Placement("north.west.bench", "KD_CL_StreetSettle", -15f, -38.35f, -44f),
            new Placement("north.west.garden", "KD_CL_ApothecaryBed", -17.9f, -38.1f, -72f),
            new Placement("north.west.fence", "KD_CL_WattleBoundary", -20.1f, -39.4f, -82f),
            new Placement("north.west.tradeStock", "KD_CL_MarketCargo", -19.02f, -9.45f, -70f),
            new Placement("north.east.bench", "KD_CL_StreetSettle", 15f, -38.35f, 44f),
            new Placement("north.east.garden", "KD_CL_ApothecaryBed", 17.9f, -38.1f, 72f),
            new Placement("north.east.fence", "KD_CL_WattleBoundary", 20.1f, -39.4f, 82f),
            new Placement("north.east.tradeStock", "KD_CL_MarketCargo", 19.02f, -9.45f, 70f),
        };

        static readonly Placement[] Gold =
        {
            new Placement("gold.guild", "KD_CL_GoldClothDyer", -23f, 3.9f, 25f),
            new Placement("gold.guild.goods", "KD_CL_MarketCargo", -26.15f, 3.1f, -25f),
            new Placement("gold.guild.handbarrow", "KD_CL_MarketHandbarrow", -19f, 3.6f, -18f),
            new Placement("gold.guild.notice", "KD_CL_GuildNotice", -16.7f, -0.8f, 44f),
            new Placement("gold.guild.arch", "KD_CL_GoldGuildArch", -15.3f, 4.9f, 86f),
            new Placement("gold.guild.seat", "KD_CL_StreetSettle", -26.9f, 6.7f, 25f),
            new Placement("gold.guild.fence0", "KD_CL_WattleBoundary", -24.1f, 7.2f, 8f),
            new Placement("gold.guild.fence1", "KD_CL_WattleBoundary", -21.12f, 7.62f, 8f),
            new Placement("gold.guild.setts.0", "KD_CL_WornPaving", -21.8f, 0.2f, 0f),
            new Placement("gold.guild.setts.1", "KD_CL_WornPaving", -24.7f, -0.8f, 0f),
            new Placement("gold.guild.setts.2", "KD_CL_WornPaving", -19.4f, -1.6f, 0f),
            new Placement("gold.well", "KD_CL_WaterCourtWell", 18.5f, 4.4f, -22f),
            new Placement("gold.well.seat", "KD_CL_StreetSettle", 21.5f, 7.9f, 12f),
            new Placement("gold.well.herbs1", "KD_CL_ApothecaryBed", 16.1f, 8.65f, -8f),
            new Placement("gold.well.herbs2", "KD_CL_ApothecaryBed", 22.5f, 4.25f, 54f),
            new Placement("gold.well.setts.0", "KD_CL_WornPaving", 17.1f, 1.7f, 0f),
            new Placement("gold.well.setts.1", "KD_CL_WornPaving", 20f, 0.4f, 0f),
            new Placement("gold.guild.supplyYard", "KD_CL_GoldBakeCourt", -30.5f, 10.5f, 37f),
            new Placement("gold.guild.rowan", "KD_CL_CourtRowan", -33.4f, 5.6f, -18f),
            new Placement("gold.well.rowan", "KD_CL_CourtRowan", 26.4f, 11.2f, -87f),
            new Placement("gold.guild.dispatch", "KD_CL_MarketCargo", -29.4f, 7.6f, -20f),
            new Placement("gold.west.bench", "KD_CL_StreetSettle", -15f, -38.35f, -44f),
            new Placement("gold.west.garden", "KD_CL_ApothecaryBed", -17.9f, -38.1f, -72f),
            new Placement("gold.west.fence", "KD_CL_WattleBoundary", -20.1f, -39.4f, -82f),
            new Placement("gold.west.tradeStock", "KD_CL_MarketCargo", -19.02f, -9.45f, -70f),
            new Placement("gold.east.bench", "KD_CL_StreetSettle", 15f, -38.35f, 44f),
            new Placement("gold.east.garden", "KD_CL_ApothecaryBed", 17.9f, -38.1f, 72f),
            new Placement("gold.east.fence", "KD_CL_WattleBoundary", 20.1f, -39.4f, 82f),
            new Placement("gold.east.tradeStock", "KD_CL_MarketCargo", 19.02f, -9.45f, 70f),
        };

        static Placement[] For(Town t) => t.Key == "North" ? North : t.Key == "Gold" ? Gold : Array.Empty<Placement>();

        public static bool IsPiece(string model) => model != null && Modules.ContainsKey(model);
        /// <summary>Преграды одной вещи, поставленной где угодно: yaw — куда смотрит её лицо.</summary>
        public static Obb[] Boxes(string model, Vec2 at, float yaw)
        {
            var hulls = Modules[model].Hulls;
            var boxes = new Obb[hulls.Length];
            for (int i = 0; i < boxes.Length; i++)
                boxes[i] = new Obb(at + Vec2.FromYaw(yaw - 90f) * hulls[i].X + Vec2.FromYaw(yaw + 180f) * hulls[i].Y, hulls[i].Width, hulls[i].Depth, yaw);
            return boxes;
        }
        public static float Height(string model, int box) => Modules[model].Hulls[box].Height;

        static Vec2 World(Town t, Placement p, float x, float y)
        {
            float a = p.Heading * Angles.Deg2Rad;
            float u = p.U + x * MathF.Cos(a) - y * MathF.Sin(a);
            float v = p.V + x * MathF.Sin(a) + y * MathF.Cos(a);
            return t.Center + Vec2.FromYaw(t.GateYaw - 90f) * u + Vec2.FromYaw(t.GateYaw + 180f) * v;
        }

        /// <summary>Append to the normal Town.Pieces exactly once, so pure-core placement/solid queries
        /// use this layout too, independent of runtime culling, platform or loading order.</summary>
        public static void Append(Town t)
        {
            foreach (var existing in t.Pieces) if (IsPiece(existing.Model)) return;
            foreach (var p in For(t))
            {
                var m = Modules[p.Asset];
                float yaw = t.GateYaw - p.Heading;
                var boxes = new Obb[m.Hulls.Length];
                for (int i = 0; i < boxes.Length; i++)
                {
                    var b = m.Hulls[i];
                    boxes[i] = new Obb(World(t, p, b.X, b.Y), b.Width, b.Depth, yaw);
                }
                t.Pieces.Add(new TownPiece(p.Asset, World(t, p, 0f, 0f), yaw, boxes, p.Id));
            }
        }

        readonly List<Spot> _spots = new List<Spot>();
        public IReadOnlyList<Spot> Spots => _spots;
        public CityLivingLayout(IEnumerable<Town> towns)
        {
            foreach (var town in towns)
            {
                PublicVenueLayout.AddDesk(town,_spots);
                foreach (var p in For(town))
                    foreach (var m in Modules[p.Asset].Markers)
                        _spots.Add(new Spot(town, p.Id + "/" + m.Action, m.Action, World(town, p, m.X, m.Y), m.Player));
            }
            _spots.Sort((a,b) => StringComparer.Ordinal.Compare(a.Id, b.Id));
        }

        /// <summary>Nearest authored player approach. The caller owns all action validation, text and economy.</summary>
        public bool TryNearestSpot(Vec2 p, float max, out Town town, out string stableId, out string action, out Vec2 approach)
        {
            town = null; stableId = action = null; approach = default;
            if (max < 0f || float.IsNaN(max) || float.IsInfinity(max)) return false;
            float best = max * max;
            foreach (var s in _spots)
            {
                if (!s.Player) continue;
                float d = Vec2.SqrDistance(s.Approach, p);
                if (d > best || (d == best && town != null) || float.IsNaN(d)) continue;
                best = d; town = s.Town; stableId = s.Id; action = s.Action; approach = s.Approach;
            }
            return town != null;
        }
    }
}
