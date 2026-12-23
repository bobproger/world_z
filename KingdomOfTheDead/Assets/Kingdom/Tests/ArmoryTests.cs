using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class ArmoryTests
    {
        [Test]
        public void AmmunitionIsSpecificAndOnlyPaidOnce()
        {
            var state = new ArmoryState();
            Assert.AreEqual(ArmoryResult.NoAmmo, state.Change(ArmoryAction.Begin, ItemId.Bow, 0));
            state.Grant(ItemId.Arrow, 2);
            state.Grant(ItemId.Bolt, 3);
            Assert.AreEqual(ArmoryResult.Started, state.Change(ArmoryAction.Begin, ItemId.Bow, 1));
            Assert.AreEqual(ArmoryResult.Ignored, state.Change(ArmoryAction.Release, ItemId.Crossbow, 1.73f));
            Assert.AreEqual(ArmoryResult.Fired, state.Change(ArmoryAction.Release, ItemId.Bow, 1.74f));
            Assert.AreEqual(ArmoryResult.Ignored, state.Change(ArmoryAction.Release, ItemId.Bow, 1.75f));
            Assert.AreEqual(ArmoryResult.Ignored, state.Change(ArmoryAction.Begin, ItemId.Bow, 1.75f));
            Assert.AreEqual(1, state.Arrows);
            Assert.AreEqual(3, state.Bolts);
        }

        [Test]
        public void EarlyCancelledAndExpiredChargesDoNotConsume()
        {
            var state = new ArmoryState();
            state.Grant(ItemId.Bolt, 2);
            Assert.AreEqual(ArmoryResult.Started, state.Change(ArmoryAction.Begin, ItemId.Crossbow, 0));
            Assert.AreEqual(ArmoryResult.TooSoon, state.Change(ArmoryAction.Release, ItemId.Crossbow, .2f));
            Assert.AreEqual(ArmoryResult.Started, state.Change(ArmoryAction.Begin, ItemId.Crossbow, 1));
            state.Cancel();
            Assert.AreEqual(ArmoryResult.Ignored, state.Change(ArmoryAction.Release, ItemId.Crossbow, 1.5f));
            Assert.AreEqual(ArmoryResult.Started, state.Change(ArmoryAction.Begin, ItemId.Crossbow, 2));
            Assert.AreEqual(ArmoryResult.Ignored, state.Change(ArmoryAction.Release, ItemId.Crossbow, 18));
            Assert.AreEqual(2, state.Bolts);
        }

        [Test]
        public void LocalCraftFireAndSaveSpendOneItemEvenOnMiss()
        {
            var s = Game.New();
            s.Hero.Position = TestMap.Shared.Camps[0].Position;
            s.Hero.Yaw = 0;
            s.ArmoryObstructed = (_, _, _, _) => false;
            s.Bag.Add(ItemId.Bow, 1);
            Assert.IsTrue(s.Use(ItemId.Bow, out _));
            Assert.AreEqual(ArmoryResult.NoAmmo, s.UseArmory(ArmoryAction.Begin, ItemId.Bow, 0, 0, 0));
            s.Bag.Add(ItemId.Wood, 2); s.Bag.Add(ItemId.Stone, 1);
            Assert.IsTrue(s.Craft(System.Array.Find(Recipe.All, x => x.Result.Item == ItemId.Arrow), out var p), p);
            Assert.AreEqual(6, s.Ammo(ItemId.Bow));
            Assert.AreEqual(ArmoryResult.Started, s.UseArmory(ArmoryAction.Begin, ItemId.Bow, 0, 0, 0));
            for (int i = 0; i < 40; i++) s.Tick(.02f);
            int launches = 0;
            s.ArmoryLaunched += _ => launches++;
            Assert.AreEqual(ArmoryResult.Fired, s.UseArmory(ArmoryAction.Release, ItemId.Bow, 0, 0, 0));
            Assert.AreEqual(5, s.Ammo(ItemId.Bow));
            Assert.AreEqual(1, launches);
            var restored = SaveCodec.Decode(SaveCodec.Encode(s), new GameConfig(), TestMap.Shared.Grid);
            Assert.AreEqual(5, restored.Ammo(ItemId.Bow));
            Assert.AreEqual(ItemId.Bow, restored.Hero.Tool);
        }

        [Test]
        public void BlockedEnemyIsNotHitAndUnblockedHitIsDelayed()
        {
            var s = Game.New();
            Game.Heart(s, TestMap.Shared);
            Game.ToNight(s);
            var zombie = Game.SpawnFirst(s);
            var h = s.Hero; h.Yaw = 0; h.Position = zombie.Position - new Vec2(0, 7f); h.Elevation = zombie.Elevation;
            s.Bag.Add(ItemId.Crossbow, 1); s.Bag.Add(ItemId.Bolt, 2);
            Assert.IsTrue(s.Use(ItemId.Crossbow, out _));
            float oldHealth = zombie.Health;
            void Time(float seconds) { for (int i = 0; i < seconds * 60; i++) s.Tick(1f / 60f); }
            // Fix the intended target position so this tests occlusion, not the mover AI.
            void ResetTarget() { zombie.Position = h.Position + new Vec2(0, 7f); zombie.Elevation = h.Elevation; }
            s.ArmoryObstructed = (_, _, _, _) => true;
            Assert.AreEqual(ArmoryResult.Started, s.UseArmory(ArmoryAction.Begin, ItemId.Crossbow, zombie.Id, 0, 0));
            Time(.6f); ResetTarget();
            Assert.AreEqual(ArmoryResult.Fired, s.UseArmory(ArmoryAction.Release, ItemId.Crossbow, zombie.Id, 0, 0));
            Time(.9f);
            Assert.AreEqual(oldHealth, zombie.Health);
            s.ArmoryObstructed = (_, _, _, _) => false;
            Assert.AreEqual(ArmoryResult.Started, s.UseArmory(ArmoryAction.Begin, ItemId.Crossbow, zombie.Id, 0, 0));
            Time(.6f); ResetTarget();
            Assert.AreEqual(ArmoryResult.Fired, s.UseArmory(ArmoryAction.Release, ItemId.Crossbow, zombie.Id, 0, 0));
            Assert.AreEqual(oldHealth, zombie.Health, "the shot has not arrived yet");
            for (int i = 0; i < 15; i++) { ResetTarget(); s.Tick(.02f); }
            Assert.Less(zombie.Health, oldHealth);
        }
    }
}
