using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Грядки растут, созревают и собираются: сами к утру, фермером и руками игрока.</summary>
    public class GardenTests
    {
        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        static (HeadlessGame g, Building farm) Plot(int seed = 5)
        {
            var g = new HeadlessGame(TestMap.Fresh(), seed) { Bot = null };
            g.S.Folk.Enter(g.Map);
            g.Heart(g.Map.Camps[0].Position);
            var at = g.S.Heart.Position + new Vec2(8f, 0f);
            var farm = new Building(800, BuildingDef.Get(BuildingType.Farm), at, g.Map.Elevation(at), 0f);
            g.S.Buildings.Add(farm);
            g.S.Hero.Position = at + new Vec2(0f, 3f);
            return (g, farm);
        }

        static void Run(HeadlessGame g, float seconds, float dt = 0.25f) { for (float t = 0f; t < seconds; t += dt) g.S.Tick(dt); }

        [Test]
        public void GrowsByItselfAndPlayerReapsIt()
        {
            var (g, farm) = Plot();
            Assert.That(Garden.State(farm), Is.EqualTo("только посажено"));
            Assert.IsFalse(g.S.Reap(farm), "зелёное не собрать");
            float day = g.S.Config.DayLength;
            var steps = new List<string>();
            for (float t = 0f; t < day * Garden.DayShare + 1f; t += 1f)
            {
                g.S.Tick(1f);
                string word = Garden.State(farm).Split(',')[0];
                if (steps.Count == 0 || steps[steps.Count - 1] != word) steps.Add(word);
            }
            CollectionAssert.AreEqual(new[] { "только посажено", "всходы", "растёт", "урожай созрел" }, steps);
            int food = g.S.Bag.Count(ItemId.Food);
            Assert.IsTrue(g.S.Reap(farm));
            Assert.AreEqual(food + g.S.Config.FarmFood, g.S.Bag.Count(ItemId.Food));
            Assert.AreEqual(0f, farm.WorkProgress);
            Assert.IsFalse(g.S.Reap(farm), "дважды одно и то же не собрать");
        }

        [Test]
        public void MorningGivesWhatHasGrown()
        {
            foreach (float grown in new[] { 0f, 0.5f, 1f })
            {
                var (g, farm) = Plot();
                farm.SetLevel(2, true);
                farm.WorkProgress = grown;
                g.S.Cycle.Restore(DayPhase.Night, 3, 0f);
                g.S.Wave.Restore(3, g.S.Seed, WaveTable.Compose(3, g.S.Seed).Count, WaveTable.Compose(3, g.S.Seed).Count);
                g.S.MealDay = 99; // Завтрак героя проверяется отдельно: здесь считаем только урожай.
                int food = g.S.Bag.Count(ItemId.Food);
                for (float t = 0f; t < 60f && g.S.Cycle.Phase != DayPhase.Day; t += 0.5f) g.S.Tick(0.5f);
                Assert.AreEqual(DayPhase.Day, g.S.Cycle.Phase);
                Assert.That(g.S.Bag.Count(ItemId.Food) - food, Is.InRange((int)(6 * grown), (int)(6 * grown) + 1), $"выросло {grown}");
            }
        }

        [Test]
        public void SaveKeepsRipeness()
        {
            var (g, farm) = Plot();
            farm.WorkProgress = 0.63f;
            var copy = SaveCodec.Decode(SaveCodec.Encode(g.S), g.S.Config, g.Map.Grid);
            Assert.AreEqual(0.63f, copy.Buildings.First(b => b.Def.Type == BuildingType.Farm).WorkProgress, 0.005f);
        }

        [Test]
        public void PromptAppearsOnlyWhenRipe()
        {
            var (g, farm) = Plot();
            var finder = new Interactor(g.Map);
            g.S.Hero.Position = farm.Position + new Vec2(0f, 2.6f);
            Assert.AreNotEqual(farm, finder.Find(g.S).Building);
            farm.WorkProgress = 1f;
            var i = finder.Find(g.S);
            Assert.AreEqual(farm, i.Building);
            Assert.AreEqual("Собрать урожай", i.Verb);
            finder.Use(g.S, i);
            Assert.AreEqual(0f, farm.WorkProgress);
        }
    }
}
