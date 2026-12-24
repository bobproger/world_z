using System;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;
namespace Kotd.Tests
{
    public sealed class LocalSiteRouteTests
    {
        HeadlessGame Start(bool heart=true)
        {
            var g=new HeadlessGame(TestMap.Fresh(),7){Bot=null};
            g.S.Folk.Enter(g.Map);
            if(heart) g.Heart(g.Map.Camps[0].Position);
            return g;
        }
        [Test] public void GuideOnlyKnownRealSitesAndClearWithoutSaving()
        {
            var g=Start(); var guide=new LocalSiteRoute();
            var site=g.Map.ExplorationSites.First(x=>!g.S.Explored.IsSeen(x.Position));
            Assert.IsFalse(guide.Choose(g.S,site.Id));
            Assert.IsFalse(guide.Choose(g.S,"fake"));
            g.S.Explored.Reveal(site.Position);
            var before=SaveCodec.Encode(g.S);
            Assert.IsTrue(guide.Choose(g.S,site.Id));
            Assert.IsTrue(guide.TryGuide(g.S,0f,out var line));
            StringAssert.StartsWith("Метка:",line);
            Assert.AreEqual(before,SaveCodec.Encode(g.S));
            guide.Clear(); Assert.IsFalse(guide.TryGuide(g.S,0f,out _));
        }

        [Test] public void WarningPausesGuideAndArrivalClearsIt()
        {
            var g=Start(); var guide=new LocalSiteRoute();
            var site=g.Map.ExplorationSites.OrderByDescending(x=>Vec2.Distance(x.Position,g.S.Hero.Position)).First();
            g.S.Explored.Reveal(site.Position); guide.Choose(g.S,site.Id);
            Assert.IsTrue(guide.TryGuide(g.S,0f,out _));
            g.S.Raids.Summon(1); g.S.Cycle.SkipTo(10);
            Assert.IsFalse(guide.TryGuide(g.S,0f,out _));
            Assert.AreEqual(site.Id,guide.Selected);
            g.S.Cycle.Restore(DayPhase.Day,1,0);
            Assert.IsTrue(guide.TryGuide(g.S,0f,out _));
            g.S.Hero.Position=site.Position;
            g.S.Lairs.Get(site.Id).ClearedOn=1;
            Assert.IsFalse(guide.TryGuide(g.S,0f,out _));
            Assert.IsNull(guide.Selected);
        }
        [Test] public void TutorialBeforeHeartAndDirectionsAreNotOverridden()
        {
            var g=Start(false); var guide=new LocalSiteRoute();
            var site=g.Map.ExplorationSites[0];g.S.Explored.Reveal(site.Position);guide.Choose(g.S,site.Id);
            Assert.IsFalse(guide.TryGuide(g.S,0,out _));
            Assert.AreEqual("прямо",LocalSiteRoute.Direction(359));
            Assert.AreEqual("левее",LocalSiteRoute.Direction(-90));
            Assert.AreEqual("правее",LocalSiteRoute.Direction(90));
            Assert.AreEqual("назад",LocalSiteRoute.Direction(180));
        }
    }
}
