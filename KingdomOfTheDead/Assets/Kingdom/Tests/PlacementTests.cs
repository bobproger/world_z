using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class PlacementTests
    {
        readonly List<Obstacle> _scratch = new List<Obstacle>();
        PlacementError Check(MapData map, BuildingType type, Vec2 p, float yaw, params Building[] built) =>
            PlacementRules.Check(BuildingDef.Get(type), p, yaw, map, built, _scratch).Error;
        static Building Make(int id, BuildingType type, Vec2 p, float yaw = 0) => new Building(id, BuildingDef.Get(type), p, TestMap.Shared.Elevation(p), yaw);

        [Test]
        public void HeartFitsEveryCampAndManyOtherPlaces()
        {
            var map = TestMap.Shared;
            foreach (var camp in map.Camps) Assert.AreEqual(PlacementError.None, Check(map, BuildingType.Heart, camp.Position, 0), camp.Name);
            // Пять точек — не ограничение: свободных мест по острову должно быть много.
            int ok = 0;
            var rng = new Rng(5);
            for (int i = 0; i < 4000; i++)
                if (Check(map, BuildingType.Heart, new Vec2(rng.Range(-1200, 1200), rng.Range(-900, 900)), rng.Range(0, 360)) == PlacementError.None) ok++;
            Assert.That(ok, Is.GreaterThan(400), "свободных мест из 4000 проб");
        }

        /// <summary>Пол хижины не проваливается под землю и не висит: сходни у двери (до 3 м длиной, Doorstep) достают до земли на любом разрешённом склоне.</summary>
        [Test]
        public void HutFloorStaysAboveGroundAndWithinReachOfItsPorch()
        {
            const float floor = 0.15f, porch = 3f * 0.62f;
            var map = TestMap.Shared;
            var def = BuildingDef.Get(BuildingType.Hut);
            var heart = Make(1, BuildingType.Heart, map.Camps[0].Position);
            int fits = 0;
            float highest = 0f;
            var rng = new Rng(11);
            for (int i = 0; i < 6000; i++)
            {
                var p = heart.Position + Vec2.FromYaw(rng.Range(0, 360)) * rng.Range(5, 58);
                float yaw = rng.Range(0, 360);
                var r = PlacementRules.Check(def, p, yaw, map, new[] { heart }, _scratch);
                if (!r.Ok) continue;
                fits++;
                var foot = new Obb(p, def.Width, def.Depth, yaw);
                for (int k = 0; k < 4; k++) Assert.That(map.Elevation(foot.Corner(k)), Is.LessThan(r.Elevation + floor), "земля проступила сквозь пол");
                float rise = r.Elevation + floor - map.Elevation(p + Vec2.FromYaw(yaw) * (def.DoorOffset + 1.6f));
                highest = System.MathF.Max(highest, rise);
            }
            Assert.That(fits, Is.GreaterThan(50), "мест для хижины у первого лагеря");
            Assert.That(highest, Is.LessThan(porch), "самый высокий порог");
        }

        [Test]
        public void ForbiddenGroundIsRejected()
        {
            var map = TestMap.Shared;
            Assert.AreEqual(PlacementError.OldVillage, Check(map, BuildingType.Heart, map.VillageCenter, 0));
            Assert.AreEqual(PlacementError.OutOfMap, Check(map, BuildingType.Heart, new Vec2(-1278, 0), 0));
            Assert.AreEqual(PlacementError.Water, Check(map, BuildingType.Heart, map.WaterAccess[0].Position, 0));
            var trees = new List<VhmpRecord>();
            map.Nearby(map.Camps[0].Position, 40, trees, null);
            foreach (var t in trees)
                Assert.AreNotEqual(PlacementError.None, Check(map, BuildingType.Heart, t.Position, 0), "сердце на дереве " + t.Id);
            // Круче 45° под пятном 3 м не строится ничего.
            int steep = 0;
            for (float x = -1100; x < 1100 && steep < 5; x += 7)
                for (float z = -800; z < 800 && steep < 5; z += 7)
                {
                    var p = new Vec2(x, z);
                    if (map.IsWater(p) || map.Grid.SlopeDegrees(p) < 40) continue;
                    steep++;
                    Assert.AreNotEqual(PlacementError.None, Check(map, BuildingType.Heart, p, 0), p.ToString());
                }
            Assert.AreEqual(5, steep);
        }

        [Test]
        public void FelledTreeFreesGroundOnlyAfterStumpIsGone()
        {
            var map = TestMap.Fresh();
            map.Harvest = new HarvestLedger();
            var trees = new List<VhmpRecord>();
            map.Nearby(map.Camps[0].Position, 45, trees, null);
            foreach (var t in trees)
            {
                if (Check(map, BuildingType.Heart, t.Position, 0) != PlacementError.Tree) continue;
                void Chop() { while (!map.Harvest.HitTree(t.Id, 0.4f, 30f).Finished) { } }
                Chop();
                Assert.AreEqual(PlacementError.Tree, Check(map, BuildingType.Heart, t.Position, 0), "пень ещё мешает");
                Chop();
                if (Check(map, BuildingType.Heart, t.Position, 0) == PlacementError.None) return;
            }
            Assert.Fail("не нашлось дерева, после уборки которого можно строить");
        }

        [Test]
        public void NeighboursAndHeartRules()
        {
            var map = TestMap.Shared;
            var c = map.Camps[0].Position;
            var heart = Make(1, BuildingType.Heart, c);
            Assert.AreEqual(PlacementError.None, Check(map, BuildingType.Palisade, c, 0), "строить можно и без сердца");
            Assert.AreEqual(PlacementError.HeartExists, Check(map, BuildingType.Heart, c + new Vec2(5, 0), 0, heart));
            Assert.AreEqual(PlacementError.Building, Check(map, BuildingType.Chest, c + new Vec2(1.6f, 0), 0, heart));
            Assert.AreEqual(PlacementError.None, Check(map, BuildingType.Chest, c + new Vec2(2.4f, 0), 0, heart));
            Assert.AreEqual(PlacementError.None, Check(map, BuildingType.Chest, map.Camps[4].Position, 0, heart), "и далеко от него");
            var closed = new BuildingDef { Type = BuildingType.Fence, Name = "Закрытое", Width = 1f, Depth = 1f, Height = 1f, MaxHealth = 1f, Cost = Cost.Free, Locked = "позже" };
            Assert.AreEqual(PlacementError.Locked, PlacementRules.Check(closed, c + new Vec2(5f, 0f), 0, map, new[] { heart }, new List<Obstacle>()).Error);
            heart.Health = 0;
            Assert.AreEqual(PlacementError.None, Check(map, BuildingType.Chest, c + new Vec2(2.4f, 0), 0, heart), "сердце пало, а строить можно");
        }

        /// <summary>К лестнице башни и к баллисте всегда остаётся подход: ни соседняя постройка, ни дерево его не закрывают.</summary>
        [Test]
        public void NothingStandsInFrontOfTowerLadder()
        {
            var map = TestMap.Shared;
            var c = map.Camps[0].Position;
            var heart = Make(1, BuildingType.Heart, c);
            int towers = 0, refused = 0;
            for (int i = 0; i < 400; i++)
            {
                var p = c + Vec2.FromYaw(i * 137.5f) * (6f + i * 0.06f);
                float yaw = i * 40f % 360f;
                if (Check(map, BuildingType.Tower, p, yaw, heart) != PlacementError.None) continue;
                towers++;
                var tower = Make(2, BuildingType.Tower, p, yaw);
                var entry = SiegeRules.Entry(BuildingType.Tower, p, yaw);
                foreach (var type in new[] { BuildingType.Camp, BuildingType.Hut, BuildingType.Chest, BuildingType.Palisade })
                    for (int k = 0; k < 12; k++)
                    {
                        var at = entry + Vec2.FromYaw(k * 30f) * (k % 4 * 1.5f);
                        if (Check(map, type, at, k * 25f, heart, tower) == PlacementError.None)
                            Assert.That(new Obb(at, BuildingDef.Get(type).Width, BuildingDef.Get(type).Depth, k * 25f).Distance(entry), Is.GreaterThanOrEqualTo(SiegeRules.Doorway), type.ToString());
                        else refused++;
                    }
                // И наоборот: башню нельзя повернуть лестницей в хижину.
                var wall = Make(3, BuildingType.Chest, entry);
                Assert.AreEqual(PlacementError.Building, Check(map, BuildingType.Tower, p, yaw, heart, wall));
            }
            TestContext.WriteLine($"башен {towers}, отказов рядом {refused}");
            Assert.That(towers, Is.GreaterThan(30));
            Assert.That(refused, Is.GreaterThan(100));
        }

        [Test]
        public void WallsJoinButDoNotStack()
        {
            var map = TestMap.Shared;
            var c = map.Camps[0].Position;
            var heart = Make(1, BuildingType.Heart, c);
            var wall = Make(2, BuildingType.Palisade, c + new Vec2(0, 5));
            Assert.AreEqual(PlacementError.None, Check(map, BuildingType.Palisade, c + new Vec2(3, 5), 0, heart, wall), "вплотную в линию");
            Assert.AreEqual(PlacementError.None, Check(map, BuildingType.Palisade, c + new Vec2(1.5f, 3.5f), 90, heart, wall), "угол");
            Assert.AreEqual(PlacementError.Building, Check(map, BuildingType.Palisade, c + new Vec2(0.5f, 5), 0, heart, wall), "поверх");
            Assert.AreEqual(PlacementError.Building, Check(map, BuildingType.Palisade, c + new Vec2(0, 5), 90, heart, wall), "крест");

            var p = c + new Vec2(3.3f, 5.4f);
            Assert.IsTrue(PlacementRules.SnapWall(BuildingDef.Get(BuildingType.Palisade), ref p, 0, new[] { heart, wall }));
            Assert.That(Vec2.Distance(p, c + new Vec2(3, 5)), Is.LessThan(0.01f), "секция прилипла к концу соседней");
            var far = c + new Vec2(8, 9);
            Assert.IsFalse(PlacementRules.SnapWall(BuildingDef.Get(BuildingType.Palisade), ref far, 0, new[] { heart, wall }));
        }

        [Test]
        public void FoundationCarriesBuildings()
        {
            var map = TestMap.Shared;
            var c = map.Camps[0].Position;
            var heart = Make(1, BuildingType.Heart, c);
            var f = Make(2, BuildingType.Foundation, c + new Vec2(4.2f, 0));
            var on = PlacementRules.Check(BuildingDef.Get(BuildingType.Workbench), f.Position, 20, map, new[] { heart, f }, _scratch);
            Assert.AreEqual(PlacementError.None, on.Error);
            Assert.That(on.Elevation, Is.EqualTo(f.Elevation + f.Def.Height).Within(1e-3), "стоит на площадке");
            Assert.AreEqual(PlacementError.Building, Check(map, BuildingType.Workbench, f.Position + new Vec2(2, 0), 0, heart, f), "половина висит в воздухе");
        }

        (HeadlessGame game, Plan support, Villager worker, Vec2 elsewhere) PendingFoundation()
        {
            var g=new HeadlessGame(TestMap.Fresh(),11){Bot=null};
            var s=g.S;var map=g.Map;var home=map.Camps[0].Position;
            s.Hero.Position=home+new Vec2(-5,0);s.Folk.Enter(map);
            g.Heart(home);
            var worker=s.Folk.People[0];worker.Stage=VillagerStage.Settled;worker.Job=Job.Builder;
            worker.Position=home+new Vec2(-5,-5);worker.Elevation=map.Elevation(worker.Position);
            s.Bag.Add(ItemId.Wood,60);s.Bag.Add(ItemId.Stone,30);
            var foundation=BuildingDef.Get(BuildingType.Foundation);var bench=BuildingDef.Get(BuildingType.Workbench);
            Plan support=null;
            for(int i=0;i<200&&support==null;i++)
            {
                var at=home+Vec2.FromYaw(i*17f)*(7f+.08f*i);
                var check=s.CheckPlan(foundation,at,0,map); if(!check.Ok)continue;
                var floor=new Building(9000,foundation,at,check.Elevation,0);
                var buildings=new List<Building>(s.Buildings){floor};
                var top=PlacementRules.Check(bench,at,0,map,buildings,new List<Obstacle>());
                if(!top.Ok || top.Elevation<=map.Elevation(at)+.1f)continue;
                support=s.Mark(foundation,at,0,map,out _);
            }
            Assert.IsNotNull(support);
            Assert.IsFalse(s.Buildings.Exists(b=>b.Def.Type==BuildingType.Foundation));
            Vec2 elsewhere=default;bool valid=false;
            for(int i=0;i<200&&!valid;i++)
            {
                var at=home+Vec2.FromYaw(19f*i)*(12f+.1f*i);
                if(Vec2.Distance(at,support.Site.Position)<6f)continue;
                if(!s.CheckPlacement(bench,at,0,map).Ok)continue;
                elsewhere=at;valid=true;
            }
            Assert.IsTrue(valid);
            return(g,support,worker,elsewhere);
        }

        [TestCase(false),TestCase(true)]
        public void APlanIsNotASolidFoundationForManualPlacement(bool moving)
        {
            var (g,support,worker,elsewhere)=PendingFoundation();var s=g.S;var map=g.Map;
            var at=support.Site.Position;var d=BuildingDef.Get(BuildingType.Workbench);
            Building bench=moving?s.Build(d,elsewhere,0,map,out _):null;
            if(moving)Assert.IsNotNull(bench);
            int before=s.Resources().Count(ItemId.Wood);
            bool allowed;
            if(moving)allowed=s.Move(bench,at,0,map,out _);
            else {bench=s.Build(d,at,0,map,out _);allowed=bench!=null;}
            if(allowed)TestContext.WriteLine($"Ghost foundation: move={moving}, workbench exists={s.Buildings.Contains(bench)}, elevationAboveGround={bench.Elevation-map.Elevation(at):F3}, foundationBuilt=false");
            Assert.IsFalse(allowed,"paper blueprint is not a solid working platform");
            Assert.AreEqual(before,s.Resources().Count(ItemId.Wood),"failed placement costs nothing");
            if(moving)Assert.AreEqual(elsewhere,bench.Position);
            StringAssert.Contains("дострой фундамент",s.CheckPlacement(d,at,0,map).Message);
            Assert.IsNull(s.BuildFor(d,at,0,map,out var remote),"authoritative host must reject it too");
            StringAssert.Contains("дострой фундамент",remote.Message);
            Assert.IsTrue(s.CheckPlan(d,at,0,map).Ok,"ordinary automatic plan queue unchanged");

            // An actual builder finishes the foundation, then the very same site is valid.
            var builder=new RaisePlan(s,worker,support);
            for(int i=0;i<100&&s.Folk.Plans.Contains(support);i++)builder.Strike();
            Assert.IsTrue(s.Buildings.Contains(support.Site));Assert.AreEqual(0,s.Folk.Plans.Count);
            if(moving)Assert.IsTrue(s.Move(bench,at,0,map,out var moved),moved.Message);
            else Assert.IsNotNull(s.Build(d,at,0,map,out _));
        }

        [Test]
        public void PreviewSpendsNothingAndConfirmSpendsOnce()
        {
            var map = TestMap.Shared;
            var s = new GameSession(new GameConfig(), 1, map.Grid);
            s.Hero.Position = map.Camps[0].Position + new Vec2(4, 0);
            var def = BuildingDef.Get(BuildingType.Heart);
            Assert.AreEqual(PlacementError.NoResources, s.CheckPlacement(def, map.Camps[0].Position, 0, map).Error);
            Assert.IsNull(s.Build(def, map.Camps[0].Position, 0, map, out _));
            s.Bag.Add(ItemId.Wood, 30); s.Bag.Add(ItemId.Stone, 10);
            for (int i = 0; i < 50; i++) s.CheckPlacement(def, map.Camps[0].Position, i * 7, map);
            Assert.AreEqual(30, s.Bag.Count(ItemId.Wood));
            Assert.IsNull(s.Build(def, map.VillageCenter, 0, map, out var bad));
            Assert.AreEqual(PlacementError.OldVillage, bad.Error);
            Assert.AreEqual(30, s.Bag.Count(ItemId.Wood), "запрет не тратит материал");
            Assert.AreEqual(PlacementError.Creature, s.CheckPlacement(def, s.Hero.Position, 0, map).Error, "нельзя замуровать героя");
            Assert.IsNotNull(s.Build(def, map.Camps[0].Position, 0, map, out _));
            Assert.AreEqual(30 - 12, s.Bag.Count(ItemId.Wood));
            Assert.AreEqual(10 - 6, s.Bag.Count(ItemId.Stone));
        }
    }
}
