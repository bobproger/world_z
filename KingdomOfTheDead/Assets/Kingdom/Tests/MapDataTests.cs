using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class MapDataTests
    {
        [Test]
        public void EveryChunkLoadsWithUniqueIds()
        {
            var map = TestMap.Shared;
            int chunks = 0, trees = 0, rocks = 0, plants = 0, shrubs = 0, freshTrees = 0, freshRocks = 0, freshPlants = 0;
            var ids = new HashSet<ulong>();
            var cleared = new HashSet<string>();
            var csv = new Csv(System.IO.File.ReadAllText(System.IO.Path.Combine(TestMap.Folder, "Cleared_Entities.csv")));
            for (int i = 0; i < csv.Rows.Count; i++) cleared.Add(csv.Str(i, "id"));
            for (int n = 0; n < MapData.ChunksNorth; n++)
                for (int e = 0; e < MapData.ChunksEast; e++)
                {
                    var c = map.Chunk(e, n);
                    if (c == null) continue;
                    chunks++;
                    foreach (var set in new[] { c.Trees, c.Rocks, c.Plants })
                        foreach (var r in set)
                        {
                            Assert.IsTrue(ids.Add(r.Id.Key), "повтор ID " + r.Id);
                            Assert.AreEqual(VhmpChunk.Name(e, n), VhmpChunk.NameAt(r.East, r.North), "запись лежит в своём чанке");
                            Assert.IsFalse(cleared.Contains(r.Id.ToString()), "расчищенный объект вернулся: " + r.Id);
                        }
                    foreach (var t in c.Trees) { Assert.IsTrue(t.IsHarvestableTree && t.Id.IsTree); Assert.That(map.SpeciesOf(t).Trunk, Is.GreaterThan(0)); }
                    foreach (var r in c.Rocks) Assert.IsTrue(r.Id.IsRock);
                    // Всё, что посажено на новых землях, имеет свои номера.
                    foreach (var r in c.Trees) if (r.Id.Number > 20000) freshTrees++; else trees++;
                    foreach (var r in c.Rocks) if (r.Id.Number > 2000) freshRocks++; else rocks++;
                    foreach (var r in c.Plants) if (r.Id.Number > 500000) freshPlants++; else plants++;
                    shrubs += c.Shrubs.Count;
                }
            Assert.That(chunks, Is.GreaterThan(54 + 60));
            TestContext.WriteLine($"новые земли: деревьев {freshTrees}, камней {freshRocks}, растений {freshPlants}, всего кустов {shrubs}");
            Assert.That(freshTrees, Is.InRange(15000, 40000)); Assert.That(freshRocks, Is.InRange(600, 2000)); Assert.That(freshPlants, Is.GreaterThan(50000));
            Assert.AreEqual(18270, trees);
            Assert.AreEqual(501, rocks);
            Assert.AreEqual(143875, trees + rocks + plants);
            Assert.That(shrubs, Is.GreaterThan(3250 + 3000));
            Assert.AreEqual(87, cleared.Count);
        }

        [Test]
        public void EntityIdsSurviveText()
        {
            foreach (string s in new[] { "VH-BU-000001", "VH-FE-123456", "VH-RP-000042", "VH-RP-V5-00042", "VH-T07431", "VH-RO-000501" })
            {
                Assert.IsTrue(EntityId.TryParse(s, out var id), s);
                Assert.AreEqual(s, id.ToString());
            }
            Assert.IsTrue(EntityId.TryParse("VH-T07431", out var tree) && tree.IsTree);
            foreach (string s in new[] { "", null, "VH-T1", "VH-T0743x", "VH-ZZ-000001", "VH-RP-V5-000042" }) Assert.IsFalse(EntityId.TryParse(s, out _), s);
        }

        [Test]
        public void HeightsAgreeWithPlacements()
        {
            var map = TestMap.Shared;
            Assert.That(map.Grid.Elevation(map.Start.Position), Is.EqualTo(map.Start.Elevation).Within(0.03));
            foreach (var c in map.Camps) Assert.That(map.Grid.Elevation(c.Position), Is.EqualTo(c.Elevation).Within(0.05), c.Name);
            // Деревья стоят на рельефе: сетка 2 м не должна расходиться с посадкой больше чем на полметра.
            int far = 0, total = 0;
            for (int n = 0; n < MapData.ChunksNorth; n++)
                for (int e = 0; e < MapData.ChunksEast; e++)
                    foreach (var t in map.Chunk(e, n)?.Trees ?? new VhmpRecord[0]) { total++; if (System.Math.Abs(map.Grid.Elevation(t.Position) - t.Elevation) > 0.5f) far++; }
            Assert.That(far / (float)total, Is.LessThan(0.01f), $"{far} из {total}");
        }

        [Test]
        public void StartIsDryForestNearResources()
        {
            var map = TestMap.Shared;
            var p = map.Start.Position;
            Assert.IsFalse(map.IsWater(p));
            Assert.IsTrue(map.Grid.IsRoute(p));
            var trees = new List<VhmpRecord>(); var rocks = new List<VhmpRecord>();
            map.Nearby(p, 60, trees, null);
            map.Nearby(p, 80, null, rocks);
            Assert.That(trees.Count, Is.GreaterThan(30));
            Assert.That(rocks.Count, Is.GreaterThan(3));
        }

        [Test]
        public void InteractivePropsHaveKnownLoot()
        {
            var map = TestMap.Shared;
            int loot = 0;
            foreach (var list in new[] { map.Props, map.Furniture })
                foreach (var p in list)
                {
                    if (!p.Interactive) continue;
                    if(MapData.KindOf(p)==PropKind.Blueprint) { Assert.NotNull(ResearchDef.ForProp(p.Id));continue; }
                    loot++;
                    Assert.IsTrue(LootTables.IsKnown(p.LootTable), p.Id + ": " + p.LootTable);
                    var kind = MapData.KindOf(p);
                    Assert.IsTrue(kind == PropKind.Container || kind == PropKind.Pickup || kind == PropKind.Water, p.Id + " " + kind);
                    Assert.AreNotEqual("Находка", MapData.TitleOf(p.Model), p.Model);
                }
            Assert.That(loot, Is.GreaterThanOrEqualTo(224 + 20));
        }

        [Test]
        public void ChunkParserRejectsDamage()
        {
            Assert.Throws<System.FormatException>(() => VhmpChunk.Parse(new byte[5]));
            Assert.Throws<System.FormatException>(() => VhmpChunk.Parse(new byte[] { (byte)'V', (byte)'H', (byte)'M', (byte)'P', 1, 0, 28, 0, 2, 0, 0, 0 }));
            Assert.Throws<System.FormatException>(() => VhmpChunk.Parse(new byte[] { (byte)'V', (byte)'H', (byte)'M', (byte)'P', 2, 0, 28, 0, 0, 0, 0, 0 }));
        }

        [Test]
        public void MapPictureHasLandAndSea()
        {
            var map = TestMap.Shared;
            var px = MapPainter.Paint(map.Grid, map.Village, 256, 192);
            Assert.AreEqual(256 * 192 * 4, px.Length);
            int sea = 0, land = 0;
            for (int i = 0; i < px.Length; i += 4) { if (px[i + 2] > px[i]) sea++; else land++; }
            Assert.That(sea, Is.GreaterThan(5000));
            Assert.That(land, Is.GreaterThan(5000));
        }
    }
}
