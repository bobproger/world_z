using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class HarvestInterruptionTests
    {
        static GameSession Setup(bool rock,out MapData map,out Villager worker,out VhmpRecord target,out float radius)
        {
            map=TestMap.Fresh();
            var s=GameSession.Begin(new GameConfig {Refugees=false},19,map);
            var h=Game.Heart(s,map);Assert.NotNull(h);
            var items=new List<VhmpRecord>();map.Nearby(h.Position,280f,rock?null:items,rock?items:null);
            target=default;radius=0f;bool found=false;
            foreach(var record in items.OrderBy(r=>Vec2.SqrDistance(r.Position,h.Position)))
            {
                float r=(rock?MapData.RockRadius(map.NameOf(record)):map.SpeciesOf(record).Trunk)*record.Scale;
                var ledger=new HarvestLedger();
                var first=rock?ledger.HitRock(record.Id,r,BreakRock.Damage):ledger.HitTree(record.Id,r,ChopTree.Damage);
                if(first.Finished||first.Yield.IsEmpty)continue;
                target=record;radius=r;found=true;break;
            }
            Assert.IsTrue(found,"натуральная модель карты с ненулевой промежуточной добычей");
            worker=s.Folk.Get(1);worker.Stage=VillagerStage.Settled;worker.Job=rock?Job.Miner:Job.Woodcutter;
            worker.Position=target.Position+new Vec2(radius+.7f,0);worker.Elevation=map.Elevation(worker.Position);
            return s;
        }

        static int Total(GameSession s,ItemId item) => s.Bag.Count(item)+s.Piles.Sum(p=>p.Items.Where(i=>i.Item==item).Sum(i=>i.Count));
        static void Finish(Errand task)
        {
            bool done=false;
            for(int i=0;i<1000;i++)if(task.Strike()){done=true;break;}
            Assert.IsTrue(done,"контактные фазы реального поручения завершены");
        }

        [Test] public void InterruptedWorkerTreeKeepsEveryUnitOfWood()
        {
            var s=Setup(false,out var map,out var v,out var tree,out float radius);
            int expected=HarvestLedger.TreeWood(radius);
            var first=new ChopTree(s,v,tree,map.SpeciesOf(tree));v.Brain.Take(first);
            Assert.IsFalse(first.Strike());
            int partial=Total(s,ItemId.Wood);
            v.Brain.Reconsider(); // real job reset: evening / an order / alarm
            var next=new ChopTree(s,v,tree,map.SpeciesOf(tree));v.Brain.Take(next);Finish(next);
            TestContext.Progress.WriteLine($"Wood after first hit: {partial}; final total {Total(s,ItemId.Wood)} / expected {expected}");
            Assert.AreEqual(HarvestState.Felled,s.Harvest.StateOf(tree.Id));
            Assert.AreEqual(expected,Total(s,ItemId.Wood));
            Assert.AreEqual(1,s.Piles.Count,"порции из одного места объединены в одну кучу");
        }

        [Test] public void SavedMidRockKeepsFragmentsAndSingleFinalOre()
        {
            var s=Setup(true,out var map,out var v,out var rock,out float radius);
            var first=new BreakRock(s,v,rock,radius);v.Brain.Take(first);Assert.IsFalse(first.Strike());
            int partial=Total(s,ItemId.Stone),expected=HarvestLedger.RockStone(radius);
            int ore=HarvestLedger.RockIron(s.Seed,rock.Id,Tool.Pickaxe);
            var copy=SaveCodec.Decode(SaveCodec.Encode(s),s.Config,map.Grid);
            map.Harvest=copy.Harvest;copy.Folk.Enter(map);
            var restored=copy.Folk.Get(v.Def.Id);
            Assert.That(copy.Harvest.DamageOf(rock.Id),Is.GreaterThan(0));
            var next=new BreakRock(copy,restored,rock,radius);restored.Brain.Take(next);Finish(next);
            TestContext.Progress.WriteLine($"Stone before save {partial}; final total {Total(copy,ItemId.Stone)} / expected {expected}");
            Assert.AreEqual(HarvestState.Removed,copy.Harvest.StateOf(rock.Id));
            Assert.AreEqual(expected,Total(copy,ItemId.Stone));
            Assert.AreEqual(ore,Total(copy,ItemId.Iron));
            Assert.AreEqual(1,copy.Piles.Count);
        }

        [Test] public void HeroFinishingWorkerTreeCannotLoseWorkersPriorYield()
        {
            var s=Setup(false,out var map,out var v,out var tree,out float radius);
            var first=new ChopTree(s,v,tree,map.SpeciesOf(tree));v.Brain.Take(first);Assert.IsFalse(first.Strike());
            v.Brain.Reconsider();
            var species=map.SpeciesOf(tree).Name;
            bool done=false;
            for(int i=0;i<1000;i++)if(s.HitTree(tree.Id,species,tree.Scale).Finished){done=true;break;}
            Assert.IsTrue(done);
            int expected=HarvestLedger.TreeWood(radius),actual=Total(s,ItemId.Wood);
            TestContext.Progress.WriteLine($"Worker + hero total {actual} / expected {expected}");
            Assert.AreEqual(expected,actual);
        }
    }
}
