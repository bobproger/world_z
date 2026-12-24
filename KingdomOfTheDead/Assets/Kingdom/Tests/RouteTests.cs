using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Контрольный маршрут из поручения: лес → брод → Старый Брод.</summary>
    public class RouteTests
    {
        static readonly Vec2 Ford = new Vec2(-84, 30), FarBank = new Vec2(-76, 22);

        /// <summary>Те же правила, что у героя: не глубже брода и не круче 40°.</summary>
        static bool Walkable(MapData map, Vec2 p) =>
            PlanningGrid.InBounds(p) && (!map.Grid.IsWater(p) || map.WaterDepth(p) < MapData.WadeDepth) && map.Grid.SlopeDegrees(p) < 40f;

        [Test]
        public void ForestToFordToOldFordVillageIsWalkable()
        {
            var map = TestMap.Shared;
            var gate = map.Village[0];
            Assert.AreEqual("TumbledGate", gate.Model);
            var nav = new GridNav(new Vec2(-130, 25), 130, 1f, p => Walkable(map, p));
            var there = nav.Find(map.Start.Position, FarBank, out bool complete, 2f);
            Assert.IsTrue(complete, "лес → брод → другой берег");
            float wet = 0, deepest = 0;
            for (int i = 1; i < there.Count; i++)
            {
                Assert.That(Math.Abs(map.Grid.Elevation(there[i]) - map.Grid.Elevation(there[i - 1])), Is.LessThan(1.3f), "без обрывов на пути");
                if (!map.Grid.IsWater(there[i])) continue;
                wet += Vec2.Distance(there[i], there[i - 1]);
                deepest = Math.Max(deepest, map.WaterDepth(there[i]));
                Assert.That(Vec2.Distance(there[i], Ford), Is.LessThan(20), "ручей переходится именно у брода");
            }
            Assert.That(wet, Is.InRange(5, 25), "ширина брода, м");
            Assert.That(deepest, Is.InRange(0.2f, 0.85f), "глубина брода, м");
            var back = nav.Find(FarBank, gate.Position, out complete, 4f);
            Assert.IsTrue(complete, "брод → Старый Брод");
            Assert.That(back.Count, Is.GreaterThan(80));
        }

        [Test]
        public void StreamIsTooDeepAwayFromFord()
        {
            var map = TestMap.Shared;
            var csv = new Csv(System.IO.File.ReadAllText(System.IO.Path.Combine(TestMap.Folder, "Planning8m", "stream.csv")));
            int deep = 0, total = 0;
            for (int i = 0; i < csv.Rows.Count; i++)
            {
                var p = new Vec2(csv.Float(i, "east"), csv.Float(i, "north"));
                if (Vec2.Distance(p, Ford) < 40) continue;
                total++;
                if (map.WaterDepth(p) > MapData.WadeDepth) deep++;
            }
            Assert.That(deep / (float)total, Is.GreaterThan(0.95f), $"{deep} из {total}");
            Assert.AreEqual(0, map.WaterDepth(map.Start.Position));
            Assert.That(map.WaterDepth(new Vec2(-1200, -900)), Is.GreaterThan(3), "море");
        }

        [Test]
        public void EveryCampIsReachableFromStart()
        {
            var map = TestMap.Shared;
            var nav = new GridNav(new Vec2(1280, 0), 2560, 4f, p => Walkable(map, p));
            // Через перешеек пешком доходят до всех новых мест, до обоих королевств и обратно.
            foreach (var place in map.Camps.Concat(map.ExplorationSites).Concat(map.Kingdoms))
            {
                nav.Find(map.Start.Position, place.Position, out bool complete, 8f);
                Assert.IsTrue(complete, place.Name);
            }
            foreach (var road in map.Roads)
                foreach (var p in road.Value)
                    Assert.IsTrue(Walkable(map, p), $"дорога {road.Key} проходима у {p.X:0}; {p.Z:0}: глубина {map.WaterDepth(p):0.0}, уклон {map.Grid.SlopeDegrees(p):0}");
        }

        [Test]
        public void EveryHouseHasDryEntrance()
        {
            var map = TestMap.Shared;
            foreach (var v in map.Village)
            {
                Assert.IsFalse(map.Grid.IsWater(v.Entry), v.Id);
                Assert.IsTrue(map.InVillage(v.Position), v.Id);
            }
        }

        [Test]
        public void ClosedPalisadeForcesZombieToBreakIt()
        {
            var map = TestMap.Shared;
            var game = new HeadlessGame(map, 7);
            var heart = game.Heart(map.Camps[0].Position);
            game.Ring(heart.Position, 6.2f, gate: false);
            game.Bot = null;
            game.S.Hero.Position = heart.Position + new Vec2(200, 0);
            Game.ToNight(game.S);
            Building broken = null;
            game.S.BuildingRemoved += b => broken ??= b;
            bool crossed = false;
            for (float t = 0; t < 900 && broken == null; t += 0.05f)
            {
                game.Step(0.05f);
                foreach (var e in game.S.Enemies)
                    foreach (var b in game.S.Buildings)
                        if (b.BlocksPath && b.Footprint.Contains(e.Position)) crossed = true;
            }
            Assert.IsFalse(crossed, "никто не прошёл сквозь стену");
            Assert.IsNotNull(broken, "зомби сломал преграду");
            Assert.IsTrue(broken.Def.IsWall);
            Assert.AreEqual(heart.Def.MaxHealth, heart.Health, "до сердца он до этого не дотянулся");
            for (float t = 0; t < 900 && game.S.Status == SessionStatus.Playing; t += 0.05f) game.Step(0.05f);
            Assert.AreEqual(SessionStatus.Defeat, game.S.Status, "дальше дошёл до сердца и разрушил его");
        }

        [Test]
        public void GapInPalisadeIsUsedInsteadOfBreaking()
        {
            var map = TestMap.Shared;
            var game = new HeadlessGame(map, 7);
            var heart = game.Heart(map.Camps[0].Position);
            game.Ring(heart.Position, 6.2f, gate: true);
            foreach (var b in game.S.Buildings) if (b.Def.Type == BuildingType.Gate) { game.S.ToggleDoor(b); Assert.IsTrue(b.DoorOpen); }
            game.Bot = null;
            game.S.Hero.Position = heart.Position + new Vec2(200, 0);
            Game.ToNight(game.S);
            int hurtWalls = 0;
            game.S.BuildingHurt += b => { if (b.Def.IsWall) hurtWalls++; };
            for (float t = 0; t < 400 && heart.Health == heart.Def.MaxHealth; t += 0.05f) game.Step(0.05f);
            Assert.That(heart.Health, Is.LessThan(heart.Def.MaxHealth), "нашёл открытые ворота и дошёл до сердца");
            Assert.AreEqual(0, hurtWalls, "стены при этом не ломал");
        }
    }
}
