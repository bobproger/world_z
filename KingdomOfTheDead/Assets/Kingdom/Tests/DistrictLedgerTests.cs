using System;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class DistrictLedgerTests
    {
        static (DistrictLedger lookup, HeadlessGame game) Map()
        {
            var g = new HeadlessGame(TestMap.Fresh(), 372, new GameConfig { Refugees=false }) {Bot=null};
            g.S.Folk.Enter(g.Map);
            return (new DistrictLedger(new CityLivingLayout(g.Map.Towns)),g);
        }

        [Test] public void AdmitsExactlyTenPhysicalFrontsAndRejectsInvalidViews()
        {
            var (ledger,g)=Map();
            Assert.AreEqual(10,ledger.Desks.Count);
            foreach(var desk in ledger.Desks)
            {
                var spot=desk.Spot; var t=spot.Town; var p=spot.Approach;
                var forward=(desk.FacingPoint-p).Normalized;float yaw=forward.Yaw;
                Assert.IsTrue(ledger.Find(t,p,t.Elevation,yaw,(xy,h)=>true,out var hit),spot.Id);
                Assert.AreEqual(spot.Id,hit.Spot.Id);
                Assert.IsFalse(t.Solid(p,.38f));
                Assert.IsFalse(ledger.Find(t,p,t.Elevation,yaw+180f,null,out _),"Указатель за спиной");
                Assert.IsFalse(ledger.Find(t,p,t.Elevation,yaw,(xy,h)=>false,out _),"Сквозь преграду");
                Assert.IsFalse(ledger.Find(t,p,t.Elevation+2f,yaw,null,out _),"Другой этаж");
                Assert.IsFalse(ledger.Find(t,p-forward*1.7f,t.Elevation,yaw,null,out _),"Слишком далеко");
                Assert.IsFalse(ledger.Find(t,p+forward*.63f,t.Elevation,yaw,null,out _),"Обратная сторона");
                Assert.IsFalse(ledger.Find(t,p,t.Elevation,float.NaN,null,out _));
            }
            Assert.IsFalse(ledger.Find(null,new Vec2(0,0),0,0,null,out _));
        }

        [Test] public void ReadingReflectsActualExistingStockWithoutMutatingAnything()
        {
            var (ledger,g)=Map(); var s=g.S;
            var realm=s.Realms.Get(1);Assert.NotNull(realm);
            var desk=ledger.Desks.Single(x=>x.Type==DistrictLedger.Kind.Cloth);
            int original=realm.Count(ItemId.Cloth);
            int purse=s.Purse;
            string first=DistrictLedger.Read(desk,realm);
            StringAssert.Contains("Ткань: "+original+".",first);StringAssert.Contains("прилавок:",first);
            for(int i=0;i<20;i++)Assert.AreEqual(first,DistrictLedger.Read(desk,realm));
            Assert.AreEqual(original,realm.Count(ItemId.Cloth));Assert.AreEqual(purse,s.Purse);
            var wrong=s.Realms.Get(0);Assert.AreEqual("",DistrictLedger.Read(desk,wrong));
            // Only the real pre-existing transaction at its own counter can change this inventory.
            s.Hero.Position=realm.Town.Counters[0];s.Hero.Elevation=realm.Town.Elevation;s.Bag.Add(ItemId.Gold,100);
            Assert.IsTrue(s.Realms.Buy(s.Realms.Here(s.Hero.Position),ItemId.Cloth,out string why),why);
            StringAssert.Contains("Ткань: "+(original-Trade.Lot(ItemId.Cloth))+".",DistrictLedger.Read(desk,realm));
            Assert.AreEqual(Trade.Lot(ItemId.Cloth),s.Bag.Count(ItemId.Cloth));
            var board=ledger.Desks.Single(x=>x.Spot.Town.Key==realm.Town.Key && x.Type==DistrictLedger.Kind.Board);
            StringAssert.Contains("зелёным навесом",DistrictLedger.Read(board,realm));
        }

        [Test] public void WaterBoardIsNotASecondSourceOrAnOracleAndGuestStockIsConfirmedOnly()
        {
            var (ledger,g)=Map();var s=g.S;
            var desk=ledger.Desks.Single(x=>x.Type==DistrictLedger.Kind.Water&&x.Spot.Town.Key=="Gold");
            var north=ledger.Desks.Single(x=>x.Type==DistrictLedger.Kind.Water&&x.Spot.Town.Key=="North");
            var gold=s.Realms.Get(1);var n=s.Realms.Get(0);
            int bag=s.Bag.Count(ItemId.Water), treasury=s.Purse;
            var fog=new ExplorationMap();
            string txt=DistrictLedger.Read(desk,gold,false,g.Map,fog);
            StringAssert.Contains("200 воды, партия 10",txt);StringAssert.Contains("У ручья",txt);
            Assert.AreEqual(0,fog.SeenCount);
            StringAssert.DoesNotContain("Известный берег",txt);
            StringAssert.Contains("нет полной партии",DistrictLedger.Read(north,n,false,g.Map,fog));
            foreach(var p in g.Map.WaterAccess) fog.Reveal(p.Position,32f);
            Assert.IsTrue(DistrictLedger.KnownBank(g.Map,fog,desk.Spot.Approach,out var known));
            Assert.IsTrue(fog.IsSeen(known));
            StringAssert.Contains("по прямой",DistrictLedger.Read(desk,gold,false,g.Map,fog));
            var guest=new Realm(gold.Index,gold.Def,gold.Town);
            StringAssert.Contains("Ведомость ещё не получена",DistrictLedger.Read(desk,guest,true));
            var guestNorth=new Realm(n.Index,n.Def,n.Town);
            StringAssert.Contains("Ведомость ещё не получена",DistrictLedger.Read(north,guestNorth,true));
            foreach(var pair in n.Stock) guestNorth.Restore(pair.Key,pair.Value);
            Assert.IsFalse(guestNorth.HasConfirmedDisplayCount(ItemId.Water,true));
            StringAssert.Contains("нет полной партии",DistrictLedger.Read(north,guestNorth,true));
            guest.Restore(ItemId.Water,20);
            guest.Put(ItemId.Water,10);
            StringAssert.Contains("20 воды",DistrictLedger.Read(desk,guest,true));
            Assert.AreEqual(bag,s.Bag.Count(ItemId.Water));Assert.AreEqual(treasury,s.Purse);
            Assert.AreEqual(200,gold.Count(ItemId.Water));Assert.AreEqual(0,n.Count(ItemId.Water));
        }
    }
}
