using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Показ леса и предметов: подгрузка чанков, состояния, бюджет треугольников на настоящей карте.</summary>
    [Parallelizable(ParallelScope.Self | ParallelScope.Children)]
    public class FieldTests
    {
        sealed class Catalog
        {
            public readonly List<FieldModel> Models = new List<FieldModel>();
            public readonly List<int[]> Triangles = new List<int[]>();
            readonly Dictionary<string, int> _index = new Dictionary<string, int>();

            public Catalog(MapData map)
            {
                foreach (var a in new JsonNode(Json.Parse(TestMap.Files.Text("Asset_Catalog.json"))).Items)
                {
                    string name = a["name"].Str, kind = a["kind"].Str;
                    if (kind == "building") continue;
                    var tris = a["triangles"].Items.Select(t => t.Int).ToArray();
                    if (kind == "tree") Add(name, "tree", Species.Get(name).Height, Species.Get(name).Height * 0.42f, tris);
                    else Add(name, kind == "nature" ? a["category"].Str : "prop", a["height_m"].Exists?a["height_m"].Float:1f, a["radius_m"].Exists?a["radius_m"].Float:.8f, tris);
                }
                foreach (var s in new[] { "Hazel", "Willow", "Juniper", "Bilberry" }) Add("V7_Shrub_" + s, "shrub", 1.8f, 1.2f, new[] { 308, 90, 38 });
                foreach (var p in map.Furniture) if (IndexOf(p.Model) < 0) Add(p.Model, "interior", 1.6f, 1f, new[] { 474 });
                foreach (var p in map.Stains) if (IndexOf(p.Model) < 0) Add(p.Model, "stain", 0.1f, 0.6f, new[] { 2 });
            }

            void Add(string name, string category, float height, float radius, int[] tris)
            {
                Assert.IsFalse(_index.ContainsKey(name), "Duplicate catalog model: " + name);
                _index[name] = Models.Count;
                Models.Add(new FieldModel(name, Field.ClassOf(category, name), height, radius));
                Triangles.Add(tris);
            }
            public int IndexOf(string name) => _index.TryGetValue(name, out int i) ? i : -1;
        }

        sealed class Counter : IFieldSink
        {
            public Catalog Catalog;
            public int Triangles, Items, Shadowed;
            public readonly HashSet<(int, int)> Batches = new HashSet<(int, int)>();
            public void Draw(in FieldItem item, FieldModel model, int lod, float fade, float distance)
            {
                var t = Catalog.Triangles[item.Model];
                int count = t[Math.Min(lod, t.Length - 1)];
                Triangles += count;
                Items++;
                Batches.Add((item.Model, Math.Min(lod, t.Length - 1)));
                Assert.That(fade, Is.InRange(0f, 1f));
            }
        }

        static FieldView View(Vec2 p, float ground, float yaw, float aspect, float keep)
        {
            float x = p.X, y = ground + 3f, z = p.Z, pitch = 12f * Angles.Deg2Rad, a = yaw * Angles.Deg2Rad;
            float half = 27.5f * Angles.Deg2Rad, side = MathF.Atan(MathF.Tan(half) * aspect);
            var f = (X: MathF.Sin(a) * MathF.Cos(pitch), Y: -MathF.Sin(pitch), Z: MathF.Cos(a) * MathF.Cos(pitch));
            var r = (X: MathF.Cos(a), Y: 0f, Z: -MathF.Sin(a));
            var u = (X: f.Y * r.Z - f.Z * r.Y, Y: f.Z * r.X - f.X * r.Z, Z: f.X * r.Y - f.Y * r.X);
            ClipPlane Side((float X, float Y, float Z) s, float angle)
            {
                float c = MathF.Cos(angle), t = MathF.Sin(angle);
                var n = new ClipPlane { X = f.X * t + s.X * c, Y = f.Y * t + s.Y * c, Z = f.Z * t + s.Z * c };
                n.D = -(n.X * x + n.Y * y + n.Z * z);
                return n;
            }
            var minusR = (-r.X, -r.Y, -r.Z); var minusU = (-u.X, -u.Y, -u.Z);
            return new FieldView { X = x, Y = y, Z = z, KeepRadius = keep, Planes = new[] { Side(r, side), Side(minusR, side), Side(u, half), Side(minusU, half) } };
        }

        [Test]
        public void ViewPlanesPointInside()
        {
            var v = View(new Vec2(0, 0), 0, 90, 2f, 0);   // взгляд на восток
            bool In(float x, float y, float z) => v.Planes.All(p => p.X * x + p.Y * y + p.Z * z + p.D >= 0);
            Assert.IsTrue(In(20, 0, 0)); Assert.IsFalse(In(-20, 3, 0)); Assert.IsFalse(In(5, 3, 30)); Assert.IsTrue(In(20, 0, 15));
        }

        /// <summary>
        /// ТЗ: около 250 тыс. видимых треугольников вместе с врагами и постройками. Рельеф, дома, база и толпа берутся по верхней оценке.
        /// </summary>
        [Test]
        public void TriangleBudgetHoldsOnTheRealMap()
        {
            var map = TestMap.Fresh();
            var catalog = new Catalog(map);
            var stream = new FieldStreamer(map, catalog.Models, catalog.IndexOf);
            Assert.IsTrue(stream.Update(new Vec2(0, 0), 5000f, 200), "все чанки загружены");
            Assert.That(stream.Nature.Count, Is.GreaterThan(140000));
            foreach (var p in map.Props.Concat(map.Furniture).Concat(map.Stains)) Assert.That(catalog.IndexOf(p.Model),Is.GreaterThanOrEqualTo(0),p.Model);
            Assert.That(stream.Props.Count, Is.EqualTo(map.Props.Count+map.Furniture.Count+map.Stains.Count));

            const int creatures = 14 * 3100 + 4700, playerBase = 40 * 404 + 6000, water = 23100;
            var rng = new Rng(5);
            var points = new List<(Vec2 p, float yaw)>();
            while (points.Count < 260)
            {
                // Половина точек — в местах, где игрок бывает чаще: старт, лагеря, деревня.
                var c = points.Count % 2 == 0 ? map.Camps[points.Count / 2 % map.Camps.Count].Position : points.Count % 4 == 1 ? map.VillageCenter : new Vec2(rng.Range(-1000, 1000), rng.Range(-700, 700));
                var p = c + new Vec2(rng.Range(-60, 60), rng.Range(-60, 60));
                if (PlanningGrid.InBounds(p) && map.Grid.IsRoute(p)) points.Add((p, rng.Range(0, 360)));
            }
            for (int k = 0; k < 160;)
            {
                var p = new Vec2(rng.Range(1300, 3750), rng.Range(-880, 880));
                if (map.Grid.IsRoute(p)) { points.Add((p, rng.Range(0, 360))); k++; }
            }
            foreach (var s in map.ExplorationSites)
                for(int i=0;i<8;i++) points.Add((s.Position+Vec2.FromYaw(i*45)*4f,i*45f));
            foreach (var profile in LodProfile.All)
            {
                var totals = new List<int>(); int batches = 0, items = 0, worst = 0; Vec2 heavy = default;
                foreach (var (p, yaw) in points)
                {
                    var view = View(p, map.Grid.Elevation(p), yaw, 20f / 9f, profile.ShadowDistance*.75f);
                    for(int i=0;i<view.Planes.Length;i++)view.Planes[i].D+=profile==LodProfile.Low?3f:2f;
                    var counter = new Counter { Catalog = catalog };
                    stream.Nature.Visit(view, profile, counter);
                    stream.Props.Visit(view, profile, counter);
                    int land = 0, houses = 0;
                    for (int n = 0; n < MapData.ChunksNorth; n++)
                        for (int e = 0; e < MapData.ChunksEast; e++)
                            if (Vec2.Distance(p, new Vec2(-1280 + e * 256 + 128, -960 + n * 256 + 128)) < profile.Land + 181) land += 1200;
                    foreach (var h in map.Village) { float d = Vec2.Distance(h.Position, p); if (d < profile.BuildingFar) houses += d < profile.BuildingLod ? 2400 : 1050; }
                    totals.Add(counter.Triangles + land / 3 + houses / 2 + creatures + playerBase + water);
                    if (totals[^1] > worst) { worst = totals[^1]; heavy = p; }
                    batches = Math.Max(batches, counter.Batches.Count);
                    items = Math.Max(items, counter.Items);
                }
                totals.Sort();
                TestContext.WriteLine($"{profile.Name}: медиана {totals[totals.Count / 2]:N0}, 95% {totals[totals.Count * 95 / 100]:N0}, максимум {totals[^1]:N0}; пачек до {batches}, объектов до {items}; тяжелее всего у {heavy.X:0}; {heavy.Z:0}");
                Assert.That(totals[totals.Count * 95 / 100], Is.LessThan(profile == LodProfile.Low ? 210000 : 250000), profile.Name);
                Assert.That(totals[^1],Is.LessThanOrEqualTo(250000),profile.Name + " sampled maximum");
            }
        }

        [Test]
        public void TrailBudgetCatalogContainsVerifiedModelsExactlyOnce()
        {
            var map = TestMap.Fresh();
            var catalog = new Catalog(map);
            var expected = new Dictionary<string,int[]>
            {
                ["KD_TR_TornDryingNet"] = new[] { 3554, 1532, 554 },
                ["KD_TR_SpentBeacon"] = new[] { 1210, 914, 504 },
                ["KD_TR_BrokenBier"] = new[] { 996, 524, 388 }
            };
            foreach (var kv in expected)
            {
                int i = catalog.IndexOf(kv.Key);
                Assert.That(i, Is.GreaterThanOrEqualTo(0), kv.Key);
                CollectionAssert.AreEqual(kv.Value, catalog.Triangles[i], kv.Key);
                Assert.AreEqual(1, map.AssetNames.Count(n => n == kv.Key), kv.Key);
                Assert.AreEqual(1, map.Props.Count(p => p.Model == kv.Key), kv.Key);
                Assert.AreEqual(1, catalog.Models.Count(m => m.Name == kv.Key), kv.Key);
            }
        }

        [Test]
        public void OldFordBudgetCatalogContainsVerifiedModelsExactlyOnce()
        {
            var map = TestMap.Fresh();
            var catalog = new Catalog(map);
            var expected = new Dictionary<string,int[]>
            {
                ["KD_OF_SilentBell"] = new[] { 1730, 1134, 564 },
                ["KD_OF_TornLinen"] = new[] { 1378, 744, 224 },
                ["KD_OF_LeftCradle"] = new[] { 868, 592, 428 }
            };
            foreach (var kv in expected)
            {
                int i = catalog.IndexOf(kv.Key);
                Assert.That(i, Is.GreaterThanOrEqualTo(0), kv.Key);
                CollectionAssert.AreEqual(kv.Value, catalog.Triangles[i], kv.Key);
                Assert.AreEqual(1, map.AssetNames.Count(n => n == kv.Key), kv.Key);
                Assert.AreEqual(1, map.Props.Count(p => p.Model == kv.Key), kv.Key);
                Assert.AreEqual(1, catalog.Models.Count(m => m.Name == kv.Key), kv.Key);
            }
        }

        [Test] public void DecorationGovernorPreservesInteractiveObjectsAndNearGrass()
        {
            var map=TestMap.Fresh();
            var catalog=new Catalog(map);
            var g=new FieldDetailGovernor();
            for(int i=0;i<25;i++)g.Observe(170000,93000,.1f);
            Assert.That(g.Scale,Is.EqualTo(FieldDetailGovernor.Minimum).Within(.001f));
            for(int i=0;i<80;i++)g.Observe(50000,93000,.1f);
            Assert.That(g.Scale,Is.EqualTo(1f).Within(.001f));
            var models=new List<FieldModel>{ new FieldModel("Grass",FieldClass.Grass,.5f,.3f),new FieldModel("Chest",FieldClass.LargeProp,1f,.5f) };
            var field=new Field(models);
            field.Add(FieldItem.Place(0,0,0,0,0,1,1));
            field.Add(FieldItem.Place(0,19,0,0,0,1,2));
            field.Add(FieldItem.Place(1,19,0,0,0,1,3));
            var view=new FieldView{X=0,Y=0,Z=0,Planes=new ClipPlane[0],DetailScale=FieldDetailGovernor.Minimum};
            var sink=new Keys();field.Visit(view,LodProfile.Low,sink);
            Assert.IsTrue(sink.Found.Contains(1UL));Assert.IsFalse(sink.Found.Contains(2UL));Assert.IsTrue(sink.Found.Contains(3UL));
            var masked=FieldItem.Place(0,1,0,1,0,1,4);masked.StaticCovered=true;field.Add(masked);
            field.ResetCoverage();sink.Found.Clear();field.Visit(view,LodProfile.Low,sink);
            Assert.IsFalse(sink.Found.Contains(4UL),"камень не прорастает травой после загрузки");
            var rev=field.Revision;field.SetState(3,FieldItem.Hidden);Assert.That(field.Revision,Is.GreaterThan(rev));
            rev=field.Revision;field.SetState(3,FieldItem.Hidden);Assert.AreEqual(rev,field.Revision);
        }
        sealed class Keys : IFieldSink
        {
            public readonly List<ulong> Found=new List<ulong>();
            public void Draw(in FieldItem item,FieldModel model,int lod,float fade,float distance)=>Found.Add(item.Key);
        }

        [Test]
        public void ChunksFollowTheCamera()
        {
            var map = TestMap.Fresh();
            var catalog = new Catalog(map);
            var stream = new FieldStreamer(map, catalog.Models, catalog.IndexOf);
            float range = LodProfile.Medium.MaxRange + 24f;
            int most = 0;
            for (float x = -900; x <= 900; x += 20)
            {
                var p = new Vec2(x, 0);
                for (int guard = 0; !stream.Update(p, range, 1); guard++) Assert.That(guard, Is.LessThan(30));
                most = Math.Max(most, stream.LoadedChunks);
            }
            Assert.That(most, Is.InRange(4, 12), "вокруг игрока, а не вся карта");
            Assert.That(map.LoadedCount, Is.LessThanOrEqualTo(12), "данные далёких чанков выгружены");
        }

        [Test]
        public void HarvestAndLootChangeTheField()
        {
            var map = TestMap.Fresh();
            var catalog = new Catalog(map);
            var stream = new FieldStreamer(map, catalog.Models, catalog.IndexOf);
            var s = Game.New();
            stream.Bind(s);
            stream.Update(s.Hero.Position, 100, 20);
            var trees = new List<VhmpRecord>();
            map.Nearby(s.Hero.Position, 60, trees, null);
            var tree = trees[0];
            HarvestResult r;
            do r = s.HitTree(tree.Id, map.NameOf(tree), tree.Scale); while (!r.Finished);
            stream.OnHarvest(tree.Id, r.State);
            Assert.IsTrue(stream.Nature.TryGet(tree.Id.Key, out var item));
            Assert.AreEqual(FieldItem.Changed, item.State);

            int log = stream.PropTable.FindIndex(p => p.Model == "Fallen_Log_01"), chest = stream.PropTable.FindIndex(p => p.Model == "Chest_01" && p.HasLoot);
            foreach (int i in new[] { log, chest }) { s.TakeLoot(stream.PropTable[i].Id, stream.PropTable[i].LootTable); stream.RefreshProp(i); }
            stream.Props.TryGet(FieldStreamer.PropKey(log), out var gone); stream.Props.TryGet(FieldStreamer.PropKey(chest), out var open);
            Assert.AreEqual(FieldItem.Hidden, gone.State);
            Assert.AreEqual(FieldItem.Changed, open.State);

            // После сохранения и загрузки картина та же, хотя чанки прочитаны заново.
            var loaded = SaveCodec.Decode(SaveCodec.Encode(s), new GameConfig(), map.Grid);
            stream.Bind(loaded);
            stream.Update(s.Hero.Position, 100, 20);
            stream.Nature.TryGet(tree.Id.Key, out item); stream.Props.TryGet(FieldStreamer.PropKey(log), out gone);
            Assert.AreEqual(FieldItem.Changed, item.State);
            Assert.AreEqual(FieldItem.Hidden, gone.State);
            // Новая партия ничего не помнит о прошлой.
            stream.Bind(Game.New());
            stream.Update(s.Hero.Position, 100, 20);
            stream.Nature.TryGet(tree.Id.Key, out item); stream.Props.TryGet(FieldStreamer.PropKey(log), out gone);
            Assert.AreEqual(FieldItem.Normal, item.State);
            Assert.AreEqual(FieldItem.Normal, gone.State);
        }

        [Test]
        public void GrassUnderBuildingsIsHidden()
        {
            var map = TestMap.Fresh();
            var catalog = new Catalog(map);
            var stream = new FieldStreamer(map, catalog.Models, catalog.IndexOf);
            var s = Game.New();
            stream.Bind(s);
            stream.Update(map.Camps[0].Position, 100, 20);
            int Visible(Vec2 at, float radius)
            {
                var sink = new Near { Center = at, Radius = radius };
                stream.Nature.Visit(new FieldView { X = at.X, Y = map.Elevation(at), Z = at.Z, Planes = new ClipPlane[0] }, LodProfile.High, sink);
                return sink.Count;
            }
            var heart = Game.Heart(s, map);
            int before = Visible(heart.Position, 1.4f);
            stream.OnBuildingsChanged(heart);
            Assert.AreEqual(0, Visible(heart.Position, 1.4f));
            s.DamageBuilding(heart, 9999);
            stream.OnBuildingsChanged(heart);
            Assert.AreEqual(before, Visible(heart.Position, 1.4f), "после сноса трава возвращается");
        }

        [Test]
        public void CellFilteredCoverageEqualsExactReference()
        {
            // Горизонтальный охват в старом и новом коде один и тот же: выбранные клетки 32 м.
            // Проверяем повёрнутые пятна, поля по обе стороны границы, мёртвые дома и снятие покрытия.
            var models = new List<FieldModel>();
            for (int c = 0; c < 11; c++) models.Add(new FieldModel("test_" + c, (FieldClass)c, 1f, .2f));
            var field = new Field(models);
            var items = new List<FieldItem>();
            var buildings = new List<Building>();
            var rng = new Rng(7913);
            int id = 1;
            foreach (var type in new[] { BuildingType.Hut, BuildingType.Palisade, BuildingType.Farm, BuildingType.Storage })
            {
                for (int i = 0; i < 40; i++)
                {
                    var b = new Building(id++, BuildingDef.Get(type), new Vec2(rng.Range(-80f, 80f), rng.Range(-80f, 80f)), 0f, rng.Range(0f, 360f));
                    if (i % 7 == 0) b.Health = 0;
                    buildings.Add(b);
                }
            }
            // У самого края клеток и ровно на границе расчистки.
            var edge = new Building(id++, BuildingDef.Get(BuildingType.Hut), new Vec2(32.01f, -32.01f), 0f, 33f);
            buildings.Add(edge);
            void Add(Vec2 p, int model)
            {
                var item = FieldItem.Place((ushort)model, p.X, p.Z, 1f, 40f, 1f, (ulong)items.Count + 1);
                item.StaticCovered = items.Count % 17 == 0;
                field.Add(item); items.Add(item);
            }
            for (int i = 0; i < 12000; i++) Add(new Vec2(rng.Range(-92f, 92f), rng.Range(-92f, 92f)), i % models.Count);
            foreach (float margin in new[] { -.0001f, 0f, .25f, .5499f, .55f, .5501f, .551f, 1.2f, 1.201f })
                Add(edge.Footprint.Point(1f, .17f) + edge.Footprint.Right * margin, (int)FieldClass.Grass);
            bool Expected(FieldItem item)
            {
                var cls = models[item.Model].Class;
                return cls >= FieldClass.Grass && cls <= FieldClass.SmallProp && cls != FieldClass.Rock &&
                    buildings.Any(b => b.IsAlive && b.Footprint.Distance(item.Position) < Field.Gap(cls));
            }
            void Verify()
            {
                uint before = field.Revision;
                field.Cover(default, 145f, buildings);
                uint changes = 0;
                foreach (var item in items)
                {
                    Assert.IsTrue(field.TryGet(item.Key, out var got));
                    bool want = Expected(item);
                    Assert.AreEqual(want, got.Covered, "key " + item.Key);
                    Assert.AreEqual(item.StaticCovered, got.StaticCovered, "static mask");
                    if (before == (uint)items.Count && want) changes++;
                }
                if (before == (uint)items.Count) Assert.AreEqual(before + changes, field.Revision);
                before = field.Revision;
                field.Cover(default, 145f, buildings);
                Assert.AreEqual(before, field.Revision, "повторная обработка без изменений");
            }
            Verify();
            foreach (var b in buildings) if (b.Id % 3 == 0) b.Health = 0;
            edge.Shift(new Vec2(-32.01f, 32.01f), 0f, 247f);
            Verify();
            buildings.Clear();
            Verify();
        }

        sealed class Near : IFieldSink
        {
            public Vec2 Center; public float Radius; public int Count;
            public void Draw(in FieldItem item, FieldModel model, int lod, float fade, float distance) { if (Vec2.Distance(item.Position, Center) < Radius) Count++; }
        }
    }
}
