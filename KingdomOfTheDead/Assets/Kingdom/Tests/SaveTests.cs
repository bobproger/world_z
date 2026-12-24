using System;
using System.IO;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public class SaveTests
    {
        string _dir;
        [SetUp] public void Up() { _dir = Path.Combine(Path.GetTempPath(), "kotd-" + Guid.NewGuid().ToString("N")); }
        [TearDown] public void Down() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

        static GameSession Rich(MapData map)
        {
            var s = Game.New(21);
            var heart = Game.Heart(s, map);
            s.Bag.Add(ItemId.Wood, 44); s.Bag.Add(ItemId.Iron, 3); s.Bag.Add(ItemId.Axe, 1);
            s.Use(ItemId.Axe, out _);
            Building chest = null;
            for (int a = 0; a < 360 && chest == null; a += 15) chest = s.Build(BuildingDef.Get(BuildingType.Chest), heart.Position + Vec2.FromYaw(a) * 3, a, map, out _);
            chest.Storage.Add(ItemId.Food, 7);
            foreach (var p in map.Props) if (p.HasLoot && s.Loot.OpenedCount < 6) s.TakeLoot(p.Id, p.LootTable);
            while (!s.HitTree(new EntityId(EntityId.TreePrefix, 100), "ElderOak", 1).Finished) { }
            s.HitTree(new EntityId(EntityId.TreePrefix, 101), "ElderOak", 1);
            for (int i = 0; i < 40; i++) s.HitRock(new EntityId(EntityId.RockPrefix, 5), "Rock_01", 1);
            s.Opened.Add("VH-B-002");
            s.DropSlot(0);
            Game.ToNight(s);
            Game.SpawnFirst(s).Health = 31;
            s.DamageBuilding(heart, 250);
            s.Hero.Health = 63; s.Hero.Yaw = 33.5f;
            return s;
        }

        [Test]
        public void SaveRestoresEverythingExactly()
        {
            var map = TestMap.Shared;
            var s = Rich(map);
            string text = SaveCodec.Encode(s);
            var r = SaveCodec.Decode(text, new GameConfig(), map.Grid);
            Assert.AreEqual(text, SaveCodec.Encode(r), "сохранение → загрузка → сохранение даёт тот же текст");
            Assert.AreEqual(s.Heart.Health, r.Heart.Health);
            Assert.AreEqual(31, r.Enemies[0].Health);
            Assert.AreEqual(ItemId.Axe, r.Hero.Tool);
            Assert.AreEqual(HarvestState.Felled, r.Harvest.StateOf(new EntityId(EntityId.TreePrefix, 100)));
            Assert.AreEqual(HarvestState.Removed, r.Harvest.StateOf(new EntityId(EntityId.RockPrefix, 5)));
            Assert.AreEqual(s.Explored.SeenCount, r.Explored.SeenCount);
        }

        [Test]
        public void LoadingDoesNotDuplicateAnything()
        {
            var map = TestMap.Shared;
            var s = Rich(map);
            for (int i = 0; i < 5; i++) s = SaveCodec.Decode(SaveCodec.Encode(s), new GameConfig(), map.Grid);
            int wood = s.Bag.Count(ItemId.Wood), opened = s.Loot.OpenedCount, piles = s.Piles.Count;
            foreach (var p in map.Props)
                if (p.HasLoot && s.Loot.IsEmptied(p.Id)) Assert.AreEqual(0, s.TakeLoot(p.Id, p.LootTable).Count, "забранное после загрузки не возвращается");
            Assert.AreEqual(wood, s.Bag.Count(ItemId.Wood));
            Assert.AreEqual(opened, s.Loot.OpenedCount);
            Assert.AreEqual(piles, s.Piles.Count);
            // Номера новых объектов не совпадают со старыми.
            int max = 0; foreach (var b in s.Buildings) max = Math.Max(max, b.Id);
            s.Bag.Add(ItemId.Wood, 20);
            Building fence = null;
            for (int a = 0; a < 360 && fence == null; a += 15) fence = s.Build(BuildingDef.Get(BuildingType.Fence), s.Heart.Position + Vec2.FromYaw(a) * 5, a, map, out _);
            Assert.That(fence.Id, Is.GreaterThan(max));
        }

        [Test]
        public void LoadedNightContinuesToDawn()
        {
            var map = TestMap.Shared;
            var s = SaveCodec.Decode(SaveCodec.Encode(Rich(map)), new GameConfig(), map.Grid);
            Assert.AreEqual(DayPhase.Night, s.Cycle.Phase);
            int left = WaveTable.Compose(1, s.Seed).Count;
            Assert.AreEqual(left, s.Wave.Remaining);
            for (int i = 0; i < 500; i++) s.Tick(0.1f);
            Assert.AreEqual(left, s.Enemies.Count, "загрузка не выпускает лишних врагов");
            foreach (var e in s.Enemies.ToArray()) s.StrikeEnemy(e, 999, s.Hero.Position);
            for (int i = 0; i < 1000 && s.Cycle.Day == 1; i++) s.Tick(0.1f);
            Assert.AreEqual(2, s.Cycle.Day);
        }

        [Test]
        public void DamagedFileFallsBackToPreviousSave()
        {
            var store = new SaveStore(_dir);
            Assert.IsFalse(store.TryLoad(out _, out _));
            store.Write("{\"n\":1}");
            store.Write("{\"n\":2}");
            Assert.IsTrue(store.TryLoad(out string body, out bool backup));
            Assert.AreEqual("{\"n\":2}", body); Assert.IsFalse(backup);
            // Обрыв записи: файл короче, чем был.
            string text = File.ReadAllText(store.MainPath);
            File.WriteAllText(store.MainPath, text.Substring(0, text.Length - 3));
            Assert.IsTrue(store.TryLoad(out body, out backup));
            Assert.AreEqual("{\"n\":1}", body); Assert.IsTrue(backup);
            // Новая запись не должна сделать копией повреждённый файл.
            store.Write("{\"n\":3}");
            File.Delete(store.MainPath);
            Assert.IsTrue(store.TryLoad(out body, out backup));
            Assert.AreEqual("{\"n\":1}", body);
            store.Delete();
            Assert.IsFalse(store.Exists);
        }

        /// <summary>Файлы записаны кодом выпущенных версий: v010 — 0.1.0, v020 — 0.2.0. Обновление игры не должно отнимать поселение.</summary>
        [TestCase("v010_day"), TestCase("v010_night"), TestCase("v020_day"), TestCase("v020_night")]
        public void SavesOfReleasedVersionsStillOpen(string name)
        {
            string text = File.ReadAllText(Path.Combine(TestMap.Folder, "..", "..", "Kingdom", "Tests", "Saves", name + ".json"));
            var was = new JsonNode(Json.Parse(text));
            int Count(string list) { int n = 0; if (was[list].Exists) foreach (var _ in was[list].Items) n++; return n; }
            var map = TestMap.Fresh();
            var g = new HeadlessGame(map, 1);
            g.S = SaveCodec.Decode(text, new GameConfig(), map.Grid);
            map.Harvest = g.S.Harvest;
            Assert.AreEqual(Count("buildings"), g.S.Buildings.Count);
            Assert.AreEqual(Count("enemies"), g.S.Enemies.Count);
            Assert.AreEqual(Count("folk"), g.S.Folk.Count);
            Assert.AreEqual(Count("harvest"), g.S.Harvest.ChangedCount);
            Assert.IsNotNull(g.S.Heart);
            int i = 0;
            foreach (var n in was["buildings"].Items) { Assert.AreEqual(n["hp"].Float, g.S.Buildings[i].Health, 0.01f); Assert.AreEqual(n["door"].Bool, g.S.Buildings[i++].DoorOpen); }
            // Партия идёт дальше и снова сохраняется уже по-новому.
            for (int k = 0; k < 200; k++) g.Step(0.05f);
            Assert.AreEqual(SessionStatus.Playing, g.S.Status);
            var again = SaveCodec.Decode(SaveCodec.Encode(g.S), new GameConfig(), map.Grid);
            Assert.AreEqual(g.S.Buildings.Count, again.Buildings.Count);
            Assert.AreEqual(g.S.Folk.Count, again.Folk.Count);
        }

        [Test]
        public void ForeignAndBrokenDataIsRejectedWithMessage()
        {
            var map = TestMap.Shared;
            string text = SaveCodec.Encode(Rich(map));
            Assert.Throws<FormatException>(() => SaveCodec.Decode(text.Replace("\"version\":1", "\"version\":99"), new GameConfig(), map.Grid));
            Assert.Throws<FormatException>(() => SaveCodec.Decode("{\"version\":1}", new GameConfig(), map.Grid));
            Assert.Throws<FormatException>(() => SaveCodec.Decode(text.Replace("VH-T00100", "VH-T-oops"), new GameConfig(), map.Grid));
            Assert.Throws<FormatException>(() => Json.Parse("{\"a\":[1,2}"));
            Assert.Throws<FormatException>(() => Json.Parse("{} x"));
        }

        [Test]
        public void JsonKeepsNumbersAndText()
        {
            var map = new System.Collections.Generic.Dictionary<string, object> { ["f"] = 0.1f, ["d"] = 1e-7, ["neg"] = -3, ["s"] = "Старый Брод \"\\\n\t\u0001" };
            var n = new JsonNode(Json.Parse(Json.Write(map)));
            Assert.AreEqual(0.1f, n["f"].Float);
            Assert.AreEqual(1e-7, n["d"].Double);
            Assert.AreEqual(-3, n["neg"].Int);
            Assert.AreEqual(map["s"], n["s"].Str);
            // Запятая вместо точки в русской локали не должна портить файл.
            var old = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ru-RU");
                StringAssert.Contains("0.1", Json.Write(0.1f));
                Assert.AreEqual(2.5f, new JsonNode(Json.Parse("2.5")).Float);
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = old; }
        }

        [Test]
        public void LateBackgroundWriteNeverReplacesNewerSave()
        {
            var map = TestMap.Shared;
            var desk = new SaveDesk(_dir, new GameConfig(), map.Grid);
            var s = Game.New(3);
            for (int i = 1; i <= 20; i++)
            {
                s.Bag.Add(ItemId.Gold, 1);
                var late = desk.SaveLater(s);
                s.Bag.Add(ItemId.Gold, 1);
                Assert.IsTrue(desk.Save(s, out string problem), problem);
                late.Wait();
                Assert.IsTrue(desk.Load(out var r, out problem), problem);
                Assert.AreEqual(i * 2, r.Bag.Count(ItemId.Gold), "на диске осталось последнее состояние");
            }
        }

        [Test]
        public void DefeatReturnsToEveningAndDropsPendingSaves()
        {
            var map = TestMap.Shared;
            var desk = new SaveDesk(_dir, new GameConfig(), map.Grid);
            Assert.IsFalse(desk.Load(out _, out string problem));
            Assert.IsNull(problem, "нет сохранения — это не ошибка");
            Assert.IsFalse(desk.ReturnToEvening());

            var s = Game.New(3);
            var heart = Game.Heart(s, map);
            desk.SaveEvening(s).Wait();
            Game.ToNight(s);
            s.DamageBuilding(heart, heart.Health - 1);
            var pending = desk.SaveLater(s);
            s.DamageBuilding(heart, 10);
            Assert.AreEqual(SessionStatus.Defeat, s.Status);
            Assert.IsTrue(desk.ReturnToEvening());
            pending.Wait();
            Assert.IsTrue(desk.Load(out var r, out _));
            Assert.AreEqual(SessionStatus.Playing, r.Status);
            Assert.AreEqual(DayPhase.Day, r.Cycle.Phase);
            Assert.AreEqual(heart.Def.MaxHealth, r.Heart.Health);
            desk.Clear();
            Assert.IsFalse(desk.Exists);
        }

        [Test]
        public void UnreadableSaveFallsBackAndNeverThrows()
        {
            var map = TestMap.Shared;
            var desk = new SaveDesk(_dir, new GameConfig(), map.Grid);
            var s = Game.New(3);
            desk.Save(s, out _);
            s.Bag.Add(ItemId.Gold, 5);
            desk.Save(s, out _);
            var raw = new SaveStore(_dir);
            // Контрольная сумма верна, а содержимое непонятно: такое бывает у файла из другой версии.
            raw.Write("{\"version\":1,\"buildings\":[{\"type\":77}]}");
            Assert.IsTrue(desk.Load(out var r, out _), "взята предыдущая копия");
            Assert.AreEqual(5, r.Bag.Count(ItemId.Gold));
            raw.Write("[]");
            Assert.IsFalse(desk.Load(out _, out string problem));
            Assert.IsNotEmpty(problem);
        }
    }
}
