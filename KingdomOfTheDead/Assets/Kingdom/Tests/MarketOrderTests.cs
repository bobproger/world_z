using System;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class MarketOrderTests
    {
        static GameSession Prepare(int level, out Building heart)
        {
            var s = Game.New(57, new GameConfig { Refugees = false });
            heart = Game.Heart(s, TestMap.Shared);
            Assert.NotNull(heart);
            heart.SetLevel(level, true);
            s.Hero.Position = heart.Position + new Vec2(3, 0);
            s.Hero.Elevation = heart.Elevation;
            for (int i=0; i<s.Bag.SlotCount; i++) s.Bag.ClearSlot(i);
            s.RestoreBuilding(new Building(301, BuildingDef.Get(BuildingType.Market), heart.Position+new Vec2(20,0),heart.Elevation,0));
            foreach (var p in heart.NextTier.Cost.Parts)
                if (p.Item != ItemId.Crystal) Assert.AreEqual(0, s.Bag.Add(p.Item,p.Count));
            Assert.AreEqual(0,s.Bag.Add(ItemId.Gold,200));
            return s;
        }

        static int Crystals(GameSession s) => s.Realms.All.Sum(r=>r.Count(ItemId.Crystal));
        static float Coins(GameSession s) => s.Realms.All.Sum(r=>r.Coins);
        static void Both(GameSession s) { s.Realms.Get(0).Restore(ItemId.Crystal,4); s.Realms.Get(1).Restore(ItemId.Crystal,2); }

        [Test] public void ShortStockAndClosedResearchNeverCharge()
        {
            var s = Prepare(4,out var heart);
            int gold=s.Purse, stock=Crystals(s), local=s.Resources().Count(ItemId.Crystal);
            Assert.AreEqual(4,stock);
            Assert.AreEqual(0,s.Shortfall(heart,out var why));
            Assert.That(why,Does.Contain("Нет у соседей"));
            Assert.IsFalse(s.BuyMissing(heart,out why));
            Assert.AreEqual(gold,s.Purse); Assert.AreEqual(stock,Crystals(s)); Assert.AreEqual(local,s.Resources().Count(ItemId.Crystal));

            var locked=Prepare(3,out heart);
            Assert.AreEqual(0,locked.Shortfall(heart,out why));
            Assert.That(why,Does.Contain("Найди чертёж"));
            Assert.IsFalse(locked.BuyMissing(heart,out why));
            Assert.AreEqual(200,locked.Purse); Assert.AreEqual(4,Crystals(locked)); Assert.AreEqual(0,locked.Resources().Count(ItemId.Crystal));
        }

        [Test] public void SplitDeliveryPaysOnceAndPersistsWithoutNewSaveFields()
        {
            var s=Prepare(4,out var heart); Both(s);
            int gold=s.Purse;
            float coins=Coins(s);
            Assert.AreEqual(144,s.Shortfall(heart));
            Assert.IsTrue(s.BuyMissing(heart,out var why),why);
            Assert.AreEqual(0,s.Realms.Get(0).Count(ItemId.Crystal)); Assert.AreEqual(0,s.Realms.Get(1).Count(ItemId.Crystal));
            Assert.AreEqual(6,s.Resources().Count(ItemId.Crystal)); Assert.AreEqual(gold-144,s.Purse);
            Assert.AreEqual(coins+144,Coins(s),.01f);
            Assert.AreEqual(0,s.Shortfall(heart));
            Assert.IsFalse(s.BuyMissing(heart,out why)); Assert.AreEqual(gold-144,s.Purse);
            var copy=SaveCodec.Decode(SaveCodec.Encode(s),s.Config,TestMap.Shared.Grid);
            copy.Folk.Enter(TestMap.Shared);
            Assert.AreEqual(0,Crystals(copy)); Assert.AreEqual(6,copy.Resources().Count(ItemId.Crystal));
            Assert.AreEqual(gold-144,copy.Purse);
            Assert.IsTrue(copy.Upgrade(copy.Heart,out why),why);
            Assert.AreEqual(5,copy.Heart.Level);
        }

        [Test] public void NoMoneyOrNoRoomIsAtomic()
        {
            var s=Prepare(4,out var heart); Both(s);
            s.Bag.Remove(ItemId.Gold,199);
            Assert.IsFalse(s.BuyMissing(heart,out var why));
            Assert.That(why,Does.Contain("Нужно золота")); Assert.AreEqual(1,s.Purse); Assert.AreEqual(6,Crystals(s));
            var vault=new Building(302,BuildingDef.Get(BuildingType.Treasury),heart.Position+new Vec2(-20,0),heart.Elevation,0);
            s.RestoreBuilding(vault); s.Bag.Remove(ItemId.Gold,1); Assert.AreEqual(0,vault.Storage.Add(ItemId.Gold,200));
            s.Bag.Add(ItemId.Bandage, s.Bag.SpaceFor(ItemId.Bandage));
            Assert.AreEqual(0,s.Bag.SpaceFor(ItemId.Crystal));
            Assert.IsFalse(s.BuyMissing(heart,out why));
            Assert.That(why,Does.Contain("Освободи место"));
            Assert.AreEqual(200,s.Purse); Assert.AreEqual(6,Crystals(s)); Assert.AreEqual(0,s.Resources().Count(ItemId.Crystal));
        }

        [Test] public void ChangedStockBetweenQuoteAndClickIsNotACharge()
        {
            var s=Prepare(4,out var heart); Both(s);
            Assert.AreEqual(144,s.Shortfall(heart));
            s.Realms.Get(1).Put(ItemId.Crystal,-1);
            Assert.IsFalse(s.BuyMissing(heart,out var why));
            Assert.That(why,Does.Contain("Нет у соседей"));
            Assert.AreEqual(200,s.Purse); Assert.AreEqual(5,Crystals(s));
        }

        [Test] public void TrialDoesNotConsumeRealKingdomStock()
        {
            var s=Game.New(57,GameConfig.Trial());
            var heart=Game.Heart(s,TestMap.Shared);
            Assert.NotNull(heart); heart.SetLevel(3,true);
            s.Hero.Position=heart.Position+new Vec2(3,0);
            s.RestoreBuilding(new Building(301,BuildingDef.Get(BuildingType.Market),heart.Position+new Vec2(20,0),heart.Elevation,0));
            int stock=Crystals(s); float coins=Coins(s);
            Assert.AreEqual(0,s.Shortfall(heart,out var why)); Assert.AreEqual("Всё уже есть",why);
            Assert.IsFalse(s.BuyMissing(heart,out why));
            Assert.IsTrue(s.Upgrade(heart,out why),why);
            Assert.AreEqual(stock,Crystals(s)); Assert.AreEqual(coins,Coins(s),.01f);
        }

        [Test] public void RangeAndHeartCapStillApply()
        {
            var s=Prepare(4,out var heart); Both(s);
            s.Hero.Position=heart.Position+new Vec2(80,0);
            Assert.IsFalse(s.BuyMissing(heart,out var why)); Assert.AreEqual("Подойди ближе",why);
            s.Hero.Position=heart.Position+new Vec2(3,0); heart.SetLevel(1,false);
            var wall=new Building(303,BuildingDef.Get(BuildingType.Palisade),s.Hero.Position+new Vec2(3,0),heart.Elevation,0,3);
            s.RestoreBuilding(wall);
            Assert.IsFalse(s.BuyMissing(wall,out why)); Assert.That(why,Does.Contain("Сердце держит"));
            Assert.AreEqual(200,s.Purse);
        }
    }
}
