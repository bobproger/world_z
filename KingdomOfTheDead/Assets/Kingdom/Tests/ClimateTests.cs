using System;
using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Времена года и погода: порядок, плавность, одинаковость у обоих игроков и влияние на игру.</summary>
    public class ClimateTests
    {
        static Climate At(int seed, int day, float share, DayPhase phase = DayPhase.Day)
        {
            var c = new GameConfig();
            var cycle = new DayCycle(c);
            cycle.Restore(phase, day, phase == DayPhase.Day ? share * c.DayLength : share);
            return Climate.At(seed, cycle, c);
        }

        [Test]
        public void SeasonsFollowOneAnother()
        {
            Assert.AreEqual(Season.Spring, At(1, 1, 0f).Season);
            for (int day = 1; day <= 40; day++) Assert.AreEqual((Season)((day - 1) / 4 % 4), At(5, day, 0f).Season, "день " + day);
            var summer = At(1, 6, 0.5f); var autumn = At(1, 10, 0.5f); var winter = At(1, 14, 0.5f);
            Assert.AreEqual(0f, summer.Snow); Assert.AreEqual(0f, summer.Autumn);
            Assert.AreEqual(1f, autumn.Autumn, 0.01f); Assert.AreEqual(1f, winter.Snow, 0.01f);
            Assert.That(winter.Growth, Is.LessThan(0.7f * summer.Growth)); Assert.That(winter.Pace, Is.LessThan(summer.Pace));
        }

        [Test]
        public void EverythingChangesSmoothlyAndTheSameForBoth()
        {
            var config = new GameConfig();
            for (int seed = 1; seed <= 4; seed++)
            {
                var a = new DayCycle(config); var b = new DayCycle(config);
                Climate? was = null;
                for (int i = 0; i < 24000; i++)
                {
                    a.Tick(0.5f, a.PhaseTime > config.CalmNight); b.Restore(a.Phase, a.Day, a.PhaseTime);
                    var x = Climate.At(seed, a, config); var y = Climate.At(seed, b, config);
                    Assert.AreEqual(x.Rain, y.Rain); Assert.AreEqual(x.Snow, y.Snow); Assert.AreEqual(x.Weather, y.Weather);
                    if (was is Climate w)
                    {
                        float jump = MathF.Max(MathF.Max(MathF.Abs(x.Rain - w.Rain), MathF.Abs(x.Snowfall - w.Snowfall)), MathF.Max(MathF.Max(MathF.Abs(x.Fog - w.Fog), MathF.Abs(x.Clouds - w.Clouds)), MathF.Max(MathF.Abs(x.Snow - w.Snow), MathF.Abs(x.Autumn - w.Autumn))));
                        Assert.That(jump, Is.LessThan(0.06f), $"день {a.Day}, {a.Phase} {a.PhaseTime:0}");
                    }
                    was = x;
                }
            }
        }

        [Test]
        public void EverySeasonHasItsWeather()
        {
            var seen = new Dictionary<Season, int[]>();
            foreach (Season s in Enum.GetValues(typeof(Season))) seen[s] = new int[6];
            for (int seed = 1; seed <= 60; seed++)
                for (int day = 1; day <= 16; day++)
                    for (int k = 0; k < Climate.Spells; k++) { var c = At(seed, day, (k + 0.5f) / Climate.Spells); seen[c.Season][(int)c.Weather]++; }
            foreach (var p in seen) TestContext.WriteLine($"{Climate.Name(p.Key)}: ясно {p.Value[0]}, облачно {p.Value[1]}, дождь {p.Value[2]}, снег {p.Value[3]}, туман {p.Value[4]}, ветер {p.Value[5]}");
            Assert.AreEqual(0, seen[Season.Summer][3], "летом снега нет");
            Assert.AreEqual(0, seen[Season.Winter][2], "зимой дождя нет");
            Assert.Greater(seen[Season.Winter][3], seen[Season.Winter][0]);
            foreach (var p in seen) foreach (int i in new[] { 0, 1, 4, 5 }) Assert.Greater(p.Value[i], 0);
        }
    }
}
