using System;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class LightMoodTests
    {
        static float Before(float grey) => .72f * (1f - .55f * grey);
        static float Veil(in Climate air) => MathF.Max(air.Fog, MathF.Max(.75f * air.Snowfall, .45f * air.Rain));

        [Test]
        public void ClearDayMakesExistingShadowsMoreDistinct()
        {
            const float grey = .08f;
            float baseline = Before(grey);
            float after = LightMood.SunShadowStrength(1f, grey, 0f, 0f);
            Assert.That(after, Is.InRange(.78f, .80f));
            // Доля ПРОШЕДШЕГО прямого света в полном shadow map, не яркость целого пикселя.
            float directLeak = (1f - after) / (1f - baseline);
            Assert.That(directLeak, Is.InRange(.64f, .70f));
            Assert.AreEqual(baseline, LightMood.SunShadowStrength(.4f, grey, 0f, 0f), 1e-6f);
            Assert.AreEqual(baseline, LightMood.SunShadowStrength(1f, grey, 1f, 0f), 1e-6f);
            Assert.Less(LightMood.SunShadowStrength(1f, grey, 0f, 1f), after, "Снег смягчает контраст");
        }

        [Test]
        public void ClearSkyUnaffectedAndWeatherNeverErasesMoon()
        {
            Assert.AreEqual(1f, LightMood.NightSkyTransmission(.08f, 0f));
            Assert.AreEqual(1f, LightMood.MoonTransmission(1f));
            Assert.AreEqual(.28f, LightMood.NightSkyTransmission(1f, 1f), 1e-6f);
            Assert.That(LightMood.MoonTransmission(.28f), Is.GreaterThanOrEqualTo(.60f));
            for (int c = 0; c <= 29; c++)
                for (int f = 0; f <= 30; f++)
                {
                    float clouds = c / 30f, fog = f / 30f;
                    Assert.That(LightMood.NightSkyTransmission(clouds + 1f/30f, fog), Is.LessThanOrEqualTo(LightMood.NightSkyTransmission(clouds, fog) + 1e-6f));
                    Assert.That(LightMood.NightSkyTransmission(clouds, MathF.Min(1f, fog + 1f/30f)), Is.LessThanOrEqualTo(LightMood.NightSkyTransmission(clouds, fog) + 1e-6f));
                }
        }

        [Test]
        public void RealClimateStatesRemainBoundedContinuousAndDeterministic()
        {
            var config = new GameConfig();
            var cycle = new DayCycle(config);
            var guest = new DayCycle(config);
            int samples = 0, weatherMask = 0;
            float mostShadowPerSec = 0, mostSkyPerSec = 0, mostSkyFrame = 0, mostBoostFrame = 0;
            for (int seed = 1; seed <= 16; seed++)
                for (int day = 1; day <= 17; day++)
                    foreach (DayPhase phase in Enum.GetValues(typeof(DayPhase)))
                    {
                        float length = phase == DayPhase.Day ? config.DayLength : phase == DayPhase.Night ? 90f : phase == DayPhase.Aftermath ? config.AftermathLength : config.DawnLength;
                        float? lastShadow = null, lastSky = null;
                        float step = phase == DayPhase.Day ? .5f : .25f;
                        for (float t = 0f; t <= length; t += step)
                        {
                            cycle.Restore(phase, day, t);
                            guest.Restore(cycle.Phase, cycle.Day, cycle.PhaseTime);
                            var a = Climate.At(seed, cycle, config);
                            var b = Climate.At(seed, guest, config);
                            float light = cycle.Daylight, grey = a.Clouds * light;
                            float veil = Veil(a);
                            // Exactly the same moon-light branch as current DayLight (untouched).
                            float after = light > .2f ? LightMood.SunShadowStrength(light, grey, veil, a.Snow) : .55f;
                            float before = light > .2f ? Before(grey) : .55f;
                            float trans = LightMood.NightSkyTransmission(a.Clouds, veil);
                            if (after + 1e-6f < before || after - before > .120001f || after <= 0 || after >= 1) Assert.Fail("Invalid shadow bound");
                            if (light <= .4f && after != before) Assert.Fail("Изменилась ночь/первые сумерки");
                            if (trans < .279999f || trans > 1.000001f || LightMood.MoonTransmission(trans) < .60f) Assert.Fail("Sky visibility bound");
                            // Новые коэффициенты не знают локального времени, частоты кадров или RNG.
                            float copy = guest.Daylight > .2f ? LightMood.SunShadowStrength(guest.Daylight, b.Clouds * guest.Daylight, Veil(b), b.Snow) : .55f;
                            if (after != copy || trans != LightMood.NightSkyTransmission(b.Clouds, Veil(b))) Assert.Fail("Host/guest visual coefficient mismatch");
                            if (a.Sight != b.Sight || a.Pace != b.Pace || a.Growth != b.Growth || a.Waters != b.Waters) Assert.Fail("Gameplay weather mismatch");
                            float boost = after - before;
                            // Проверяем только добавку к исходному источнику; прежняя смена солнца/луны не меняется.
                            if (lastShadow.HasValue) mostShadowPerSec = MathF.Max(mostShadowPerSec, MathF.Abs(boost - lastShadow.Value) / step);
                            if (lastSky.HasValue) mostSkyPerSec = MathF.Max(mostSkyPerSec, MathF.Abs(trans - lastSky.Value) / step);
                            lastShadow = boost; lastSky = trans;
                            // .5 с — это окно отчёта, не кадр Android. Отдельно проверяем реальные 1/30 с
                            // по обе стороны контрольной точки (включая смену погодного spell).
                            for (int side = -1; side <= 1; side += 2)
                            {
                                float frame = side / 30f;
                                if (t + frame < 0f || t + frame > length) continue;
                                cycle.Restore(phase, day, t + frame);
                                var next = Climate.At(seed, cycle, config);
                                float nextLight = cycle.Daylight, nextGrey = next.Clouds * nextLight;
                                float nextBoost = nextLight > .2f ? LightMood.SunShadowStrength(nextLight, nextGrey, Veil(next), next.Snow) - Before(nextGrey) : 0f;
                                float jumpSky = MathF.Abs(trans - LightMood.NightSkyTransmission(next.Clouds, Veil(next)));
                                float jumpShadow = MathF.Abs(boost - nextBoost);
                                mostSkyFrame = MathF.Max(mostSkyFrame, jumpSky);
                                mostBoostFrame = MathF.Max(mostBoostFrame, jumpShadow);
                                // Плавный переход погоды за 25–29 с; ограничиваем добавку на кадр, не прежний свет.
                                if (jumpSky > .005f || jumpShadow > .004f) Assert.Fail($"Visual coefficient step: {phase} {day}/{t:F2}, sky {jumpSky:F5}, boost {jumpShadow:F5}");
                            }
                            weatherMask |= 1 << (int)a.Weather; samples++;
                        }
                    }
            Assert.AreEqual((1 << 6) - 1, weatherMask);
            TestContext.WriteLine($"Real Climate/DayCycle samples: {samples}, max/s shadow boost {mostShadowPerSec:F5}, sky {mostSkyPerSec:F5}; actual 1/30 s samples max boost {mostBoostFrame:F5}, sky {mostSkyFrame:F5}");
        }
    }
}
