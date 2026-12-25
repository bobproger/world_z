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
            Assert.AreEqual(ArmoryResult.TooSoon, state.Change(ArmoryAction.Release, ItemId.Crossbow, .1f));
            Assert.AreEqual(ArmoryResult.Started, state.Change(ArmoryAction.Begin, ItemId.Crossbow, 1));
            state.Cancel();
            Assert.AreEqual(ArmoryResult.Ignored, state.Change(ArmoryAction.Release, ItemId.Crossbow, 1.5f));
            Assert.AreEqual(ArmoryResult.Started, state.Change(ArmoryAction.Begin, ItemId.Crossbow, 2));
            Assert.AreEqual(ArmoryResult.Ignored, state.Change(ArmoryAction.Release, ItemId.Crossbow, 2.1f + ArmoryState.MaxHold));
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

        [Test]
        public void TrunkCatchesTheArrowInsteadOfTheEnemyBehindIt()
        {
            var (s, e) = Range(20f);
            s.ArmoryObstructed = (_, _, _, _) => false;
            var h = s.Hero;
            var shots = new System.Collections.Generic.List<ArmoryShot>();
            s.ArmoryLaunched += shots.Add;
            float yaw = (e.Position - h.Position).Yaw, health = e.Health, trunk = 8f;
            s.ArmoryTrunk = (a, h1, b, h2) => { float all = Vec2.Distance(a, b); return all > trunk ? trunk / all : 1f; };
            Assert.AreEqual(ArmoryResult.Started, s.UseArmory(ArmoryAction.Begin, ItemId.Bow, e.Id, yaw, 0f));
            for (int i = 0; i < 80; i++) s.Tick(1f / 60f);
            e.Position = h.Position + Vec2.FromYaw(yaw) * 20f;
            Assert.AreEqual(ArmoryResult.Fired, s.UseArmory(ArmoryAction.Release, ItemId.Bow, e.Id, yaw, 0f));
            Assert.AreEqual(8f, Vec2.Distance(shots[0].From, shots[0].To), 0.05f, "стрела осталась в стволе");
            for (int i = 0; i < 60; i++) s.Tick(1f / 60f);
            Assert.AreEqual(health, e.Health, "мертвец за деревом цел");
        }

        static (GameSession s, Enemy e) Range(float distance, ZombieType type = ZombieType.Ordinary)
        {
            var s = Game.New();
            Game.Heart(s, TestMap.Shared);
            Game.ToNight(s);
            var e = Game.SpawnFirst(s, type);
            var h = s.Hero; h.Yaw = 0; h.Position = e.Position - new Vec2(0, distance); h.Elevation = e.Elevation;
            s.ArmoryObstructed = (_, _, _, _) => false;
            s.Bag.Add(ItemId.Bow, 1); s.Bag.Add(ItemId.Arrow, 20);
            s.Use(ItemId.Bow, out _);
            return (s, e);
        }

        /// <summary>Держит тетиву seconds секунд, отпускает и ждёт, пока стрела долетит. Возвращает потерянное здоровье.</summary>
        static float Shoot(GameSession s, Enemy e, float seconds, float yaw, float pitch)
        {
            var at = e.Position;
            float before = e.Health;
            Assert.AreEqual(ArmoryResult.Started, s.UseArmory(ArmoryAction.Begin, ItemId.Bow, 0, yaw, pitch));
            for (float t = 0; t < seconds; t += .01f) s.Tick(.01f);
            e.Position = at;
            s.UseArmory(ArmoryAction.Release, ItemId.Bow, e.Id, yaw, pitch);
            for (int i = 0; i < 60; i++) { e.Position = at; s.Tick(.02f); }
            return before - e.Health;
        }

        static float Up(GameSession s, Enemy e, float height) => System.MathF.Atan2(e.Elevation + height - s.Hero.Elevation - 1.2f, Vec2.Distance(e.Position, s.Hero.Position)) * Angles.Rad2Deg;

        [Test]
        public void LongerPullHitsHarderAndEarlyReleaseStillShoots()
        {
            var (s, e) = Range(10f, ZombieType.Mutant);
            float weak = Shoot(s, e, .33f, 0, Up(s, e, 1.2f)), strong = Shoot(s, e, .8f, 0, Up(s, e, 1.2f)), longer = Shoot(s, e, 3f, 0, Up(s, e, 1.2f));
            TestContext.WriteLine($"слабый {weak:0.0}, полный {strong:0.0}, дольше полного {longer:0.0}");
            Assert.Greater(weak, 3f);
            Assert.Greater(strong, weak * 1.8f);
            Assert.AreEqual(strong, longer, .6f);
        }

        [Test]
        public void HeadIsWorthAimingAtAndASlowSideStepDoesNotSaveTheTarget()
        {
            var (s, e) = Range(16f, ZombieType.Mutant);
            float body = Shoot(s, e, .8f, 0, Up(s, e, 1.2f)), head = Shoot(s, e, .8f, 0, Up(s, e, e.Def.Height * .92f));
            Assert.AreEqual(body * ArmoryRules.HeadShot, head, .5f);
            // Мимо тела дальше, чем прощает прицел: промах.
            Assert.AreEqual(0f, Shoot(s, e, .8f, 9f, Up(s, e, 1.2f)), .01f);
            Assert.Greater(Shoot(s, e, .8f, 2.2f, Up(s, e, 1.2f)), 5f, "на волосок мимо — засчитано");
        }

        [Test]
        public void FullDrawReachesFarAndWeakDrawDoesNot()
        {
            var (s, e) = Range(33f, ZombieType.Mutant);
            Assert.AreEqual(0f, Shoot(s, e, .33f, 0, Up(s, e, 1.2f)), .01f);
            Assert.Greater(Shoot(s, e, .8f, 0, Up(s, e, 1.2f)), 10f);
        }
    }
}
