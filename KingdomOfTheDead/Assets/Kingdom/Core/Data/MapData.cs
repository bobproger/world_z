using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Откуда берутся файлы карты: в игре это ассеты проекта, в тестах — папка MapData.</summary>
    public interface IMapFiles
    {
        /// <summary>null, если файла нет (у воды нет чанка).</summary>
        byte[] Bytes(string name);
        string Text(string name);
    }

    /// <summary>Порода дерева: размеры ствола и пня измерены по сечениям LOD0 при масштабе 1.</summary>
    public readonly struct Species
    {
        public readonly string Name;
        /// <summary>Радиус ствола для столкновений, радиус корней для стройки, высота реза, высота дерева.</summary>
        public readonly float Trunk, Root, Cut, Height;
        Species(string name, float trunk, float root, float cut, float height) { Name = name; Trunk = trunk; Root = root; Cut = cut; Height = height; }

        static readonly Species[] All =
        {
            new Species("ElderOak", 0.66f, 1.00f, 0.54f, 14.0f),
            new Species("StreamAlder", 0.33f, 0.50f, 0.38f, 13.2f),
            new Species("HighlandFir", 0.47f, 0.70f, 0.48f, 16.2f),
            new Species("YoungFir", 0.24f, 0.38f, 0.34f, 7.5f),
            new Species("Birch", 0.25f, 0.45f, 0.48f, 13.0f),
            new Species("MountainPine", 0.38f, 0.65f, 0.48f, 18.0f)
        };

        public static Species Get(string name)
        {
            foreach (var s in All) if (s.Name == name) return s;
            throw new ArgumentException("Неизвестная порода: " + name);
        }
    }

    /// <summary>Чанк 256 м, разложенный по назначению.</summary>
    public sealed class MapChunk
    {
        public readonly int East, North;
        public readonly VhmpRecord[] Trees, Rocks, Plants;
        public readonly List<ShrubPlacement> Shrubs;
        public MapChunk(int east, int north, VhmpRecord[] trees, VhmpRecord[] rocks, VhmpRecord[] plants, List<ShrubPlacement> shrubs)
        { East = east; North = north; Trees = trees; Rocks = rocks; Plants = plants; Shrubs = shrubs; }
    }

    /// <summary>Как ведёт себя реквизит при взаимодействии.</summary>
    public enum PropKind { Decor, Container, Pickup, Water, Lamp, Inspect, Blueprint }

    /// <summary>
    /// Карта Вейрхольм: чанки читаются по мере приближения, деревня и точки — сразу. Источник препятствий для стройки.
    /// VHMP и CSV — два представления одних ID, поэтому читается только VHMP.
    /// </summary>
    public partial class MapData : IPlacementWorld
    {
        public const int ChunksEast = 20, ChunksNorth = 8;
        /// <summary>Охраняемая зона Старого Брода из планировочной карты комплекта.</summary>
        public const float VillageRadius = 80f;

        public readonly PlanningGrid Grid;
        public readonly string[] AssetNames;
        public readonly List<SettlementBuilding> Village;
        public readonly List<PropPlacement> Props, Furniture, Stains;
        public readonly List<MapPoint> Camps, WaterAccess, ExplorationSites;
        /// <summary>Дороги между землями: по ним ходят купцы и телеги.</summary>
        public readonly Dictionary<string, Vec2[]> Roads = new Dictionary<string, Vec2[]>();
        /// <summary>Середины двух соседних королевств.</summary>
        public readonly List<MapPoint> Kingdoms = new List<MapPoint>();
        readonly List<SettlementBuilding> _explorationBuildings = new List<SettlementBuilding>();
        public readonly MapPoint Start;
        public readonly Vec2 StartLook, VillageCenter;
        /// <summary>Состояние вырубки: срубленное дерево оставляет пень, убранное место свободно. Подключает партия.</summary>
        public HarvestLedger Harvest { get => _harvest; set { _harvest = value; if (value != null) value.Where = TreePlace; } }
        HarvestLedger _harvest;
        public Func<string, bool> IsPropTaken;

        readonly IMapFiles _files;
        string _networkFingerprint;
        public string NetworkFingerprint => _networkFingerprint ??= Fingerprint();

        string Fingerprint()
        {
            using var hash = System.Security.Cryptography.SHA256.Create();
            void Add(string name, byte[] data)
            {
                byte[] label = System.Text.Encoding.UTF8.GetBytes(name + "\n" + (data?.Length ?? -1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n");
                hash.TransformBlock(label, 0, label.Length, label, 0);
                if (data != null && data.Length > 0) hash.TransformBlock(data, 0, data.Length, data, 0);
            }
            foreach (var name in new[] { "Height_2m_Centimetres_I16_LE.bytes", "Navigation_2m_Flags_U8.bytes" }) Add(name, _files.Bytes(name));
            void Text(string name)
            {
                string data = _files.Text(name);
                Add(name, data == null ? null : System.Text.Encoding.UTF8.GetBytes(data));
            }
            foreach (var name in new[] { "Asset_Catalog.json", "Settlement_Buildings.csv", "Settlement_Props.csv", "Interior_Placements.csv", "Horror_Stains.csv",
                "Exploration_Buildings.csv", "Exploration_Props.csv", "Exploration_Stains.csv", "Exploration_Points.csv", "Camp_Candidates.csv", "Water_Access.csv", "Player_Start.csv", "Planning8m/stream.csv", "Roads.csv", "Fords.csv", "Kingdoms.csv", "Bridges.csv", "Cliffs.csv" }) Text(name);
            // Include the optional static story layer in the compatibility hash only when present.
            // It is not a loot/marker/blueprint table, and older map readers remain safe.
            string trailProps = _files.Text("TrailSites_Props.csv");
            if (trailProps != null) Add("TrailSites_Props.csv", System.Text.Encoding.UTF8.GetBytes(trailProps));
            string oldFordProps = _files.Text("OldFord_Props.csv");
            if (oldFordProps != null) Add("OldFord_Props.csv", System.Text.Encoding.UTF8.GetBytes(oldFordProps));
            for (int n = 0; n < ChunksNorth; n++) for (int e = 0; e < ChunksEast; e++)
            {
                string name=VhmpChunk.Name(e,n);
                Add("Chunks/"+name+".bytes",_files.Bytes("Chunks/"+name+".bytes"));
                Text("ShrubChunks/"+name+".csv");
            }
            hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant();
        }
        readonly bool[] _treeAsset, _rockAsset;
        readonly Dictionary<int, MapChunk> _chunks = new Dictionary<int, MapChunk>();
        readonly Dictionary<int, List<PropPlacement>> _solidProps = new Dictionary<int, List<PropPlacement>>();
        readonly struct StreamSample { public readonly Vec2 Position; public readonly float Surface, HalfWidth; public StreamSample(Vec2 p, float surface, float half) { Position = p; Surface = surface; HalfWidth = half; } }
        readonly Dictionary<int, List<StreamSample>> _stream = new Dictionary<int, List<StreamSample>>();

        public MapData(IMapFiles files)
        {
            _files = files;
            Grid = new PlanningGrid(Need(files.Bytes("Height_2m_Centimetres_I16_LE.bytes"), "высоты"), Need(files.Bytes("Navigation_2m_Flags_U8.bytes"), "признаки"));

            var names = new List<string>();
            var tree = new List<bool>();
            var rock = new List<bool>();
            foreach (var a in new JsonNode(Json.Parse(Need(files.Text("Asset_Catalog.json"), "каталог"))).Items)
            {
                names.Add(a["name"].Str);
                tree.Add(a["kind"].Str == "tree");
                rock.Add(a["category"].Exists && a["category"].Str == "Rock");
            }
            AssetNames = names.ToArray();
            _treeAsset = tree.ToArray();
            _rockAsset = rock.ToArray();

            Village = SettlementBuilding.Parse(Need(files.Text("Settlement_Buildings.csv"), "дома"));
            Props = PropPlacement.Parse(Need(files.Text("Settlement_Props.csv"), "реквизит"));
            Furniture = PropPlacement.Parse(Need(files.Text("Interior_Placements.csv"), "мебель"));
            Stains = PropPlacement.Parse(Need(files.Text("Horror_Stains.csv"), "следы"));
            Camps = MapPoint.Parse(Need(files.Text("Camp_Candidates.csv"), "лагеря"));
            WaterAccess = MapPoint.Parse(Need(files.Text("Water_Access.csv"), "вода"));
            string startCsv = Need(files.Text("Player_Start.csv"), "старт");
            Start = MapPoint.Parse(startCsv)[0];
            var look = new Csv(startCsv);
            StartLook = new Vec2(look.Float(0, "look_toward_east_m"), look.Float(0, "look_toward_north_m"));

            LoadStream(new Csv(Need(files.Text("Planning8m/stream.csv"), "ручей")));
            LoadLandmarks(files.Text("Bridges.csv"), files.Text("Cliffs.csv"));

            var sum = new Vec2(0, 0);
            foreach (var v in Village) sum += v.Position;
            VillageCenter = sum * (1f / Village.Count);
            // Старый Брод остаётся на прежнем месте; новые места не меняют его центр или старт.
            string houses = files.Text("Exploration_Buildings.csv");
            if (houses != null) { _explorationBuildings.AddRange(SettlementBuilding.Parse(houses)); Village.AddRange(_explorationBuildings); }
            string props = files.Text("Exploration_Props.csv");
            if (props != null) Props.AddRange(PropPlacement.Parse(props));
            string trailProps = files.Text("TrailSites_Props.csv");
            if (trailProps != null) Props.AddRange(PropPlacement.Parse(trailProps));
            string oldFordProps = files.Text("OldFord_Props.csv");
            if (oldFordProps != null) Props.AddRange(PropPlacement.Parse(oldFordProps));
            string stains = files.Text("Exploration_Stains.csv");
            if (stains != null) Stains.AddRange(PropPlacement.Parse(stains));
            string points = files.Text("Exploration_Points.csv");
            LoadRoads(files.Text("Roads.csv"), files.Text("Kingdoms.csv"));
            ExplorationSites = points == null ? new List<MapPoint>() : MapPoint.Parse(points);

            foreach (var p in Props)
                if (SolidRadius(p.Model) > 0f)
                {
                    int key = PropCell(p.Position);
                    if (!_solidProps.TryGetValue(key, out var list)) _solidProps[key] = list = new List<PropPlacement>();
                    list.Add(p);
                }
        }

        void LoadRoads(string roads, string kingdoms)
        {
            if (roads != null)
            {
                var csv = new Csv(roads);
                var line = new List<Vec2>();
                for (int i = 0; i < csv.Rows.Count; i++)
                {
                    line.Add(new Vec2(csv.Float(i, "east"), csv.Float(i, "north")));
                    if (i + 1 < csv.Rows.Count && csv.Str(i + 1, "road") == csv.Str(i, "road")) continue;
                    Roads[csv.Str(i, "road")] = line.ToArray();
                    line.Clear();
                }
            }
            Lanes = new RoadMap(Roads.Values);
            if (kingdoms == null) return;
            var k = new Csv(kingdoms);
            for (int i = 0; i < k.Rows.Count; i++)
                Kingdoms.Add(new MapPoint(k.Str(i, "id"), k.Str(i, "id"), new Vec2(k.Float(i, "east"), k.Float(i, "north")), k.Float(i, "elevation")));
            // Раскладка города считается по середине и воротам: север впускает с юга, Златополье — с запада и востока.
            foreach (var p in Kingdoms)
            {
                bool gold = p.Id.IndexOf("Gold", StringComparison.OrdinalIgnoreCase) >= 0;
                var gate = p.Position + (gold ? new Vec2(-Town.Apothem, 0f) : new Vec2(0f, -Town.Apothem));
                Towns.Add(new Town(gold ? "Gold" : "North", p.Position, p.Elevation, gate, gold));
            }
        }

        /// <summary>Города соседних королевств.</summary>
        public readonly List<Town> Towns = new List<Town>();
        /// <summary>Дороги острова одной сетью.</summary>
        public RoadMap Lanes { get; private set; } = new RoadMap(Array.Empty<Vec2[]>());
        /// <summary>Чей город стоит на этом месте. null — ничей.</summary>
        public Town TownAt(Vec2 p, float margin = 0f) { foreach (var t in Towns) if (t.Contains(p, margin)) return t; return null; }

        void LoadStream(Csv csv)
        {
            for (int i = 0; i < csv.Rows.Count; i++)
            {
                var s = new StreamSample(new Vec2(csv.Float(i, "east"), csv.Float(i, "north")), csv.Float(i, "water_elev_m"), csv.Float(i, "half_width_m"));
                // Русло кладётся во все ячейки, до которых достаёт его ширина.
                float reach = MathF.Max(14f, s.HalfWidth + 4f);
                int c0 = PropCell(s.Position - new Vec2(reach, reach)), c1 = PropCell(s.Position + new Vec2(reach, reach));
                for (int z = c0 >> 16; z <= c1 >> 16; z++)
                    for (int x = c0 & 0xFFFF; x <= (c1 & 0xFFFF); x++)
                    {
                        if (!_stream.TryGetValue(z << 16 | x, out var list)) _stream[z << 16 | x] = list = new List<StreamSample>();
                        list.Add(s);
                    }
            }
        }

        static T Need<T>(T value, string what) where T : class => value ?? throw new FormatException("Нет данных карты: " + what);

        // ---------------------------------------------------------------- чанки

        /// <summary>Чанк по индексу сетки; null за краем и в открытом море.</summary>
        public MapChunk Chunk(int east, int north)
        {
            if (east < 0 || north < 0 || east >= ChunksEast || north >= ChunksNorth) return null;
            int key = north * ChunksEast + east;
            if (!_chunks.TryGetValue(key, out var chunk)) _chunks[key] = chunk = Load(east, north);
            return chunk;
        }

        public bool IsLoaded(int east, int north) => _chunks.ContainsKey(north * ChunksEast + east);
        public int LoadedCount => _chunks.Count;
        public void Unload(int east, int north) => _chunks.Remove(north * ChunksEast + east);

        MapChunk Load(int east, int north)
        {
            string name = VhmpChunk.Name(east, north);
            var data = _files.Bytes("Chunks/" + name + ".bytes");
            string shrubs = _files.Text("ShrubChunks/" + name + ".csv");
            if (data == null && shrubs == null) return null;
            var trees = new List<VhmpRecord>();
            var rocks = new List<VhmpRecord>();
            var plants = new List<VhmpRecord>();
            if (data != null)
                foreach (var r in VhmpChunk.Parse(data))
                    (_treeAsset[r.Asset] ? trees : _rockAsset[r.Asset] ? rocks : plants).Add(r);
            return new MapChunk(east, north, trees.ToArray(), rocks.ToArray(), plants.ToArray(), shrubs != null ? ShrubPlacement.Parse(shrubs) : new List<ShrubPlacement>());
        }

        /// <summary>Обходит деревья и камни вокруг точки, включая соседние чанки.</summary>
        public void Nearby(Vec2 center, float radius, List<VhmpRecord> trees, List<VhmpRecord> rocks)
        {
            float sqr = radius * radius;
            for (int n = VhmpChunk.IndexNorth(center.Z - radius); n <= VhmpChunk.IndexNorth(center.Z + radius); n++)
                for (int e = VhmpChunk.IndexEast(center.X - radius); e <= VhmpChunk.IndexEast(center.X + radius); e++)
                {
                    var chunk = Chunk(e, n);
                    if (chunk == null) continue;
                    if (trees != null) foreach (var t in chunk.Trees) if (Vec2.SqrDistance(t.Position, center) <= sqr) trees.Add(Harvest != null && Harvest.AnySmall ? t.Sized(Harvest.SizeOf(t.Id)) : t);
                    if (rocks != null) foreach (var r in chunk.Rocks) if (Vec2.SqrDistance(r.Position, center) <= sqr) rocks.Add(r);
                }
        }

        /// <summary>Где на карте дерево с этим номером. null — его кусок карты сейчас не загружен.</summary>
        public Vec2? TreePlace(EntityId id)
        {
            foreach (var chunk in _chunks.Values)
                if (chunk != null) foreach (var t in chunk.Trees) if (t.Id.Key == id.Key) return t.Position;
            return null;
        }

        public string NameOf(in VhmpRecord r) => AssetNames[r.Asset];
        public Species SpeciesOf(in VhmpRecord tree) => Species.Get(AssetNames[tree.Asset]);

        // ---------------------------------------------------------------- препятствия для стройки

        public virtual float Elevation(Vec2 p) => Over(p, Grid.Elevation(p));
        public bool IsWater(Vec2 p) => Grid.NearWater(p) || Elevation(p) < 0.35f;
        /// <summary>Глубже этого не заходят зомби, жители и конь без седока: они переходят ручей вброд. Здесь же не строят.</summary>
        public const float WadeDepth = 0.85f;
        /// <summary>Глубже этого вода держит героя на плаву по грудь, коня — по спину. Дальше SwimDepth уже открытое море.</summary>
        public const float FloatDepth = 1.2f, SwimDepth = 2.4f;

        /// <summary>Глубина воды, м: море на нуле, у ручья своя поверхность по stream.csv. 0 — суша.</summary>
        public float WaterDepth(Vec2 p) => DepthAt(p, Elevation(p));

        /// <summary>То же для известной высоты. Не обращается к движку, поэтому годится для расчётов в фоне.</summary>
        public float DepthAt(Vec2 p, float ground)
        {
            float depth = -ground;
            if (_stream.TryGetValue(PropCell(p), out var samples))
            {
                float best = float.MaxValue, surface = 0f;
                foreach (var s in samples)
                {
                    float d = Vec2.SqrDistance(s.Position, p);
                    if (d < best && d < (s.HalfWidth + 3f) * (s.HalfWidth + 3f)) { best = d; surface = s.Surface; }
                }
                if (best < float.MaxValue) depth = MathF.Max(depth, surface - ground);
            }
            return MathF.Max(0f, depth);
        }

        /// <summary>У ручья: здесь можно набрать питьевой воды. Море не подходит.</summary>
        public bool IsFreshWater(Vec2 p)
        {
            if (!_stream.TryGetValue(PropCell(p), out var samples)) return false;
            foreach (var s in samples) if (Vec2.SqrDistance(s.Position, p) < (s.HalfWidth + 1f) * (s.HalfWidth + 1f)) return true;
            return false;
        }

        public bool InVillage(Vec2 p)
        {
            if (Vec2.SqrDistance(p, VillageCenter) < VillageRadius * VillageRadius) return true;
            foreach (var house in _explorationBuildings)
                if (house.Footprint.Grow(0.8f).Contains(p)) return true;
            return TownAt(p, 8f) != null;
        }

        /// <summary>Насколько близко дом карты: 0 — под стеной, дальше метры, но не больше предела.</summary>
        public float HouseGap(Vec2 p, float limit)
        {
            foreach (var house in Village)
                if (Vec2.SqrDistance(house.Footprint.Center, p) < 625f) limit = Math.Min(limit, house.Footprint.Distance(p));
            return limit;
        }

        public bool OverlapsExploration(in Obb footprint)
        {
            foreach (var house in _explorationBuildings)
                if (footprint.Overlaps(house.Footprint.Grow(0.8f))) return true;
            return false;
        }

        // Свои у каждого потока: проверки ведут несколько партий на одной карте сразу.
        [ThreadStatic] static List<VhmpRecord> _trees, _rocks;

        public void Obstacles(Vec2 center, float radius, List<Obstacle> result)
        {
            _trees ??= new List<VhmpRecord>();
            _rocks ??= new List<VhmpRecord>();
            _trees.Clear();
            _rocks.Clear();
            // Запас на самый крупный валун и дуб: их центр может лежать вне пятна.
            Nearby(center, radius + 3f, _trees, _rocks);
            foreach (var t in _trees)
                if (Harvest == null || Harvest.StateOf(t.Id) != HarvestState.Removed)
                    result.Add(new Obstacle(t.Position, SpeciesOf(t).Root * t.Scale, PlacementError.Tree));
            foreach (var r in _rocks)
                if (Harvest == null || Harvest.StateOf(r.Id) != HarvestState.Removed)
                    result.Add(new Obstacle(r.Position, RockRadius(NameOf(r)) * r.Scale, PlacementError.Rock));
            foreach (var c in Cliffs) if (Vec2.SqrDistance(c.Position, center) < (radius + 8f) * (radius + 8f)) result.Add(new Obstacle(c.Position, c.Radius, PlacementError.Rock));
            int c0 = PropCell(new Vec2(center.X - radius, center.Z - radius)), c1 = PropCell(new Vec2(center.X + radius, center.Z + radius));
            for (int z = c0 >> 16; z <= c1 >> 16; z++)
                for (int x = c0 & 0xFFFF; x <= (c1 & 0xFFFF); x++)
                    if (_solidProps.TryGetValue(z << 16 | x, out var list))
                        foreach (var p in list)
                            if (IsPropTaken == null || !IsPropTaken(p.Id))
                                result.Add(new Obstacle(p.Position, SolidRadius(p.Model) * p.Scale, PlacementError.Prop));
        }

        static int PropCell(Vec2 p) => (int)((p.Z + 960f) / 32f) << 16 | (int)((p.X + 1280f) / 32f);

        /// <summary>Горизонтальный радиус валуна при масштабе 1 (по габаритам моделей).</summary>
        public static float RockRadius(string model)
        {
            switch (model)
            {
                case "Rock_01": return 0.66f;
                case "Rock_02": return 0.60f;
                case "Rock_03": return 0.38f;
                case "Rock_04": return 0.58f;
                case "Rock_05": return 0.65f;
                default: return 0.44f;
            }
        }

        /// <summary>Радиус плотных предметов; 0 — мелочь без столкновений (цветы, грибы, мох, щепа).</summary>
        public static float SolidRadius(string model)
        {
            switch (model)
            {
                case "KD_TR_TornDryingNet": return 1.6f;
                case "KD_TR_SpentBeacon": return 1.08f;
                case "KD_TR_BrokenBier": return 1.37f;
                case "KD_OF_SilentBell": return 1.10f;
                case "KD_OF_TornLinen": return 1.48f;
                case "KD_OF_LeftCradle": return 1.10f;
                case "KD_ShrineRuin": return 1.84f;
                case "KD_BurnedWall": return 1.76f;
                case "KD_GraveCross": case "KD_GraveSlab": return 0.55f;
                case "KD_WaySign": return 0.45f;
                case "KD_CampAshes": return 0.58f;
                case "KD_RaidCart": return 1.45f;
                case "KD_RaidBarricade": return 1.15f;
                case "KD_RaidDoor": return 0f; // лежит на земле, не невидимая стена
                case "KD_RaidSupplies": return 0.55f;
                case "Fallen_Log_01": case "Cart_Broken_01": return 1.0f;
                case "Fence_01": case "Gate_Broken_01": return 0.9f;
                case "Well_01": return 0.85f;
                case "Root_Snag_01": case "Trough_01": case "Bench_01": return 0.6f;
                case "Stump_01": case "Chest_01": case "Crate_01": case "Crate_Open_01": case "Stone_Rubble_01": return 0.5f;
                case "Barrel_01": case "Barrel_Fallen_01": case "Sacks_01": case "Firewood_01": case "Hearth_01": case "Wheel_01": return 0.4f;
                case "Sack_01": case "Waymarker_01": return 0.25f;
                default: return 0f;
            }
        }

        public static bool IsStoryRuin(string model) => model == "KD_ShrineRuin" || model == "KD_BurnedWall" || model == "KD_GraveCross" ||
            model == "KD_GraveSlab" || model == "KD_WaySign" || model == "KD_CampAshes" ||
            model == "KD_TR_TornDryingNet" || model == "KD_TR_SpentBeacon" || model == "KD_TR_BrokenBier" ||
            model == "KD_OF_SilentBell" || model == "KD_OF_TornLinen" || model == "KD_OF_LeftCradle";

        /// <summary>Крупная мебель, о которую упираются. Коврики, посуда и книги не мешают.</summary>
        public static bool IsSolidFurniture(string model)
        {
            switch (model)
            {
                case "Bed_Quilted": case "Bench_Joiner": case "Bench_Pegged": case "Coffer_Linen": case "Cot_Rush": case "Cupboard_Hutch": case "Shelf_Standing": case "Stand_Wash": case "Table_Trestle": return true;
                default: return false;
            }
        }

        /// <summary>Сундуки и ящики открываются и остаются; мелкую добычу герой забирает вместе с предметом.</summary>
        public static PropKind KindOf(PropPlacement p)
        {
            if (ResearchDef.ForProp(p.Id)!=null)return PropKind.Blueprint;
            if (p.Model == "Lantern_01" && !p.HasLoot) return PropKind.Lamp;
            if (p.Model == "Well_01" || p.Model == "Trough_01") return PropKind.Water;
            if (!p.HasLoot) return IsStoryRuin(p.Model) ? PropKind.Inspect : PropKind.Decor;
            switch (p.Model)
            {
                case "KD_RaidCart": case "Chest_01": case "Crate_01": case "Crate_Open_01": case "Coffer_Linen": case "Barrel_01": case "Barrel_Fallen_01": case "Cart_Broken_01": return PropKind.Container;
                default: return PropKind.Pickup;
            }
        }

        public static string StoryClue(string model)
        {
            switch(model)
            {
                case "KD_TR_TornDryingNet": return "Сеть порвана изнутри. Один поплавок сорвался вниз.";
                case "KD_TR_SpentBeacon": return "Золу залило дождём. Последний дозор так и не увидел ответного огня.";
                case "KD_TR_BrokenBier": return "Носилки пусты. Погребальный покров разорван там, где его придерживали ремни.";
                case "KD_OF_SilentBell": return "Опустился перекошенный колокол; оборванный конец верёвки внизу. Когда к воротам ворвались, набат замолк.";
                case "KD_OF_TornLinen": return "Сырой лён сорван со шнура; домашние вещи остались прямо во дворе.";
                case "KD_OF_LeftCradle": return "Деревянная игрушка под колыбелью, а рядом маленький башмак. Похоже, семью успели увести.";
                case "KD_ShrineRuin": return "Алтарь разрушен. Кто-то оставил здесь последние подношения.";
                case "KD_BurnedWall": return "Чёрные балки и обломки. Похоже, жители не успели потушить пожар.";
                case "KD_GraveCross": case "KD_GraveSlab": return "Старая могила. Имена стёрты дождём и временем.";
                case "KD_WaySign": return "Дорожный указатель. Ищи открытые места на карте острова.";
                case "KD_CampAshes": return "Костёр погас. Кто-то покинул стоянку в спешке.";
                default: return "";
            }
        }

        public static string TitleOf(string model)
        {
            switch (model)
            {
                case "KD_BlueprintScroll": return "Чертёж";
                case "KD_BlueprintLedger": return "Записки";
                case "KD_BlueprintTablet": return "Каменная табличка";
                case "Chest_01": return "Сундук";
                case "Coffer_Linen": return "Ларь";
                case "Crate_01": case "Crate_Open_01": return "Ящик";
                case "Barrel_01": case "Barrel_Fallen_01": return "Бочка";
                case "KD_RaidCart": case "Cart_Broken_01": return "Разбитая телега";
                case "KD_RaidSupplies": return "Брошенные припасы";
                case "KD_RaidBarricade": return "Разрушенная баррикада";
                case "KD_RaidDoor": return "Выбитая дверь";
                case "KD_RaidRemains": return "Останки";
                case "KD_TR_TornDryingNet": return "Рваная рыбацкая сеть";
                case "KD_TR_SpentBeacon": return "Остывший сигнальный огонь";
                case "KD_TR_BrokenBier": return "Брошенные погребальные носилки";
                case "KD_OF_SilentBell": return "Сорванный набат";
                case "KD_OF_TornLinen": return "Оборванная бельевая верёвка";
                case "KD_OF_LeftCradle": return "Оставленная колыбель";
                case "KD_ShrineRuin": return "Разрушенное святилище";
                case "KD_BurnedWall": return "Сгоревшая стена";
                case "KD_GraveCross": case "KD_GraveSlab": return "Старая могила";
                case "KD_WaySign": return "Дорожный указатель";
                case "KD_CampAshes": return "Погасший костёр";
                case "Fallen_Log_01": return "Поваленное бревно";
                case "Stump_01": return "Старый пень";
                case "Sack_01": case "Sacks_01": return "Мешок";
                case "Jug_01": return "Кувшин";
                case "Bottles_01": return "Бутылки";
                case "Provisions_01": return "Припасы";
                case "Firewood_01": return "Дрова";
                case "Stone_Rubble_01": return "Обломки камня";
                case "Wheel_01": return "Колесо";
                case "Bucket_01": return "Ведро";
                case "Lantern_01": return "Фонарь";
                case "Well_01": return "Колодец";
                case "Trough_01": return "Корыто";
                default: return "Находка";
            }
        }
    }
}
