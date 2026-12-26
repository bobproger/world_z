using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>«Обычно» и «Тяжело»: выбирают в начале, дальше разница держится всю партию.</summary>
    public class DifficultyTests
    {
        static GameSession New(int seed, bool hard) => GameSession.Begin(new GameConfig(), seed, TestMap.Fresh(), hard);

        [Test]
        public void HardRaidsStayStrongerThroughTheWholeGame()
        {
            for (int seed = 1; seed <= 5; seed++)
            {
                GameSession usual = New(seed, false), hard = New(seed, true);
                for (int i = 0; i < WaveTable.Goal; i++)
                {
                    Assert.AreEqual(usual.Raids.Next.Kind, hard.Raids.Next.Kind, "виды нападений те же");
                    Assert.AreEqual(usual.Raids.NextDay, hard.Raids.NextDay, "и дни те же");
                    Assert.AreEqual(i == 0 ? 1.3f : i < 3 ? 1.3f + 0.7f * i / 3f : 2f, hard.Raids.Next.Strength / usual.Raids.Next.Strength, 0.06f, $"нападение {i + 1}");
                    usual.Raids.Repel(); hard.Raids.Repel();
                }
            }
        }

        [Test]
        public void TheChoiceIsSavedAndOldSavesStayUsual()
        {
            var s = New(3, true);
            string text = SaveCodec.Encode(s);
            var back = SaveCodec.Decode(text, new GameConfig(), s.Grid);
            Assert.IsTrue(back.Raids.Hard);
            Assert.AreEqual(s.Raids.Next.Strength, back.Raids.Next.Strength, 0.01f);
            Assert.IsTrue(text.Contains("\"hard\":true"));
            Assert.IsFalse(SaveCodec.Decode(text.Replace(",\"hard\":true", ""), new GameConfig(), s.Grid).Raids.Hard, "прежние сохранения — «Обычно»");
            Assert.IsFalse(New(3, false).Raids.Hard);
        }

        [Test]
        public void ThereAreMoreDeadOnHard()
        {
            int usual = 0, hard = 0;
            foreach (bool h in new[] { false, true })
            {
                var s = New(4, h);
                for (int level = 2; level <= 10; level += 4)
                {
                    s.Raids.Summon(level);
                    s.Wave.Begin(s.Raids.Next, s.Seed);
                    if (h) hard += s.Wave.Total; else usual += s.Wave.Total;
                    s.Wave.End();
                }
            }
            Assert.Greater(hard, usual * 1.5f);
        }
    }
}
