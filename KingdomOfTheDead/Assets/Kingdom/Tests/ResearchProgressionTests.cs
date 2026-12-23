using System;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class ResearchProgressionTests
    {
        [Test] public void AllNineArtifactsAreUniqueReachableAndPersist()
        {
            var map=TestMap.Fresh();
            var s=GameSession.Begin(new GameConfig(),39,map);
            foreach(var r in ResearchDef.All)
            {
                var prop=map.Props.Single(p=>p.Id==r.PropId);
                var site=map.ExplorationSites.Single(p=>p.Id==r.SiteId);
                Assert.AreEqual(PropKind.Blueprint,MapData.KindOf(prop));
                Assert.IsFalse(map.IsWater(prop.Position));
                Assert.Less(Vec2.Distance(prop.Position,site.Position),13f);
                Assert.NotNull(s.ResearchProblem(r.Building,r.Level));
                s.Hero.Position=prop.Position+new Vec2(25,0);s.Hero.Elevation=prop.Elevation;
                Assert.IsFalse(s.StudyResearch(prop.Id,out _));
                s.Hero.Position=prop.Position;s.Hero.Elevation=prop.Elevation;
                Assert.IsTrue(s.StudyResearch(prop.Id,out var why),why);
                Assert.IsFalse(s.StudyResearch(prop.Id,out _));
                Assert.IsNull(s.ResearchProblem(r.Building,r.Level));
                Assert.IsTrue(FieldStreamer.IsTaken(s,prop));
            }
            Assert.AreEqual(9,s.ResearchCount);
            var restored=SaveCodec.Decode(SaveCodec.Encode(s),s.Config,map.Grid);restored.Folk.Enter(map);
            Assert.AreEqual(ResearchDef.AllMask,restored.ResearchMask);
            foreach(var r in ResearchDef.All)Assert.IsFalse(restored.StudyResearch(r.PropId,out _));
        }
        [Test] public void GateBlocksConstructionUntilPhysicalDiscovery()
        {
            var map=TestMap.Fresh();var s=GameSession.Begin(new GameConfig(),43,map);
            var def=BuildingDef.Get(BuildingType.SignalPost);
            var pos=map.Camps[0].Position;
            var denied=s.CheckPlan(def,pos,0,map);
            Assert.AreEqual(PlacementError.Locked,denied.Error);
            Assert.That(denied.Message,Does.Contain("чертёж"));
            var prop=map.Props.Single(p=>p.Id==ResearchDef.All[0].PropId);
            s.Hero.Position=prop.Position;s.Hero.Elevation=prop.Elevation;
            Assert.IsTrue(s.StudyResearch(prop.Id,out _));
            Assert.AreNotEqual(PlacementError.Locked,s.CheckPlan(def,pos,0,map).Error);
            Assert.AreEqual(4,BuildingDef.Get(BuildingType.Heart).MaxLevel);
            Assert.NotNull(s.ResearchProblem(BuildingType.Heart,4));
            Assert.IsNull(s.ResearchProblem(BuildingType.Heart,3));
        }
        [Test] public void WorkshopsProduceAndReserveInputs()
        {
            var map=TestMap.Fresh();var s=GameSession.Begin(new GameConfig{DayLength=600},44,map);
            var pos=map.Camps[0].Position;
            var h=new Building(900,BuildingDef.Get(BuildingType.HealingTent),pos,map.Elevation(pos),0);
            var f=new Building(901,BuildingDef.Get(BuildingType.ForgeWorkshop),pos+new Vec2(10,0),map.Elevation(pos),0);
            var water=map.WaterAccess[0].Position;
            var fish=new Building(902,BuildingDef.Get(BuildingType.FishRack),water,map.Elevation(water),0);
            s.Buildings.Add(h);s.Buildings.Add(f);s.Buildings.Add(fish);
            int cloth=s.Resources().Count(ItemId.Cloth);
            h.Storage.Add(ItemId.Cloth,4);h.Storage.Add(ItemId.Water,2);
            f.Storage.Add(ItemId.Wood,6);f.Storage.Add(ItemId.Iron,3);
            Assert.AreEqual(cloth,s.Resources().Count(ItemId.Cloth));
            for(int n=0;n<1210;n++)s.Tick(.1f);
            Assert.AreEqual(4,h.Storage.Count(ItemId.Bandage));
            Assert.AreEqual(0,h.Storage.Count(ItemId.Cloth));
            Assert.AreEqual(1,f.Storage.Count(ItemId.Axe));
            Assert.AreEqual(1,f.Storage.Count(ItemId.Pickaxe));
            Assert.AreEqual(2,fish.Storage.Count(ItemId.Food));
            var restored=SaveCodec.Decode(SaveCodec.Encode(s),s.Config,map.Grid);
            Assert.AreEqual(2,restored.Buildings.Find(b=>b.Id==900).WorkCycles);
        }
        [Test] public void WardConsumesOnceAndDoesNotStack()
        {
            var s=Game.New(7,new GameConfig{DayLength=600});var heart=Game.Heart(s,TestMap.Shared);
            Assert.NotNull(heart);
            Building Ward(int id,float offset)
            {
                var b=new Building(id,BuildingDef.Get(BuildingType.WardStone),heart.Position+new Vec2(offset,0),heart.Elevation,0);
                b.Storage.Add(ItemId.Crystal,2);s.Buildings.Add(b);return b;
            }
            var a=Ward(903,5);var b=Ward(904,10);
            Game.ToNight(s);s.Tick(.1f);s.Tick(.1f);
            Assert.AreEqual(3,a.Storage.Count(ItemId.Crystal)+b.Storage.Count(ItemId.Crystal));
            float old=heart.Health; s.DamageBuilding(heart,100);
            Assert.That(old-heart.Health,Is.EqualTo(75f).Within(.01f));
            var restored=SaveCodec.Decode(SaveCodec.Encode(s),s.Config,s.Grid);
            old=restored.Heart.Health;restored.DamageBuilding(restored.Heart,100);
            Assert.That(old-restored.Heart.Health,Is.EqualTo(75f).Within(.01f));
        }
    }
}
