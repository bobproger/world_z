using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class HonourTests
    {
        [Test]
        public void TheRecordOpensBannersOnce()
        {
            Assert.AreEqual(0, Honour.Rank(0)); Assert.AreEqual(0, Honour.Rank(5));
            Assert.AreEqual(1, Honour.Rank(6)); Assert.AreEqual(1, Honour.Rank(11));
            Assert.AreEqual(2, Honour.Rank(12)); Assert.AreEqual(2, Honour.Rank(40));
            Assert.IsNull(Honour.Unlocked(0, 5), "рано");
            StringAssert.Contains("синее", Honour.Unlocked(5, 6));
            StringAssert.Contains("чёрное", Honour.Unlocked(6, 12));
            StringAssert.Contains("чёрное", Honour.Unlocked(0, 12), "сразу лучшее");
            Assert.IsNull(Honour.Unlocked(12, 13), "больше открывать нечего");
        }
    }
}
