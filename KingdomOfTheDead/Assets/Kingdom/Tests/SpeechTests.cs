using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class SpeechTests
    {
        [Test]
        public void Voice_BelongsToThePerson()
        {
            foreach (var v in VillagerDef.All) Assert.That(Speech.Of(v), v.Woman ? Is.EqualTo(Voice.Astrid) : Is.Not.EqualTo(Voice.Astrid), v.Name);
            Assert.That(Speech.Of(VillagerDef.Get(1)), Is.EqualTo(Voice.Astrid));
            Assert.That(Speech.Of(VillagerDef.Get(2)), Is.EqualTo(Voice.Bjarni));
            // Среди мужчин деревни слышны все три мужских голоса, голос героя никто не занимает.
            var men = VillagerDef.All.Where(v => !v.Woman).Select(Speech.Of).Distinct().ToList();
            Assert.That(men, Is.EquivalentTo(new[] { Voice.Bjarni, Voice.Lad, Voice.Veteran }));
            for (int id = VillagerDef.FirstStranger; id < VillagerDef.FirstStranger + 60; id++)
            {
                var v = VillagerDef.Get(id);
                Assert.That(Speech.Of(v), Is.EqualTo(Speech.Of(VillagerDef.Get(v.Body))));
                Assert.That(Speech.Pitch(v), Is.InRange(0.95f, 1.05f));
            }
        }

        [Test]
        public void People_DoNotChatter()
        {
            var rules = new Speech();
            Assert.That(rules.Allow(1, Cue.Greet, 0f));
            Assert.That(rules.Allow(2, Cue.Greet, 10f), Is.False, "только что говорил другой");
            Assert.That(rules.Allow(2, Cue.Breach, 10f), "пролом важнее тишины");
            Assert.That(rules.Allow(1, Cue.Greet, 40f), Is.False, "он уже здоровался");
            Assert.That(rules.Allow(1, Cue.Greet, 200f));
            // За десять минут рядом с одним человеком не больше семи обычных реплик.
            rules = new Speech();
            int said = 0;
            for (float t = 0f; t < 600f; t += 0.5f) if (rules.Allow(5, Cue.Greet, t)) said++;
            Assert.That(said, Is.LessThanOrEqualTo(7));
        }

        [Test]
        public void Passing_MatchesTheHour()
        {
            Assert.That(Speech.Passing(false, DayPhase.Day, true, false, false), Is.EqualTo(Cue.Greet));
            Assert.That(Speech.Passing(true, DayPhase.Day, true, true, true), Is.EqualTo(Cue.Hungry));
            Assert.That(Speech.Passing(false, DayPhase.Day, true, true, false), Is.EqualTo(Cue.Eve));
            Assert.That(Speech.Passing(false, DayPhase.Day, false, true, false), Is.EqualTo(Cue.Greet), "тихий вечер");
            Assert.That(Speech.Passing(false, DayPhase.Day, false, false, true), Is.EqualTo(Cue.Morning));
            Assert.That(Speech.Passing(true, DayPhase.Night, true, false, false), Is.EqualTo(Cue.Night));
        }

        /// <summary>У каждой реплики, которую может попросить игра, есть запись, и нет записей, которых никто не просит.</summary>
        [Test]
        public void EveryLine_IsRecorded()
        {
            string dir = Path.Combine(new DirectoryInfo(TestMap.Folder).Parent.Parent.Parent.FullName, "Assets/Kingdom/Resources/KingdomAudio/Voice");
            var files = Directory.GetFiles(dir).Where(f => !f.EndsWith(".meta")).Select(Path.GetFileNameWithoutExtension).ToList();
            var hero = new[] { Cue.Intro, Cue.Heart, Cue.Dusk, Cue.Night, Cue.LastNight, Cue.Dawn, Cue.Low, Cue.HeartHurt, Cue.HeroDown, Cue.Victory, Cue.Defeat, Cue.DragonSoon, Cue.DragonCame, Cue.DragonDown, Cue.Hungry, Cue.Cold, Cue.Horse };
            var folk = new[] { Cue.Order, Cue.Greet, Cue.Eve, Cue.Night, Cue.Morning, Cue.Hungry, Cue.Arrive, Cue.Leave, Cue.Built };
            var need = hero.Select(c => $"{Voice.Knight}_{c}").Concat(new[] { Voice.Veteran, Voice.Astrid, Voice.Bjarni, Voice.Lad }.SelectMany(v => folk.Select(c => $"{v}_{c}"))).Append("Bjarni_Breach").Append("Lad_Hurt").ToList();
            Assert.That(need.Where(n => !files.Contains(n + "_01")), Is.Empty);
            foreach (string f in files)
            {
                var parts = f.Split('_');
                Assert.That(parts.Length == 3 && Enum.TryParse<Voice>(parts[0], out _) && Enum.TryParse<Cue>(parts[1], out _), f);
                Assert.That(need, Does.Contain(parts[0] + "_" + parts[1]), f);
                int take = int.Parse(parts[2]);
                Assert.That(take == 1 || files.Contains($"{parts[0]}_{parts[1]}_{take - 1:00}"), $"{f}: пропущен номер");
            }
        }
    }
}
