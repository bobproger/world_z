using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class BridgeTests
    {
        [Test]
        public void StoneBridgeIsHumpedButItsEndsMeetTheRoad()
        {
            var deck = new Deck("KD_Bridge_Stone", new Vec2(10f, 20f), 90f, 5f, 5.4f);
            Assert.That(deck.Height(-9f), Is.EqualTo(5f).Within(1e-4f));
            Assert.That(deck.Height(9f), Is.EqualTo(5.4f).Within(1e-4f));
            Assert.That(deck.Height(0f), Is.EqualTo(5.2f + deck.Rise).Within(1e-4f));
            // Телега и конь въезжают без ступеньки: круче дороги в холмах мост не бывает.
            for (float along = -9f; along < 9f; along += 0.1f)
                Assert.That(System.Math.Abs(deck.Height(along + 0.1f) - deck.Height(along)) / 0.1f, Is.LessThan(0.2f));
        }

        [Test]
        public void WoodenBridgeStaysStraight()
        {
            var deck = new Deck("KD_Bridge_Wood", new Vec2(0f, 0f), 0f, 1f, 2f);
            Assert.That(deck.Height(0f), Is.EqualTo(1.5f).Within(1e-4f));
        }

        [Test]
        public void EveryBridgeOfTheIslandCarriesTheHeroOverItsWholeLength()
        {
            var map = TestMap.Fresh();
            Assert.That(map.Bridges.Count, Is.GreaterThan(0));
            foreach (var b in map.Bridges)
                for (float along = -b.Half + 0.05f; along < b.Half; along += 0.5f)
                {
                    var p = b.Center + Vec2.FromYaw(b.Yaw) * along;
                    Assert.That(map.Elevation(p), Is.GreaterThanOrEqualTo(b.Height(along) - 1e-3f), $"{b.Model} {along}");
                }
        }
    }
}
