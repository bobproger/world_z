using System;
using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>
    /// Сценарий приёмки на правилах игры и настоящей карте, без движка. Это не замена прохождению в Unity:
    /// здесь нет физики, анимаций и сенсорного ввода.
    /// </summary>
    [Parallelizable(ParallelScope.Self | ParallelScope.Children)]
    public class AcceptanceTests
    {
        const float Dt = 0.05f;
        const float Jog = 5.489f;

        static bool Goto(HeadlessGame g, Vec2 p, float near)
        {
            for (float t = 0; t < 120; t += Dt)
            {
                var d = p - g.S.Hero.Position;
                if (d.Length <= near) return true;
                g.S.Hero.Position += d.Normalized * Math.Min(d.Length - near + 0.01f, Jog * Dt);
                g.S.Hero.Yaw = d.Yaw;
                g.Step(Dt);
            }
            return false;
        }

        /// <summary>Рубит ближайшие деревья или камни, пока не наберёт нужное. Время идёт как в игре: удар 0,7 с.</summary>
        static void Gather(HeadlessGame g, ItemId item, int need)
        {
            var found = new List<VhmpRecord>();
            for (int guard = 0; guard < 200 && g.S.Bag.Count(item) < need; guard++)
            {
                found.Clear();
                if (item == ItemId.Wood) g.Map.Nearby(g.S.Hero.Position, 80, found, null); else g.Map.Nearby(g.S.Hero.Position, 200, null, found);
                found.RemoveAll(r => g.S.Harvest.StateOf(r.Id) != HarvestState.Intact);
                found.Sort((a, b) => Vec2.SqrDistance(a.Position, g.S.Hero.Position).CompareTo(Vec2.SqrDistance(b.Position, g.S.Hero.Position)));
                Assert.That(found.Count, Is.GreaterThan(0));
                var r0 = found[0];
                Assert.IsTrue(Goto(g, r0.Position, 1.6f));
                while (true)
                {
                    for (float t = 0; t < 0.7f; t += Dt) g.Step(Dt);
                    var hit = item == ItemId.Wood ? g.S.HitTree(r0.Id, g.Map.NameOf(r0), r0.Scale) : g.S.HitRock(r0.Id, g.Map.NameOf(r0), r0.Scale);
                    if (hit.Finished) break;
                }
            }
        }

        [Test]
        public void FirstPlayableLoop()
        {
            var map = TestMap.Fresh();
            var g = new HeadlessGame(map, 7);
            var log = new List<string>();
            g.S.Message += m => log.Add($"{g.S.PlayTime,6:0} с  {m}");

            // 1. Спавн в лесу: меч, пустая сумка, ни замка, ни поселения.
            Assert.IsTrue(g.S.Bag.IsEmpty && g.S.Heart == null && g.S.Buildings.Count == 0);
            StringAssert.StartsWith("Сруби дерево", g.S.Objective);

            // 2. Исследование и подбор.
            PropPlacement loot = null; float best = float.MaxValue;
            foreach (var p in map.Props) if (p.HasLoot) { float d = Vec2.Distance(p.Position, g.S.Hero.Position); if (d < best) { best = d; loot = p; } }
            Goto(g, loot.Position, 1.3f);
            Assert.That(g.S.TakeLoot(loot.Id, loot.LootTable).Count, Is.GreaterThan(0), loot.Id);

            // 3. Рубка и камень мечом.
            Gather(g, ItemId.Wood, 12);
            Gather(g, ItemId.Stone, 6);
            Assert.That(g.S.PlayTime, Is.LessThan(420), "на сердце остаётся минимум 5 минут до заката");

            // 4. Выбор участка и сердце.
            Assert.AreEqual("Выбери место и поставь сердце", g.S.Objective);
            var site = map.Camps[0].Position;
            Goto(g, site + new Vec2(4, 0), 0.5f);
            Assert.IsNotNull(g.S.Build(BuildingDef.Get(BuildingType.Heart), site, 0, map, out var placed), placed.Message);
            Gather(g, ItemId.Wood, 24);
            Goto(g, site + new Vec2(0, 5), 0.5f);
            int walls = 0;
            for (int i = 0; i < 3; i++) if (g.S.Build(BuildingDef.Get(BuildingType.Palisade), site + new Vec2(-3 + 3 * i, 7), 0, map, out _) != null) walls++;
            Assert.AreEqual(3, walls);

            // 5. Сохранение среди дня.
            g.S = SaveCodec.Decode(SaveCodec.Encode(g.S), new GameConfig(), map.Grid);
            map.Harvest = g.S.Harvest;
            g.S.Message += m => log.Add($"{g.S.PlayTime,6:0} с  {m}");
            Assert.AreEqual(0, g.S.TakeLoot(loot.Id, loot.LootTable).Count, "лут после загрузки не вернулся");

            // 6. Ночь нападения: приходят, бьют, получают и умирают.
            g.S.Raids.Summon(1);
            int came = WaveTable.Compose(1, g.S.Seed).Count;
            while (g.S.Cycle.Phase == DayPhase.Day) g.Step(Dt);
            Assert.That(g.S.PlayTime, Is.EqualTo(GameConfig.DefaultDayLength).Within(2));
            Goto(g, site + new Vec2(0, 3), 0.5f);
            while (g.S.Cycle.Phase == DayPhase.Night && g.S.PlayTime < 1200) g.Step(Dt);
            Assert.AreEqual(came, g.S.Kills);
            Assert.IsTrue(g.S.Hero.Alive);

            // 7. Рассвет и второй день.
            while (g.S.Cycle.Day == 1) g.Step(Dt);
            Assert.AreEqual(DayPhase.Day, g.S.Cycle.Phase);
            Assert.AreEqual(SessionStatus.Playing, g.S.Status);

            // 8. Разрушенное сердце — поражение.
            g.S.DamageBuilding(g.S.Heart, 5000);
            Assert.AreEqual(SessionStatus.Defeat, g.S.Status);
            TestContext.WriteLine(string.Join("\n", log));
        }

        /// <summary>Развитие поселения, на которое хватает дневного времени среднего игрока.</summary>
        static void Fortify(HeadlessGame g, int day)
        {
            var s = g.S; var c = s.Heart.Position;
            void Stock(ItemId id, int n) { int lack = n - s.Resources().Count(id); if (lack > 0) s.Bag.Add(id, lack); }
            // Добыча дня: столько выходит у бота за 60 % дня при рубке мечом, а со второго дня — топором.
            Stock(ItemId.Wood, day == 1 ? 120 : 200); Stock(ItemId.Stone, 24); Stock(ItemId.Iron, 4); Stock(ItemId.Food, 5);
            if (day == 1) g.Ring(c, 7.7f, true, free: false);
            else if (day <= 7)
                for (int a = 45; a < 360; a += 15)
                    if (s.Build(BuildingDef.Get(BuildingType.Tower), c + Vec2.FromYaw(a) * 5.2f, a, g.Map, out _) != null) break;
            foreach (var b in s.Buildings.ToArray()) while (s.Repair(b, out _)) { }
            // Проломы закрываются новыми секциями.
            g.Ring(c, 7.7f, true, free: false);
        }

        /// <summary>Двенадцать нападений средним игроком с укреплениями. Возвращает нападение, на котором проиграл, или 0 при победе.</summary>
        static int TenNights(int seed, float skill, out string text, out HeadlessGame g)
        {
            var report = new List<string>();
            var map = TestMap.Fresh();
            g = new HeadlessGame(map, seed, new GameConfig { DayLength = 60, DuskWarning = 10 });
            g.Bot.BlockSkill = skill;
            g.Heart(map.Camps[0].Position);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(3, 0);
            int deaths = 0;
            g.S.HeroDied += () => deaths++;
            for (int day = 1; day <= 60 && g.S.Raids.Repelled < WaveTable.Goal && g.S.Status == SessionStatus.Playing; day++)
            {
                Fortify(g, day);
                while (g.S.Cycle.Phase == DayPhase.Day) g.Step(Dt);
                float night = (float)g.S.PlayTime;
                int level = g.S.Raids.Tonight ? g.S.Raids.Next.Level : 0;
                while (g.S.Cycle.Day == day && g.S.Status == SessionStatus.Playing && g.S.PlayTime - night < 1500) g.Step(Dt);
                Assert.That(g.S.PlayTime - night, Is.LessThan(1500), $"ночь {day} затянулась: врагов {g.S.Wave.Remaining}");
                if (level > 0) report.Add($"seed {seed} ночь {day,2}, нападение {level,2}: врагов {g.S.Wave.Total,2}, длилась {g.S.PlayTime - night,4:0} с, сердце {g.S.Heart?.Health ?? 0,4:0}, герой {g.S.Hero.Health,3:0}, смертей {deaths}, построек {g.S.Buildings.Count}, попаданий по герою {g.Bot.HitsTaken}");
            }
            text = string.Join("\n", report);
            return g.S.Status == SessionStatus.Defeat ? g.S.Raids.Next.Level : 0;
        }

        /// <summary>Бой хаотичен, поэтому судим не по одному зерну, а по доле побед среднего игрока.</summary>
        [Test]
        public void FirstNightsHoldAndLateOnesAreHard()
        {
            const int runs = 12;
            var lost = new int[runs]; var hits = new int[runs]; var texts = new string[runs];
            System.Threading.Tasks.Parallel.For(0, runs, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
            {
                lost[i] = TenNights(1 + i, 0.5f, out texts[i], out var g);
                hits[i] = g.Bot.HitsTaken;
            });
            int wins = 0;
            // Сложность впятеро выше по просьбе владельца игры: одиночка с простым частоколом до десятой ночи почти не доходит.
            TestContext.WriteLine("нападения поражений (0 — победа): " + string.Join(", ", lost));
            for (int i = 0; i < runs; i++)
            {
                if (lost[i] == 0) wins++;
                else Assert.That(lost[i], Is.GreaterThanOrEqualTo(2), "с укреплениями первое нападение не проигрывается\n" + texts[i]);
                Assert.That(hits[i], Is.GreaterThan(5), "ночи не должны быть прогулкой");
            }
            TestContext.WriteLine($"побед {wins} из {runs}\n{texts[0]}");
        }

        /// <summary>Для подбора чисел: dotnet test --filter Balance -- NUnit.ExplicitMode=Relaxed</summary>
        [Test, Explicit("долгий подбор баланса")]
        public void Balance([Values(0f, 0.5f, 0.9f)] float skill)
        {
            var lost = new List<string>(); int wins = 0; const int runs = 10;
            for (int seed = 11; seed < 11 + runs; seed++) { int n = TenNights(seed, skill, out _, out var g); if (n == 0) wins++; else lost.Add(n.ToString()); }
            TestContext.WriteLine($"БАЛАНС щит {skill:0.0}: побед {wins} из {runs}, поражения в ночи: {string.Join(", ", lost)}");
        }

        [Test]
        public void DayIsLongEnoughToGatherForWalls()
        {
            var map = TestMap.Fresh();
            var g = new HeadlessGame(map, 7) { Bot = null };
            Gather(g, ItemId.Wood, 150);
            TestContext.WriteLine($"150 дерева мечом за {g.S.PlayTime:0} с, деревьев {g.S.Harvest.ChangedCount}");
            // Дровосек теста идёт от дерева к дереву по прямой и не отдыхает: живой игрок тратит раза в два больше.
            Assert.That(g.S.PlayTime, Is.InRange(25, 300));
        }

        [Test]
        public void DoingNothingLosesTheHeart()
        {
            var map = TestMap.Fresh();
            var g = new HeadlessGame(map, 4, new GameConfig { DayLength = 30, DuskWarning = 5 });
            g.Heart(map.Camps[0].Position);
            g.Bot = null;
            g.S.Hero.Position = map.Camps[4].Position;
            while (g.S.Status == SessionStatus.Playing && g.S.PlayTime < 4000) g.Step(Dt);
            Assert.AreEqual(SessionStatus.Defeat, g.S.Status);
            TestContext.WriteLine($"без защиты сердце пало на {g.S.PlayTime:0} с, ночь {g.S.Cycle.Day}");
        }
    }
}
