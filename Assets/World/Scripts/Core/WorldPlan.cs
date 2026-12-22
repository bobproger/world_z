using System;
using System.Collections.Generic;

namespace LastBase.World.Core
{
    public enum DistrictKind { City, Village, Farm, Industrial, Military, Airfield }
    public enum RoadClass { Main, Street, Dirt, Footpath }

    public sealed class District
    {
        public string Id, Name;
        public DistrictKind Kind;
        public V2 Center;
        public double SizeX, SizeZ, PadHeight, Falloff;

        /// <summary>Distance outside the district rectangle, 0 when inside.</summary>
        public double Outside(double x, double z)
        {
            double dx = Math.Max(0, Math.Abs(x - Center.X) - SizeX / 2);
            double dz = Math.Max(0, Math.Abs(z - Center.Z) - SizeZ / 2);
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }

    public sealed class Road
    {
        public string Id;
        public RoadClass Class;
        public double Width;
        public V2[] Control;
        /// <summary>Resampled centre line, filled together with the heights by HeightField.</summary>
        public List<V2> Points;
        public double[] Heights;
        public bool[] OnBridge;
    }

    public sealed class BuildSite
    {
        public string Id, Terrain;
        public V2 Center;
        public double Size;
    }

    /// <summary>
    /// The master plan: everything placed by hand. The generator only derives data from it,
    /// so district positions can be edited here without touching generation code.
    /// </summary>
    public static class WorldPlan
    {
        public const int Seed = 6102026;
        public const double Size = 4000, Half = Size / 2;
        public const int SectorsPerSide = 8;
        public const double SectorSize = Size / SectorsPerSide;

        public const double LakeLevel = 26, LakeRadiusX = 175, LakeRadiusZ = 125;
        public static readonly V2 LakeCenter = new V2(-1550, 1500);

        /// <summary>The river falls gently from north to south.</summary>
        public static double RiverLevel(double z) => 19 + 3 * Math.Max(-1, Math.Min(1, z / Half));
        public static double RiverHalfWidth(double z) => 15 + 3 * Math.Sin(z / 230.0);

        public static readonly V2[] RiverControl =
        {
            P(-1050, 2400), P(-950, 2000), P(-1030, 1650), P(-880, 1300), P(-960, 1000), P(-850, 760), P(-760, 450),
            P(-860, 150), P(-760, -60), P(-840, -350), P(-700, -700), P(-600, -1050), P(-480, -1330), P(-520, -1650),
            P(-420, -2000), P(-460, -2400)
        };

        /// <summary>Where roads cross the map border.</summary>
        public static readonly V2[] Exits = { P(100, 2000), P(2000, 960), P(600, -2000) };

        public static readonly District[] Districts =
        {
            D("city", "Центральный город", DistrictKind.City, 0, 350, 1000, 850, 34, 130),
            D("village_nw", "Деревня Приречная (линейная)", DistrictKind.Village, -1300, 900, 300, 500, 36, 90),
            D("village_ne", "Деревня Круглое (вокруг площади)", DistrictKind.Village, 1300, 950, 420, 400, 44, 90),
            D("village_sw", "Хутора Дальние (разбросанная)", DistrictKind.Village, -1200, -1000, 450, 400, 38, 90),
            D("farms_sw", "Фермы и поля", DistrictKind.Farm, -1650, -350, 500, 600, 36, 90),
            D("industrial", "Промзона", DistrictKind.Industrial, 950, -350, 500, 400, 38, 90),
            D("military", "Военная база", DistrictKind.Military, -950, -1550, 500, 400, 36, 80),
            D("airfield", "Аэродром", DistrictKind.Airfield, 1450, -1200, 400, 1000, 40, 100),
        };

        public static readonly BuildSite[] BuildSites =
        {
            S("build_01", "лесная поляна", 300, 1500), S("build_02", "берег озера", -1700, 1230),
            S("build_03", "западный луг", -1600, 300), S("build_04", "берег реки", -840, -1080),
            S("build_05", "южный лес", 420, -900), S("build_06", "восточные холмы", 1780, 120),
            S("build_07", "северное нагорье", 850, 1550), S("build_08", "равнина у трассы", 700, -1350),
            S("build_09", "долина", -300, -650), S("build_10", "каменистое плато", 1700, 1500),
        };

