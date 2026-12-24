using System;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class ApprovedActorPolicyTests
    {
        [TestCase("Guard_North", "Court_North_Outfit", false)]
        [TestCase("Guard_Gold", "Court_Gold_Outfit", false)]
        [TestCase("Trader_North", "Court_North_Outfit", false)]
        [TestCase("Trader_Gold", "Court_Gold_Outfit", false)]
        [TestCase("King_North", "Court_North_Outfit", true)]
        [TestCase("Queen_Gold", "Court_Gold_Outfit", true)]
        public void ExactSourceSlotContract(string name, string court, bool groomFar)
        {
            for (int i = 0; i < 3; i++)
            {
                bool groom = i != 2 || groomFar;
                var expected = groom ? new[] { court, name+"_SkinEyes",name+"_Groom" } : new[] { court,name+"_SkinEyes" };
                Assert.AreEqual(expected, ApprovedActorPolicy.RoyalSlots(name, i));
                var source = (string[])expected.Clone(); Array.Reverse(source);
                var map = ApprovedActorPolicy.SlotMap(source, expected);
                for (int k = 0; k < source.Length; k++) Assert.AreEqual(source[k], expected[map[k]]);
                source[0] = source[1];
                Assert.IsNull(ApprovedActorPolicy.SlotMap(source, expected));
                source[0] = "Default-Material";
                Assert.IsNull(ApprovedActorPolicy.SlotMap(source, expected));
            }
        }

        [Test]
        public void NewTexturePathsDoNotAffectOriginalArt()
        {
            Assert.True(ApprovedActorPolicy.RoyalPath("Assets/Kingdom/Characters/Royals/V4/Textures/Court_Gold_MetalSmooth.png"));
            Assert.False(ApprovedActorPolicy.RoyalPath("Assets/Kingdom/Characters/Royals/Textures/People_Atlas.png"));
            Assert.False(ApprovedActorPolicy.RoyalPath("Assets/Kingdom/Characters/Royals/V40/Textures/Fake.png"));
            Assert.True(ApprovedActorPolicy.RoyalMetal("Court_Gold_MetalSmooth"));
            Assert.True(ApprovedActorPolicy.RoyalGroom("Guard_North_Groom"));
            Assert.False(ApprovedActorPolicy.RoyalGroom("Guard_North_SkinEyes"));
            Assert.False(ApprovedActorPolicy.RoyalMetal("Court_North_Color"));
        }

        [Test]
        public void LodsHysteresisAndTeleportDoNotChangeNearVisual()
        {
            foreach (var (near, far) in new[] { (8f,22f),(10f,26f) })
            {
                Assert.AreEqual(0, ApprovedActorPolicy.ChooseLod(0f,2,near,far));
                Assert.AreEqual(0, ApprovedActorPolicy.ChooseLod(near-.1f,0,near,far));
                Assert.AreEqual(1, ApprovedActorPolicy.ChooseLod(near+.1f,0,near,far));
                Assert.AreEqual(1, ApprovedActorPolicy.ChooseLod(near-.1f,1,near,far));
                Assert.AreEqual(0, ApprovedActorPolicy.ChooseLod(near-.9f,1,near,far));
                Assert.AreEqual(2, ApprovedActorPolicy.ChooseLod(90f,0,near,far));
                Assert.AreEqual(2, ApprovedActorPolicy.ChooseLod(far-.2f,2,near,far));
                Assert.AreEqual(1, ApprovedActorPolicy.ChooseLod(far-.9f,2,near,far));
            }
        }
        [Test]
        public void HorseCoatsAndSlotsMatchActualSource()
        {
            string[] expected = {"KD_FieldHorse_Coat", "KD_FieldHorse_Groom"};
            Assert.AreEqual(expected, ApprovedActorPolicy.HorseSlots());
            Assert.AreEqual(new[]{1,0}, ApprovedActorPolicy.SlotMap(new[]{expected[1],expected[0]},expected));
            Assert.AreEqual(new[]{0,0,1,2,3,4}, Array.ConvertAll(new[]{0,1,2,3,4,5},ApprovedActorPolicy.HorseLook));
            Assert.AreEqual(0, ApprovedActorPolicy.HorseLook(-1)); Assert.AreEqual(4,ApprovedActorPolicy.HorseLook(6));
            Assert.AreEqual(.975f, ApprovedActorPolicy.HorseOuterScale);
            Assert.True(ApprovedActorPolicy.HorseGroom("Horse_Mane"));
            Assert.True(ApprovedActorPolicy.HorseGroom("Horse_Mane_Palomino"));
            Assert.False(ApprovedActorPolicy.HorseGroom("Horse_Groom_MetallicSmoothness"));
            Assert.True(ApprovedActorPolicy.HorsePath("Assets/Kingdom/Characters/Horse/Detail/Textures/Horse_Mane.png"));
            Assert.False(ApprovedActorPolicy.HorsePath("Assets/Kingdom/Characters/Horse/Textures/Horse_Bay.png"));
        }
    }
}
