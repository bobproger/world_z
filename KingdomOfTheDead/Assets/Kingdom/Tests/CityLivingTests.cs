using System;
using System.Linq;
using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class CityLivingTests
    {
        [Test]
        public void HensWanderTheirYardAndNeverWalkIntoAWall()
        {
            foreach (string key in new[] { "North", "Gold" })
            {
                var center = new Vec2(381f, 470f);
                var t = new Town(key, center, 2f, center + Vec2.FromYaw(37f) * Town.Apothem, key == "Gold");
                var yard = new Barnyard(t);
                Assert.That(yard.Hens.Count, Is.GreaterThanOrEqualTo(8), key);
                var start = yard.Hens.Select(h => h.Position).ToArray();
                float moved = 0f, fled = 0f;
                for (int i = 0; i < 2400; i++)
                {
                    // Последнюю минуту герой ходит за первой курицей по пятам.
                    var hero = i > 1200 ? yard.Hens[0].Position + new Vec2(1.2f, 0f) : new Vec2(0f, 0f);
                    yard.Tick(0.05f, hero);
                    foreach (var h in yard.Hens) Assert.IsFalse(t.Solid(h.Position, 0.1f), $"{key}: курица в преграде");
                    if (yard.Hens[0].State == BeastState.Flee) fled += 0.05f;
                }
                for (int i = 0; i < start.Length; i++) moved = MathF.Max(moved, Vec2.Distance(start[i], yard.Hens[i].Position));
                Assert.That(moved, Is.GreaterThan(1f)); Assert.That(fled, Is.GreaterThan(2f));
            }
        }

        [Test]
        public void YardsFillBothTownsWithoutClosingAnything()
        {
            foreach (string key in new[] { "North", "Gold" })
            {
                var center = new Vec2(381f, 470f);
                var t = new Town(key, center, 2f, center + Vec2.FromYaw(37f) * Town.Apothem, key == "Gold");
                var again = new Town(key, center, 2f, center + Vec2.FromYaw(37f) * Town.Apothem, key == "Gold");
                var yard = t.Pieces.Where(p => TownYards.Name(p) != null).ToArray();
                CollectionAssert.AreEqual(yard.Select(p => p.Model + p.At.X + p.At.Z), again.Pieces.Where(p => TownYards.Name(p) != null).Select(p => p.Model + p.At.X + p.At.Z), "у обоих игроков двор один");
                foreach (var g in yard.GroupBy(p => p.Id)) TestContext.WriteLine($"{key} {g.Key}: {string.Join(" ", g.GroupBy(p => TownYards.Name(p)).Select(x => x.Key.Replace("KD_CL_", "") + "×" + x.Count()))}");
                Assert.That(yard.Length, Is.GreaterThan(90), key);
                Assert.That(yard.Count(p => TownYards.IsTree(TownYards.Name(p))), Is.GreaterThan(10), key);
            }
        }

        [Test]
        public void CityLivingStableAcrossGateAnglesAndRebuilds()
        {
            var ids = new HashSet<string>();
            foreach (string key in new[] {"North","Gold"})
            {
                foreach(float yaw in new[] {0f, 90f,180f,-90f,37f})
                {
                    var center=new Vec2(381f,470f);
                    var t = new Town(key, center, 2f, center + Vec2.FromYaw(yaw) * Town.Apothem, key=="Gold");
                    var pieces = t.Pieces.Where(p => CityLivingLayout.IsPiece(p.Model)).ToArray();
                    Assert.AreEqual(29, pieces.Length);
                    Assert.AreEqual(29, pieces.Select(p=>p.Id).Distinct().Count());
                    CityLivingLayout.Append(t);
                    Assert.AreEqual(29, t.Pieces.Count(p=>CityLivingLayout.IsPiece(p.Model)));
                    var l = new CityLivingLayout(new [] {t});
                    var well = l.Spots.Single(s=>s.Action=="At_DrawWater");
                    Assert.AreEqual(key.ToLowerInvariant()+".well/At_DrawWater", well.Id);
                    var again = new CityLivingLayout(new[] {new Town(key,center,2f,center+Vec2.FromYaw(yaw)*Town.Apothem,key=="Gold")});
                    Assert.AreEqual(well.Approach, again.Spots.Single(s=>s.Action=="At_DrawWater").Approach);
                    // Exact approach within the anchor itself, not guessed from a model bound or FBX renderer.
                    Assert.IsTrue(l.TryNearestSpot(well.Approach,.25f,out var town,out var id,out var action,out var at));
                    Assert.AreSame(t,town);
                    Assert.AreEqual(well.Id,id); Assert.AreEqual("At_DrawWater",action); Assert.AreEqual(well.Approach,at);
                    Assert.IsFalse(l.TryNearestSpot(center+new Vec2(300f,300f),5f,out _,out _,out _,out _));
                    Assert.IsFalse(l.TryNearestSpot(center,-5f,out _,out _,out _,out _));
                    if(yaw==0f) foreach(var p in pieces) Assert.IsTrue(ids.Add(p.Id),p.Id);
                }
            }
            Assert.AreEqual(58,ids.Count);
        }

        [Test]
        public void CityLivingAllAnchorsAndExistingTownRoutesAccessible()
        {
            var map=TestMap.Fresh();
            var living=new CityLivingLayout(map.Towns);
            Assert.AreEqual(58,map.Towns.SelectMany(t=>t.Pieces).Count(p=>CityLivingLayout.IsPiece(p.Model)));
            foreach(var t in map.Towns)
            {
                var nav=new GridNav(t.Center,90f,.25f,p=>!t.Solid(p,.38f));
                foreach(var s in living.Spots.Where(s=>s.Town==t))
                {
                    Assert.IsFalse(t.Solid(s.Approach,.38f), s.Id+" inside blocker");
                    Assert.IsNotNull(nav.Find(t.Gate+(t.Gate-t.Center).Normalized*10f,s.Approach,out bool complete,.5f),s.Id);
                    Assert.IsTrue(complete,s.Id+" inaccessible");
                }
            }
        }
    }
}
