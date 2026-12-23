using System;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class SettlementGrowthTests
    {
        static GameSession Camp(out Building heart)
        {
            var s = Game.New(57, new GameConfig { DayLength = 600f });
            heart = Game.Heart(s, TestMap.Shared);
            Assert.NotNull(heart);
            s.Hero.Position = heart.Position + new Vec2(2.5f, 0f);
            s.Hero.Elevation = heart.Elevation;
            return s;
        }

        static void Supply(GameSession s, Cost c) { foreach (var p in c.Parts) Assert.AreEqual(0, s.Bag.Add(p.Item,p.Count)); }
        static void Improve(GameSession s, Building b)
        {
            Supply(s, b.NextTier.Cost);
            Assert.IsTrue(s.Upgrade(b, out string why), why);
        }
        static Building Add(GameSession s, BuildingType type, int id, Vec2 at)
        {
            var b = new Building(id, BuildingDef.Get(type), at, s.Grid.Elevation(at), 0f);
            s.Buildings.Add(b); return b;
        }

        [Test] public void WallHasFiveDistinctTiersWithStoneAtMaximum()
        {
            var s = Camp(out var heart);
            var wall = Add(s, BuildingType.Palisade, 201, s.Hero.Position + new Vec2(2,0));
            Assert.AreEqual(5, wall.Def.MaxLevel);
            Improve(s, wall); Assert.AreEqual(2,wall.Level);
            Supply(s, wall.NextTier.Cost);
            Assert.IsFalse(s.Upgrade(wall, out _)); // Heart still level one.
            Assert.AreEqual(2,wall.Level);
            Improve(s,heart);
            Improve(s,wall); Improve(s,wall);
            Assert.AreEqual(4,wall.Level);
            Assert.IsFalse(Climb.Over(wall));
            Assert.IsFalse(s.Upgrade(wall, out _)); // Last tier needs fortress.
            Improve(s,heart);
            Improve(s,wall);
            Assert.AreEqual(5,wall.Level);
            Assert.AreEqual(1800f,wall.MaxHealth);
            Assert.AreEqual("Крепостная стена",wall.Name);
            Assert.IsTrue(wall.BlocksPath);
            Assert.IsFalse(s.Upgrade(wall,out _));
        }

        [Test] public void UpgradeRespectsDistanceHealthAndFunds()
        {
            var s = Camp(out var heart);
            heart.Health -= 100f;
            var at=s.Hero.Position; s.Hero.Position = at + new Vec2(20,0);
            Assert.IsFalse(s.Upgrade(heart,out _));
            s.Hero.Position = at;
            Assert.IsFalse(s.Upgrade(heart,out _));
            float before=heart.Health;
            Improve(s,heart);
            Assert.AreEqual(before + 800f, heart.Health,0.001f);
            Assert.AreEqual(100f,heart.MaxHealth-heart.Health,0.001f);
        }

        [Test] public void UpgradedChestKeepsItemsAndExpandsInPlace()
        {
            var s=Camp(out var heart);
            Improve(s,heart);
            var chest=Add(s,BuildingType.Chest,202,s.Hero.Position+new Vec2(1f,0f));
            var inventory=chest.Storage; inventory.Add(ItemId.Food,9);
            Improve(s,chest);
            Assert.AreSame(inventory,chest.Storage);
            Assert.AreEqual(20,inventory.SlotCount);
            Assert.AreEqual(9,inventory.Count(ItemId.Food));
            var saved=SaveCodec.Decode(SaveCodec.Encode(s),new GameConfig(),s.Grid);
            var loaded=saved.Buildings.Find(x=>x.Id==202);
            Assert.AreEqual(2,loaded.Level);
            Assert.AreEqual(20,loaded.Storage.SlotCount);
            Assert.AreEqual(9,loaded.Storage.Count(ItemId.Food));
        }

        [Test] public void OldSaveWithoutNewFieldsDefaultsToLevelOne()
        {
            var s=Camp(out _);
            var encoded=SaveCodec.Encode(s).Replace("\"level\":1,","").Replace("\"mineProgress\":0,","").Replace("\"mineCycles\":0,","");
            var restored=SaveCodec.Decode(encoded,new GameConfig(),s.Grid);
            Assert.AreEqual(1,restored.Heart.Level);
            Assert.AreEqual(1200f,restored.Heart.MaxHealth);
        }

        [Test] public void MineProducesOnlyDuringDayAndPersistsProgress()
        {
            var s=Camp(out _);
            var mine=Add(s,BuildingType.Mine,203,s.Hero.Position+new Vec2(6,0));
            s.Tick(84f);
            Assert.AreEqual(0,mine.Storage.Count(ItemId.Iron));
            var loaded=SaveCodec.Decode(SaveCodec.Encode(s),new GameConfig { DayLength=600f },s.Grid);
            var b=loaded.Buildings.Find(x=>x.Id==203);
            loaded.Tick(2f);
            Assert.AreEqual(1,b.Storage.Count(ItemId.Iron));
            Assert.AreEqual(1,b.Storage.Count(ItemId.Stone));
            loaded.Cycle.Restore(DayPhase.Night,1,0f);
            loaded.Tick(100f);
            Assert.AreEqual(1,b.Storage.Count(ItemId.Iron));
        }

        [Test] public void FullCartNeverLosesOrDuplicatesOre()
        {
            var s=Camp(out _);
            var mine=Add(s,BuildingType.Mine,204,s.Hero.Position+new Vec2(6,0));
            mine.Storage.Add(ItemId.Iron,12);
            s.Tick(100f);
            Assert.AreEqual(12,mine.Storage.Count(ItemId.Iron));
            Assert.AreEqual(0,mine.Storage.Count(ItemId.Stone));
            Assert.AreEqual(0,mine.MineCycles);
            Assert.IsTrue(mine.Storage.Remove(ItemId.Iron,2));
            s.Tick(86f);
            Assert.AreEqual(11,mine.Storage.Count(ItemId.Iron));
            Assert.AreEqual(1,mine.Storage.Count(ItemId.Stone));
        }

        [Test] public void WellIsARealPlayerInteraction()
        {
            var s=Camp(out var heart);
            var well=Add(s,BuildingType.Well,205,heart.Position+new Vec2(8f,0f));
            s.Hero.Position=well.Position+new Vec2(1.4f,0);
            s.Hero.Elevation=well.Elevation;
            s.Hero.Yaw=(well.Position-s.Hero.Position).Yaw;
            var interactor=new Interactor(TestMap.Shared);
            var hit=interactor.Find(s);
            Assert.AreEqual(InteractionKind.Water,hit.Kind);
            Assert.AreSame(well,hit.Building);
            int count=s.Bag.Count(ItemId.Water);
            Assert.IsTrue(interactor.Use(s,hit));
            Assert.Greater(s.Bag.Count(ItemId.Water),count);
        }
    }
}
