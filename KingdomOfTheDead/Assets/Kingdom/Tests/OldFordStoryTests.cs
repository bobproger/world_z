using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;
namespace Kotd.Tests
{
    public sealed class OldFordStoryTests
    {
        static readonly string[] Names={"KD_OF_SilentBell","KD_OF_TornLinen","KD_OF_LeftCradle"};
        sealed class Before : IMapFiles
        {
            readonly IMapFiles _f;
            public Before(IMapFiles f){_f=f;}
            public byte[] Bytes(string n)=>_f.Bytes(n);
            public string Text(string n)=>n=="OldFord_Props.csv"?null:_f.Text(n);
        }
        [Test]
        public void OldFordAddsExactlyThreeLocalInspectPropsAndNoRewards()
        {
            var old=new MapData(new Before(TestMap.Files)); var map=TestMap.Fresh();
            var added=map.Props.Where(p=>Names.Contains(p.Model)).ToArray();
            CollectionAssert.AreEqual(new[]{"VH-OF-01","VH-OF-02","VH-OF-03"},added.Select(p=>p.Id));
            Assert.AreEqual(old.Props.Count+3,map.Props.Count);
            Assert.AreEqual(map.Props.Count,map.Props.Select(p=>p.Id).Distinct().Count());
            CollectionAssert.AreEqual(old.Props.Where(p=>p.HasLoot).Select(p=>p.Id),map.Props.Where(p=>p.HasLoot).Select(p=>p.Id));
            CollectionAssert.AreEqual(old.Furniture.Select(p=>p.Id),map.Furniture.Select(p=>p.Id));
            CollectionAssert.AreEqual(old.Village.Select(p=>p.Id),map.Village.Select(p=>p.Id));
            CollectionAssert.AreEqual(old.ExplorationSites.Select(p=>p.Id),map.ExplorationSites.Select(p=>p.Id));
            Assert.AreNotEqual(old.NetworkFingerprint,map.NetworkFingerprint);
            var models=added.Select(p=>new FieldModel(p.Model,Field.ClassOf("prop",p.Model),2f,MapData.SolidRadius(p.Model))).ToList();
            var stream=new FieldStreamer(map,models,n=>models.FindIndex(m=>m.Name==n));
            Assert.AreEqual(3,stream.Props.Count);
            Assert.AreEqual(3,stream.PropTable.Count(p=>Names.Contains(p.Model)));
            var session=GameSession.Begin(new GameConfig(),7,map);
            var interactor=new Interactor(map);
            string message=null; session.Message+=s=>message=s;
            foreach(var p in added)
            {
                Assert.IsFalse(p.HasLoot);
                Assert.AreEqual(PropKind.Inspect,MapData.KindOf(p),p.Id);
                Assert.AreEqual(FieldClass.LargeProp,Field.ClassOf("prop",p.Model),p.Id);
                var before=Enumerable.Range(0,session.Bag.SlotCount).Select(i=>(session.Bag[i].Item,session.Bag[i].Count)).ToArray();
                for(int i=0;i<2;i++)
                {
                    Assert.IsTrue(interactor.Use(session,new Interaction(InteractionKind.Inspect,MapData.TitleOf(p.Model),"Осмотреть",p.Position,p.Elevation,p)));
                    Assert.AreEqual(MapData.StoryClue(p.Model),message);
                    Assert.IsFalse(session.Loot.IsOpened(p.Id));
                }
                CollectionAssert.AreEqual(before,Enumerable.Range(0,session.Bag.SlotCount).Select(i=>(session.Bag[i].Item,session.Bag[i].Count)));
            }
        }
        static bool Ground(MapData m,List<Obstacle> solids,Vec2 v) =>
            PlanningGrid.InBounds(v) && !m.IsWater(v) && m.Grid.SlopeDegrees(v)<=42f &&
            !solids.Any(o=>Vec2.Distance(v,o.Position)<o.Radius+.38f);
        static bool Outside(MapData m,List<Obstacle> solids,Vec2 v) =>
            Ground(m,solids,v)&& !m.Village.Any(h=>h.Footprint.Distance(v)<.38f);
        static IEnumerable<Vec2> Samples(Vec2 center,float reach)
        {
            yield return center;
            for(float r=.45f;r<=reach+.001f;r+=.3f)
                for(int i=0;i<24;i++)yield return center+Vec2.FromYaw(i*15f)*r;
        }
        static Interaction Face(GameSession s,Interactor i,Vec2 at,float y,Vec2 target)
        {s.Hero.Position=at;s.Hero.Elevation=y;s.Hero.Yaw=(target-at).Yaw;return i.Find(s);}
        static bool SegmentClear(Vec2 a,Vec2 b,Vec2 c,float r)
        {
            var d=b-a;
            float t=d.Length>0.0001f?Num.Clamp(Vec2.Dot(c-a,d)/(d.Length*d.Length),0f,1f):0f;
            return Vec2.Distance(a+d*t,c)>=r;
        }

