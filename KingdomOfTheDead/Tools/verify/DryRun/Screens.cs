using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Kotd.Core;
using Kotd.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Kotd.DryRun
{
    /// <summary>
    /// Обход всех экранов пальцем на заданном размере, при желании с вырезами: screens 2400x1080+110,60,40,0 (слева, справа, снизу, сверху).
    /// Проверяет, что надписи помещаются, буквы есть в шрифте, кнопки достаются пальцу, а подписи и кнопки не наезжают друг на друга.
    /// Каждый вид записывается описанием в views/*.json; картинку раскладки из него делает paint.py. Это не снимок игры.
    /// </summary>
    static class Screens
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static GameRoot G => Program.Game;
        static GameSession S => G.Play.Session;
        static int _bad, _views, _texts, _buttons;
        static string _folder;
        static readonly HashSet<string> _said = new HashSet<string>();

        public static bool Run(string size)
        {
            string[] parts = size.Split('+'), wh = parts[0].Split('x');
            float[] cut = parts.Length > 1 ? parts[1].Split(',').Select(float.Parse).ToArray() : new float[4];
            Screen.width = int.Parse(wh[0]);
            Screen.height = int.Parse(wh[1]);
            Screen.safeArea = new Rect(cut[0], cut[2], Screen.width - cut[0] - cut[1], Screen.height - cut[2] - cut[3]);
            _folder = Path.Combine(Engine.DataPath, "views");
            Directory.CreateDirectory(_folder);

            Loading();
            if (!FirstMenu()) return false;
            if (!Playing()) return false;
            Bag();
            Map();
            Building();
            Night();
            Endings();
            foreach (var f in new[] { G.Content.Font, G.Content.FontBold })
                if (f.Missing.Count > 0) Bad($"в шрифте {f.name} нет букв: {string.Join(" ", f.Missing)}");
            Program.Say($"Экран {Screen.width}×{Screen.height}, безопасная область {Screen.safeArea}: видов {_views}, надписей {_texts}, кнопок {_buttons}, замечаний {_bad}. Описания в {_folder}");
            return _bad == 0;
        }

        static void Bad(string text) { if (!_said.Add(text)) return; _bad++; Console.WriteLine("  НЕ ТАК: " + text); }
        static void Expect(bool ok, string text) { if (!ok) Bad(text); }
        static void Frames(int n) { for (int i = 0; i < n; i++) Program.Frame(); }
        static T Get<T>(object from, string field) => (T)from.GetType().GetField(field, Hidden).GetValue(from);
        static void Set(object to, string property, object value) => to.GetType().GetProperty(property, Hidden).GetSetMethod(true).Invoke(to, new[] { value });
        static void Put(Vec2 p, float yaw = 0f) { S.Hero.Position = p; S.Hero.Yaw = yaw; G.Play.Hero.Place(); }

        // ---------------------------------------------------------------- экраны

        static void Loading()
        {
            Program.Frame();
            var screen = Get<LoadingScreen>(G, "_loading");
            foreach (string tip in (string[])typeof(LoadingScreen).GetField("Tips", Hidden).GetValue(null)) { Get<Text>(screen, "_tip").text = tip; Check("Загрузка", false); }
            screen.Set(0.63f, "Собираю лес: 124 из 180");
            Check("Загрузка");
        }

        static bool FirstMenu()
        {
            for (int i = 0; i < 4000 && !G.InMenu; i++) Program.Frame();
            if (!G.InMenu) { Bad("меню не открылось"); return false; }
            Frames(3);
            Check("Меню без сохранения");
            Tap("Продолжить", false);
            Expect(G.InMenu, "«Продолжить» без сохранения что-то сделало");

            Tap("Настройки");
            Check("Настройки");
            var settings = Get<GameSettings>(G, "_settings");
            Tap("Низкое"); Expect(settings.Quality == 0, "низкое качество не выбралось");
            Tap("Среднее"); Expect(settings.Quality == 1, "среднее качество не выбралось");
            Tap("30"); Expect(settings.FrameRate == 30 && Application.targetFrameRate == 30, "30 кадров не выбрались");
            Tap("1,7"); Expect(Mathf.Approximately(settings.Sensitivity, 1.7f), "чувствительность не выбралась");
            Tap("1"); Expect(Mathf.Approximately(settings.Sensitivity, 1f), "чувствительность не вернулась");
            Tap("I_Close");
            Expect(G.Top == null, "крестик не закрыл настройки");

            Tap("Об игре");
            Check("Об игре");
            var scroll = Seen(true).Select(s => s.G.GetComponentInParentScroll()).First(s => s != null);
            Swipe(scroll, new Vector2(0f, 0.8f));
            Swipe(scroll, new Vector2(0f, 0.8f));
            Check("Об игре, низ");
            var view = ((RectTransform)scroll.transform).OnScreen;
            Expect(Mathf.Abs(scroll.content.OnScreen.yMin - view.yMin) < 3f || scroll.content.OnScreen.height < view.height, "список источников не прокрутился до конца");
            Key();
            Expect(G.Top == null, "«Назад» не закрыл экран «Об игре»");
            Key();
            Check("Выход из игры");
            Tap("Отмена");
            Expect(G.Top == null && Engine.Quit == null, "отмена выхода не сработала");

            Tap("Новая игра");
            for (int i = 0; i < 3000 && !G.InGame; i++) Program.Frame();
            Expect(G.InGame, "новая игра не началась");
            return G.InGame;
        }

        static bool Playing()
        {
            Frames(12);
            Check("Начало игры");
            Tap("Pause");
            Check("Пауза");
            Tap("Сохранить");
            Check("Пауза, сохранено");
            Expect(Seen(true).Any(s => s.G is Text { text: { } t } && t.StartsWith("Сохранено")), "нет ответа «Сохранено»");
            Tap("Настройки");
            Tap("Высокое");
            Expect(Get<GameSettings>(G, "_settings").Quality == 2, "качество из паузы не выбралось");
            // Да у счётчика кадров — вторая сверху вниз.
            TapAt(Buttons().Where(b => Named(b, "Да")).OrderBy(b => ((RectTransform)b.transform).OnScreen.y).First());
            Expect(Get<GameSettings>(G, "_settings").ShowFrames, "счётчик кадров не включился");
            Key();
            Expect(G.Top != null, "«Назад» закрыл сразу два экрана");
            Tap("Продолжить");
            Expect(G.Top == null && Time.timeScale == 1f, "игра не продолжилась");
            Frames(20);
            Check("Счётчик кадров");
            Get<GameSettings>(G, "_settings").ShowFrames = false;
            Engine.Pause(true);
            Program.Frame();
            Expect(G.Top != null, "свёрнутая игра не встала на паузу");
            Engine.Pause(false);
            Tap("I_Close");
            return true;
        }

        static void Bag()
        {
            Tap("Bag");
            Check("Сумка пустая");
            Tap("I_Close");
            foreach (var item in Items.All) S.Bag.Add(item, Items.MaxStack(item));
            S.Bag.Add(ItemId.Gold, 100);
            Frames(80);
            Check("Добыча слева");
            Tap("Bag");
            for (int i = 0; i < S.Bag.SlotCount; i++)
            {
                if (S.Bag[i].IsEmpty) continue;
                var item = S.Bag[i].Item;
                TapAt(Cells()[i]);
                Check("Сумка: " + Items.Name(item), item == ItemId.Food || item == ItemId.Iron);
                Expect(Seen(true).Any(s => s.G is Text t && t.text == S.Bag[i].ToString()), $"«{Items.Name(item)}» не выбралось");
            }
            S.Hero.Health = 40f;
            Pick(ItemId.Food);
            Tap("Съесть");
            Expect(S.Hero.Health > 41f && S.Bag.Count(ItemId.Food) == 19, "еда не съелась");
            Pick(ItemId.Bandage);
            Tap("Перевязать");
            S.Hero.Health = HeroState.MaxHealth;
            Pick(ItemId.Bandage);
            Tap("Перевязать");
            Check("Сумка: здоровье полное");
            int piles = S.Piles.Count;
            Pick(ItemId.Gold);
            Tap("Выбросить");
            Expect(S.Piles.Count == piles + 1, "выброшенное не легло на землю");

            Tap("Ремесло");
            Check("Ремесло");
            for (int i = 0; i < S.Bag.SlotCount; i++) if (!S.Bag[i].IsEmpty && S.Bag[i].Item != ItemId.Wood) S.Bag.ClearSlot(i);
            Tap("Вещи");
            Tap("Ремесло");
            Check("Ремесло без материалов");
            foreach (var item in Items.All) if (!Items.IsTool(item)) S.Bag.Add(item, 20);
            Tap("Вещи");
            Tap("Ремесло");
            foreach (var b in Buttons().Where(b => Named(b, "Сделать")).ToArray()) { TapAt(b); Check("Ремесло, ответ", false); }
            Tap("I_Close");
            Expect(G.Top == null, "сумка не закрылась");
        }

        static void Map()
        {
            Tap("Map");
            Check("Карта в начале");
            Tap("I_Close");
            for (int r = 0; r < ExplorationMap.Rows; r++) for (int c = 0; c < ExplorationMap.Columns; c++) if ((c + r * 2) % 9 < 7) Reveal(c, r);
            Tap("Map");
            Check("Карта открыта");
            Key();
            Expect(G.Top == null, "карта не закрылась");
        }
        static void Reveal(int column, int row)
        {
            var seen = S.Explored.GetType().GetFields(Hidden).First(f => !f.IsStatic && f.FieldType == typeof(bool[]) || f.FieldType == typeof(byte[]) || f.FieldType == typeof(System.Collections.BitArray));
            int at = row * ExplorationMap.Columns + column;
            switch (seen.GetValue(S.Explored)) { case bool[] b: b[at] = true; break; case byte[] b: if (b.Length > at) b[at] = 1; else b[at >> 3] |= (byte)(1 << (at & 7)); break; case System.Collections.BitArray b: b[at] = true; break; }
        }

        static void Building()
        {
            var map = G.World.Map;
            var camp = map.Camps[0].Position;
            for (int i = 0; i < S.Bag.SlotCount; i++) S.Bag.ClearSlot(i);
            Put(camp + new Vec2(0f, -6f));
            Frames(60);
            Tap("Build");
            Expect(G.Play.Build.Active, "стройка не открылась");
            Frames(14);
            Check("Стройка: нет ресурсов");
            Tap("Confirm");
            Expect(S.Buildings.Count == 0, "построилось без ресурсов");
            Frames(8);
            Check("Стройка: отказ");
            foreach (var def in BuildingDef.All)
            {
                var card = Card(def);
                if (card == null) { Bad("до карточки не дотянуться: " + def.Name); continue; }
                TapAt(card);
                Frames(13);
                if (def.Locked == null) Expect(G.Play.Build.Def == def, def.Name + ": карточка не выбралась");
                Check("Стройка: " + def.Name, def.Type == BuildingType.Tower || def.Type == BuildingType.Stable);
            }
            foreach (var item in new[] { ItemId.Food, ItemId.Water, ItemId.Cloth }) S.Bag.Add(item, 20);
            foreach (var item in new[] { ItemId.Wood, ItemId.Stone, ItemId.Iron }) S.Bag.Add(item, 200);
            TapAt(Card(BuildingDef.Get(BuildingType.Heart)));
            G.Play.Build.Override = camp;
            float yaw = G.Play.Build.Yaw;
            Tap("RotateRight");
            Expect(Mathf.Abs(Mathf.DeltaAngle(yaw, G.Play.Build.Yaw)) > 14f, "поворот не сработал");
            Frames(14);
            Check("Стройка: можно");
            Tap("Confirm");
            Expect(S.Heart != null, "сердце не встало: " + G.Play.Build.Result.Message);
            Expect(!G.Play.Build.Active, "после сердца стройка не закрылась");
            Frames(10);
            Check("Сердце поставлено");
            if (S.Heart == null) return;

            // Стена рядом: подбит, починить, снести.
            Tap("Build");
            var at = Free(BuildingType.Palisade, camp, 8f);
            G.Play.Build.Override = at;
            G.Play.Build.Yaw = 0f;
            Frames(14);
            Tap("Confirm");
            var wall = S.Buildings.LastOrDefault();
            Expect(wall != null && wall.Def.IsWall, "стена не встала");
            Frames(14);
            Check("Стройка: снос");
            if (wall != null)
            {
                Tap("Cancel");
                Expect(!G.Play.Build.Active, "крестик не закрыл стройку");
                S.DamageBuilding(wall, wall.Def.MaxHealth * 0.6f);
                Put(at + new Vec2(0f, -1.2f));
                Frames(12);
                Check("Ремонт рядом");
                Tap("Repair");
                Frames(80);
                Expect(wall.Health > wall.Def.MaxHealth * 0.6f, $"ремонт кнопкой не сработал: {wall.Health:0} из {wall.Def.MaxHealth:0}");
                Tap("Build");
                G.Play.Build.Override = at;
                Frames(14);
                Tap("Demolish");
                Expect(!S.Buildings.Contains(wall), "снос не сработал");
            }
            foreach (float turn in new[] { 0f, 180f }) Hold("RotateLeft", 26);
            Tap("Cancel");
            G.Play.Build.Override = null;

            // Сердце, верстак, сундук и амбар кнопкой взаимодействия.
            S.DamageBuilding(S.Heart, 700f);
            S.Hero.Health = 55f;
            Near(S.Heart);
            Expect(S.BestHeal() != ItemId.None, "нет кнопки лечения для проверки");
            Check("Подсказка у сердца");
            Tap("Interact");
            Expect(G.Top is HeartScreen, "экран сердца не открылся");
            Check("Сердце");
            float weak = S.Heart.Health;
            Tap("I_Repair");
            Expect(S.Heart.Health > weak + 100f, "сердце не чинится");
            Check("Сердце подлатано");
            for (int i = 0; i < 4 && S.Heart.Health < S.Heart.Def.MaxHealth; i++) Tap("I_Repair");
            Expect(S.Heart.Health > S.Heart.Def.MaxHealth - 1f, "сердце не починилось до конца");
            Check("Сердце починено");
            Tap("I_Close");
            foreach (var type in new[] { BuildingType.Workbench, BuildingType.Chest, BuildingType.Storage })
            {
                foreach (var item in new[] { ItemId.Wood, ItemId.Stone, ItemId.Iron }) S.Bag.Add(item, 60);
                var b = S.Build(BuildingDef.Get(type), Free(type, camp, 9f), 0f, map, out var result);
                if (b == null) { Bad($"{type} не встал: {result.Message}"); continue; }
                Near(b);
                Tap("Interact");
                Expect(G.Top is BagScreen, $"экран не открылся: {b.Def.Name}");
                Check(b.Def.Name);
                if (type == BuildingType.Workbench) { Tap("I_Close"); continue; }
                int before = S.Bag.Count(ItemId.Wood), slots = S.Bag.SlotCount;
                for (int i = 0; i < 6; i++) TapAt(Cells()[i]);
                Check(b.Def.Name + ": переложено");
                Expect(S.Bag.Count(ItemId.Wood) + b.Storage.Count(ItemId.Wood) == before, "дерево размножилось или пропало");
                Expect(!b.Storage.IsEmpty, "вещи не переложились");
                var scroll = Seen(true).Select(s => s.G.GetComponentInParentScroll()).Last(s => s != null);
                Swipe(scroll, new Vector2(0f, 0.7f));
                Check(b.Def.Name + ": низ", false);
                Key();
            }
            Put(camp + new Vec2(0f, -60f));
            Frames(12);
            Check("Далеко от сердца");
        }

        static void Night()
        {
            foreach (string text in Messages()) { S_Say(text); Program.Frame(); Check("Сообщение: " + text, false); Clear(); }
            foreach (string text in Messages().OrderByDescending(t => t.Length).Take(3)) S_Say(text);
            foreach (var item in new[] { ItemId.Crystal, ItemId.Bandage, ItemId.Wood, ItemId.Iron, ItemId.Gold }) Gain(item, item == ItemId.Gold ? 100 : 50);
            Program.Frame();
            Check("Всё сразу");
            S.Cycle.SkipTo(100f);
            Frames(12);
            Check("Сумерки");
            S.Cycle.SkipTo(0.05f);
            for (int i = 0; i < 600 && S.Enemies.Count == 0; i++) Program.Frame();
            Frames(12);
            Check("Ночь");
            Put(S.Heart.Position + new Vec2(0f, -5f));
            S.Hero.Health = 0.5f;
            S.Hero.InvulnerableTime = 0f;
            var e = S.Enemies[0];
            for (int i = 0; i < 4000 && S.Hero.Alive; i++) Program.Frame();
            Expect(!S.Hero.Alive, "мертвец так и не добил героя");
            Frames(20);
            Check("Герой пал");
            for (int i = 0; i < 1200 && !S.Hero.Alive; i++) Program.Frame();
            Expect(S.Hero.Alive, "герой не вернулся к сердцу");
            foreach (var z in S.Enemies.ToArray()) S.StrikeEnemy(z, 1e6f, S.Hero.Position);
            Frames(12);
            Check("Последний пал");
            for (int i = 0; i < 1500 && S.Cycle.Phase != DayPhase.Day; i++) Program.Frame();
            Frames(8);
            Check("День второй");
        }

        static void Endings()
        {
            Tap("Pause");
            Tap("Главное меню");
            Frames(3);
            Expect(G.InMenu, "в меню не вышли");
            Check("Меню с сохранением");
            Tap("Новая игра");
            Check("Стереть прежнюю партию");
            Tap("Отмена");
            Expect(G.InMenu && G.Top == null, "отмена новой игры не сработала");
            Tap("Продолжить");
            for (int i = 0; i < 3000 && !G.InGame; i++) Program.Frame();
            Expect(G.InGame && S.Heart != null, "продолжение без сердца");
            if (!G.InGame) return;

            S.Cycle.SkipTo(60f);
            Frames(12);
            S.DamageBuilding(S.Heart, 1e6f);
            for (int i = 0; i < 400 && G.Top == null; i++) Program.Frame();
            Expect(G.Top is ResultScreen, "экран поражения не открылся");
            Check("Поражение");
            Key();
            Expect(G.Top is ResultScreen, "«Назад» закрыл итог");
            Tap("Вернуться к вечеру");
            for (int i = 0; i < 3000 && !G.InGame; i++) Program.Frame();
            Expect(G.InGame && S.Heart != null && S.Status == SessionStatus.Playing, "вечер не вернулся");
            Frames(10);
            Check("Снова вечер");

            Set(S.Cycle, "Day", 10);
            typeof(GameSession).GetMethod("SetStatus", Hidden).Invoke(S, new object[] { SessionStatus.Victory });
            for (int i = 0; i < 400 && G.Top == null; i++) Program.Frame();
            Check("Победа");
            Tap("Играть дальше");
            Expect(G.Top == null && S.Status == SessionStatus.Playing, "после победы игра не продолжилась");
            Frames(5);
            S.DamageBuilding(S.Heart, 1e6f);
            for (int i = 0; i < 400 && G.Top == null; i++) Program.Frame();
            Tap("Главное меню");
            Frames(3);
            Expect(G.InMenu, "из итога в меню не вышли");
            Check("Меню после поражения");
        }

        // ---------------------------------------------------------------- тексты сообщений

        static void S_Say(string text) => G.Hud.Say(text);
        static void Clear() { foreach (var t in Get<System.Collections.IEnumerable>(G.Hud, "_toasts")) { t.GetType().GetField("Life").SetValue(t, 0.001f); } Program.Frame(); }
        static void Gain(ItemId item, int n) => typeof(Hud).GetMethod("Gained", Hidden).Invoke(G.Hud, new object[] { new ItemStack(item, n) });

        /// <summary>Все сообщения, которые игра показывает во всплывающей строке.</summary>
        static IEnumerable<string> Messages()
        {
            var list = new List<string> { "Ночь. К тебе идёт мертвец", "Ночь 10. Врагов: 34", "Последний мертвец пал", "Рассвет", "Дверь выбита", "Сердце поселения разрушено", "Сумка полна", "Пусто", "Нет сил", "Сердце бьётся. Береги его ночью" };
            foreach (PlacementError e in Enum.GetValues(typeof(PlacementError))) list.Add(new PlacementResult(e, 0f).Message);
            foreach (var d in BuildingDef.All)
            {
                list.Add(d.Name + ": построено"); list.Add(d.Name + ": разрушено"); list.Add(d.Name + ": разобрано");
                list.Add("Не хватает: " + new ResourcePool(Array.Empty<Inventory>()).Missing(d.Cost));
                if (d.Locked != null) list.Add(d.Locked);
            }
            foreach (var i in Items.All) list.Add($"Сумка полна: {Items.Name(i)} 48 на земле");
            return list.Distinct();
        }

        // ---------------------------------------------------------------- палец

        static IEnumerable<Component> Buttons()
        {
            foreach (var s in Seen(true))
            {
                var b = (Component)s.G.GetComponent<Button>() ?? s.G.GetComponent<ActionButton>();
                if (b != null && s.Part.width > 1f && s.Part.height > 1f) yield return b;
            }
        }
        static bool Named(Component b, string name)
        {
            if (b.gameObject.name == name) return true;
            foreach (var t in b.GetComponentsInChildren<Text>()) if (t.text == name) return true;
            foreach (var i in b.GetComponentsInChildren<Image>()) if (i.gameObject.name == name) return true;
            return false;
        }
        static void Tap(string name, bool works = true)
        {
            var b = Buttons().FirstOrDefault(x => Named(x, name));
            if (b == null) { Bad($"нет кнопки «{name}»; видно: {string.Join(", ", Buttons().Select(x => x.gameObject.name))}"); return; }
            if (works && b is Button { interactable: false }) Bad($"кнопка «{name}» не нажимается");
            TapAt(b);
        }
        static void TapAt(Component b, int frames = 2)
        {
            var f = new Finger(((RectTransform)b.transform).OnScreen.center);
            Frames(frames);
            f.Up();
            Program.Frame();
        }
        static void Hold(string name, int frames) { var b = Buttons().FirstOrDefault(x => Named(x, name)); if (b != null) TapAt(b, frames); }
        static void Key() { Input.Pressed.Add(KeyCode.Escape); Program.Frame(); Input.Pressed.Clear(); Program.Frame(); }
        /// <summary>Провести по списку: сдвиг в долях его размера.</summary>
        static void Swipe(ScrollRect s, Vector2 by)
        {
            var r = ((RectTransform)s.transform).OnScreen;
            Vector2 from = r.center - new Vector2(by.x * r.width, by.y * r.height) * 0.5f;
            var f = new Finger(from);
            for (int i = 1; i <= 8; i++) { f.Move(from + new Vector2(by.x * r.width, by.y * r.height) * (i / 8f)); Program.Frame(); }
            f.Up();
            Program.Frame();
        }
        /// <summary>Ячейки сумки и хранилища на экране, по порядку.</summary>
        static Component[] Cells() => Seen(true).Where(s => s.G is Image i && i.sprite == Get<UiKit>(G, "_ui").Sprite("P_Slot") && s.G.GetComponent<Button>() != null).Select(s => (Component)s.G.GetComponent<Button>()).ToArray();
        static void Pick(ItemId item)
        {
            int slot = Enumerable.Range(0, S.Bag.SlotCount).First(i => S.Bag[i].Item == item && !S.Bag[i].IsEmpty);
            if (!Seen(true).Any(s => s.G is Text t && t.text == S.Bag[slot].ToString())) TapAt(Cells()[slot]);
        }
        static Component Card(BuildingDef def)
        {
            var scroll = Seen(true).Select(s => s.G.GetComponentInParentScroll()).First(s => s != null);
            var view = ((RectTransform)scroll.transform).OnScreen;
            Component Find() => scroll.content.GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentsInChildren<Image>().Any(i => i.gameObject.name == Icons.Of(def.Type)));
            for (int i = 0; i < 12; i++)
            {
                var card = Find();
                if (card == null) return null;
                float x = ((RectTransform)card.transform).OnScreen.center.x;
                if (x > view.xMin + 10f && x < view.xMax - 10f) return card;
                Swipe(scroll, new Vector2(x > view.center.x ? -0.5f : 0.5f, 0f));
            }
            return null;
        }
        static void Near(Kotd.Core.Building b)
        {
            for (int k = 0; k < 24; k++)
            {
                var side = Vec2.FromYaw(b.Yaw + k * 15f);
                float far = 0f;
                while (b.Footprint.Distance(b.Position + side * far) < 0.75f) far += 0.1f;
                Put(b.Position + side * far, (side * -1f).Yaw);
                Frames(10);
                if (G.Play.Current.Exists && G.Play.Current.Building == b) return;
            }
            Bad($"к постройке «{b.Def.Name}» не подойти: {G.Play.Current.Kind} {G.Play.Current.Title}");
        }
        static Vec2 Free(BuildingType type, Vec2 around, float from)
        {
            for (int i = 0; i < 900; i++)
            {
                var p = around + Vec2.FromYaw(i * 137.5f) * (from + i % 30);
                if (PlacementRules.Check(BuildingDef.Get(type), p, 0f, G.World.Map, S.Buildings, new List<Obstacle>()).Ok) return p;
            }
            return around;
        }

        // ---------------------------------------------------------------- взгляд на экран

        sealed class View { public Graphic G; public Rect On, Part; }
        static ScrollRect GetComponentInParentScroll(this Graphic g) { for (Transform t = g.transform; t != null; t = t.parent) if (t.GetComponent<ScrollRect>() is { } s && s != null) return s; return null; }

        static Rect Cross(Rect a, Rect b)
        {
            float x = Mathf.Max(a.xMin, b.xMin), y = Mathf.Max(a.yMin, b.yMin);
            return new Rect(x, y, Mathf.Max(0f, Mathf.Min(a.xMax, b.xMax) - x), Mathf.Max(0f, Mathf.Min(a.yMax, b.yMax) - y));
        }

        /// <summary>Всё нарисованное по порядку. top — только верхний экран: то, что лежит под затемнением, игрок не нажимает.</summary>
        static List<View> Seen(bool top)
        {
            var list = new List<View>();
            var whole = new Rect(0f, 0f, Screen.width, Screen.height);
            void Visit(Transform t, Rect clip)
            {
                if (!t.gameObject.activeSelf) return;
                var on = t is RectTransform r ? r.OnScreen : whole;
                if (t.GetComponent<RectMask2D>() is { } m && m != null && m.isActiveAndEnabled) clip = Cross(clip, on);
                var g = t.GetComponent<Graphic>();
                if (g != null && g.isActiveAndEnabled) list.Add(new View { G = g, On = on, Part = Cross(on, clip) });
                foreach (Transform c in t) Visit(c, clip);
            }
            foreach (var root in Engine.Roots.ToArray()) if (root.GetComponent<Canvas>() is { } c && c != null) Visit(root, whole);
            if (!top) return list;
            int shade = list.FindLastIndex(v => v.G is Image { raycastTarget: true } && v.On.width >= whole.width && v.On.height >= whole.height);
            return shade < 0 ? list : list.GetRange(shade + 1, list.Count - shade - 1);
        }

        /// <summary>Место, которое занимают сами буквы.</summary>
        static Rect Ink(Text t, out bool fits)
        {
            int size = t.Fitted(out fits, out float wide, out float high);
            if (t.horizontalOverflow == HorizontalWrapMode.Overflow) fits = true;
            var r = t.rectTransform.rect;
            int column = (int)t.alignment % 3, row = (int)t.alignment / 3;
            float x = column == 0 ? r.xMin : column == 1 ? r.center.x - wide * 0.5f : r.xMax - wide, y = row == 0 ? r.yMax - high : row == 1 ? r.center.y - high * 0.5f : r.yMin;
            // Над прописными и под строкой в шрифте есть пустой запас.
            float air = size * 0.22f;
            var m = t.transform.localToWorldMatrix;
            Vector3 a = m.MultiplyPoint3x4(new Vector2(x, y + air)), b = m.MultiplyPoint3x4(new Vector2(x + wide, y + high - air));
            return new Rect(a.x, a.y, b.x - a.x, b.y - a.y);
        }

        static Component Owner(Graphic g) { for (Transform t = g.transform; t != null; t = t.parent) if (t.GetComponent<Button>() is { } b && b != null) return b; else if (t.GetComponent<ActionButton>() is { } a && a != null) return a; return null; }
        static bool Inside(Transform child, Transform of) { for (; child != null; child = child.parent) if (child == of) return true; return false; }
        static string Short(string s) => s.Length > 46 ? s.Substring(0, 46).Replace('\n', ' ') + "…" : s.Replace('\n', ' ');

        static void Check(string view, bool keep = true)
        {
            var seen = Seen(true);
            float unit = Get<UiKit>(G, "_ui").Scale;
            var safe = Screen.safeArea;
            var inks = new List<(Text T, Rect R, Component Owner)>();
            foreach (var s in seen)
            {
                if (s.G is not Text t || t.text.Length == 0 || t.color.a < 0.05f) continue;
                _texts++;
                var ink = Ink(t, out bool fits);
                string label = $"[{view}] «{Short(t.text)}»";
                if (!fits) Bad($"{label} не помещается в рамку {t.rectTransform.rect.width:0}×{t.rectTransform.rect.height:0}");
                bool scrolled = t.GetComponentInParentScroll() != null;
                // 26 единиц — около 1,7 мм на телефоне 6,5 дюйма: мельче уже не прочесть. Счётчик кадров — для разработчика.
                int size = t.Fitted(out _, out _, out _);
                if (size < 26 && Screen.width / (float)Screen.height > 1.5f && !t.text.Contains("к/с")) Bad($"{label} мелко: {size}");
                if (!scrolled && (ink.xMin < safe.xMin - 1f || ink.xMax > safe.xMax + 1f || ink.yMin < safe.yMin - 1f || ink.yMax > safe.yMax + 1f)) Bad($"{label} выходит за безопасную область");
                // Рамка, внутри которой надпись должна остаться: ближайшая картинка-подложка, кроме значков.
                for (var p = scrolled ? null : t.transform.parent; p != null; p = p.parent)
                {
                    var back = p.GetComponent<Image>();
                    if (back == null || !back.enabled || p.name.StartsWith("I_")) continue;
                    var frame = ((RectTransform)p).OnScreen;
                    if (ink.xMin < frame.xMin + 2f * unit || ink.xMax > frame.xMax - 2f * unit || ink.yMin < frame.yMin - 1f || ink.yMax > frame.yMax + 1f)
                        Bad($"{label} вылезает из «{p.name}» на {Mathf.Max(frame.xMin - ink.xMin, ink.xMax - frame.xMax) / unit:0} по ширине, {Mathf.Max(frame.yMin - ink.yMin, ink.yMax - frame.yMax) / unit:0} по высоте");
                    break;
                }
                var part = Cross(ink, s.Part);
                if (t.horizontalOverflow == HorizontalWrapMode.Overflow && !scrolled) part = ink;
                if (part.width > 0f && part.height > 0f) inks.Add((t, part, Owner(t)));
            }
            for (int i = 0; i < inks.Count; i++)
                for (int k = i + 1; k < inks.Count; k++)
                {
                    var c = Cross(inks[i].R, inks[k].R);
                    if (c.width > 2f && c.height > 2f) Bad($"[{view}] надписи накрывают друг друга: «{Short(inks[i].T.text)}» и «{Short(inks[k].T.text)}»");
                }

            var buttons = new List<(Component B, Rect R)>();
            foreach (var s in seen)
            {
                var b = (Component)s.G.GetComponent<Button>() ?? s.G.GetComponent<ActionButton>();
                if (b == null || s.Part.width < s.On.width * 0.6f || s.Part.height < s.On.height * 0.6f) continue;
                _buttons++;
                string label = $"[{view}] кнопка «{Label(b)}»";
                buttons.Add((b, s.Part));
                if (Mathf.Min(s.On.width, s.On.height) < 85.5f * unit) Bad($"{label} мельче пальца: {s.On.width / unit:0}×{s.On.height / unit:0}");
                if (s.On.xMin < safe.xMin - 1f || s.On.xMax > safe.xMax + 1f || s.On.yMin < safe.yMin - 1f || s.On.yMax > safe.yMax + 1f)
                    if (s.G.GetComponentInParentScroll() == null) Bad($"{label} выходит за безопасную область");
                foreach (var at in new[] { new Vector2(0f, 0f), new Vector2(-0.24f, -0.24f), new Vector2(0.24f, -0.24f), new Vector2(-0.24f, 0.24f), new Vector2(0.24f, 0.24f) })
                {
                    var p = s.On.center + new Vector2(at.x * s.On.width, at.y * s.On.height);
                    if (!s.Part.Contains(p)) continue;
                    var hits = new List<RaycastResult>();
                    EventSystem.current.RaycastAll(new PointerEventData(null) { position = p }, hits);
                    var over = hits.Count > 0 ? hits[0].gameObject : null;
                    if (over == null || !Inside(over.transform, b.transform)) { Bad($"{label}: палец попадает в «{(over != null ? Finger.Path(over.transform) : "ничего")}»"); break; }
                }
            }
            for (int i = 0; i < buttons.Count; i++)
            {
                for (int k = i + 1; k < buttons.Count; k++)
                {
                    var c = Cross(buttons[i].R, buttons[k].R);
                    bool round = buttons[i].B is ActionButton && buttons[k].B is ActionButton;
                    if (c.width > 1f && c.height > 1f && (!round || Vector2.Distance(buttons[i].R.center, buttons[k].R.center) < (buttons[i].R.width + buttons[k].R.width) * 0.5f))
                        Bad($"[{view}] кнопки накрывают друг друга: «{Label(buttons[i].B)}» и «{Label(buttons[k].B)}»");
                }
                foreach (var ink in inks)
                {
                    if (ink.Owner == buttons[i].B) continue;
                    var c = Cross(ink.R, buttons[i].R);
                    if (c.width > 2f && c.height > 2f) Bad($"[{view}] надпись «{Short(ink.T.text)}» заходит на кнопку «{Label(buttons[i].B)}»");
                }
            }
            // Значки и подписи к ним: подпись не должна лежать на чужой картинке.
            foreach (var s in seen)
            {
                if (s.G is not Image i || i.sprite == null || i.color.a < 0.1f || !(s.G.gameObject.name.StartsWith("I_") || s.G.gameObject.name.StartsWith("Item_") || s.G.gameObject.name.StartsWith("Build_"))) continue;
                var owner = Owner(i);
                var body = new Rect(s.Part.x + s.Part.width * 0.12f, s.Part.y + s.Part.height * 0.12f, s.Part.width * 0.76f, s.Part.height * 0.76f);
                foreach (var ink in inks)
                {
                    if (owner != null && ink.Owner == owner || Inside(ink.T.transform, i.transform)) continue;
                    var c = Cross(ink.R, body);
                    if (c.width > 2f && c.height > 2f) Bad($"[{view}] надпись «{Short(ink.T.text)}» лежит на картинке «{i.gameObject.name}»");
                }
            }
            if (keep) Write(view);
        }

        static string Label(Component b)
        {
            foreach (var t in b.GetComponentsInChildren<Text>()) if (t.text.Length > 0) return Short(t.text);
            foreach (var i in b.GetComponentsInChildren<Image>()) if (i.gameObject != b.gameObject) return i.gameObject.name;
            return b.gameObject.name;
        }

        // ---------------------------------------------------------------- описание вида для paint.py

        static void Write(string view)
        {
            var ui = Get<UiKit>(G, "_ui");
            var names = Get<Dictionary<string, Sprite>>(ui, "_sprites").ToDictionary(p => p.Value, p => p.Key);
            string file = $"{++_views:00}_{string.Concat(view.Split(Path.GetInvalidFileNameChars())).Replace(' ', '_').Replace(":", "").Replace(",", "")}";
            float[] C(Color c) => new[] { c.r, c.g, c.b, c.a };
            var list = new List<object>();
            foreach (var s in Seen(false))
            {
                var t = (RectTransform)s.G.transform;
                var r = t.rect;
                Vector3 center = t.localToWorldMatrix.MultiplyPoint3x4(r.center);
                var along = t.localToWorldMatrix.MultiplyVector(Vector3.right);
                float k = along.magnitude, turn = MathF.Atan2(along.y, along.x) * Mathf.Rad2Deg;
                Rect clip = Clip(t);
                var box = new[] { center.x, center.y, r.width * k, r.height * k, turn };
                var cut = new[] { clip.xMin, clip.yMin, clip.width, clip.height };
                if (s.G is Image i && i.sprite != null) list.Add(new { kind = "image", name = names[i.sprite], box, cut, color = C(i.color), sliced = i.type == Image.Type.Sliced, fit = i.preserveAspect, dim = s.G.GetComponent<Button>() is { interactable: false } });
                else if (s.G is Text x && x.text.Length > 0)
                {
                    int size = x.Fitted(out _, out _, out _);
                    var shadow = x.GetComponent<Shadow>();
                    list.Add(new { kind = "text", lines = x.Lines(size, r.width, out _), box, cut, color = C(x.color), size = size * k, bold = x.font == G.Content.FontBold, align = (int)x.alignment, line = x.font.Line * x.lineSpacing, first = x.font.Line, shadow = shadow != null });
                }
                else if (s.G is RawImage { texture: Texture2D { Raw: { } raw } picture })
                {
                    string data = $"{file}_{list.Count}.rgba";
                    File.WriteAllBytes(Path.Combine(_folder, data), raw);
                    list.Add(new { kind = "raw", name = data, box, cut, color = C(s.G.color), w = picture.width, h = picture.height });
                }
            }
            File.WriteAllText(Path.Combine(_folder, file + ".json"), JsonSerializer.Serialize(new { view, width = Screen.width, height = Screen.height, unit = ui.Scale, dark = G.Play != null && G.Play.Session.Cycle.IsNight, items = list }));
        }
        static Rect Clip(Transform t) { var clip = new Rect(0f, 0f, Screen.width, Screen.height); for (; t != null; t = t.parent) if (t.GetComponent<RectMask2D>() is { } m && m != null && m.isActiveAndEnabled) clip = Cross(clip, ((RectTransform)t).OnScreen); return clip; }
    }
}
