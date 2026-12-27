using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>«Что будет, если не…»: у каждого бездействия есть последствие, и о нём предупреждают.</summary>
    public class ReckoningTests
    {
        const float Dt = 0.1f;
        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        static HeadlessGame Alone(int seed = 5, float day = 40f)
        {
            var g = new HeadlessGame(TestMap.Fresh(), seed, new GameConfig { DayLength = day, DuskWarning = 10f, Refugees = false, Wildlife = false }) { Bot = null };
            g.S.Folk.Enter(g.Map);
            g.S.Hero.Position = g.Map.Camps[0].Position + new Vec2(4f, 0f);
            g.S.Hero.Elevation = g.Map.Elevation(g.S.Hero.Position);
            return g;
        }

        static void Until(HeadlessGame g, Func<bool> done, float limit) { for (float t = 0f; t < limit && !done(); t += Dt) g.Step(Dt); }

        [Test]
        public void TheFallenRisesNextToALivingFriendEvenWithoutAHeart()
        {
            var g = Alone(day: 600f);
            var s = g.S;
            var friend = new Companion(1, "Друг", "device-0001");
            friend.Shown = new Snap { Position = s.Hero.Position + new Vec2(20f, 0f), Flags = Snap.Alive };
            friend.Track.Push(friend.Shown);
            s.Friends.Add(friend);
            s.Endure(s.Hero.Position + new Vec2(0f, 1f), 500f, false);
            Assert.IsFalse(s.Hero.Alive);
            for (float t = 0f; t < 30f && !s.Hero.Alive; t += Dt) { friend.Shown.Flags = Snap.Alive; g.Step(Dt); }
            Assert.IsTrue(s.Hero.Alive, "поднялся");
            Assert.AreEqual(SessionStatus.Playing, s.Status);
            Assert.Less(Vec2.Distance(s.Hero.Position, friend.Position), 2.5f, "рядом с другом");
        }

        [Test]
        public void RestingAtHomeGivesStrengthAndACosyHomeGivesMoreOfIt()
        {
            var g = Alone(day: 600f);
            var s = g.S;
            var heard = new List<string>();
            s.Message += heard.Add;
            foreach (var c in BuildingDef.Get(BuildingType.Hut).Cost.Parts) s.Bag.Add(c.Item, c.Count);
            var hut = s.Build(BuildingDef.Get(BuildingType.Hut), s.Hero.Position + new Vec2(7f, 0f), 0f, g.Map, out var why);
            Assert.IsNotNull(hut, why.ToString());
            for (float t = 0f; t < 15f; t += Dt) g.Step(Dt);
            Assert.AreEqual(0f, s.Hero.Rested, "вдали от дома не отдохнуть");
            s.Hero.Position = hut.Position;
            for (float t = 0f; t < 8f; t += Dt) g.Step(Dt);
            Assert.AreEqual(0f, s.Hero.Rested, "сел на минутку");
            for (float t = 0f; t < 4f; t += Dt) g.Step(Dt);
            Assert.Greater(s.Hero.Rested, GameSession.RestLasts(0) - 5f);
            Assert.AreEqual(1, heard.Count(t => t.StartsWith("Отдохнул")), "говорится один раз");
            Assert.Greater(GameSession.RestLasts(5), GameSession.RestLasts(0) * 3f);

            float Regained(float rested)
            {
                var h = new HeroState { Rested = rested };
                h.Drain(80f, 1f);
                for (float t = 0f; t < 2f; t += Dt) h.Tick(Dt);
                return h.Stamina - 20f;
            }
            Assert.Greater(Regained(60f), Regained(0f) * 1.3f);
            // Отдых переживает сохранение, а гибель его снимает.
            Assert.AreEqual(s.Hero.Rested, SaveCodec.Decode(SaveCodec.Encode(s), s.Config, g.Map.Grid).Hero.Rested, 1f);
            s.Hero.Revive(0.5f);
            Assert.AreEqual(0f, s.Hero.Rested);
        }

        [Test]
        public void TheShieldHoldsBestInFrontAndNotAtAllBehind()
        {
            float Through(Vec2 side)
            {
                var g = Alone(day: 600f);
                var h = g.S.Hero;
                h.Yaw = 0f; h.Blocking = true;
                float was = h.Health;
                g.S.Endure(h.Position + side, 20f, true);
                return (was - h.Health) / 20f;
            }
            Assert.AreEqual(0.12f, Through(new Vec2(0f, 1f)), 0.01f, "в лицо");
            Assert.AreEqual(0.30f, Through(new Vec2(-1f, 0f)), 0.01f, "слева");
            Assert.AreEqual(0.55f, Through(new Vec2(1f, 0f)), 0.01f, "справа");
            Assert.AreEqual(1f, Through(new Vec2(0f, -1f)), 0.01f, "со спины");
        }

        [Test]
        public void WithoutAHeartTheDeadComeForTheHeroOnTheVeryFirstNight()
        {
            var g = Alone();
            var s = g.S;
            var heard = new List<string>();
            s.Message += heard.Add;
            Until(g, () => s.Cycle.IsDusk, 60f);
            Assert.AreEqual("Без сердца ночью мёртвые придут за тобой", s.Objective, "предупреждён до темноты");
            Until(g, () => s.Cycle.Phase == DayPhase.Night, 60f);
            Assert.AreEqual(RaidKind.Hunt, s.Wave.Raid.Kind);
            Assert.AreEqual(4, s.Wave.Total);
            Assert.IsTrue(heard.Any(t => t.StartsWith("Охота мёртвых")));
            // Стоит и ничего не делает: до него доходят, и партия кончается.
            Until(g, () => s.Status != SessionStatus.Playing, 400f);
            Assert.AreEqual(SessionStatus.Defeat, s.Status, "бездействие без сердца кончается гибелью");
        }

        [Test]
        public void EveryNightWithoutAHeartIsHarderAndCountsForNothing()
        {
            var g = Alone();
            var s = g.S;
            var sizes = new List<int>();
            for (int night = 0; night < 5; night++)
            {
                Until(g, () => s.Cycle.Phase == DayPhase.Night, 80f);
                sizes.Add(s.Wave.Total);
                Until(g, () => { s.Hero.Health = 100f; foreach (var e in s.Enemies.ToArray()) if (e.Alive) s.StrikeEnemy(e, 1e5f, s.Hero.Position); return s.Cycle.Phase == DayPhase.Day; }, 400f);
            }
            TestContext.WriteLine("охота по ночам: " + string.Join(" ", sizes));
            // Число может и не вырасти: вместо простых приходят крепкие. Сила растёт всегда.
            for (int n = 0; n < 7; n++) Assert.Greater(GameSession.HuntOf(n + 1).Strength, GameSession.HuntOf(n).Strength);
            Assert.Greater(sizes[4], sizes[0]);
            Assert.AreEqual(0, s.Raids.Repelled, "победу без поселения не зарабатывают");
            Assert.AreEqual(5, s.HomelessNights);
            // Сердце поставлено: дальше обычные нападения на поселение.
            g.Heart(g.Map.Camps[0].Position);
            Assert.AreNotEqual(RaidKind.Hunt, s.Coming?.Kind ?? RaidKind.Raid);
            Assert.Greater(s.Raids.NextDay, s.Cycle.Day, "вечером поставил — этой ночью ещё не нападут");
            var back = SaveCodec.Decode(SaveCodec.Encode(s), s.Config, g.Map.Grid);
            Assert.AreEqual(5, back.HomelessNights);
        }

        [Test]
        public void NobodyOutrunsTheHunt()
        {
            var g = Alone();
            var s = g.S;
            Until(g, () => s.Cycle.Phase == DayPhase.Night, 80f);
            Until(g, () => s.Enemies.Count(e => e.Alive) >= 2, 60f);
            int total = s.Wave.Total;
            var types = s.Enemies.Select(e => e.Def.Type).ToList();
            // Ускакал на другой луг: преследователи выходят из леса уже там.
            s.Hero.Position = g.Map.Camps[1].Position;
            Assume.That(Vec2.Distance(g.Map.Camps[0].Position, s.Hero.Position), Is.GreaterThan(GameSession.HuntReach + 60f));
            Until(g, () => s.Enemies.Count(e => e.Alive && Vec2.Distance(e.Position, s.Hero.Position) < 70f) >= 2, 60f);
            Assert.GreaterOrEqual(s.Enemies.Count(e => e.Alive && Vec2.Distance(e.Position, s.Hero.Position) < 70f), 2);
            Assert.AreEqual(total, s.Wave.Total, "мертвецов не прибавилось и не убавилось");
            Assert.AreEqual(s.Enemies.Count(e => e.Alive), s.Wave.Alive);
        }

        [Test]
        public void ColdNightHurtsButAFireOrARoofSaves()
        {
            foreach (string where in new[] { "лес", "костёр", "дом" })
            {
                var g = Alone();
                var s = g.S;
                if (where == "дом") s.Hero.Position = g.Map.Village.First(h => Interactor.HasDoor(h.Model)).Position;
                if (where == "костёр")
                {
                    var fire = new Building(900, BuildingDef.Get(BuildingType.Campfire), s.Hero.Position + new Vec2(2.5f, 0f), s.Hero.Elevation, 0f);
                    s.RestoreBuilding(fire);
                    fire.Burn = 1e4f;
                }
                s.Cycle.Restore(DayPhase.Night, 1, 0f);
                for (float t = 0f; t < 400f; t += Dt) { s.Tick(Dt); s.Hero.Tick(Dt); if (t > 20f && where == "лес") Assert.Less(s.Hero.Health, 97f, "холод сильнее, чем заживают раны"); }
                TestContext.WriteLine($"{where}: здоровье {s.Hero.Health:0}, мёрзнет {s.Freezing}");
                if (where == "лес") { Assert.IsTrue(s.Freezing); Assert.AreEqual(GameSession.ColdFloor, s.Hero.Health, 0.01f, "холод сам не убивает"); }
                else { Assert.IsFalse(s.Freezing); Assert.AreEqual(100f, s.Hero.Health, 0.01f); }
            }
        }

        [Test]
        public void HungryHeroWeakensAndAMealBringsHimBack()
        {
            var g = Alone();
            var s = g.S;
            g.Heart(g.Map.Camps[0].Position);
            float might = s.Might;
            void Dawn(int day) { s.Cycle.Restore(DayPhase.Day, day, 1f); s.Tick(Dt); s.Tick(Dt); }
            s.Bag.Add(ItemId.Food, 1);
            Dawn(2);
            Assert.AreEqual(0, s.Hero.Hunger); Assert.AreEqual(0, s.Bag.Count(ItemId.Food), "утром съел порцию");
            Dawn(3);
            Assert.AreEqual(1, s.Hero.Hunger); Assert.LessOrEqual(s.Hero.Stamina, 65f); Assert.AreEqual(might, s.Might, 0.001f);
            Assert.AreEqual("Ты голоден: добудь еду", s.Objective);
            Dawn(4); Dawn(5);
            Assert.AreEqual(HeroState.Starving, s.Hero.Hunger); Assert.Less(s.Might, might); Assert.LessOrEqual(s.Hero.Stamina, 45f);
            Assert.AreEqual(100f, s.Hero.Health, 0.01f, "от голода не умирает");
            var back = SaveCodec.Decode(SaveCodec.Encode(s), s.Config, g.Map.Grid);
            Assert.AreEqual(2, back.Hero.Hunger);
            back.Tick(Dt); Assert.AreEqual(2, back.Hero.Hunger, "после загрузки день не считается второй раз");
            // Еда при полном здоровье: раньше её было не съесть.
            s.Bag.Add(ItemId.Food, 1);
            Assert.AreEqual(ItemId.Food, s.BestHeal());
            Assert.IsTrue(s.Use(ItemId.Food, out string why), why);
            Assert.AreEqual(0, s.Hero.Hunger); Assert.AreEqual(might, s.Might, 0.001f);
        }

        [Test]
        public void FallenHeroLeavesHalfOfHisSuppliesAndReturnsSlowerEachTime()
        {
            var g = Alone();
            var s = g.S;
            g.Heart(g.Map.Camps[0].Position);
            var spot = s.Hero.Position = s.Heart.Position + new Vec2(30f, 0f);
            s.Bag.Add(ItemId.Wood, 41); s.Bag.Add(ItemId.Iron, 1); s.Bag.Add(ItemId.Axe, 1); s.Bag.Add(ItemId.Mail, 1);
            int wood = s.Bag.Count(ItemId.Wood);
            s.Cycle.Restore(DayPhase.Night, 2, 0f);
            s.Endure(spot, 1e4f, false);
            Assert.IsFalse(s.Hero.Alive);
            int left = s.Bag.Count(ItemId.Wood), pile = s.Piles.Sum(p => p.Items.Where(i => i.Item == ItemId.Wood).Sum(i => i.Count));
            Assert.AreEqual(wood, left + pile, "ничего не пропало и не удвоилось"); Assert.AreEqual(wood / 2, pile);
            Assert.AreEqual(1, s.Bag.Count(ItemId.Axe)); Assert.AreEqual(1, s.Bag.Count(ItemId.Mail)); Assert.AreEqual(1, s.Bag.Count(ItemId.Iron));
            float first = s.Hero.RespawnTimer;
            for (float t = 0f; t < 40f && !s.Hero.Alive; t += Dt) s.Tick(Dt);
            s.Hero.InvulnerableTime = 0f;
            s.Endure(s.Hero.Position, 1e4f, false);
            Assert.Greater(s.Hero.RespawnTimer, first);
        }

        [Test]
        public void UnfedPeopleWarnThenLeaveButFoodStopsThem()
        {
            foreach (bool feed in new[] { false, true })
            {
                var g = Alone(day: 200f);
                var s = g.S;
                g.Heart(g.Map.Camps[0].Position);
                var told = new List<string>();
                s.Message += told.Add;
                for (int id = 1; id <= 3; id++) { var v = s.Folk.Get(id); v.Stage = VillagerStage.Settled; v.Position = s.Heart.Position + new Vec2(3f + id, 0f); v.Elevation = g.Map.Elevation(v.Position); }
                s.Folk.Morning(); Assert.IsFalse(told.Any(t => t.Contains("уйдём")));
                s.Folk.Morning(); Assert.IsTrue(told.Any(t => t.Contains("уйдём")), "предупредили за день");
                s.Folk.Morning(); Assert.AreEqual(Settlement.PartAtOnce, s.Folk.People.Count(v => v.Leaving));
                var back = SaveCodec.Decode(SaveCodec.Encode(s), s.Config, g.Map.Grid);
                Assert.AreEqual(Settlement.PartAtOnce, back.Folk.People.Count(v => v.Leaving)); Assert.AreEqual(3, back.Folk.Get(1).Starved);
                for (float t = 0f; t < 3f; t += Dt) g.Step(Dt);
                if (feed) { s.Bag.Add(ItemId.Food, 10); s.Bag.Add(ItemId.Water, 10); foreach (var v in s.Folk.People) v.Brain.Reconsider(); }
                Until(g, () => s.Folk.Count == 1, 130f);
                TestContext.WriteLine($"накормили {feed}: осталось {s.Folk.Count}");
                Assert.AreEqual(feed ? 3 : 1, s.Folk.Count);
            }
        }

        // ---------------------------------------------------------------- дракон двенадцатого дня

        static HeadlessGame Town(int seed = 5, int heart = 3)
        {
            var g = Alone(seed, 60f);
            g.Heart(g.Map.Camps[0].Position);
            g.S.Heart.SetLevel(heart, true);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(4f, 0f);
            return g;
        }

        [Test]
        public void GreatDragonIsAnnouncedThreeDaysAheadAndAsksToPrepare()
        {
            var g = Town();
            var s = g.S;
            var told = new List<string>();
            s.Message += told.Add;
            for (int day = 1; day < Skies.GreatDay - Skies.GreatNotice; day++) { s.Cycle.Restore(DayPhase.Day, day, 1f); Assert.IsNull(s.Sky.Advice, "день " + day); }
            s.Cycle.Restore(DayPhase.Day, Skies.GreatDay - Skies.GreatNotice, 1f);
            s.Sky.Morning(s.Cycle.Day);
            Assert.IsTrue(told.Any(t => t.Contains("Через три дня")));
            Assert.AreEqual("Дракон через 3 дня: сделай лук", s.Objective);
            s.Bag.Add(ItemId.Bow, 1); Assert.AreEqual("запаси 60 стрел", s.Sky.Lack());
            s.Bag.Add(ItemId.Arrow, 60); Assert.AreEqual("поставь три баллисты", s.Sky.Lack());
            for (int i = 0; i < 3; i++) s.RestoreBuilding(new Building(900 + i, BuildingDef.Get(BuildingType.Ballista), s.Heart.Position + new Vec2(8f * (i - 1), 6f), s.Heart.Elevation, 0f));
            StringAssert.StartsWith("построй хижину", s.Sky.Lack());
            s.RestoreBuilding(new Building(910, BuildingDef.Get(BuildingType.Hut), s.Heart.Position + new Vec2(0f, 12f), s.Heart.Elevation, 0f));
            Assert.AreEqual("обучи четырёх лучников", s.Sky.Lack());
            for (int id = 1; id <= 4; id++) { var v = s.Folk.Get(id) ?? s.Folk.Admit(200 + id); v.Stage = VillagerStage.Settled; v.Job = Job.Archer; }
            Assert.AreEqual("надень доспех", s.Sky.Lack());
            s.Bag.Add(ItemId.Gambeson, 1); Assert.IsNull(s.Sky.Lack());
            Assert.AreEqual("Дракон через 3 дня: ты готов", s.Objective);
        }

        [Test]
        public void OmenPassesHighTheDayBeforeAndHarmsNobody()
        {
            var g = Town();
            var s = g.S;
            s.Cycle.Restore(DayPhase.Day, Skies.GreatDay - 1, 0f);
            float before = s.Heart.Health, low = 999f;
            int seen = 0;
            for (float t = 0f; t < 58f; t += Dt)
            {
                s.Tick(Dt);
                foreach (var d in s.Sky.Dragons) { Assert.IsTrue(d.Omen); seen++; low = MathF.Min(low, d.Elevation - s.Heart.Elevation); Assert.AreEqual(0f, s.Sky.Strike(d, 500f, s.Hero.Position).Dealt); Assert.IsNull(s.Sky.InRange(d.Position, 100f)); }
                Assert.AreEqual(0, s.Sky.Left);
            }
            TestContext.WriteLine($"тень видна {seen * Dt:0} с, не ниже {low:0} м");
            Assert.Greater(seen, 200); Assert.Greater(low, 20f);
            Assert.AreEqual(before, s.Heart.Health); Assert.AreEqual(100f, s.Hero.Health, .01f);
        }

        [Test]
        public void GreatDragonComesOnTheTwelfthNightAloneAndReturnsUntilSlain()
        {
            var g = Town();
            var s = g.S;
            s.Raids.Restore(3, Skies.GreatDay, 0, RaidKind.Raid, 20f);
            s.Cycle.Restore(DayPhase.Day, Skies.GreatDay, 59f);
            Assert.IsFalse(s.Raids.Tonight, "в ночь дракона мёртвые не лезут под его огонь");
            Until(g, () => s.Cycle.Phase == DayPhase.Night, 10f);
            Assert.IsFalse(s.Wave.Active); Assert.AreEqual(1, s.Sky.Due);
            var held = SaveCodec.Decode(SaveCodec.Encode(s), s.Config, g.Map.Grid);
            for (float t = 0f; t < 60f && held.Sky.Dragons.Count == 0; t += Dt) held.Tick(Dt);
            Assert.IsTrue(held.Sky.Dragons.Single().Great, "сохранился прямо перед прилётом — прилетит он же");
            Until(g, () => { s.Hero.Health = 100f; s.Heart.Health = s.Heart.MaxHealth; return s.Sky.Dragons.Count > 0; }, 60f);
            var d = s.Sky.Dragons.Single();
            Assert.IsTrue(d.Great); Assert.AreEqual(Dragon.GreatHealth, d.Health);
            Until(g, () => { s.Hero.Health = 100f; s.Heart.Health = s.Heart.MaxHealth; return s.Cycle.Phase == DayPhase.Day; }, 500f);
            Assert.AreEqual(DayPhase.Day, s.Cycle.Phase, "ночь кончается и без лука");
            Assert.IsFalse(s.Sky.GreatSlain); Assert.AreEqual(Skies.GreatDay + Skies.GreatAgain, s.Sky.GreatDue, "он вернётся");
            // Вторая ночь: сбили.
            s.Cycle.Restore(DayPhase.Night, s.Sky.GreatDue, 0f); s.Sky.Begin(s.Cycle.Day);
            Until(g, () => { s.Hero.Health = 100f; s.Heart.Health = s.Heart.MaxHealth; return s.Sky.Dragons.Any(x => x.Great); }, 60f);
            s.Sky.Strike(s.Sky.Dragons.Single(x => x.Great), 1e5f, s.Hero.Position);
            Until(g, () => s.Piles.Any(p => p.Items.Any(i => i.Item == ItemId.DragonHeart)), 40f);
            Assert.AreEqual(3, s.Piles.Sum(p => p.Items.Where(i => i.Item == ItemId.DragonHeart).Sum(i => i.Count)));
            Assert.IsTrue(s.Sky.GreatSlain);
            for (int day = 16; day < 30; day++) { s.Cycle.Restore(DayPhase.Night, day, 0f); Assert.IsFalse(s.Sky.GreatTonight); }
        }

        [Test]
        public void OldSaveBeyondTheTwelfthDayGetsTimeToPrepare()
        {
            var g = Town();
            g.S.Cycle.Restore(DayPhase.Day, 20, 5f);
            string old = SaveCodec.Encode(g.S);
            int at = old.IndexOf("\"great\":", StringComparison.Ordinal), end = old.IndexOf('}', at);
            old = old.Remove(at, end - at + 2);
            var back = SaveCodec.Decode(old, g.S.Config, g.Map.Grid);
            Assert.AreEqual(20 + Skies.GreatNotice, back.Sky.GreatDue);
            Assert.AreEqual(0, back.Hero.Hunger);
        }

        /// <summary>Поселение для боя с драконом: столько-то баллист кругом и лучников на башнях.</summary>
        static HeadlessGame Fort(int seed, int heart, int ballistas, int archers, int level = 1)
        {
            var g = Town(seed, heart);
            var s = g.S;
            g.Ring(s.Heart.Position, 9f, true);
            for (int i = 0; i < ballistas; i++)
            {
                var gun = new Building(900 + i, BuildingDef.Get(BuildingType.Ballista), s.Heart.Position + Vec2.FromYaw(i * 360f / ballistas + 20f) * (ballistas > 5 ? 10.4f : 4.6f), s.Heart.Elevation, i * 72f);
                gun.SetLevel(level, true);
                s.RestoreBuilding(gun);
            }
            for (int i = 0; i < archers; i++)
            {
                // Восемь башен вокруг сердца, остальные — вторым кольцом.
                int near = Math.Min(8, archers), far = archers - near;
                var spot = i < near ? Vec2.FromYaw(i * 360f / near) * 7f : Vec2.FromYaw((i - near) * 360f / far + 22f) * 14.5f;
                var tower = new Building(920 + i, BuildingDef.Get(BuildingType.Tower), s.Heart.Position + spot, s.Heart.Elevation, 0f);
                tower.SetLevel(level, true);
                s.RestoreBuilding(tower);
                var v = s.Folk.Admit(200 + i); v.Stage = VillagerStage.Settled; v.Job = Job.Archer; v.Health = v.MaxHealth; v.Position = tower.Position + new Vec2(0f, -3f); v.Elevation = tower.Elevation;
            }
            return g;
        }

        /// <summary>
        /// Герой стреляет сам, как живой игрок: каждые две секунды, только туда, куда достаёт камера, четыре выстрела из пяти попадают.
        /// Возвращает, сколько секунд дракон держался, и сколько заходов из скольких он довёл до огня.
        /// </summary>
        static (float held, int dives, int burns, float heart, int lost, bool slain, float left, float most) Duel(int seed, int heart, int ballistas, int archers, ItemId weapon, bool great, int ammo = 60, int level = 1)
        {
            var g = Fort(seed, heart, ballistas, archers, level);
            var s = g.S;
            s.ArmoryObstructed = (a, b, c, d) => false;
            int built = s.Buildings.Count, dives = 0, burns = 0, shots = 0;
            s.Sky.Swooped += _ => dives++;
            if (great) s.Cycle.Restore(DayPhase.Day, Skies.GreatDay, 59.5f);
            else { s.Sky.RestoreGreat(1, true, 1, false, 0); s.Raids.Restore(3, 99, 0, RaidKind.Raid, 20f); s.Cycle.Restore(DayPhase.Day, 16, 59.5f); s.Sky.Summon(); }
            float held = 0f, reload = 0f, left = 1f, most = 0f; bool burnt = false;
            for (float t = 0f; t < 560f && s.Status == SessionStatus.Playing && (s.Cycle.Phase == DayPhase.Night || t < 5f); t += Dt)
            {
                g.Step(Dt);
                s.Hero.Health = 100f;
                var d = s.Sky.Dragons.FirstOrDefault();
                if (d == null || !d.Alive) { if (s.Sky.GreatSlain && great || !great && s.Sky.Quiet && held > 0f) break; continue; }
                if (d.State != DragonState.Leave) held += Dt;
                left = d.Health / d.Most; most = d.Most;
                if (d.Burns && !burnt) burns++;
                burnt = d.Burns;
                reload -= Dt;
                var to = d.Position - s.Hero.Position;
                float pitch = MathF.Min(32f, MathF.Atan2(d.Elevation - s.Hero.Elevation - 1.2f, to.Length) * Angles.Rad2Deg);
                if (weapon == ItemId.None || shots >= ammo || reload > 0f || !GameSession.AimsAt(s.Hero.Position, s.Hero.Elevation, to.Yaw, pitch, ArmoryRules.Range(weapon), d)) continue;
                reload = 2f;
                if (++shots % 5 != 0) s.Loose(s.Hero.Position, s.Hero.Elevation + 1.2f, d, ArmoryRules.Damage(weapon), s.Hero, weapon);
            }
            return (held, dives, burns, s.Heart != null ? s.Heart.Health / s.Heart.MaxHealth : 0f, built - s.Buildings.Count, !s.Sky.Dragons.Any(d => d.Alive) && s.Sky.Quiet && (great ? s.Sky.GreatSlain : s.Kills > 0), left, most);
        }

        /// <summary>Дракона не отбивают за полминуты: даже крепость с метким героем возится с ним минутами, и он успевает жечь.</summary>
        [Test]
        public void DragonIsNotDrivenOffQuickly()
        {
            var rows = new List<(string name, int heart, int ballistas, int archers, ItemId weapon, bool great)>();
            foreach (bool great in new[] { true, false })
            {
                rows.Add(("один с луком", 2, 0, 0, ItemId.Bow, great));
                rows.Add(("чуть-чуть + лук", 2, 1, 0, ItemId.Bow, great));
                rows.Add(("по подсказке", 3, Skies.ReadyGuns, Skies.ReadyArchers, ItemId.Bow, great));
                rows.Add(("готов + арбалет", 3, 3, 4, ItemId.Crossbow, great));
                rows.Add(("крепость без героя", 4, 5, 8, ItemId.None, great));
                rows.Add(("крепость + арбалет", 4, 5, 8, ItemId.Crossbow, great));
            }
            const int games = 3;
            var all = new (float held, int dives, int burns, float heart, int lost, bool slain, float left, float most)[rows.Count * games];
            System.Threading.Tasks.Parallel.For(0, all.Length, i => { var r = rows[i / games]; all[i] = Duel(i % games + 1, r.heart, r.ballistas, r.archers, r.weapon, r.great); });
            for (int i = 0; i < rows.Count; i++)
            {
                var own = all.Skip(i * games).Take(games).ToArray(); var r = rows[i];
                TestContext.WriteLine($"{(r.great ? "древний" : "обычный")}, {r.name}: сбит {own.Count(o => o.slain)}/{games}, держался {own.Average(o => o.held):0} с (от {own.Min(o => o.held):0}), заходов {own.Average(o => o.dives):0.0}, дожёг {own.Average(o => o.burns):0.0}, осталось здоровья {own.Average(o => o.slain ? 0f : o.left) * 100f:0}%, сердце {own.Average(o => o.heart) * 100f:0}%, потеряно построек {own.Average(o => o.lost):0.0}");
                bool ready = r.archers >= 4;
                if (ready) Assert.GreaterOrEqual(own.Count(o => o.slain), 2, r.name + ": готовый его сбивает");
                if (ready) Assert.Greater(own.Min(o => o.held), r.great ? 100f : 55f, r.name + ": не за полминуты");
                if (ready) Assert.Greater(own.Average(o => o.heart), 0.5f, r.name + ": и поселение устояло");
                if (r.great && r.ballistas < 2) Assert.AreEqual(0, own.Count(o => o.slain), r.name + ": без подготовки его не сбить");
                Assert.Greater(own.Average(o => o.burns), own.Average(o => o.dives) * 0.5f, r.name + ": больше половины заходов он доводит до огня");
            }
        }

        /// <summary>Владелец: «будет армия, лучников и башен по десять и больше, каждый бьёт, и я». Большая армия не должна сбивать его быстрее малой.</summary>
        [Test]
        public void ArmyDoesNotShredTheDragon()
        {
            var rows = new List<(int heart, int ballistas, int archers, int level, bool great)>();
            foreach (bool great in new[] { true, false }) foreach (var r in new[] { (4, 0, 10, 1), (4, 10, 10, 1), (4, 5, 10, 3), (5, 10, 15, 6), (5, 10, 20, 9) }) rows.Add((r.Item1, r.Item2, r.Item3, r.Item4, great));
            const int games = 3;
            var all = new (float held, int dives, int burns, float heart, int lost, bool slain, float left, float most)[rows.Count * games];
            System.Threading.Tasks.Parallel.For(0, all.Length, i => { var r = rows[i / games]; all[i] = Duel(i % games + 1, r.heart, r.ballistas, r.archers, ItemId.Crossbow, r.great, 90, r.level); });
            for (int i = 0; i < rows.Count; i++)
            {
                var own = all.Skip(i * games).Take(games).ToArray(); var r = rows[i];
                string who = $"{(r.great ? "древний" : "обычный")} баллист {r.ballistas}, башен с лучниками {r.archers}, уровень {r.level}";
                TestContext.WriteLine($"{who}: сбит {own.Count(o => o.slain)}/{games}, держался {string.Join("/", own.Select(o => o.held.ToString("0")))} с, заходов {own.Average(o => o.dives):0.0}, дожёг {own.Average(o => o.burns):0.0}, сердце {own.Average(o => o.heart) * 100f:0}%, потеряно {own.Average(o => o.lost):0.0}, жизни {own[0].most:0}");
                Assert.AreEqual(games, own.Count(o => o.slain), who + ": армия его всё же сбивает");
                Assert.Greater(own.Min(o => o.held), r.great ? 140f : 85f, who + ": но не расстреливает на подлёте");
                Assert.Greater(own.Average(o => o.heart), 0.6f, who + ": поселение стоит");
                if (i > 0 && rows[i - 1].great == r.great) Assert.Greater(own[0].most, all[(i - 1) * games].most, who + ": против большей силы жизни больше");
            }
        }

        [Test]
        public void BetterBallistaReallyHitsHarder()
        {
            Assert.AreEqual(1f, SiegeRules.Power(1)); Assert.AreEqual(1.5f, SiegeRules.Power(3)); Assert.AreEqual(2.25f, SiegeRules.Power(Levels.Max), .01f);
            float First(int level)
            {
                var g = Fort(5, 5, 5, 0, level);
                var d = Fetch(g);
                float full = d.Health, hide = 1f;
                Until(g, () => { g.S.Hero.Health = 100f; g.S.Heart.Health = g.S.Heart.MaxHealth; if (d.Health < full) return true; hide = d.Hide; return false; }, 90f);
                Assert.Less(d.Health, full);
                return (full - d.Health) / hide;
            }
            float weak = First(1), strong = First(9);
            TestContext.WriteLine($"первый болт: {weak:0} и {strong:0}");
            Assert.AreEqual(SiegeRules.OwnDamage, weak, 1f); Assert.AreEqual(SiegeRules.OwnDamage * SiegeRules.Power(9), strong, 2f);
        }

        static Dragon Fetch(HeadlessGame g)
        {
            var s = g.S;
            s.Cycle.Restore(DayPhase.Night, Skies.GreatDay, 0f); s.Sky.Begin(s.Cycle.Day);
            Until(g, () => { s.Hero.Health = 100f; s.Heart.Health = s.Heart.MaxHealth; return s.Sky.Dragons.Any(x => x.Great); }, 60f);
            return s.Sky.Dragons.Single(x => x.Great);
        }

        [Test]
        public void ScalesHoldArrowsButTheOpenThroatDoesNot()
        {
            var g = Town();
            var s = g.S;
            var d = Fetch(g);
            int raged = 0; s.Sky.Enraged += _ => raged++;
            Assert.AreEqual(DragonState.Circle, d.State);
            float closed = s.Sky.Strike(d, 40f, s.Hero.Position).Dealt;
            Until(g, () => { s.Hero.Health = 100f; s.Heart.Health = s.Heart.MaxHealth; return d.State == DragonState.Breathe; }, 90f);
            float open = s.Sky.Strike(d, 40f, s.Hero.Position).Dealt;
            Assert.AreEqual(26f, closed, .1f); Assert.AreEqual(60f, open, .1f);
            for (int stage = 1; stage <= 2; stage++)
            {
                while (d.Anger < stage) s.Sky.Strike(d, 40f, s.Hero.Position);
                Assert.AreEqual(DragonState.Fury, d.State); Assert.AreEqual(stage, raged);
                float high = d.Elevation, top = high;
                int burns = 0; bool burnt = false;
                Until(g, () => { s.Hero.Health = 100f; s.Heart.Health = s.Heart.MaxHealth; top = MathF.Max(top, d.Elevation); if (d.Burns && !burnt) burns++; burnt = d.Burns; return burns > stage; }, 120f);
                Assert.Greater(top, high + 3f, "уходит вверх, под стрелы не лезет");
                Assert.AreEqual(stage + 1, burns);
                // Пока он жжёт свои заходы, никакой обстрел его не свернёт.
            }
            Assert.IsTrue(d.Alive);
        }

        [Test]
        public void DragonGrowsWithTheSettlementAndTheFriend()
        {
            float Most(int ballistas, int archers, bool hard, bool friend)
            {
                var g = Fort(5, 3, ballistas, archers);
                if (hard) typeof(RaidCalendar).GetMethod("Harden", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(g.S.Raids, null);
                if (friend) g.S.Friends.Add(new Companion(1, "Друг", "device-0001"));
                var d = Fetch(g);
                var back = SaveCodec.Decode(SaveCodec.Encode(g.S), g.S.Config, g.Map.Grid).Sky.Dragons.Single();
                Assert.AreEqual(d.Most, back.Most, 1f, "сохранение помнит и полное здоровье"); Assert.AreEqual(d.Health, back.Health, 1f);
                return d.Most;
            }
            float alone = Most(0, 0, false, false), fort = Most(3, 4, false, false), hardly = Most(0, 0, true, false), both = Most(0, 0, false, true);
            TestContext.WriteLine($"здоровье: один {alone:0}, поселение {fort:0}, «Тяжело» {hardly:0}, вдвоём {both:0}");
            Assert.AreEqual(Dragon.GreatHealth, alone, 1f);
            Assert.Greater(fort, alone * 1.5f); Assert.AreEqual(alone * 1.3f, hardly, 5f); Assert.AreEqual(alone * 1.5f, both, 5f);
        }

        /// <summary>Сколько бед приносит древний дракон тому, кто не готовился, и тому, кто готов.</summary>
        [Test]
        public void GreatDragonRuinsTheUnpreparedAndFallsToTheReady()
        {
            foreach (var (name, heart, ballistas, archers) in new[] { ("не готовился", 1, 0, 0), ("чуть-чуть", 2, 1, 0), ("крепость", 4, 5, 8) })
            {
                float share = 0f, time = 0f; int slain = 0, lost = 0, falls = 0; const int games = 3;
                for (int seed = 1; seed <= games; seed++)
                {
                    var g = Fort(seed, heart, ballistas, archers);
                    var s = g.S;
                    s.HeroDied += () => falls++;
                    int built = s.Buildings.Count;
                    s.Cycle.Restore(DayPhase.Day, Skies.GreatDay, 59.5f);
                    float night = 0f;
                    for (float t = 0f; t < 520f && s.Status == SessionStatus.Playing && s.Cycle.Day == Skies.GreatDay; t += Dt) { g.Step(Dt); if (s.Cycle.Phase == DayPhase.Night) night += Dt; }
                    share += s.Heart != null ? s.Heart.Health / s.Heart.MaxHealth : 0f; time += night; lost += built - s.Buildings.Count; if (s.Sky.GreatSlain) slain++;
                }
                TestContext.WriteLine($"{name}: сбит {slain}/{games}, сердце к утру {share / games * 100f:0}%, потеряно построек {lost / games}, пал герой {falls / games}, ночь {time / games:0} с");
                if (ballistas == 0) { Assert.AreEqual(0, slain); Assert.Less(share / games, 0.6f, "неготовому он наносит настоящий урон"); }
                if (archers >= 4) { Assert.GreaterOrEqual(slain, 2, "крепость сбивает его и сама"); Assert.Greater(time / games, 120f, "но не быстро"); }
            }
        }
    }
}
