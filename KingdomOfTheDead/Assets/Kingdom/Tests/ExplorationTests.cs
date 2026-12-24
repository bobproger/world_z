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
            Assert.AreEqual(9+7,map.ExplorationSites.Count);
            Assert.AreEqual(original.Count+6+5,map.Village.Count);
            foreach(var site in map.ExplorationSites)
            {
                Assert.IsFalse(map.IsWater(site.Position),site.Name);
                Assert.IsTrue(map.Grid.IsRoute(site.Position),site.Name);
                Assert.That(site.Description.Length, Is.GreaterThan(10),site.Name);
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

        [Test] public void StoryInspectionIsLocalAndDoesNotCreateLoot()
        {
            var map=TestMap.Fresh();var session=Game.New();
            var prop=map.Props.Find(p=>p.Model=="KD_ShrineRuin");
            Assert.IsNotNull(prop);
            Assert.AreEqual(PropKind.Inspect,MapData.KindOf(prop));
            string message=null;
            session.Message += text=>message=text;
            var act=new Interactor(map);
            session.Hero.Position=prop.Position+new Vec2(0,-2.0f);
            session.Hero.Elevation=prop.Elevation;session.Hero.Yaw=0;
            Assert.IsTrue(act.Use(session,new Interaction(InteractionKind.Inspect,MapData.TitleOf(prop.Model),"Осмотреть",prop.Position,prop.Elevation,prop)));
            Assert.That(message,Does.Contain("Алтарь"));
            Assert.IsFalse(session.Loot.IsOpened(prop.Id));
        }

        [Test] public void ArrivalAnnouncesNewLocationOnlyOnce()
        {
            var map=TestMap.Fresh();var s=Game.New();s.Folk.Enter(map);
            var site=map.ExplorationSites.Find(x=>x.Id=="KD-E-GR");
            int notices=0;s.Message+=m=>{if(m.Contains(site.Name))notices++;};
            s.Hero.Position=site.Position;s.Hero.Elevation=site.Elevation;
            s.Tick(.1f); s.Tick(.1f);
            Assert.AreEqual(1,notices);Assert.IsTrue(s.Explored.IsSeen(site.Position));
            var save=SaveCodec.Decode(SaveCodec.Encode(s),s.Config,map.Grid);
            save.Folk.Enter(map);save.Message+=m=>{if(m.Contains(site.Name))notices++;};
            save.Tick(.1f);
            Assert.AreEqual(1,notices,"сохранённая разведка не объявляется повторно");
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
            var east=map.ExplorationSites[12].Position;
            restored.Reveal(east);
            var again=new ExplorationMap(); again.Decode(restored.Encode());
            Assert.IsTrue(again.IsSeen(east) && again.IsSeen(site.Position));
            // Запись старой игры: сорок клеток в строке.
            var bits=new byte[150]; int cell=12*40+17; bits[cell>>3]|=(byte)(1<<(cell&7));
            var past=new ExplorationMap(); past.Decode(System.Convert.ToBase64String(bits));
            Assert.AreEqual(1,past.SeenCount); Assert.IsTrue(past.IsSeen(17,12));
            Assert.IsFalse(restored.IsSeen(map.ExplorationSites[1].Position));
        }
    }
}
