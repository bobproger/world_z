using System;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class WellDrawCycleTests
    {
        [Test]
        public void WellDrawCycleStartsRestsAndReturnsExactlyOnce()
        {
            var c = new WellDrawCycle();
            Assert.IsFalse(c.Running);
            Assert.IsFalse(c.Start(false));
            c.Step(1f, true);
            Assert.AreEqual(0f, c.Drop);
            Assert.IsTrue(c.Start(true));
            Assert.IsFalse(c.Start(true), "Repeated confirmation cannot restart a cycle.");
            Assert.AreEqual(0f, c.Drop);
            c.Step(WellDrawCycle.LowerSeconds, true);
            Assert.AreEqual(.48f, c.Drop, .000001f);
            Assert.AreEqual(1f + .48f/.66f, c.RopeScale, .000001f);
            Assert.AreEqual(.48f/.13f * Angles.Rad2Deg, c.WinchDegrees, .0001f);
            c.Step(WellDrawCycle.HoldSeconds, true);
            Assert.AreEqual(.48f, c.Drop, .000001f);
            c.Step(WellDrawCycle.RaiseSeconds, true);
            Assert.IsFalse(c.Running);
            Assert.AreEqual(0f, c.Drop);
            Assert.AreEqual(1f, c.RopeScale);
            Assert.AreEqual(0f, c.WinchDegrees);
            Assert.IsTrue(c.Start(true));
            c.Step(4f, true);
            Assert.IsFalse(c.Running, "No repeat, even after an unusually slow frame.");
        }

        [Test]
        public void WellDrawCycleMaintainsGeometricContactAndC1Boundaries()
        {
            const float top = 1.95f, bucketHinge = 1.29f;
            float last = 0f;
            for (int i = 0; i <= 2000; i++)
            {
                float time = i * .001f, drop = WellDrawCycle.At(time);
                Assert.That(drop, Is.InRange(0f,.48f));
                // Rope end must follow bucket pivot over the complete cycle.
                Assert.AreEqual(bucketHinge - drop, top - .66f * (1f + drop/.66f), .000001f);
                // Converted winch circumference path is precisely the linear lowering.
                Assert.AreEqual(drop, (drop/.13f * Angles.Rad2Deg) * Angles.Deg2Rad * .13f, .000001f);
                Assert.That(MathF.Abs(drop-last), Is.LessThanOrEqualTo(.00081f), "No pose jump");
                if (time < WellDrawCycle.LowerSeconds) Assert.GreaterOrEqual(drop,last - .000001f);
                if (time > WellDrawCycle.LowerSeconds + WellDrawCycle.HoldSeconds) Assert.LessOrEqual(drop,last + .000001f);
                last = drop;
            }
            foreach(float t in new[]{0f, WellDrawCycle.LowerSeconds, WellDrawCycle.LowerSeconds+WellDrawCycle.HoldSeconds, WellDrawCycle.Duration})
            {
                Assert.That(MathF.Abs(WellDrawCycle.At(t+.0005f)-WellDrawCycle.At(t-.0005f)), Is.LessThan(.000002f));
            }
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void WellDrawCycleInvalidTimeCancels(float bad)
        {
            var c = new WellDrawCycle();
            Assert.IsTrue(c.Start(true)); c.Step(.35f,true);
            Assert.Greater(c.Drop,0f);
            c.Step(bad,true);
            Assert.IsFalse(c.Running); Assert.AreEqual(0f,c.Drop);
            Assert.AreEqual(1f,c.RopeScale); Assert.AreEqual(0f,c.WinchDegrees);
        }

        [Test]
        public void WellDrawCycleInvalidActorOrVisualCancelsAndCannotSelfResume()
        {
            var at = new Vec2(5f,2f);
            Assert.IsFalse(WellDrawCycle.WithinApproach(null,at));
            Assert.IsTrue(WellDrawCycle.WithinApproach(new Vec2(8f,2f),at));
            Assert.IsFalse(WellDrawCycle.WithinApproach(new Vec2(8.001f,2f),at));
            Assert.IsFalse(WellDrawCycle.WithinApproach(new Vec2(float.NaN,2f),at));
            var c = new WellDrawCycle();
            Assert.IsTrue(c.Start(true)); c.Step(.4f,true);
            c.Step(.1f,false);
            Assert.IsFalse(c.Running); Assert.AreEqual(0f,c.Drop); Assert.AreEqual(1f,c.RopeScale);
            c.Step(.2f,true);
            Assert.IsFalse(c.Running, "Re-entering range or LOD0 alone cannot start animation.");
            Assert.IsTrue(c.Start(true)); c.Step(.35f,true);
            c.Cancel();
            Assert.IsFalse(c.Running); Assert.AreEqual(0f,c.Drop);
        }
    }
}
