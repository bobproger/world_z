using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class SiegeTests
    {
        internal static Building Create(GameSession s, BuildingType type, int id = 401)
        {
            var p = TestMap.Shared.Camps[0].Position + new Vec2(7f, 3f);
            var site = new Building(id, BuildingDef.Get(type), p, s.Grid.Elevation(p), 0f);
            s.Buildings.Add(site);
            return site;
        }

        internal static void AtEntrance(GameSession s, Building b)
        {
            var entry = s.Anchor(b);
            s.Hero.Position = entry.Entry;
            s.Hero.Elevation = entry.Floor;
            s.Hero.Yaw = b.Yaw + (b.Def.Type == BuildingType.Ballista ? 180f : 0f);
        }

        static void Time(GameSession s, float sec) { for (int i = 0; i < sec * 60; i++) s.Tick(1f / 60f); }

        [Test]
        public void TowerRequiresTheOpenSideAndRestoresTheDeckThenEvacuates()
        {
            var s = Game.New();
            var b = Create(s, BuildingType.Tower);
            Assert.That(s.ToggleStation(b), Is.Not.Null);
            AtEntrance(s, b);
            s.StationAccessBlocked = (_, _, _, _) => true;
            Assert.That(s.ToggleStation(b), Does.Contain("вход"));
            s.StationAccessBlocked = (_, _, _, _) => false;
            Assert.That(new Interactor(TestMap.Shared).Find(s).Kind, Is.EqualTo(InteractionKind.Station));
            Assert.That(s.ToggleStation(b), Is.Null);
            Assert.That(s.HeroStation, Is.SameAs(b));
            Assert.That(s.Hero.Position, Is.EqualTo(b.Position));
            Assert.That(s.Hero.Elevation, Is.EqualTo(b.Elevation + 3.76f).Within(.001f));
            Assert.That(s.ShelterDoor(TestMap.Shared.Village), Is.SameAs(b), "it is attackable, not an invulnerability perch");
            s.Bag.Add(ItemId.Bow, 1); s.Bag.Add(ItemId.Arrow, 2); s.Use(ItemId.Bow, out _);
            Assert.That(s.UseArmory(ArmoryAction.Begin, ItemId.Bow, 0, 0f, 0f), Is.EqualTo(ArmoryResult.Ignored));
            Time(s, 3.0f);
            Assert.That(s.UseArmory(ArmoryAction.Begin, ItemId.Bow, 0, 0f, 0f), Is.EqualTo(ArmoryResult.Started));
            Time(s, .75f);
            Assert.That(s.UseArmory(ArmoryAction.Release, ItemId.Bow, 0, 0f, 0f), Is.EqualTo(ArmoryResult.Fired));
            var restored = SaveCodec.Decode(SaveCodec.Encode(s), new GameConfig(), s.Grid);
            Assert.That(restored.HeroStation?.Id, Is.EqualTo(b.Id));
            Assert.That(restored.Hero.Elevation, Is.EqualTo(s.Hero.Elevation));
            // Check blocked normal descent without recursively evaluating Anchor inside the callback.
            var former = restored.HeroStation;
            restored.StationGroundBlocked = null;
            var old = restored.Anchor(former);
            // Перед лестницей узкая преграда: спускаются чуть сбоку. Занято всё — не спускаются вовсе.
            restored.StationGroundBlocked = (p, y) => Vec2.Distance(p, old.Entry) < .2f;
            Assert.That(restored.Anchor(former).Valid);
            Assert.That(Vec2.Distance(restored.Anchor(former).Entry, old.Entry), Is.EqualTo(.55f).Within(.01f));
            restored.StationGroundBlocked = (p, y) => Vec2.Distance(p, old.Entry) < 1.2f;
            Assert.That(restored.ToggleStation(null), Does.Contain("перекрыт"));
            restored.DamageBuilding(former, former.Health + 1);
            Assert.That(restored.HeroStation, Is.Null);
            Assert.That(restored.Hero.Elevation, Is.EqualTo(restored.Grid.Elevation(restored.Hero.Position)));
            Assert.That(Vec2.Distance(restored.Hero.Position, old.Entry), Is.GreaterThan(1.2f));
        }

        [Test]
        public void BallistaFiresFromTheHandWithoutCarriedBolts()
        {
            var s = Game.New();
            var b = Create(s, BuildingType.Ballista);
            AtEntrance(s, b);
            var anchor = s.Anchor(b);
            Assert.That(Vec2.Distance(anchor.Entry, b.Position), Is.EqualTo(1.63f).Within(.0001f));
            Assert.Null(s.ToggleStation(b));
            Assert.That(Vec2.Distance(s.Hero.Position, b.Position), Is.EqualTo(1.064f).Within(.0001f));
            Assert.That(s.Hero.Elevation, Is.EqualTo(b.Elevation + .191f).Within(.0001f));
            var restored = SaveCodec.Decode(SaveCodec.Encode(s), new GameConfig(), s.Grid);
            Assert.That(restored.HeroStation?.Id, Is.EqualTo(b.Id));
            Assert.That(restored.Hero.Position, Is.EqualTo(anchor.Hold));
            Assert.That(restored.Hero.Elevation, Is.EqualTo(anchor.Deck));
            Time(s, .25f);
            var launch = default(ArmoryShot); int fired = 0;
            s.ArmoryLaunched += a => { launch = a; fired++; };
            s.ArmoryObstructed = (_, _, _, _) => false;
            s.Bag.Add(ItemId.Bolt, 2); s.Bag.Add(ItemId.Arrow, 3);
            Assert.That(s.UseArmory(ArmoryAction.Begin, ItemId.Crossbow, 0, 90, 0), Is.EqualTo(ArmoryResult.Ignored));
            Assert.That(s.UseArmory(ArmoryAction.Begin, ItemId.Crossbow, 0, 180, 0), Is.EqualTo(ArmoryResult.Started));
            Time(s, .1f);
            Assert.That(s.UseArmory(ArmoryAction.Release, ItemId.Crossbow, 0, 180, 0), Is.EqualTo(ArmoryResult.TooSoon));
            Assert.That(s.UseArmory(ArmoryAction.Begin, ItemId.Crossbow, 0, 180, 0), Is.EqualTo(ArmoryResult.Started));
            Time(s, 1.05f);
            Assert.That(s.UseArmory(ArmoryAction.Release, ItemId.Crossbow, 0, 180, 0), Is.EqualTo(ArmoryResult.Fired));
            Assert.That(s.UseArmory(ArmoryAction.Release, ItemId.Crossbow, 0, 180, 0), Is.EqualTo(ArmoryResult.Ignored));
            Assert.That(fired, Is.EqualTo(1));
            Assert.That(launch.Siege, Is.True);
            Assert.That(launch.FromHeight, Is.EqualTo(b.Elevation + 1.84f).Within(.001f));
            Assert.That(s.Bag.Count(ItemId.Bolt), Is.EqualTo(2), "у баллисты свой запас");
            Assert.That(s.Bag.Count(ItemId.Arrow), Is.EqualTo(3));
            Assert.Null(s.ToggleStation(null));
            Assert.That(s.Hero.Position, Is.EqualTo(anchor.Entry));
            Assert.That(s.Hero.Elevation, Is.EqualTo(anchor.Floor));
            Assert.That(s.UseArmory(ArmoryAction.Begin, ItemId.Crossbow, 0, 180, 0), Is.EqualTo(ArmoryResult.Ignored));
        }

        [Test]
        public void EmptyBallistaTurnsAndFiresItselfOnlyForward()
        {
            var s = Game.New();
            Game.Heart(s, TestMap.Shared);
            Game.ToNight(s);
            var b = Create(s, BuildingType.Ballista);
            s.ArmoryObstructed = (_, _, _, _) => false;
            var e = Game.SpawnFirst(s, ZombieType.Mutant);
            s.Hero.Position = b.Position + new Vec2(60f, 0f);
            int shots = 0;
            s.ArmoryLaunched += a => { if (a.Siege) shots++; };
            void Hold(Vec2 at, float sec) { for (int i = 0; i < sec * 30; i++) { foreach (var o in s.Enemies) o.Position = o == e ? at : b.Position + new Vec2(0f, 60f); e.Elevation = b.Elevation; s.Tick(1f / 30f); } }
            // За спиной ложа она мертвеца не видит.
            Hold(b.Position + Vec2.FromYaw(b.Yaw) * 9f, 9f);
            Assert.AreEqual(0, shots);
            var front = b.Position + Vec2.FromYaw(b.Yaw + 180f + 30f) * 15f;
            float before = e.Health;
            Hold(front, SiegeRules.OwnEvery * 2f + 1f);
            Assert.That(shots, Is.InRange(2, 3));
            Assert.Less(e.Health, before - SiegeRules.OwnDamage);
            Assert.AreEqual(0f, Angles.Delta(b.Turret.Value, b.Yaw + 210f), 4f);
            // Встал к ней сам — она слушается только его.
            AtEntrance(s, b);
            Assert.Null(s.ToggleStation(b));
            shots = 0;
            Hold(front, SiegeRules.OwnEvery * 2f);
            Assert.AreEqual(0, shots);
        }
    }
}
