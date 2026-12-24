using System;
using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    [TestFixture]
    public sealed class KeepWeatherRoofTests
    {
        static TownPiece Keep(Town town) => town.Pieces.Find(p => p.Model == "Keep");

        // Same model-to-world orientation as Space3.Facade (local -Z points out of door).
        static Vec2 At(Town town, float localX, float localZ)
        {
            var p = Keep(town);
            return p.At + Vec2.FromYaw(p.Yaw - 90f) * localX + Vec2.FromYaw(p.Yaw + 180f) * localZ;
        }

        static bool Dry(List<WeatherRoofVolume> volumes, Vec2 p, float y)
        {
            foreach (var v in volumes) if (v.HidesCenter(p, y)) return true;
            return false;
        }

        static bool ShaderRule(in WeatherRoofVolume r, Vec2 p, float y)
        {
            // Exact float scalar structure of KingdomWeather.UnderRoof, without Unity APIs.
            var f = r.Footprint;
            var d = p - f.Center;
            float lx = d.X * f.Right.X + d.Z * f.Right.Z;
            float lz = d.X * -f.Right.Z + d.Z * f.Right.X;
            return MathF.Abs(lx) <= f.HalfWidth && MathF.Abs(lz) <= f.HalfDepth
                && y >= r.Bottom && y <= r.Top;
        }

        [Test]
        public void ActualKeepsAreDryInsideButOpenForecourtStillWet()
        {
            var map = TestMap.Fresh();
            var session = GameSession.Begin(new GameConfig(), 7, map);
            Assert.AreEqual(2, map.Towns.Count);
            var all = new List<WeatherRoofVolume>();
            var groups = new List<List<WeatherRoofVolume>>();
            foreach (var town in map.Towns)
            {
                var volumes = new List<WeatherRoofVolume>();
                groups.Add(volumes);
                KeepWeatherRoof.Append(town, volumes);
                all.AddRange(volumes);
                Assert.AreEqual(2, volumes.Count, town.Key + " hall + roofed doorway");
                bool north = town.Key == "North";
                float foot = town.Elevation, head = foot + 1.7f;

                // Reproduces the previous visual bug, but deliberately leaves actual combat protection unchanged.
                Assert.False(session.Sky.Covered(town.Throne), town.Key + " original combat-shelter predicate");
                Assert.True(Dry(volumes, town.Throne, head), town.Key + " ruler hall weather cover");
                for (float x = -4f; x <= 4f; x += .5f)
                    for (float z = -3f; z <= 6f; z += .5f)
                        foreach (float height in new[] { .3f, 1.7f, 3.6f })
                            Assert.True(Dry(volumes, At(town, x,z), foot + height), $"{town.Key} interior ({x},{z},{height})");

                float threshold = north ? -8.6f : -7.2f;
                Assert.True(Dry(volumes, At(town, 0f, threshold), head), town.Key + " threshold under real roof");
                // Open approach and the space visible beyond the door from inside.
                var outside = At(town, 0f, north ? -10.3f : -8.3f);
                Assert.False(Dry(volumes, outside, head), town.Key + " outside door still rains");
                Assert.False(Dry(volumes, town.Square, head), town.Key + " market square not covered by castle");
                Assert.False(Dry(volumes, At(town,0f,0f), foot + 16f), town.Key + " roof/sky above rooms still rains");

                // Both camera cases: outside looking in and inside looking out.
                Assert.True(volumes[0].NearCamera(outside, foot + 2.2f));
                Assert.True(volumes[0].NearCamera(town.Throne, foot + 2.2f));
                Assert.False(volumes[0].NearCamera(town.Throne, foot + 30f));
                Assert.False(volumes[0].NearCamera(town.Square, foot + 2.2f));
            }
            Assert.AreEqual(4, all.Count);
            // Actual world spacing is why only two volumes are sent to the shader near a camera.
            foreach (var a in groups[0])
                foreach (var b in groups[1])
                    Assert.Greater(Vec2.Distance(a.Footprint.Center,b.Footprint.Center),
                        a.Footprint.Radius+b.Footprint.Radius+27f,
                        "The two keeps cannot overlap a single precipitation field.");
        }

        [Test]
        public void RotationAndShaderPackingAgreeAtActualWorldScale()
        {
            var rng = new Rng(6183);
            foreach (string key in new[] { "North", "Gold" })
                foreach (float yaw in new[] { 0f, 31f, 90f, 170f, 270f, 325f })
                {
                    var centre = new Vec2(3500f, -700f);
                    var town = new Town(key, centre, 12f, centre + Vec2.FromYaw(yaw) * 64f, key == "Gold");
                    var volumes = new List<WeatherRoofVolume>();
                    KeepWeatherRoof.Append(town, volumes);
                    Assert.AreEqual(2, volumes.Count);
                    Assert.True(Dry(volumes, At(town, 1f, 2f),14f));
                    Assert.False(Dry(volumes, At(town, 0f, -11f),14f));
                    Assert.False(Dry(volumes, At(town,0f,0f),30f));
                    for (int i = 0; i < 1500; i++)
                    {
                        var point = At(town,rng.Range(-12f,12f),rng.Range(-13f,10f));
                        float y = rng.Range(11f,25f);
                        foreach (var v in volumes)
                            Assert.AreEqual(v.HidesCenter(point,y), ShaderRule(v,point,y), $"{key} yaw {yaw}");
                    }
                }
        }

        [Test]
        public void CameraCullIncludesAllPotentiallyIntersectingCards()
        {
            var map = TestMap.Fresh();
            var rng = new Rng(1236);
            foreach (var town in map.Towns)
            {
                var roofs = new List<WeatherRoofVolume>();
                KeepWeatherRoof.Append(town,roofs);
                foreach (var roof in roofs)
                    for (int i = 0; i < 1000; i++)
                    {
                        var card = roof.Footprint.Point(rng.Range(-1f,1f),rng.Range(-1f,1f));
                        float cardY = rng.Range(roof.Bottom,roof.Top);
                        // A card within the 13m radial × 15m vertical precipitation cube.
                        var camera = card + Vec2.FromYaw(rng.Range(0f,360f))*rng.Range(0f,13f);
                        float cameraY = cardY+rng.Range(-7.9f,7.9f);
                        Assert.True(roof.NearCamera(camera,cameraY));
                    }
            }
        }
    }
}