        [Test]
        public void OldFordPreservesLocalApproachesAndExistingTargets()
        {
            var old=new MapData(new Before(TestMap.Files)); var map=TestMap.Fresh();
            var oldSession=GameSession.Begin(new GameConfig(),7,old);var newSession=GameSession.Begin(new GameConfig(),7,map);
            var oldInteractor=new Interactor(old);var newInteractor=new Interactor(map);
            foreach(var p in map.Props.Where(x=>Names.Contains(x.Model)))
            {
                float r=MapData.SolidRadius(p.Model);
                Assert.IsFalse(map.IsWater(p.Position),p.Id);
                Assert.That(MathF.Abs(map.Grid.Elevation(p.Position)-p.Elevation),Is.LessThan(.21f),p.Id+" elevation");
                var before=new List<Obstacle>();old.Obstacles(p.Position,30f,before);
                var after=new List<Obstacle>();map.Obstacles(p.Position,30f,after);
                Assert.IsTrue(after.Any(o=>o.Kind==PlacementError.Prop && Vec2.Distance(o.Position,p.Position)<.005f && MathF.Abs(o.Radius-r)<.001f),p.Id);
                Assert.IsFalse(before.Any(o=>Vec2.Distance(o.Position,p.Position)<r+o.Radius-.05f),p.Id+" overlaps obstacle");
                Assert.IsFalse(map.Village.Any(h=>h.Footprint.Distance(p.Position)<r+.38f),p.Id+" overlaps house");
                var origin=Samples(p.Position,13f).Where(v=>Vec2.Distance(v,p.Position)>6f && Outside(old,before,v) && Outside(map,after,v)).FirstOrDefault();
                Assert.IsTrue(Vec2.Distance(origin,p.Position)<13f,p.Id+" no local origin");
                var a=new GridNav(p.Position,22f,.25f,v=>Outside(old,before,v));
                var b=new GridNav(p.Position,22f,.25f,v=>Outside(map,after,v));
                bool Reach(GridNav n,Vec2 v)=>n.Connected(origin,v,.26f);
                // Exact visible approach samples: no proxy collision; choose two opposing sides if the street permits.
                var hands=new List<Vec2>();
                for(int angle=0;angle<360;angle+=15)
                {
                    Vec2 at=p.Position+Vec2.FromYaw(angle)*(r+.70f);
                    if(!Outside(map,after,at)||!Reach(b,at))continue;
                    var act=Face(newSession,newInteractor,at,map.Grid.Elevation(at),p.Position);
                    if(act.Kind==InteractionKind.Inspect&&act.Prop.Id==p.Id)hands.Add(at);
                }
                Assert.IsTrue(hands.Any(x=>hands.Any(y=>Vec2.Distance(x,y)>=1.5f*(r+.70f))),p.Id+" lacks independent approaches");

                bool DoorReach(MapData m,List<Obstacle> solids,GridNav nav,GameSession s,Interactor i,SettlementBuilding h)
                {
                    // Exterior shoulder clearance + actual Door selection.
                    return Samples(h.Door,1.75f).Any(at=>Outside(m,solids,at)&&Reach(nav,at)&&
                        Face(s,i,at,m.Grid.Elevation(at),h.Door).House?.Id==h.Id);
                }
                bool Target(MapData m,List<Obstacle> solids,GridNav nav,GameSession s,Interactor i,Vec2 pos,float elev,float reach,Func<Interaction,bool> match)
                {
                    foreach(var at in Samples(pos,reach))
                    {
                        var h=m.Village.FirstOrDefault(x=>x.Footprint.Contains(at));
                        // Indoors: test available interaction and unchanged exterior route through the original door.
                        // Existing room geometry is unmodified; no claim of physics/navmesh bake here.
                        bool accessible=h==null?
                            Outside(m,solids,at)&&Reach(nav,at):
                            Ground(m,solids,at)&&Interactor.HasDoor(h.Model)&&DoorReach(m,solids,nav,s,i,h);
                        if(!accessible)continue;
                        if(match(Face(s,i,at,h==null?m.Grid.Elevation(at):elev,pos)))return true;
                    }
                    return false;
                }
                int doors=0,loot=0,survivors=0,paths=0;
                foreach(var h in old.Village.Where(x=>Interactor.HasDoor(x.Model)&&Vec2.Distance(x.Door,p.Position)<=16f))
                    if(DoorReach(old,before,a,oldSession,oldInteractor,h))
                    {
                        var nh=map.Village.Single(x=>x.Id==h.Id);
                        Assert.IsTrue(DoorReach(map,after,b,newSession,newInteractor,nh),p.Id+" blocks door "+h.Id);doors++;
                    }
                foreach(var q in old.Props.Concat(old.Furniture).Where(x=>(x.HasLoot||MapData.KindOf(x)==PropKind.Blueprint)&&Vec2.Distance(x.Position,p.Position)<=16f))
                {
                    bool Match(Interaction i)=>i.Prop?.Id==q.Id&&(i.Kind==InteractionKind.Loot||i.Kind==InteractionKind.Blueprint);
                    float reach=1.55f+MapData.SolidRadius(q.Model)*q.Scale;
                    if(Target(old,before,a,oldSession,oldInteractor,q.Position,q.Elevation,reach,Match))
                    {
                        Assert.IsTrue(Target(map,after,b,newSession,newInteractor,q.Position,q.Elevation,reach,Match),p.Id+" blocks loot "+q.Id);loot++;
                    }
                }
                foreach(var v in oldSession.Folk.People.Where(x=>x.Hideout!=null&&Vec2.Distance(x.Position,p.Position)<=16f))
                {
                    bool Match(Interaction i)=>i.Kind==InteractionKind.Survivor&&i.Person?.Def.Id==v.Def.Id;
                    if(Target(old,before,a,oldSession,oldInteractor,v.Position,v.Elevation,2.2f,Match))
                    {
                        Assert.IsTrue(Target(map,after,b,newSession,newInteractor,v.Position,v.Elevation,2.2f,Match),p.Id+" blocks survivor "+v.Def.Id);survivors++;
                    }
                }
                foreach(var hideout in Hideout.All)
                {
                    var path=hideout.Path;
                    for(int i=1;i<path.Length;i++)
                        if(Vec2.Distance(path[i-1],p.Position)<16f||Vec2.Distance(path[i],p.Position)<16f)
                        {
                            Assert.IsTrue(SegmentClear(path[i-1],path[i],p.Position,r+Villager.Radius),p.Id+" blocks escape path "+hideout.Villager);paths++;
                        }
                    if(path.Length>0 && Vec2.Distance(path[path.Length-1],p.Position)<16f && Reach(a,path[path.Length-1]))
                        Assert.IsTrue(Reach(b,path[path.Length-1]),p.Id+" blocks exterior escape route "+hideout.Villager);
                }
                // Compass route endpoints (several local links) preserve previous connectedness.
                int links=0;
                foreach(var v in Samples(p.Position,15f).Where(x=>Vec2.Distance(x,p.Position)>12f && Outside(old,before,x)))
                    if(Reach(a,v)){Assert.IsTrue(Reach(b,v),p.Id+" disconnects nearby route "+v);links++;}
                TestContext.WriteLine($"{p.Id}: {hands.Count} approaches; {doors} old doors, {loot} loot/blueprints, {survivors} survivors, {paths} escape segments, {links} local paths preserved.");
            }
        }
    }
}
