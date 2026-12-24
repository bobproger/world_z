using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class NightCallNoticeTests
    {
        static GameSession Camp(out Building heart)
        {
            var s = Game.New(57);
            heart = Game.Heart(s, TestMap.Shared);
            Assert.NotNull(heart);
            return s;
        }

        [Test] public void NoHeartAndNoResidentsDescribeStateWithoutChangingTime()
        {
            var s = Game.New(57);
            StringAssert.Contains("Сначала поставь сердце", s.CallNightNotice(out bool low));
            Assert.IsFalse(low); Assert.IsFalse(s.CanCallNight);
            Assert.NotNull(Game.Heart(s, TestMap.Shared));
            StringAssert.Contains("Жителей пока нет", s.CallNightNotice(out low));
            Assert.IsFalse(low); Assert.AreEqual(720f, s.Cycle.TimeToNight);
            Assert.IsTrue(s.CallNight());
            Assert.AreEqual(GameSession.CallAhead, s.Cycle.TimeToNight);
            Assert.IsFalse(s.CanCallNight);
        }

        [Test] public void NoticeCountsOnlyConsumableCurrentStockAndUpdates()
        {
            var s = Camp(out var heart);
            for (int i=0;i<3;i++) s.Folk.People[i].Stage=VillagerStage.Settled;
            s.Folk.People[3].Stage=VillagerStage.Travelling;
            s.Bag.Add(ItemId.Food,2); s.Bag.Add(ItemId.Water,1);
            Building Store(int id, BuildingType type)
            {
                var b=new Building(id,BuildingDef.Get(type),heart.Position+new Vec2(id,0),heart.Elevation,0);
                s.RestoreBuilding(b); return b;
            }
            var chest=Store(201,BuildingType.Chest);
            chest.Storage.Add(ItemId.Food,3); chest.Storage.Add(ItemId.Water,1);
            foreach (var special in new[] {Store(202,BuildingType.Campfire),Store(203,BuildingType.Market),Store(204,BuildingType.Treasury)})
            { special.Storage.Add(ItemId.Food,10); special.Storage.Add(ItemId.Water,10); }
            s.Drop(new ItemStack(ItemId.Food,1),heart.Position+new Vec2(4,0),heart.Elevation);
            s.Drop(new ItemStack(ItemId.Water,30),heart.Position+new Vec2(20,0),heart.Elevation);
            var before=s.CallNightNotice(out bool low);
            Assert.IsTrue(low);
            StringAssert.Contains("еда 6, вода 2. Нужно по 3",before);
            StringAssert.Contains("Запас пока мал",before);
            Assert.AreEqual(720f,s.Cycle.TimeToNight);
            s.Drop(new ItemStack(ItemId.Water,1),heart.Position+new Vec2(4,0),heart.Elevation);
            StringAssert.Contains("еда 6, вода 3. Нужно по 3",s.CallNightNotice(out low));
            Assert.IsFalse(low);
            s.Folk.Morning(); // actual ration consumption only; no future farm harvest assumed
            StringAssert.Contains("еда 3, вода 0. Нужно по 3",s.CallNightNotice(out low));
            Assert.IsTrue(low);
            Assert.AreEqual(3,s.Folk.Settled);
        }

        [Test] public void WarningDoesNotRevealHiddenRaidOrSpendAnything()
        {
            var s=Camp(out _);
            s.Folk.People[0].Stage=VillagerStage.Settled;
            s.Bag.Add(ItemId.Food,2); s.Bag.Add(ItemId.Water,1);
            string quiet=s.CallNightNotice(out bool low);
            Assert.IsFalse(low);
            s.Raids.Summon(1);
            Assert.IsFalse(s.Raids.Warned);
            for(int i=0;i<10;i++)
            {
                Assert.AreEqual(quiet,s.CallNightNotice(out low)); Assert.IsFalse(low);
            }
            Assert.AreEqual(2,s.Bag.Count(ItemId.Food)); Assert.AreEqual(1,s.Bag.Count(ItemId.Water));
            Assert.AreEqual(720f,s.Cycle.TimeToNight);
        }

        [Test] public void TrialHasNoFalseShortageAndKeepsFastCall()
        {
            var s=Game.New(57,GameConfig.Trial());
            Assert.NotNull(Game.Heart(s,TestMap.Shared));
            s.Folk.People[0].Stage=VillagerStage.Settled;
            for(int i=0;i<s.Bag.SlotCount;i++)s.Bag.ClearSlot(i);
            StringAssert.Contains("Проба: припасы бесконечны",s.CallNightNotice(out bool low));
            Assert.IsFalse(low); Assert.IsTrue(s.CallNight());
            Assert.AreEqual(GameSession.CallAhead*s.Config.Haste,s.Cycle.TimeToNight,0.01f);
        }
    }
}
