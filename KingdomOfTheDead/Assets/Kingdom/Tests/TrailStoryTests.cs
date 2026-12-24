using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class TrailStoryTests
    {
        static readonly string[] Names = { "KD_TR_TornDryingNet","KD_TR_SpentBeacon","KD_TR_BrokenBier" };

        sealed class WithoutTrail : IMapFiles
        {
            readonly IMapFiles _files;
            public WithoutTrail(IMapFiles files) { _files=files; }
            public byte[] Bytes(string n)=>_files.Bytes(n);
            public string Text(string n)=>n=="TrailSites_Props.csv"? null : _files.Text(n);
        }

        [Test]
        public void TrailStoryUsesOneLayerAndDoesNotChangeSitesOrLoot()
        {
            var old = new MapData(new WithoutTrail(TestMap.Files));
            var map = TestMap.Fresh();
            var newProps=map.Props.Where(p=>Names.Contains(p.Model)).ToArray();
            Assert.AreEqual(3,newProps.Length);
            Assert.AreEqual(3,map.Props.Count-old.Props.Count);
            CollectionAssert.AreEqual(old.ExplorationSites.Select(p=>p.Id).ToArray(),map.ExplorationSites.Select(p=>p.Id).ToArray());
            CollectionAssert.AreEqual(old.Village.Select(h=>h.Id).ToArray(),map.Village.Select(h=>h.Id).ToArray());
            CollectionAssert.AreEqual(old.Props.Where(p=>p.HasLoot).Select(p=>p.Id).ToArray(),map.Props.Where(p=>p.HasLoot).Select(p=>p.Id).ToArray());
            Assert.AreEqual(map.Props.Count,map.Props.Select(x=>x.Id).Distinct().Count());
            foreach(var p in newProps)
            {
                Assert.AreEqual(PropKind.Inspect,MapData.KindOf(p),p.Id);
                Assert.IsFalse(p.HasLoot,p.Id);
                Assert.AreNotEqual("Находка",MapData.TitleOf(p.Model),p.Id);
                Assert.That(MapData.StoryClue(p.Model).Length,Is.GreaterThan(20));
                Assert.AreEqual(FieldClass.LargeProp,Field.ClassOf("prop",p.Model),p.Id);
                Assert.IsTrue(map.ExplorationSites.Any(s=>p.Id.StartsWith(s.Id+"-TR")),p.Id);
            }
            Assert.AreNotEqual(old.NetworkFingerprint,map.NetworkFingerprint,"clients with different static map versions must not pair");
            var models=newProps.Select(p=>new FieldModel(p.Model,Field.ClassOf("prop",p.Model),2f,MapData.SolidRadius(p.Model))).ToList();
            var stream=new FieldStreamer(map,models,name=>models.FindIndex(m=>m.Name==name));
            Assert.AreEqual(3,stream.Props.Count,"Only one instance of each new story mesh.");
            Assert.AreEqual(3,stream.PropTable.Count(p=>Names.Contains(p.Model)));
        }

        static bool Walkable(MapData map,List<Obstacle> solids,Vec2 p)
        {
            if (map.IsWater(p) || map.Grid.SlopeDegrees(p)>42f || !PlanningGrid.InBounds(p)) return false;
            if (solids.Any(o=>Vec2.Distance(p,o.Position)<o.Radius+.38f)) return false;
            foreach(var h in map.Village)
                if(h.Footprint.Distance(p)<.38f) return false;
            return true;
        }

        [Test]
        public void TrailStoryApproachesAreDryAndOldLootRoutesRemainOpen()
        {
            var map = TestMap.Fresh();
            var old = new MapData(new WithoutTrail(TestMap.Files));
            foreach(var p in map.Props.Where(x=>Names.Contains(x.Model)))
            {
                var site=map.ExplorationSites.Single(s=>p.Id.StartsWith(s.Id+"-TR"));
                Assert.IsFalse(map.IsWater(p.Position),p.Id);
                Assert.That(MathF.Abs(map.Grid.Elevation(p.Position)-p.Elevation),Is.LessThan(.21f),p.Id+" ground");
                float radius=MapData.SolidRadius(p.Model);
                var obstacles=new List<Obstacle>(); map.Obstacles(site.Position,29f,obstacles);
                var existing=new List<Obstacle>(); old.Obstacles(site.Position,29f,existing);
                Assert.IsTrue(obstacles.Any(o=>o.Kind==PlacementError.Prop && Vec2.Distance(o.Position,p.Position)<.005f && MathF.Abs(o.Radius-radius)<.001f),p.Id+" not a real obstacle");
                Assert.IsFalse(existing.Any(o=>Vec2.Distance(o.Position,p.Position)<o.Radius+radius-.05f),p.Id+" overlaps existing obstacle");
                Assert.IsFalse(map.Village.Any(h=>h.Footprint.Distance(p.Position)<radius+.38f),p.Id+" obstructs building");
                var nav=new GridNav(site.Position,26f,.25f,v=>Walkable(map,obstacles,v));
                var oldNav=new GridNav(site.Position,26f,.25f,v=>Walkable(old,existing,v));
                var axis=Vec2.FromYaw(-p.YawDeg); float distance=radius+.70f;
                foreach(float side in new[]{-1f,1f})
                {
                    var at=p.Position+axis*(distance*side);
                    Assert.IsTrue(Walkable(map,obstacles,at),p.Id+" blocked approach "+side);
                    Assert.IsTrue(nav.Connected(site.Position,at,.35f),p.Id+" inaccessible approach "+side);
                    var s=GameSession.Begin(new GameConfig(),7,map);
                    s.Hero.Position=at;s.Hero.Elevation=map.Grid.Elevation(at);s.Hero.Yaw=(p.Position-at).Yaw;
                    var a=new Interactor(map).Find(s);
                    Assert.AreEqual(InteractionKind.Inspect,a.Kind,p.Id+" selected kind side "+side);
                    Assert.AreEqual(p.Id,a.Prop.Id,p.Id+" selected on approach side "+side);
                }
                // Old targets (loot and blueprint) that were reachable from this site's original marker
                // must remain reachable after adding the conservative radius. Do not claim baseline NPC routing.
                foreach(var q in old.Props.Where(x=>x.Id.StartsWith(site.Id+"-") && x.HasLoot || x.Id.StartsWith("KD-BP-") && Vec2.Distance(x.Position,site.Position)<20f))
                {
                    float reach=1.55f+MapData.SolidRadius(q.Model)*q.Scale;
                    if(oldNav.Connected(site.Position,q.Position,reach))
                        Assert.IsTrue(nav.Connected(site.Position,q.Position,reach),p.Id+" old target obstructed "+q.Id);
                }
            }
        }

        [Test]
        public void TrailStoryInspectShowsClueWithoutLootOrInventoryChange()
        {
            var map=TestMap.Fresh();
            var s=GameSession.Begin(new GameConfig(),7,map);
            var interactor=new Interactor(map);
            foreach(var p in map.Props.Where(x=>Names.Contains(x.Model)))
            {
                string message=null;
                void OnMessage(string text)=>message=text;
                s.Message+=OnMessage;
                var before=Enumerable.Range(0,s.Bag.SlotCount).Select(i=>(s.Bag[i].Item,s.Bag[i].Count)).ToArray();
                s.Hero.Position=p.Position+Vec2.FromYaw(-p.YawDeg)*(MapData.SolidRadius(p.Model)+.70f);
                s.Hero.Elevation=map.Grid.Elevation(s.Hero.Position); s.Hero.Yaw=(p.Position-s.Hero.Position).Yaw;
                for(int j=0;j<2;j++)
                {
                    Assert.IsTrue(interactor.Use(s,new Interaction(InteractionKind.Inspect,MapData.TitleOf(p.Model),"Осмотреть",p.Position,p.Elevation,p)));
                    Assert.AreEqual(MapData.StoryClue(p.Model),message,p.Id);
                    Assert.IsFalse(s.Loot.IsOpened(p.Id),p.Id);
                }
                CollectionAssert.AreEqual(before,Enumerable.Range(0,s.Bag.SlotCount).Select(i=>(s.Bag[i].Item,s.Bag[i].Count)).ToArray());
                s.Message-=OnMessage;
            }
        }
    }
}
