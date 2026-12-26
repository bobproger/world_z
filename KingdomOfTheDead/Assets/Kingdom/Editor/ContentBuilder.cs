using System;
using System.Collections.Generic;
using System.IO;
using Kotd.Core;
using Kotd.Game;
using UnityEditor;
using UnityEngine;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Собирает GameContent: карту, модели, персонажей, материалы и интерфейс. Модели комплекта не меняются,
    /// их копии в игровых осях лежат в папке Generated.
    /// </summary>
    sealed class ContentBuilder
    {
        readonly Report _report;
        readonly MeshBaker _baker;
        readonly MaterialKit _materials;
        readonly Dictionary<string, List<MeshBaker.Node>> _files = new Dictionary<string, List<MeshBaker.Node>>();
        readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>();

        public ContentBuilder(Report report, MeshBaker baker, MaterialKit materials) { _report = report; _baker = baker; _materials = materials; }

        // Calibrate from the actual project's Coordinate_Check, not by fitting a screenshot.
        // Four noncoplanar markers, already present in BOTH existing LODs; XYZ values are metres in game coordinates.
        Quaternion ValidateHallFrame(GameObject prefab, string side, Quaternion correction, string asset)
        {
            bool north=side=="North";
            string[] names=north ? new[] {"MarchRunner","OathLights","NorthernCoast","MessNear"} :
                new[] {"HarvestRunner","HighCrown","GrainRoutes","TitheRegistry"};
            Vector3[] expected=north ? new[] {new Vector3(0f,.12976f,.77135f),new Vector3(0f,3.53562f,1.15703f),
                new Vector3(-3.63478f,.98734f,-.82645f),new Vector3(3.63478f,.98734f,-.82645f)} :
                new[] {new Vector3(0f,.0895f,-1.19834f),new Vector3(0f,5.22f,.44090f),
                new Vector3(-5.32711f,.07f,-3.53848f),new Vector3(5.09787f,.07f,-4.11504f)};
            return ResolveFrame(prefab,correction,asset,names,expected);
        }
        // Only two supported cases: the raw basis measured by the project's calibration or an already canonical import.
        // Never fit arbitrary angles/scales to the four landmarks.
        Quaternion ResolveFrame(GameObject prefab,Quaternion calibration,string asset,string[] names,Vector3[] expected)
        {
            var hierarchy=prefab.GetComponentsInChildren<Transform>(true);
            float rawMax=0f, fixedMax=0f;int worst=0;var values=new Vector3[names.Length];
            for(int i=0;i<names.Length;i++) {
                Transform found=null;
                foreach(var t in hierarchy) if(t.name==names[i]) {found=t;break;}
                if(found==null){_report.Fail(asset+": отсутствует узел "+names[i]+
                    ". Сохраните иерархию исходного FBX и повторите Kingdom → Собрать проект.");return Quaternion.identity;}
                values[i]=found.position;
                float raw=(values[i]-expected[i]).magnitude, corrected=(calibration*values[i]-expected[i]).magnitude;
                if(float.IsNaN(raw)||float.IsInfinity(raw)||float.IsNaN(corrected)||float.IsInfinity(corrected)){
                    _report.Fail(asset+": неверное положение узла "+names[i]+". Проверьте единицы импорта.");return Quaternion.identity;}
                rawMax=Mathf.Max(rawMax,raw);
                if(corrected>fixedMax){fixedMax=corrected;worst=i;}
            }
            const float tol=.022f;
            if(rawMax<=tol) { _report.Line(asset+": 4 узла уже в игровых осях; повторный поворот не нужен.");return Quaternion.identity;}
            if(fixedMax<=tol) { _report.Line(asset+": 4 узла по Coordinate_Check, максимальное отклонение "+fixedMax.ToString("0.0000")+" м");return calibration;}
            _report.Fail(asset+": контроль "+names[worst]+": ожидалось "+expected[worst]+", в исходном импорте "+values[worst]+
                ", после Coordinate_Check "+(calibration*values[worst])+"; ошибка "+fixedMax.ToString("0.000")+" м (допуск 0.022)."+
                " Сверьте единицы (метры), Bake Axis Conversion, трансформ корня и настройки импорта с оригинальным FBX; затем повторите Kingdom → Собрать проект.");
            return Quaternion.identity;
        }

        public void Fill(GameContent c)
        {
            _report.Progress("Рельеф, вода и дороги", 0.2f);
            c.Ground = Ground();
            _report.Progress("Лес, камни и предметы", 0.35f);
            c.Models = Models();
            c.WarArrow = Armament("War_Arrow", _materials.Arrows);
            c.WarBolt = Armament("War_Bolt", _materials.Arrows);
            c.WarBow = Armament("War_Bow", _materials.Archery, "_LOD1");
            c.WarCrossbow = Armament("War_Crossbow", _materials.Archery, "_LOD1");
            c.ArrowModel = c.WarArrow ?? Ammunition("KD_Arrow");
            c.BoltModel = c.WarBolt ?? Ammunition("KD_Bolt");
            c.MeatModel = Simple("KD_Meat", "item", _materials.Heritage, Paths.Structures + "KD_Meat.fbx");
            _report.Progress("Дома и постройки", 0.6f);
            c.Houses = Houses();
            c.Buildings = Buildings();
            foreach (var m in c.Buildings) if (m.Name.StartsWith("Hut")) m.Chimney = Chimney(m.Part("Body")?.Lods[0]);
            c.Realms = RealmModels();
            // Keep the imported sockets and lids. Never pass these four assets through Simple / Whole.
            c.HallImportRotation = _baker.HierarchyRotation;
            c.HallLayerFrames = new Quaternion[4];
            c.HallLayers = new GameObject[4];
            for (int k = 0; k < c.HallLayers.Length; k++)
            {
                string side = k < 2 ? "North" : "Gold";
                string asset = Paths.Realms + $"KD_{side}_HallLayer_LOD{k % 2}.fbx";
                c.HallLayers[k] = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
                if (c.HallLayers[k] == null) _report.Fail("Нет слоя зала: " + asset);
                else c.HallLayerFrames[k]=ValidateHallFrame(c.HallLayers[k],side,c.HallImportRotation,asset);
            }
            c.PublicRoomLayers=new GameObject[4];c.PublicRoomFrames=new Quaternion[4];
            for(int i=0;i<4;i++){
                string kind=i<2?"KD_North_GuildRoom":"KD_Gold_FactorsHall";
                string file=Paths.Realms+kind+"_LOD"+(i%2)+".fbx";
                c.PublicRoomLayers[i]=AssetDatabase.LoadAssetAtPath<GameObject>(file);
                if(c.PublicRoomLayers[i]==null) _report.Fail("Нет общественного интерьера: "+file);
                else {
                    var targets=i<2 ? new[]{"JoinersBench","QuenchTub","At_GuildBook","PatternWheel"} : new[]{"FactorsTable","GrainTests","At_FactorsBook","DyersSamples"};
                    var xyz=i<2 ? new[]{new Vector3(-.75f,.057f,2.56f),new Vector3(1.29f,.057f,-.53f),new Vector3(-1.60f,1.057f,1.80f),new Vector3(-2.94f,.057f,.75f)} :
                        new[]{new Vector3(.63f,.074f,2.67f),new Vector3(2.94f,.074f,.90f),new Vector3(-.01f,1.074f,1.91f),new Vector3(-3.44f,.074f,1.48f)};
                    c.PublicRoomFrames[i]=ResolveFrame(c.PublicRoomLayers[i],c.HallImportRotation,file,targets,xyz);
                }
            }
            c.HallMaterial = _materials.HallSurface();
            c.PavingNorth = _materials.Paving("North"); c.PavingGold = _materials.Paving("Gold"); c.TownEarth = _materials.Roads; c.Yard = _materials.Yard();
            c.Litter = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(new[] { "Log", "Stump", "Boletus", "Twigs", "Honey" }, n => Simple("Litter_" + n, "meadow", _materials.Litter, Paths.Realms + "Litter_" + n + ".fbx").Parts[0].Lods[0]));
            c.LitterPaint = new[] { _materials.Litter, _materials.Litter, _materials.Mushroom, _materials.Litter, _materials.Mushroom };
            c.Meadow = _materials.Meadow;
            c.MeadowPatches = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(new[] { "Field_A", "Field_B", "Field_C", "Wood_A", "Wood_B" }, n => Simple("Meadow_" + n, "meadow", _materials.Meadow, Paths.Realms + "Meadow_" + n + ".fbx").Parts[0].Lods[0]));
            c.GroundCover = Cover(c.Ground); c.GroundRoads = Trodden(c.Ground);
            _report.Progress("Герой и зомби", 0.7f);
            var characters = new CharacterBuilder(_report, _materials);
            c.Hero = characters.Hero();
            c.Zombies = characters.Zombies();
            c.Villager = characters.Villager();
            c.Horse = characters.Horse();
            c.Tack = characters.Tack(c.Horse);
            c.Harness = characters.Harness(c.Horse);
            c.DragonParts = characters.DragonParts(c.Hero);
            c.Royals = characters.Royals(c.Villager);
            c.Folk = FolkBuilder.Build(c.Villager, _report);
            c.HorseCoats = _materials.Coats;
            c.HorseManes = _materials.Manes;
            c.Beasts = characters.Beasts();
            c.Dragon = characters.Dragon();
            _report.Progress("Карта и интерфейс", 0.8f);
            MapFiles(c);
            Interface(c);
            c.GhostGood = _materials.GhostGood;
            c.Masonry = _materials.Heritage;
            c.Banner = _materials.Banner;
            c.HonourBanners = new[] { _materials.Banner, _materials.BannerBlue, _materials.BannerBlack };
            c.FireGlow = _materials.FireGlow;
            c.HeartFire = _materials.HeartFire;
            c.Treasures = _materials.Treasures;
            c.FireSword = AssetDatabase.LoadAssetAtPath<GameObject>(Paths.Realms + "KD_Sword_Fire.fbx");
            if (c.FireSword == null) _report.Fail("Нет огненного меча");
            c.GhostBad = _materials.GhostBad;
            c.GhostPlan = _materials.GhostPlan;
            c.Sky = _materials.Sky;
            c.Weather = _materials.Weather;
            c.Flutter = _materials.Flutter;
            c.Rays = _materials.Rays;
            c.Particle = _materials.Particle;
            c.Chip = _materials.Chip;
            c.FreshWood = _materials.FreshWood;
            c.FreshRock = _materials.FreshRock;
            c.Line = _materials.Line;
            c.Glow = _materials.Glow;
            c.Mist = _materials.Mist;
            c.Stamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm");
            _report.Line($"кусков земли {c.Ground.Length}, моделей {c.Models.Length}, домов {c.Houses.Length}, построек {c.Buildings.Length}, файлов карты {c.MapNames.Length}");
            _report.Line("трубы у домов: " + string.Join(", ", System.Array.ConvertAll(System.Array.FindAll(c.Buildings, m => m.Chimney != Vector3.zero), m => m.Name + " " + m.Chimney.ToString("0.0"))));
            if (_baker.Turned.Count > 0) _report.Line("вывернутые грани исправлены: " + string.Join(", ", _baker.Turned));
        }

        // ---------------------------------------------------------------- земля

        GroundPart[] Ground()
        {
            var parts = new List<GroundPart>();
            foreach (string file in new[] { Paths.Terrain, Paths.Roads })
                foreach (var node in _baker.Read(file))
                {
                    // Море до горизонта теперь шире: в нём есть место и под новые земли.
                    if (node.Name == "VH_Ocean_Horizon") continue;
                    var kind = node.Name.StartsWith("VH_Land_") ? GroundKind.Land : node.Name.StartsWith("VH_Ocean") ? GroundKind.Ocean
                        : node.Name.StartsWith("VH_Stream") ? GroundKind.Stream : node.Name.StartsWith("VH5_ROAD_") ? GroundKind.Road : GroundKind.Foundation;
                    var material = kind == GroundKind.Land ? _materials.Terrain : kind == GroundKind.Ocean ? _materials.Ocean
                        : kind == GroundKind.Stream ? _materials.Stream : kind == GroundKind.Road ? _materials.Roads : _materials.Foundations;
                    // Рельеф остаётся в мировых метрах, как просит документация: без перецентровки.
                    var mesh = _baker.Bake(node.Name, Vector3.zero, true, node);
                    if (kind == GroundKind.Ocean) Shoal(mesh);
                    parts.Add(new GroundPart { Name = node.Name, Kind = kind, Mesh = mesh, Material = material });
                }
            East(parts);
            return parts.ToArray();
        }

        /// <summary>У перешейка старое море обмелело: глубина в сетке воды берётся с новых высот.</summary>
        void Shoal(Mesh sea)
        {
            var heights = AssetDatabase.LoadAssetAtPath<TextAsset>(Paths.East + "Height_2m_Centimetres_I16_LE.bytes");
            var flags = AssetDatabase.LoadAssetAtPath<TextAsset>(Paths.East + "Navigation_2m_Flags_U8.bytes");
            if (heights == null || flags == null) { _report.Fail("Нет высот новых земель"); return; }
            var grid = new PlanningGrid(heights.bytes, flags.bytes);
            var at = sea.vertices;
            var channel = sea.uv2;
            for (int i = 0; i < at.Length; i++)
                if (at[i].x > 930f && Mathf.Abs(at[i].z) < 220f)
                    channel[i].x = Mathf.Min(channel[i].x, Mathf.Clamp01(-grid.Elevation(new Vec2(at[i].x, at[i].z)) / 2.5f));
            sea.uv2 = channel;
            EditorUtility.SetDirty(sea);
        }

        /// <summary>Новые земли: сетки уже лежат в осях игры, их пишет Tools/map/build_east.py.</summary>
        void East(List<GroundPart> parts)
        {
            var file = AssetDatabase.LoadAssetAtPath<TextAsset>(Paths.East + "East_Ground.bytes");
            if (file == null) { _report.Fail("Нет сеток новых земель"); return; }
            using var r = new BinaryReader(new MemoryStream(file.bytes));
            if (new string(r.ReadChars(4)) != "KTM1") { _report.Fail("Сетки новых земель: другой формат"); return; }
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                var kind = new[] { GroundKind.Land, GroundKind.Ocean, GroundKind.Stream, GroundKind.Road }[r.ReadInt32()];
                string name = System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
                int vertices = r.ReadInt32(), indices = r.ReadInt32();
                bool colored = r.ReadBoolean(), tangent = r.ReadBoolean();
                Vector3[] Points() { var a = new Vector3[vertices]; for (int k = 0; k < vertices; k++) a[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); return a; }
                Vector2[] Pairs() { var a = new Vector2[vertices]; for (int k = 0; k < vertices; k++) a[k] = new Vector2(r.ReadSingle(), r.ReadSingle()); return a; }
                var mesh = new Mesh { name = name, vertices = Points(), normals = Points(), uv = Pairs(), uv2 = Pairs() };
                if (colored) { var c = new Color32[vertices]; for (int k = 0; k < vertices; k++) c[k] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte()); mesh.colors32 = c; }
                if (tangent) { var t = new Vector4[vertices]; for (int k = 0; k < vertices; k++) t[k] = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); mesh.tangents = t; }
                var triangles = new int[indices];
                for (int k = 0; k < indices; k++) triangles[k] = r.ReadInt32();
                mesh.triangles = triangles;
                mesh.RecalculateBounds();
                mesh.Optimize();
                parts.Add(new GroundPart
                {
                    Name = name, Kind = kind, Mesh = Assets.Save(mesh, Paths.Meshes + name + ".asset"),
                    Material = kind == GroundKind.Land ? _materials.Terrain : kind == GroundKind.Ocean ? _materials.Ocean : kind == GroundKind.Stream ? _materials.Stream : _materials.Roads
                });
            }
        }

        /// <summary>По каким клеткам 2 м идут дороги: середина клетки накрыта непрозрачной частью дороги.</summary>
        byte[] Trodden(GroundPart[] ground)
        {
            var bits = new byte[GroundCover.RoadBytes];
            int marked = 0;
            foreach (var part in ground)
            {
                if (part.Kind != GroundKind.Road) continue;
                var at = part.Mesh.vertices; var paint = part.Mesh.colors; var faces = part.Mesh.triangles;
                for (int t = 0; t < faces.Length; t += 3)
                {
                    Vector3 a = at[faces[t]], b = at[faces[t + 1]], c = at[faces[t + 2]];
                    int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((b - a).magnitude, (c - a).magnitude, (c - b).magnitude) / 0.35f), 1, 60);
                    for (int i = 0; i <= steps; i++)
                        for (int j = 0; j + i <= steps; j++)
                        {
                            float v = i / (float)steps, w = j / (float)steps;
                            float alpha = paint.Length == at.Length ? paint[faces[t]].a * (1f - v - w) + paint[faces[t + 1]].a * v + paint[faces[t + 2]].a * w : 1f;
                            if (alpha < 0.45f) continue;
                            float x = a.x + (b.x - a.x) * v + (c.x - a.x) * w, z = a.z + (b.z - a.z) * v + (c.z - a.z) * w;
                            int column = Mathf.FloorToInt(x / MeadowPatch.Size), row = Mathf.FloorToInt(z / MeadowPatch.Size);
                            if (Mathf.Abs(x - (column + 0.5f) * MeadowPatch.Size) > 0.85f || Mathf.Abs(z - (row + 0.5f) * MeadowPatch.Size) > 0.85f) continue;
                            int bit = GroundCover.RoadBit(column, row);
                            if (bit < 0 || (bits[bit >> 3] & 1 << (bit & 7)) != 0) continue;
                            bits[bit >> 3] |= (byte)(1 << (bit & 7)); marked++;
                        }
                }
            }
            if (marked < 1000) _report.Fail("Луг: дороги не нашлись");
            _report.Line("дорог под ногами, клеток 2 м: " + marked);
            return bits;
        }

        /// <summary>Раскраска вершин земли в сетку 4 м: луг и лесная подстилка. По ней растёт живой покров.</summary>
        byte[] Cover(GroundPart[] ground)
        {
            var data = new byte[GroundCover.Bytes];
            int filled = 0;
            foreach (var part in ground)
            {
                if (part.Kind != GroundKind.Land) continue;
                var at = part.Mesh.vertices; var paint = part.Mesh.colors; var faces = part.Mesh.triangles;
                if (paint.Length != at.Length) continue;
                for (int t = 0; t < faces.Length; t += 3)
                {
                    Vector3 a = at[faces[t]], b = at[faces[t + 1]], c = at[faces[t + 2]];
                    float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                    if (Mathf.Abs(area) < 0.0001f) continue;
                    int c0 = Column(Mathf.Min(a.x, b.x, c.x)), c1 = Column(Mathf.Max(a.x, b.x, c.x)) + 1, r0 = Row(Mathf.Min(a.z, b.z, c.z)), r1 = Row(Mathf.Max(a.z, b.z, c.z)) + 1;
                    for (int r = Mathf.Max(0, r0); r <= Mathf.Min(GroundCover.Rows - 1, r1); r++)
                        for (int k = Mathf.Max(0, c0); k <= Mathf.Min(GroundCover.Columns - 1, c1); k++)
                        {
                            float x = PlanningGrid.OriginEast + k * GroundCover.Cell, z = PlanningGrid.OriginNorth + r * GroundCover.Cell;
                            float v = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / area, w = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / area;
                            if (v < -0.001f || w < -0.001f || v + w > 1.001f) continue;
                            var mix = paint[faces[t]] * (1f - v - w) + paint[faces[t + 1]] * v + paint[faces[t + 2]] * w;
                            int i = GroundCover.Index(k, r);
                            if (data[i] == 0 && data[i + 1] == 0) filled++;
                            data[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(mix.r * 255f), 1, 255); data[i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(mix.g * 255f), 1, 255);
                        }
                }
            }
            if (filled < GroundCover.Columns * GroundCover.Rows / 8) _report.Fail("Луг: у земли нет раскраски вершин");
            return data;
            int Column(float x) => Mathf.FloorToInt((x - PlanningGrid.OriginEast) / GroundCover.Cell);
            int Row(float z) => Mathf.FloorToInt((z - PlanningGrid.OriginNorth) / GroundCover.Cell);
        }

        // ---------------------------------------------------------------- модели

        ModelEntry[] Models()
        {
            var list = new List<ModelEntry>();
            foreach (string folder in Directory.GetDirectories(Paths.Map + "Trees"))
            {
                string name = Path.GetFileName(folder);
                if (name != "Textures") list.Add(Tree(name));
            }
            foreach (string name in new[] { "Birch", "MountainPine" }) list.Add(Tree(name));
            foreach (string f in Assets.Files(Paths.Map + "Nature/FBX", ".fbx"))
            {
                string name = Path.GetFileNameWithoutExtension(f);
                string own = Paths.Realms + name + ".fbx";
                string kind = name.Substring(0, name.IndexOf('_'));
                var paint = kind == "Rock" ? _materials.Rock : kind == "Fern" ? _materials.Fern : kind == "Bush" ? _materials.Shrub : kind == "Grass" ? _materials.Meadow : _materials.Field;
                list.Add(Simple(name, kind, paint, File.Exists(own) ? own : f));
            }
            foreach (string f in Assets.Files(Paths.Map + "Shrubs/FBX", "_LOD0.fbx"))
            {
                string name = Path.GetFileNameWithoutExtension(f).Replace("_LOD0", ""), own = Paths.Realms + name;
                list.Add(Simple(name, "shrub", name.Contains("Juniper") ? _materials.Juniper : _materials.Shrub, own + "_LOD0.fbx", own + "_LOD1.fbx", own + "_LOD2.fbx"));
            }
            foreach (string f in Assets.Files(Paths.Map + "SettlementProps/FBX", ".fbx"))
            {
                string name = Path.GetFileNameWithoutExtension(f);
                list.Add(Simple(name, "prop", name.StartsWith("Wildflowers") ? _materials.SettlementLeaves : _materials.Settlement, f));
            }
            foreach (string name in new[] { "KD_RaidCart", "KD_RaidBarricade", "KD_RaidDoor", "KD_RaidSupplies", "KD_RaidRemains" })
                list.Add(Simple(name, "prop", _materials.SettlementPalette, Paths.Structures + name + "_Body.fbx"));
            foreach (string name in new[] { "KD_ShrineRuin", "KD_GraveCross", "KD_GraveSlab", "KD_BurnedWall", "KD_WaySign", "KD_CampAshes" })
                list.Add(Simple(name, "prop", _materials.WeatheredStory, Paths.Structures + name + "_LOD0.fbx", Paths.Structures + name + "_LOD1.fbx"));
            foreach (string name in new[] { "KD_TR_TornDryingNet", "KD_TR_SpentBeacon", "KD_TR_BrokenBier" })
                list.Add(Simple(name, "prop", _materials.TrailStory, Paths.Structures + name + "_LOD0.fbx", Paths.Structures + name + "_LOD1.fbx", Paths.Structures + name + "_LOD2.fbx"));
            foreach (string name in new[] { "KD_OF_SilentBell", "KD_OF_TornLinen", "KD_OF_LeftCradle" })
                list.Add(Simple(name, "prop", _materials.OldFordStory, Paths.Structures + name + "_LOD0.fbx", Paths.Structures + name + "_LOD1.fbx", Paths.Structures + name + "_LOD2.fbx"));
            foreach(string name in new[]{"KD_BlueprintScroll","KD_BlueprintLedger","KD_BlueprintTablet"}) list.Add(Simple(name,"prop",_materials.DevelopmentAtlas,Paths.Structures+name+"_Body.fbx"));
            foreach (string f in Assets.Files(Paths.Map + "InteriorFurniture/FBX", ".fbx")) list.Add(Simple(Path.GetFileNameWithoutExtension(f), "interior", _materials.Indoor, f));
            foreach (string f in Assets.Files(Paths.Map + "Textiles/FBX", ".fbx")) list.Add(Simple(Path.GetFileNameWithoutExtension(f), "interior", _materials.Textile, f));
            foreach (string f in Assets.Files(Paths.Map + "StoryStains/FBX", ".fbx")) list.Add(Simple(Path.GetFileNameWithoutExtension(f), "stain", _materials.Stains, f));
            return list.ToArray();
        }

        /// <summary>Лук, арбалет и стрелы (Tools/assets/build_archery.py): вблизи целиком, издали — сетка попроще.</summary>
        ModelEntry Armament(string name, Material material, params string[] far)
        {
            string stem = Paths.Hero + "Equipment/" + name;
            var files = new List<string> { stem + ".fbx" };
            foreach (string f in far) files.Add(stem + f + ".fbx");
            return File.Exists(files[0]) ? Simple(name, "ammunition", material, files.ToArray()) : null;
        }

        ModelEntry Ammunition(string name)
        {
            string f = Paths.Hero + "Equipment/" + name + ".fbx";
            return File.Exists(f) ? Simple(name, "ammunition", _materials.DevelopmentAtlas, f) : null;
        }

        ModelEntry Tree(string name)
        {
            var files = new string[3];
            // Живые породы того же роста и с тем же местом реза собирает Tools/assets/build_living_trees.py, исходные деревья карты не тронуты.
            for (int i = 0; i < 3; i++) files[i] = Paths.Realms + $"{name}_LOD{i}.fbx";
            // Верх падает вокруг места реза: его начало координат в комплекте уже стоит на срезе.
            var bark = name.Contains("Fir") || name.Contains("Pine") ? _materials.Pine : _materials.Birch;
            var fell = Part(name, "Fell", bark, "_Fell", true, files);
            var stump = Part(name, "Stump", bark, "_Stump", false, files);
            var whole = new ModelPart { Role = "Whole", Material = bark, Lods = new Mesh[3] };
            for (int i = 0; i < 3; i++) whole.Lods[i] = Mesh($"{name}_Whole_LOD{i}", Vector3.zero, Nodes(files[i]).ToArray());
            return Finish(name, "tree", whole, fell, stump);
        }

        /// <summary>Модель из одного файла на уровень детализации: тело и, если есть, крышка на своём шарнире.</summary>
        ModelEntry Simple(string name, string category, Material material, params string[] files)
        {
            var parts = new List<ModelPart> { Part(name, "Body", material, null, false, files) };
            if (Has(files[0], "Lid")) parts.Add(Part(name, "Lid", material, "Lid", true, files[0]));
            return Finish(name, category, parts.ToArray());
        }

        ModelEntry[] Houses()
        {
            var list = new List<ModelEntry>();
            foreach (string folder in Directory.GetDirectories(Paths.Map + "Buildings"))
            {
                string name = Path.GetFileName(folder);
                if (name != "Textures") list.Add(House(name, name));
            }
            return list.ToArray();
        }

        ModelEntry House(string name, string model)
        {
            string near = $"{Paths.Map}Buildings/{model}/{model}_LOD0.fbx", far = near.Replace("_LOD0", "_LOD1");
            var parts = new List<ModelPart> { Part(model, "Body", _materials.Heritage, "_Structure", false, near, far) };
            if (Has(near, "_Door"))
            {
                var door = Part(model, "Door", _materials.Heritage, "_Door", true, near, far);
                // В комплекте двери стоят распахнутыми внутрь.
                door.Shut = 90f;
                door.Open = 0f;
                parts.Add(door);
            }
            return Finish(name, "house", parts.ToArray());
        }

        ModelEntry[] Buildings()
        {
            var list = new List<ModelEntry>();
            foreach (var def in BuildingDef.All)
            {
                string name = def.Type.ToString();
                switch (def.Type)
                {
                    case BuildingType.Hut: list.Add(Hut(name, def)); break;
                    case BuildingType.Storage: 
                        var barn = House(name, "ProvisionBarn");
                        // Сам амбар и въезд перед воротами.
                        barn.Base = new[] { Rect.MinMaxRect(-3.2f, -4.2f, 3.2f, 4.2f), Rect.MinMaxRect(-0.95f, -5.36f, 0.95f, -4.2f) };
                        list.Add(barn); break;
                    case BuildingType.Fence: list.Add(Borrowed(name, "Fence_01", "SettlementProps", _materials.Settlement)); break;
                    case BuildingType.Chest: list.Add(Borrowed(name, "Chest_01", "SettlementProps", _materials.Settlement)); break;
                    case BuildingType.Workbench: list.Add(Borrowed(name, "Bench_Joiner", "InteriorFurniture", _materials.Indoor)); break;
                    case BuildingType.Bed: list.Add(Borrowed(name, "Cot_Rush", "InteriorFurniture", _materials.Indoor)); break;
                    case BuildingType.Table: list.Add(Borrowed(name, "Table_Trestle", "InteriorFurniture", _materials.Indoor)); break;
                    case BuildingType.Shelf: list.Add(Borrowed(name, "Shelf_Standing", "InteriorFurniture", _materials.Indoor)); break;
                    case BuildingType.Rug: list.Add(Borrowed(name, "Rug_Worn_Red", "Textiles", _materials.Textile)); break;
                    case BuildingType.Heart: list.Add(Own(name, "KD_Heart", ("Glow", "_Crystal", _materials.HeartGlow))); break;
                    case BuildingType.Campfire: list.Add(Own(name, "KD_Campfire", ("Raw", "_Raw", _materials.Heritage), ("Done", "_Done", _materials.Heritage), ("Coals", "_Coals", _materials.HeartGlow))); break;
                    case BuildingType.FishTrap: list.Add(Own(name, "KD_FishTrap", ("Catch", "_Catch", _materials.Heritage))); break;
                    case BuildingType.Farm: list.Add(Own(name, "KD_Farm", ("Extra", "_Crops", _materials.HeritageLeaves))); break;
                    case BuildingType.Foundation: list.Add(Own(name, "KD_Foundation")); break;
                    case BuildingType.StoneWall:
                        list.Add(Simple(name, "building", _materials.SettlementPalette, Paths.Structures + "KD_Wall_Tier4_Body.fbx"));
                        list.Add(Simple(name + "_2", "building", _materials.SettlementPalette, Paths.Structures + "KD_Wall_Tier5_Body.fbx"));
                        break;
                    case BuildingType.Palisade: list.Add(Own(name, "KD_Palisade")); break;
                    case BuildingType.Market: case BuildingType.Treasury: break;
                    case BuildingType.CartYard: list.Add(Simple(name, "building", _materials.Trade, Paths.Realms + "KD_CartYard_LOD0.fbx", Paths.Realms + "KD_CartYard_LOD1.fbx")); break;
                    case BuildingType.Ballista:
                        list.Add(Ballista(name)); break;
                    case BuildingType.Tower: list.Add(Simple(name, "building", _materials.SettlementPalette, Paths.Structures + "KD_Tower_Tier1_Body.fbx")); break;
                    case BuildingType.Mine: list.Add(Simple(name, "building", _materials.SettlementPalette, Paths.Structures + "KD_Mine_Body.fbx")); break;
                    case BuildingType.SignalPost: case BuildingType.LumberCamp: case BuildingType.HealingTent: case BuildingType.FishRack: case BuildingType.ForgeWorkshop: case BuildingType.WardStone: list.Add(Simple(name,"building",_materials.DevelopmentAtlas,Paths.Structures+"KD_"+name+"_Body.fbx",Paths.Structures+"KD_"+name+"_LOD1.fbx"));break;
                    case BuildingType.Well: list.Add(Simple(name, "building", _materials.SettlementPalette, Paths.Structures + "KD_Well_Body.fbx")); break;
                    case BuildingType.Stable: list.Add(Own(name, "KD_Stable")); break;
                    case BuildingType.Camp:
                        for (int level = 1; level <= GameContent.Shapes(def.Type); level++) list.Add(Own(level == 1 ? name : name + "_" + level, "KD_Camp_" + level));
                        break;
                    case BuildingType.Gate:
                        var gate = Own(name, "KD_Palisade_Gate", ("Door", "_Leaf", _materials.Heritage));
                        // Створка ворот смоделирована закрытой и открывается внутрь двора.
                        gate.Part("Door").Open = -100f;
                        list.Add(gate);
                        break;
                    default: _report.Fail("Для постройки нет модели: " + def.Name); break;
                }
            }
            for (int tier = 2; tier <= GameContent.Shapes(BuildingType.Palisade); tier++)
                list.Add(Simple("Palisade_" + tier, "building", _materials.SettlementPalette, Paths.Structures + $"KD_Wall_Tier{tier}_Body.fbx"));
            foreach (var (type, model) in new[] { (BuildingType.Market, "KD_Market_"), (BuildingType.Treasury, "KD_Treasury_") })
                for (int tier = 1; tier <= GameContent.Shapes(type); tier++)
                    list.Add(Simple(tier == 1 ? type.ToString() : type + "_" + tier, "building", _materials.Trade, Paths.Realms + model + tier + "_LOD0.fbx", Paths.Realms + model + tier + "_LOD1.fbx"));
            for (int tier = 4; tier <= 5; tier++)
            {
                list.Add(Simple("Tower_" + tier, "building", _materials.Trade, Paths.Realms + $"KD_Tower_Tier{tier}_LOD0.fbx", Paths.Realms + $"KD_Tower_Tier{tier}_LOD1.fbx"));
                string model = $"KD_Hut_Tier{tier}", near = Paths.Realms + model + "_LOD0.fbx", far = Paths.Realms + model + "_LOD1.fbx";
                var body = Part(model, "Body", _materials.Trade, "Body", false, near, far);
                var door = Part(model, "Door", _materials.Trade, "Door", true, near, far);
                door.Shut = 0f; door.Open = -90f;
                var steps = Part("KD_Porch", "Steps", _materials.Heritage, "_Body", false, Paths.Structures + "KD_Porch.fbx");
                steps.Pivot = new Vector3(0f, 0.05f, -3.04f);
                list.Add(Finish("Hut_" + tier, "building", body, door, steps));
            }
            for (int tier = 2; tier <= 3; tier++)
            {
                list.Add(Simple("Tower_" + tier, "building", _materials.SettlementPalette, Paths.Structures + $"KD_Tower_Tier{tier}_Body.fbx"));
                string model = $"KD_Hut_Tier{tier}", file = Paths.Structures + model + ".fbx";
                var body = Part(model, "Body", _materials.SettlementPalette, "_Structure", false, file);
                var door = Part(model, "Door", _materials.SettlementPalette, "_Door", true, file);
                door.Shut = 0f; door.Open = -90f;
                // Каменная ступень модели кончается у z = −3,1; ниже по склону её продолжает то же крыльцо, что у первой хижины.
                var steps = Part("KD_Porch", "Steps", _materials.Heritage, "_Body", false, Paths.Structures + "KD_Porch.fbx");
                steps.Pivot = new Vector3(0f, 0.05f, -3.04f);
                list.Add(Finish("Hut_" + tier, "building", body, door, steps));
            }
            return list.ToArray();
        }

        // ---------------------------------------------------------------- королевства, телеги, вещи

        ModelEntry[] RealmModels()
        {
            var list = new List<ModelEntry>();
            string[] Levels(string model)
            {
                var files = new List<string>();
                for (int i = 0; i < 3 && File.Exists(Paths.Realms + model + "_LOD" + i + ".fbx"); i++) files.Add(Paths.Realms + model + "_LOD" + i + ".fbx");
                if (files.Count == 0) files.Add(Paths.Realms + model + ".fbx");
                return files.ToArray();
            }
            // Каждый узел модели — своя часть на своём шарнире: колёса, створки, крылья мельницы.
            void Whole(string model, Material material, params string[] moving)
            {
                var files = Levels(model);
                var parts = new List<ModelPart>();
                if (moving.Length == 0) { list.Add(Simple(model, "realm", material, files)); return; }
                parts.Add(Part(model, "Body", material, "Body", false, files));
                foreach (string node in moving) parts.Add(Part(model, node, material, node, true, Array.FindAll(files, f => Has(f, node))));
                list.Add(Finish(model, "realm", parts.ToArray()));
            }
            Whole("KD_CL_ApothecaryBed", _materials.CityLiving);
            Whole("KD_CL_CourtRowan", _materials.CityLiving);
            Whole("KD_CL_GoldBakeCourt", _materials.CityLiving);
            Whole("KD_CL_GoldClothDyer", _materials.CityLiving);
            Whole("KD_CL_GoldGuildArch", _materials.CityLiving);
            Whole("KD_CL_GuildNotice", _materials.CityLiving);
            Whole("KD_CL_MarketCargo", _materials.CityLiving);
            Whole("KD_CL_MarketHandbarrow", _materials.CityLiving, "Wheel");
            Whole("KD_CL_NorthGuildArch", _materials.CityLiving);
            Whole("KD_CL_NorthTimberRick", _materials.CityLiving);
            Whole("KD_CL_NorthWheelwright", _materials.CityLiving, "Grindstone", "Wheel_Truing");
            Whole("KD_CL_StreetSettle", _materials.CityLiving);
            Whole("KD_CL_WaterCourtWell", _materials.CityLiving, "Bucket", "LiftRope", "Winch");
            Whole("KD_CL_WattleBoundary", _materials.CityLiving);
            Whole("KD_CL_WornPaving", _materials.CityLiving);
            Whole("KD_Cart_Small", _materials.Carts, "Shafts", "Wheel_L", "Wheel_R");
            Whole("KD_Cart_Large", _materials.Carts, "Shafts", "Wheel_FL", "Wheel_FR", "Wheel_BL", "Wheel_BR");
            Whole("KD_Cart_People", _materials.Carts, "Shafts", "Wheel_FL", "Wheel_FR", "Wheel_BL", "Wheel_BR");
            foreach (string load in new[] { "Wood", "Stone", "Iron", "Food", "Goods" })
                foreach (string part in new[] { "Half", "Full" })
                    list.Add(Finish($"KD_Load_{load}_{part}", "realm", Part($"KD_Load_{load}_{part}", "Body", _materials.Carts, part, false, Paths.Realms + $"KD_Load_{load}.fbx")));
            foreach (var (side, material) in new[] { ("North", _materials.North), ("Gold", _materials.Gold) })
            {
                string stem = "KD_" + side + "_";
                foreach (string model in new[] { "House_A", "House_B", "Trade", "Stall", "Tower", "Wall" }) Whole(stem + model, material);
                // Variant of the actual faction stall, same dimensions/UVs. Only its tabletop stock was separated.
                string supply = stem + "SupplyStall";
                var sf = Levels(supply);
                list.Add(Finish(supply, "realm",
                    Part(supply, "Body", material, "Body", false, sf),
                    Part(supply, "LeftLow", material, "LeftLow", false, sf),
                    Part(supply, "LeftAdd", material, "LeftAdd", false, sf),
                    Part(supply, "RightLow", side == "North" ? _materials.Carts : material, "RightLow", false, sf),
                    Part(supply, "RightAdd", side == "North" ? _materials.Carts : material, "RightAdd", false, sf)));
                string pennons = stem + "WatchPennons";
                var pf = Levels(pennons);
                list.Add(Finish(pennons, "realm",
                    Part(pennons, "Warning", material, "Warning", false, pf),
                    Part(pennons, "Battle", material, "Battle", false, pf)));
                Whole(stem + "Gatehouse", material, "Gate_L", "Gate_R");
                if (side == "Gold") { Whole(stem + "Keep", material, "Door_L", "Door_R"); Whole(stem + "Works", material, "Sails"); }
                else { Whole(stem + "Keep", material); Whole(stem + "Works", material); }
                Whole(stem + "Banner", material, "Cloth");
                list.Add(Simple("KD_Spear_" + side, "realm", _materials.Royals, Paths.Realms + "KD_Spear_" + side + ".fbx"));
            }
            // Каменный мост — горбатый, с арками; прежняя плита комплекта остаётся в проекте.
            list.Add(Simple("KD_Bridge_Stone", "realm", _materials.Wild, Levels("KD_Bridge_Arch")));
            foreach (string model in new[] { "KD_Bridge_Wood", "Cliff_01", "Cliff_02", "Cliff_03" }) Whole(model, _materials.Wild);
            Whole("KD_Coins", _materials.Treasures);
            foreach (var (model, glow, material) in new[] { ("KD_DragonHeart", "Glow", _materials.HeartFire), ("KD_Potion_Dragon", "Liquid", _materials.Treasures), ("KD_Potion_Guard", "Liquid", _materials.Treasures), ("KD_Potion_Life", "Liquid", _materials.Treasures) })
            {
                string file = Paths.Realms + model + ".fbx";
                list.Add(Finish(model, "realm", Part(model, "Body", _materials.Treasures, "Body", false, file), Part(model, "Glow", material, glow, false, file)));
            }
            return list.ToArray();
        }

        ModelEntry Ballista(string name)
        {
            const string path = Paths.Structures + "KD_FantasyBallista";
            if (!File.Exists(path + "_Base.fbx") || !File.Exists(path + "_Top.fbx"))
                return Simple(name, "building", _materials.DevelopmentAtlas, path + "_Body.fbx", path + "_LOD1.fbx");
            var body = Part(name, "Body", _materials.DevelopmentAtlas, null, false, path + "_Base.fbx");
            var pivot = new Vector3(0f, 1.59390f, .23957f);
            var mesh = Mesh(name + "_AimTop", pivot, Nodes(path + "_Top.fbx").ToArray(), _materials.DevelopmentAtlas);
            var top = new ModelPart { Role = "AimTop", Material = _materials.DevelopmentAtlas, Pivot = pivot, Lods = new[] { mesh } };
            // Split meshes stay animated at distance; single-mesh LOD would freeze the visual turn.
            return Finish(name, "building", body, top);
        }

        /// <summary>Дом из деревни с крыльцом: он может встать на склоне, и порог окажется высоко над землёй.</summary>
        ModelEntry Hut(string name, BuildingDef def)
        {
            var hut = House(name, "HearthCottage");
            var steps = Part("KD_Porch", "Steps", _materials.Heritage, "_Body", false, Paths.Structures + "KD_Porch.fbx");
            var body = hut.Part("Body").Lods[0];
            float z = -def.DoorOffset + 0.5f, floor = Assets.FloorAt(body, 0f, z, 1.4f);
            // Порог кончается там, где пол обрывается наружу.
            while (z > -def.DoorOffset - 0.8f && Mathf.Abs(Assets.FloorAt(body, 0f, z - 0.02f, 1.4f) - floor) < 0.1f) z -= 0.02f;
            _report.Check(floor > 0.05f && floor < 0.7f && Mathf.Abs(z + def.DoorOffset) < 0.45f, $"крыльцо хижины у порога: пол {floor:0.00} м, кромка в {-z - def.DoorOffset:0.00} м от двери");
            steps.Pivot = new Vector3(0f, floor, z);
            hut.Parts = new List<ModelPart>(hut.Parts) { steps }.ToArray();
            // Хворост и лестница у стен к опоре дома не относятся.
            hut.Base = new[] { Rect.MinMaxRect(-3.2f, -2.72f, 3.2f, 2.7f) };
            return hut;
        }

        ModelEntry Borrowed(string name, string model, string folder, Material material) => Rename(name, Simple(model, "building", material, $"{Paths.Map}{folder}/FBX/{model}.fbx"));

        ModelEntry Own(string name, string model, params (string Role, string Node, Material Material)[] extra)
        {
            string file = $"{Paths.Structures}{model}.fbx";
            var parts = new List<ModelPart> { Part(model, "Body", _materials.Heritage, "_Body", false, file) };
            foreach (var e in extra) parts.Add(Part(model, e.Role, e.Material, e.Node, true, file));
            return Finish(name, "building", parts.ToArray());
        }

        static ModelEntry Rename(string name, ModelEntry e) { e.Name = name; return e; }

        // ---------------------------------------------------------------- части

        List<MeshBaker.Node> Nodes(string file)
        {
            if (!_files.TryGetValue(file, out var nodes)) _files[file] = nodes = _baker.Read(file);
            return nodes;
        }

        bool Has(string file, string node) => Nodes(file).Exists(n => n.Name.Contains(node));

        /// <summary>node == null — всё, кроме крышки. ownPivot оставляет начало координат на шарнире или срезе.</summary>
        ModelPart Part(string model, string role, Material material, string node, bool ownPivot, params string[] files)
        {
            var part = new ModelPart { Role = role, Material = material, Lods = new Mesh[files.Length] };
            for (int i = 0; i < files.Length; i++)
            {
                var nodes = Nodes(files[i]).FindAll(n => node == null ? !n.Name.Contains("Lid") : n.Name.Contains(node));
                if (nodes.Count == 0) { _report.Fail($"В {files[i]} нет части {node}"); continue; }
                if (i == 0 && ownPivot) part.Pivot = nodes[0].Origin;
                part.Lods[i] = Mesh($"{model}_{role}_LOD{i}", part.Pivot, nodes.ToArray(), material);
            }
            return part;
        }

        /// <summary>Хижина и дом, сундук и сундук деревни берут одну и ту же сетку.</summary>
        Mesh Mesh(string name, Vector3 pivot, MeshBaker.Node[] nodes, Material material = null)
        {
            if (!_meshes.TryGetValue(name, out var mesh)) _meshes[name] = mesh = _baker.Bake(name, pivot, false, _materials.Atlas(material), nodes);
            return mesh;
        }

        static ModelEntry Finish(string name, string category, params ModelPart[] parts)
        {
            var bounds = new Bounds();
            for (int i = 0; i < parts.Length; i++)
            {
                // Распахнутая створка и дерево по частям габарит не определяют.
                if (parts[i].Role == "Door" || parts[i].Role == "Fell" || parts[i].Role == "Stump" || parts[i].Lods[0] == null) continue;
                var b = parts[i].Lods[0].bounds;
                b.center += parts[i].Pivot;
                if (bounds.size == Vector3.zero) bounds = b; else bounds.Encapsulate(b);
            }
            return new ModelEntry { Name = name, Category = category, Parts = parts, Bounds = bounds, Base = Footing(parts), Walls = Chest(parts) };
        }

        /// <summary>Труба — самое высокое место дома, если наверху меньше полутора метров: конёк крыши длиннее.</summary>
        static Vector3 Chimney(Mesh mesh)
        {
            if (mesh == null) return Vector3.zero;
            float top = mesh.bounds.max.y;
            var box = new Bounds(); bool any = false;
            foreach (var v in mesh.vertices) if (v.y > top - 0.12f) { if (any) box.Encapsulate(v); else { box = new Bounds(v, Vector3.zero); any = true; } }
            return any && Mathf.Max(box.size.x, box.size.z) < 1.5f ? new Vector3(box.center.x, top, box.center.z) : Vector3.zero;
        }

        /// <summary>Стены на высоте груди. Ставни и ручки торчат из них единичными вершинами, поэтому крайние две сотых отбрасываются.</summary>
        static Rect Chest(ModelPart[] parts)
        {
            var x = new List<float>(); var z = new List<float>();
            foreach (var p in parts)
            {
                if (p.Role != "Body" || p.Lods[0] == null) continue;
                foreach (var v in p.Lods[0].vertices)
                    if (v.y + p.Pivot.y > 0.8f && v.y + p.Pivot.y < 1.7f) { x.Add(v.x + p.Pivot.x); z.Add(v.z + p.Pivot.z); }
            }
            if (x.Count < 40) return default;
            x.Sort(); z.Sort();
            int cut = x.Count / 50, last = x.Count - 1 - cut;
            return Rect.MinMaxRect(x[cut], z[cut], x[last], z[last]);
        }

        /// <summary>Чем модель стоит на земле: всё тело ниже колена.</summary>
        static Rect[] Footing(ModelPart[] parts)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var p in parts)
            {
                if (p.Role != "Body" || p.Lods[0] == null) continue;
                foreach (var v in p.Lods[0].vertices)
                {
                    if (v.y + p.Pivot.y > 0.35f) continue;
                    float x = v.x + p.Pivot.x, z = v.z + p.Pivot.z;
                    x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); z0 = Mathf.Min(z0, z); z1 = Mathf.Max(z1, z);
                }
            }
            return x1 < x0 ? new Rect[0] : new[] { Rect.MinMaxRect(x0, z0, x1, z1) };
        }

        // ---------------------------------------------------------------- файлы карты и интерфейс

        void MapFiles(GameContent c)
        {
            var names = new List<string>();
            var files = new List<TextAsset>();
            void Take(string name)
            {
                if (names.Contains(name)) return;
                // Файл новых земель перекрывает старый с тем же именем.
                var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(Paths.East + name);
                if (asset == null) asset = AssetDatabase.LoadAssetAtPath<TextAsset>(Paths.Data + name);
                if (asset == null) { _report.Fail("Нет файла карты " + name); return; }
                names.Add(name);
                files.Add(asset);
            }
            foreach (string name in new[] { "Height_2m_Centimetres_I16_LE.bytes", "Navigation_2m_Flags_U8.bytes", "Asset_Catalog.json", "Settlement_Buildings.csv", "Settlement_Props.csv",
                "Interior_Placements.csv", "Horror_Stains.csv", "Camp_Candidates.csv", "Water_Access.csv", "Player_Start.csv", "Planning8m/stream.csv" }) Take(name);
            foreach (string name in new[] { "Exploration_Buildings.csv", "Exploration_Props.csv", "Exploration_Stains.csv", "Exploration_Points.csv", "Roads.csv", "Fords.csv", "Kingdoms.csv", "Bridges.csv", "Cliffs.csv" }) Take(name);
            Take("TrailSites_Props.csv");
            Take("OldFord_Props.csv");
            foreach (string f in Assets.Files(Paths.Data + "Chunks", ".bytes")) Take(f.Substring(Paths.Data.Length));
            // Кустарник V7 берётся только из чанков: общая таблица тех же кустов в игру не входит.
            foreach (string f in Assets.Files(Paths.Data + "ShrubChunks", ".csv")) Take(f.Substring(Paths.Data.Length));
            foreach (string f in Assets.Files(Paths.East + "Chunks", ".bytes")) Take(f.Substring(Paths.East.Length));
            foreach (string f in Assets.Files(Paths.East + "ShrubChunks", ".csv")) Take(f.Substring(Paths.East.Length));
            c.MapNames = names.ToArray();
            c.MapFiles = files.ToArray();
        }

        void Interface(GameContent c)
        {
            T Load<T>(string path) where T : UnityEngine.Object
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>(Paths.Kingdom + path);
                if (asset == null) _report.Fail("Нет файла " + Paths.Kingdom + path);
                return asset;
            }
            c.UiAtlas = Load<Texture2D>("UI/UI_Atlas.png");
            c.ArmoryIcons = AssetDatabase.LoadAssetAtPath<Texture2D>(Paths.Kingdom + "UI/KD_ArmoryIcons.png");
            c.UiSprites = Load<TextAsset>("UI/UI_Atlas.csv");
            c.FontLicense = Load<TextAsset>("Fonts/Lora-OFL.txt");
            c.Font = Load<Font>("Fonts/Lora-Regular.ttf");
            c.FontBold = Load<Font>("Fonts/Lora-Bold.ttf");
        }
    }
}
