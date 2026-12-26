using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class ContextObjectiveTests
    {
        HeadlessGame Setup(bool heart)
        {
            var g = new HeadlessGame(TestMap.Fresh(), 7) { Bot = null };
            g.S.Folk.Enter(g.Map);
            if (heart) g.Heart(g.Map.Camps[0].Position);
            return g;
        }

        [Test] public void BothCitiesHaveLocalContextAndHomeGoalReturns()
        {
            var g = Setup(true);
            Assert.AreEqual(2, g.S.Realms.All.Count);
            foreach (var realm in g.S.Realms.All)
            {
                g.S.Hero.Position = realm.Town.Square;
                Assert.AreEqual(realm.Name + ": рынок и замок", g.S.Objective);
                g.S.Hero.Position = g.Map.Camps[0].Position;
                Assert.AreEqual("Огороди сердце частоколом", g.S.Objective);
            }
        }

        [Test] public void HiddenRaidDoesNotSpoilVisitAndKnownWarningWins()
        {
            var g = Setup(true);
            var realm = g.S.Realms.All[0];
            g.S.Hero.Position = realm.Town.Square;
            g.S.Raids.Summon(1);
            Assert.IsFalse(g.S.Raids.Warned);
            Assert.AreEqual(realm.Name + ": рынок и замок", g.S.Objective);
            var home = g.S.Heart.Position;
            g.S.RestoreBuilding(new Building(90001, BuildingDef.Get(BuildingType.SignalPost), home + new Vec2(8,0), g.Map.Grid.Elevation(home), 0f));
            Assert.IsTrue(g.S.Raids.Warned);
            Assert.AreEqual("Сегодня нападение: подготовь оборону", g.S.Objective);
            g.S.Cycle.SkipTo(10);
            Assert.IsTrue(g.S.Raids.Warned);
            Assert.AreEqual("Ночью нападут: вернись к сердцу", g.S.Objective);
        }

        [Test] public void FindingHeartRemainsFirstPriorityWithoutSettlement()
        {
            var g = Setup(false);
            var realm = g.S.Realms.All[1];
            g.S.Hero.Position = realm.Town.Square;
            StringAssert.StartsWith("Сруби дерево", g.S.Objective);
            Assert.AreEqual(ItemId.Wood, g.S.FirstNeed, "знак над деревом");
            g.S.Bag.Add(ItemId.Wood, 12);
            Assert.AreEqual(ItemId.Stone, g.S.FirstNeed, "дерева хватает — знак над камнем");
            g.S.Bag.Add(ItemId.Stone, 6);
            Assert.AreEqual(ItemId.None, g.S.FirstNeed, "всё есть — знак убран");
        }
    }
}
