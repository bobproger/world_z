using System.Linq;
using Kotd.Core;
using NUnit.Framework;
namespace Kotd.Tests
{
    public sealed class SiteCardTests
    {
        [Test] public void UnknownMapSiteDoesNotLeakNameDangerOrStory()
        {
            var g = new HeadlessGame(TestMap.Fresh(),7);
            g.S.Folk.Enter(g.Map);
            foreach (var site in g.Map.ExplorationSites.Where(x=>!g.S.Explored.IsSeen(x.Position)))
            {
                Assert.AreEqual(SiteMark.Hidden,g.S.MarkSite(site));
                Assert.AreEqual("",g.S.KnownSiteSummary(site));
            }
        }

        [Test] public void AllSixteenKnownSitesHaveMeaningfulCards()
        {
            var g = new HeadlessGame(TestMap.Fresh(),7);
            g.S.Folk.Enter(g.Map);
            Assert.AreEqual(16,g.Map.ExplorationSites.Count);
            int noBlueprint=0, withBlueprint=0;
            foreach (var site in g.Map.ExplorationSites)
            {
                g.S.Explored.Reveal(site.Position);
                Assert.AreEqual(SiteMark.Hostile,g.S.MarkSite(site));
                var card=g.S.KnownSiteSummary(site);
                StringAssert.Contains(site.Name,card);
                StringAssert.Contains(site.Description,card);
                if (ResearchDef.ForSite(site.Id)==null)
                {
                    noBlueprint++;
                    StringAssert.DoesNotContain("Чертёж:",card);
                    StringAssert.Contains("припа",card);
                }
                else
                {
                    withBlueprint++;
                    StringAssert.Contains("Чертёж:",card);
                }
            }
            Assert.AreEqual(7,noBlueprint);
            Assert.AreEqual(9,withBlueprint);
            Assert.AreEqual(0,g.S.ResearchCount);
        }

        [Test] public void ClearedAndResearchedAreDistinctAndEnemiesCanReturn()
        {
            var g=new HeadlessGame(TestMap.Fresh(),7);
            g.S.Folk.Enter(g.Map);
            var a=g.Map.ExplorationSites.First(x=>ResearchDef.ForSite(x.Id)!=null);
            var b=g.Map.ExplorationSites.First(x=>ResearchDef.ForSite(x.Id)==null);
            g.S.Explored.Reveal(a.Position);g.S.Explored.Reveal(b.Position);
            g.S.Lairs.Get(a.Id).ClearedOn=1;g.S.Lairs.Get(b.Id).ClearedOn=1;
            Assert.AreEqual(SiteMark.Unfinished,g.S.MarkSite(a));
            Assert.AreEqual(SiteMark.Complete,g.S.MarkSite(b));
            g.S.RestoreResearch(1<<ResearchDef.ForSite(a.Id).Bit);
            Assert.AreEqual(SiteMark.Complete,g.S.MarkSite(a));
            StringAssert.Contains("Изучено:",g.S.KnownSiteSummary(a));
            g.S.Lairs.Get(a.Id).ClearedOn=0;
            Assert.AreEqual(SiteMark.Hostile,g.S.MarkSite(a));
            StringAssert.Contains("Там мертвецы",g.S.KnownSiteSummary(a));
        }
    }
}
