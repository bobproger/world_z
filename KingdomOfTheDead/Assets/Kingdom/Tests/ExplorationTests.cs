using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class ExplorationTests
    {
        [Test] public void SitesPreserveOldVillageAndAreDry()
        {
            var map = TestMap.Fresh();
            var original = SettlementBuilding.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(TestMap.Folder,"Settlement_Buildings.csv")));
            Vec2 sum = new Vec2(0,0);
            foreach(var h in original) sum += h.Position;
            Assert.That(Vec2.Distance(sum*(1f/original.Count),map.VillageCenter),Is.LessThan(.001f));
            Assert.AreEqual(6,map.ExplorationSites.Count);
            Assert.AreEqual(original.Count+6,map.Village.Count);
            foreach(var site in map.ExplorationSites)
            {
                Assert.IsFalse(map.IsWater(site.Position),site.Name);
                Assert.That(Vec2.Distance(site.Position,map.VillageCenter),Is.GreaterThan(150));
                Assert.IsTrue(map.Props.Any(p=>p.Id.StartsWith(site.Id+"-") && p.HasLoot),site.Name);
            }
            foreach(var h in map.Village.Skip(original.Count))
            {
                Assert.IsFalse(map.IsWater(h.Entry),h.Id);
                Assert.IsTrue(map.OverlapsExploration(h.Footprint),h.Id);
            }
        }

        [Test] public void NewLootIsUniqueAndCannotBeCollectedTwice()
        {
            var map=TestMap.Fresh();
            var ids=new HashSet<string>();
            foreach(var p in map.Props.Concat(map.Furniture).Concat(map.Stains)) Assert.IsTrue(ids.Add(p.Id),p.Id);
            var extra=map.Props.Where(p=>p.Id.StartsWith("KD-E-") && p.HasLoot).ToList();
            Assert.That(extra.Count,Is.GreaterThanOrEqualTo(20));
            var p0=extra.First(p=>p.LootTable=="wood");
            var bag=new Inventory(20);
            var ledger=new LootLedger(42);
            Assert.That(ledger.Take(p0.Id,p0.LootTable,bag,out var left).Count,Is.GreaterThan(0));
            Assert.IsFalse(left);
            Assert.IsEmpty(ledger.Take(p0.Id,p0.LootTable,bag,out left));
        }

        [Test] public void NewMapPinsHavePersistentFog()
        {
            var map=TestMap.Fresh();
            var fog=new ExplorationMap();
            var site=map.ExplorationSites[0];
            Assert.IsFalse(fog.IsSeen(site.Position));
            fog.Reveal(site.Position);
            Assert.IsTrue(fog.IsSeen(site.Position));
            var restored=new ExplorationMap();
            restored.Decode(fog.Encode());
            Assert.IsTrue(restored.IsSeen(site.Position));
            Assert.IsFalse(restored.IsSeen(map.ExplorationSites[1].Position));
        }
    }
}
