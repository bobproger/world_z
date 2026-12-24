using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Кто летает вокруг героя: днём бабочки и птицы, тёплой ночью светлячки, зимой и в ливень почти никого.</summary>
    public class FlutterTests
    {
        static Climate Find(Season season, Weather weather, DayPhase phase)
        {
            var config = new GameConfig();
            for (int seed = 1; seed < 400; seed++)
            {
                var cycle = new DayCycle(config);
                int day = (int)season * Climate.DaysPerSeason + 2;
                cycle.Restore(phase, day, phase == DayPhase.Day ? 0.5f * config.DayLength : 30f);
                var air = Climate.At(seed, cycle, config);
                if (air.Season == season && air.Weather == weather) return air;
            }
            Assert.Fail($"нет погоды {season} {weather}");
            return default;
        }

        [Test]
        public void ButterfliesLiveOnWarmDryDays()
        {
            var summer = Find(Season.Summer, Weather.Clear, DayPhase.Day);
            Assert.That(Flutter.Butterflies(summer, 1f), Is.GreaterThan(0.9f));
            Assert.That(Flutter.Butterflies(summer, 0.1f), Is.EqualTo(0f));
            Assert.That(Flutter.Butterflies(Find(Season.Spring, Weather.Rain, DayPhase.Day), 1f), Is.LessThan(0.05f));
            Assert.That(Flutter.Butterflies(Find(Season.Winter, Weather.Clear, DayPhase.Day), 1f), Is.EqualTo(0f));
        }

        [Test]
        public void FirefliesGlowOnlyOnWarmNights()
        {
            Assert.That(Flutter.Fireflies(Find(Season.Summer, Weather.Clear, DayPhase.Night), 0f), Is.GreaterThan(0.9f));
            Assert.That(Flutter.Fireflies(Find(Season.Summer, Weather.Clear, DayPhase.Day), 1f), Is.EqualTo(0f));
            Assert.That(Flutter.Fireflies(Find(Season.Winter, Weather.Clear, DayPhase.Night), 0f), Is.EqualTo(0f));
        }

        [Test]
        public void BirdsFlyByDayAndFleeSoonerFromARider()
        {
            var summer = Find(Season.Summer, Weather.Clear, DayPhase.Day);
            Assert.That(Flutter.Birds(summer, 1f), Is.EqualTo(1f)); Assert.That(Flutter.Birds(summer, 0f), Is.EqualTo(0f));
            Assert.That(Flutter.Birds(Find(Season.Winter, Weather.Clear, DayPhase.Day), 1f), Is.EqualTo(0.5f).Within(0.02f));
            Assert.That(Flutter.Shy(1f), Is.LessThan(Flutter.Shy(5f))); Assert.That(Flutter.Shy(12f), Is.LessThanOrEqualTo(11.5f));
        }
    }
}
