using System;
using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class WeatherCardRangeTests
    {
        static float OldRank(int i) => (i + .5f) / 1500;
        static float Around(float x, int direction) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(x) + direction);

        [Test]
        public void EveryRankThresholdKeepsExactlyTheOldVisibleCards()
        {
            var amounts = new List<float> { 0f, 1f, .45f, .75f, Around(.45f,-1), Around(.45f,1), Around(.75f,-1), Around(.75f,1) };
            for (int i = 0; i < WeatherCardRange.Total; i++)
            {
                float r = OldRank(i);
                Assert.AreEqual(r, WeatherCardRange.Rank(i));
                amounts.Add(r);
                amounts.Add(Around(r,-1));
                amounts.Add(Around(r,1));
            }
            // Also dense sample of intermediate climate blends.
            for (int i = 0; i <= 10000; i++) amounts.Add(i / 10000f);
            long comparisons = 0;
            foreach (float amount in amounts)
            {
                int limit = WeatherCardRange.Count(WeatherCardRange.Submesh(amount));
                for (int i = 0; i < 1500; i++)
                {
                    bool old = OldRank(i) <= amount;
                    bool next = i < limit && WeatherCardRange.Rank(i) <= amount;
                    if (old != next) Assert.Fail($"Amount {amount:R}, particle {i}");
                    comparisons++;
                }
            }
            TestContext.WriteLine($"Exact threshold cases {amounts.Count}, card comparisons {comparisons}");
        }

        [Test]
        public void IndexPrefixesAndAllProfileMaximaMatchOriginalWinding()
        {
            var index = WeatherCardRange.Indices();
            Assert.AreEqual(1500*6,index.Length);
            for (int p = 0; p < 3; p++)
            {
                int want = p == 0 ? 675 : p == 1 ? 1125 : 1500;
                int limit = WeatherCardRange.Count(p);
                Assert.AreEqual(want,limit);
                Assert.AreEqual(want*6,WeatherCardRange.IndexCount(p));
                Assert.AreEqual(p,WeatherCardRange.Submesh(new[] {.45f,.75f,1f}[p]));
                for (int i = 0; i < limit; i++)
                {
                    int v = i * 4, t = i * 6;
                    Assert.AreEqual(v,index[t]);
                    Assert.AreEqual(v+1,index[t+1]);
                    Assert.AreEqual(v+2,index[t+2]);
                    Assert.AreEqual(v,index[t+3]);
                    Assert.AreEqual(v+2,index[t+4]);
                    Assert.AreEqual(v+3,index[t+5]);
                }
            }
        }

        [Test]
        public void ClimateAndKeepMasksDoNotChangeTheDrawnSet()
        {
            var map = TestMap.Fresh();
            var config = new GameConfig();
            var cycle = new DayCycle(config);
            var rng = new Rng(7412);
            float[] thrift={.45f,.75f,1f};
            int[] maxCount = new int[3], maxVisible = new int[3];
            long checks=0;int samples=0,both=0;
            foreach (var town in map.Towns)
            {
                var masks = new List<WeatherRoofVolume>();
                KeepWeatherRoof.Append(town,masks);
                var keep = town.Pieces.Find(p=>p.Model=="Keep");
                foreach (var eye in new[] { (at:town.Throne, y:town.Elevation+2.6f), (at:keep.At+Vec2.FromYaw(keep.Yaw)*12f,y:town.Elevation+2.6f), (at:keep.At,y:town.Elevation+27f) })
                {
                    // Stable deterministic world-space test pattern surrounding the eye; no Unity rendering.
                    var offsets = new Vec2[1500]; var ys = new float[1500]; var covered = new bool[1500]; var frustum = new bool[1500];
                    for (int i=0;i<1500;i++)
                    {
                        offsets[i]=new Vec2(rng.Range(-13,13),rng.Range(-13,13));
                        ys[i]=eye.y+rng.Range(-7.5f,7.5f);
                        frustum[i]=offsets[i].Length<13f;
                        foreach (var mask in masks) if (mask.HidesCenter(eye.at+offsets[i],ys[i])) { covered[i]=true; break; }
                    }
                    for (int seed=1;seed<=6;seed++)
                        for (int day=1;day<=16;day++)
                            foreach (DayPhase phase in new[]{DayPhase.Day,DayPhase.Night})
                            {
                                float len=phase==DayPhase.Day?config.DayLength:90f;
                                for (int k=0;k<=23;k++)
                                {
                                    cycle.Restore(phase,day,len*k/23f);
                                    var air=Climate.At(seed,cycle,config);
                                    if (air.Rain>.02f && air.Snowfall>.02f) both++;
                                    for (int p=0;p<3;p++)
                                        foreach (float precipitation in new[]{air.Rain,air.Snowfall})
                                        {
                                            if (precipitation<=.02f) continue;
                                            float amount=precipitation*thrift[p];
                                            int limit=WeatherCardRange.Count(WeatherCardRange.Submesh(amount));
                                            int n=0;
                                            for (int i=0;i<1500;i++)
                                            {
                                                bool old = OldRank(i)<=amount && frustum[i] && !covered[i];
                                                bool next = i<limit && WeatherCardRange.Rank(i)<=amount && frustum[i] && !covered[i];
                                                if(old!=next)Assert.Fail($"Climate mask mismatch {town.Key}, {p}, {seed}, {day}, {i}");
                                                if(next)n++;
                                                checks++;
                                            }
                                            maxCount[p]=Math.Max(maxCount[p],limit);
                                            maxVisible[p]=Math.Max(maxVisible[p],n);
                                            samples++;
                                        }
                                }
                            }
                }
            }
            Assert.AreEqual(new[]{675,1125,1500},maxCount);
            TestContext.WriteLine($"Climate draws {samples}, both-weather states {both}, exact card/roof comparisons {checks}; max submitted cards {string.Join("/",maxCount)}, sampled shown cards {string.Join("/",maxVisible)}");
        }
    }
}