        public static List<Road> CreateRoads()
        {
            var roads = new List<Road>
            {
                R("city_main_ew", RoadClass.Main, 14, P(-500, 350), P(500, 350)),
                R("city_main_ns", RoadClass.Main, 14, P(0, -75), P(0, 775)),
                // Ring route through every district.
                R("ring_city_village_ne", RoadClass.Main, 9, P(500, 350), P(760, 480), P(1000, 760), P(1090, 950), P(1300, 950)),
                R("ring_village_ne_industrial", RoadClass.Main, 9, P(1300, 950), P(1300, 750), P(1420, 450), P(1450, 100), P(1340, -200), P(1200, -350)),
                R("industrial_main", RoadClass.Main, 9, P(1200, -350), P(700, -350)),
                R("ring_industrial_airfield", RoadClass.Main, 9, P(1200, -350), P(1220, -600), P(1160, -900), P(1250, -1200)),
                R("ring_airfield_south", RoadClass.Main, 9, P(1250, -1200), P(1050, -1450), P(600, -1600), P(100, -1480), P(-250, -1390), P(-480, -1330), P(-700, -1285), P(-950, -1270), P(-1200, -1200)),
                R("military_gate", RoadClass.Main, 8, P(-950, -1270), P(-950, -1700)),
                R("village_sw_main", RoadClass.Main, 8, P(-1200, -1200), P(-1200, -800)),
                R("ring_west", RoadClass.Main, 9, P(-1200, -800), P(-1290, -600), P(-1330, -300), P(-1280, 0), P(-1200, 330), P(-1300, 650)),
                R("village_nw_main", RoadClass.Main, 8, P(-1300, 650), P(-1300, 900), P(-1300, 1150)),
                R("ring_village_nw_city", RoadClass.Main, 9, P(-1300, 900), P(-1150, 900), P(-1000, 850), P(-850, 760), P(-690, 630), P(-610, 430), P(-500, 350)),
                R("city_industrial", RoadClass.Main, 9, P(0, -75), P(150, -250), P(450, -380), P(700, -350)),
                // Roads that leave the map towards the horizon.
                R("exit_north", RoadClass.Main, 9, P(0, 775), P(60, 1100), P(-40, 1500), P(100, 2000), P(150, 2400)),
                R("exit_east", RoadClass.Main, 9, P(1300, 950), P(1510, 950), P(1700, 1000), P(2000, 960), P(2400, 1000)),
                R("exit_south", RoadClass.Main, 9, P(600, -1600), P(650, -1800), P(600, -2000), P(620, -2400)),
                // Alternative dirt routes.
                R("dirt_north_forest", RoadClass.Dirt, 5, P(60, 1100), P(500, 1250), P(850, 1130), P(1090, 950)),
                R("dirt_centre_south", RoadClass.Dirt, 5, P(150, -250), P(80, -700), P(200, -1100), P(100, -1480)),
                R("dirt_farm_loop", RoadClass.Dirt, 5, P(-1330, -300), P(-1550, -300), P(-1790, -430), P(-1650, -700), P(-1420, -900), P(-1200, -1000)),
                R("dirt_lake", RoadClass.Dirt, 5, P(-1300, 1150), P(-1340, 1280), P(-1400, 1345)),
                R("dirt_east_hills", RoadClass.Dirt, 5, P(1450, 100), P(1620, 200), P(1760, 420), P(1720, 720), P(1700, 1000)),
                R("footpath_river", RoadClass.Footpath, 2.5, P(-500, 10), P(-640, -30), P(-760, -60), P(-900, -80), P(-1100, -50), P(-1280, 0)),
            };
            foreach (int x in new[] { -340, -170, 170, 340, 490 })
                roads.Add(R("city_st_x" + x, RoadClass.Street, 7, P(x, -65), P(x, 765)));
            foreach (int z in new[] { 10, 180, 520, 690 })
                roads.Add(R("city_st_z" + z, RoadClass.Street, 7, P(-500, z), P(500, z)));
            return roads;
        }

        private static V2 P(double x, double z) => new V2(x, z);
        private static Road R(string id, RoadClass c, double width, params V2[] pts) => new Road { Id = id, Class = c, Width = width, Control = pts };
        private static BuildSite S(string id, string terrain, double x, double z) => new BuildSite { Id = id, Terrain = terrain, Center = P(x, z), Size = 60 };
        private static District D(string id, string name, DistrictKind k, double x, double z, double sx, double sz, double h, double falloff) =>
            new District { Id = id, Name = name, Kind = k, Center = P(x, z), SizeX = sx, SizeZ = sz, PadHeight = h, Falloff = falloff };
    }
}
