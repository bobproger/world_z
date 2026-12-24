using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class LateMealRegressionTests
    {
        static HeadlessGame Camp(out Villager worker)
        {
            Trail.Background=false;
            var g=new HeadlessGame(TestMap.Fresh(),5,new GameConfig { Refugees=false }) {Bot=null};
            var s=g.S;s.Folk.Enter(g.Map);
            var heart=g.Heart(g.Map.Camps[0].Position);
            s.Hero.Position=heart.Position+new Vec2(3,0);
            worker=s.Folk.Get(1);worker.Stage=VillagerStage.Settled;worker.Job=Job.Woodcutter;
            worker.Position=heart.Position+new Vec2(4,0);worker.Elevation=heart.Elevation;
            Assert.AreEqual(0,s.Bag.Add(ItemId.Food,30));
            s.Folk.Morning();
            Assert.IsTrue(worker.Hungry,"утром еды хватило, воды нет");
            Assert.AreEqual(29,s.Resources().Count(ItemId.Food));
            return g;
        }

        [Test] public void RepeatedJobReconsiderationWithoutWaterCannotWasteFood()
        {
            var g=Camp(out var v);var s=g.S;
            int start=s.Resources().Count(ItemId.Food);
            for(int n=0;n<6;n++)
            {
                v.Brain.Reconsider();
                v.Brain.Tick(.1f,s,new VillagerSenses());
            }
            TestContext.Progress.WriteLine($"Food after six reassignments without water: {start} -> {s.Resources().Count(ItemId.Food)}");
            Assert.AreEqual(start,s.Resources().Count(ItemId.Food));
            Assert.IsTrue(v.Hungry);
        }

        [Test] public void WorkingWoodcutterDoesNotEatAgainForEveryErrandWhenThirsty()
        {
            var g=Camp(out var v);var s=g.S;
            int food=s.Resources().Count(ItemId.Food),wood=s.Resources().Count(ItemId.Wood);
            for(float t=0;t<120f;t+=.1f)g.Step(.1f);
            TestContext.Progress.WriteLine($"120 real game seconds: food {food} -> {s.Resources().Count(ItemId.Food)}, wood {wood} -> {s.Resources().Count(ItemId.Wood)}, carried wood={ (v.Carried.Item==ItemId.Wood?v.Carried.Count:0) }, water {s.Resources().Count(ItemId.Water)}, state {v.Status}");
            Assert.AreEqual(0,s.Resources().Count(ItemId.Water),"no other worker/water delivery in this fixture");
            Assert.IsTrue(v.Hungry);
            Assert.Greater(s.Resources().Count(ItemId.Wood)+(v.Carried.Item==ItemId.Wood?v.Carried.Count:0),wood,"обычная работа действительно велась");
            Assert.AreEqual(food,s.Resources().Count(ItemId.Food),"без доступной воды нет полной догоняющей порции");
        }

        [Test] public void ReservedOrDistantWaterDoesNotTriggerPartialMealButDeliveredWaterClearsHunger()
        {
            var g=Camp(out var v);var s=g.S;var h=s.Heart;
            var fire=new Building(880,BuildingDef.Get(BuildingType.Campfire),h.Position+new Vec2(4,0),h.Elevation,0);
            s.RestoreBuilding(fire);fire.Storage.Add(ItemId.Water,5);
            s.Drop(new ItemStack(ItemId.Water,5),h.Position+new Vec2(20,0),h.Elevation);
            for(int k=0;k<4;k++){v.Brain.Reconsider();v.Brain.Tick(.1f,s,new VillagerSenses());}
            Assert.AreEqual(29,s.Resources().Count(ItemId.Food));
            Assert.IsTrue(v.Hungry);
            Assert.AreEqual(5,fire.Storage.Count(ItemId.Water));
            s.Drop(new ItemStack(ItemId.Water,1),h.Position+new Vec2(4,0),h.Elevation);
            v.Brain.Reconsider();v.Brain.Tick(.1f,s,new VillagerSenses());
            Assert.IsFalse(v.Hungry);
            Assert.AreEqual(28,s.Resources().Count(ItemId.Food));
            Assert.AreEqual(0,s.Resources().Count(ItemId.Water));
            for(int k=0;k<6;k++){v.Brain.Reconsider();v.Brain.Tick(.1f,s,new VillagerSenses());}
            Assert.AreEqual(28,s.Resources().Count(ItemId.Food));
            Assert.AreEqual(5,fire.Storage.Count(ItemId.Water));
        }
    }
}
