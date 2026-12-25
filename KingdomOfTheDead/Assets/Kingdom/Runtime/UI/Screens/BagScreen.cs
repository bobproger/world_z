using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Сумка, хранилище и ремесло на одном экране.</summary>
    public sealed class BagScreen : Modal
    {
        internal sealed class Cell { public Image Back, Icon; public Text Count; }

        /// <summary>Сетка ячеек одного инвентаря.</summary>
        internal sealed class Grid
        {
            readonly UiKit _ui;
            readonly RectTransform _content;
            readonly List<Cell> _cells = new List<Cell>();
            readonly Action<int> _tap;
            readonly int _columns;
            readonly float _size;
            public readonly RectTransform Frame;

            public Grid(UiKit ui, Transform parent, float x, float y, float width, float height, int columns, Action<int> tap)
            {
                _ui = ui;
                _tap = tap;
                _columns = columns;
                _size = width / columns;
                _content = ui.Scroll(parent, false, out Frame);
                UiKit.Top(Frame, x, y, width, height);
            }

            public void Fill(Inventory inventory, int selected)
            {
                for (int i = _cells.Count; i < inventory.SlotCount; i++)
                {
                    int index = i;
                    var b = _ui.TextButton(_content, "", () => _tap(index));
                    var back = b.GetComponent<Image>();
                    back.sprite = _ui.Sprite("P_Slot");
                    UiKit.Top(b, i % _columns * _size, i / _columns * _size, _size - 10f, _size - 10f);
                    var icon = UiKit.Center(_ui.Picture(b.transform, "Item_Wood", Color.white), 0f, 4f, _size - 34f, _size - 34f);
                    icon.preserveAspect = true;
                    var count = _ui.Label(b.transform, "", 28, TextAnchor.LowerRight, UiKit.Ink, true, true);
                    UiKit.Stretch(count.rectTransform, 0f, 4f, 10f);
                    _cells.Add(new Cell { Back = back, Icon = icon, Count = count });
                }
                for (int i = 0; i < _cells.Count; i++)
                {
                    bool exists = i < inventory.SlotCount;
                    UiKit.Show(_cells[i].Back, exists);
                    if (!exists) continue;
                    var s = inventory[i];
                    UiKit.Show(_cells[i].Icon, !s.IsEmpty);
                    if (!s.IsEmpty) _cells[i].Icon.sprite = _ui.Sprite(Icons.Of(s.Item));
                    UiKit.Set(_cells[i].Count, s.IsEmpty || Items.MaxStack(s.Item) == 1 ? "" : s.Count.ToString());
                    _cells[i].Back.color = i == selected ? new Color(1f, 0.78f, 0.45f) : Color.white;
                }
                _content.sizeDelta = new Vector2(0f, Mathf.CeilToInt(inventory.SlotCount / (float)_columns) * _size);
            }
        }

        sealed class Row { public Recipe Recipe; public Text Cost, Label; public Button Make; }

        readonly RectTransform _things, _store, _craft;
        readonly Grid _bag, _left, _right;
        readonly Image _icon;
        readonly Text _name, _about, _note, _useText;
        sealed class Worn { public Image Back, Icon; public Text Value; }
        /// <summary>Что на герое: в руке, меч, щит, доспех.</summary>
        readonly Worn[] _worn = new Worn[4];
        readonly Portrait _hero;
        int _looked = -1;
        readonly Button _use, _drop, _tabThings, _tabCraft;
        readonly List<Row> _rows = new List<Row>();
        /// <summary>Разделы ремесла: в том же порядке, что RecipeKind.</summary>
        static readonly string[] Kinds = { "Инструменты", "Оружие", "Доспехи", "Еда и зелья" };
        readonly Button[] _kinds = new Button[4];
        readonly RectTransform[] _lists = new RectTransform[4];
        RecipeKind _kind;
        Play _play;
        Building _storage;
        int _selected = -1;
        bool _crafting;

        public BagScreen(UiKit ui) : base(ui, "Сумка", 1290f, 850f)
        {
            _tabThings = UiKit.Top(ui.TextButton(Panel, "Вещи", () => Tab(false)), 496f, 17f, 292f, 94f);
            _tabCraft = UiKit.Top(ui.TextButton(Panel, "Ремесло", () => Tab(true)), 800f, 17f, 292f, 94f);

            _things = Area("Вещи");
            _hero = Portrait.Create(_things);
            UiKit.Top(_hero.GetComponent<RawImage>(), 40f, 0f, 294f, 490f);
            for (int i = 0; i < _worn.Length; i++)
            {
                int index = i;
                var b = UiKit.Top(ui.TextButton(_things, "", () => Look(index)), 344f, i * 123f, 118f, 118f);
                b.name = "На герое " + i;
                var back = b.GetComponent<Image>();
                back.sprite = ui.Sprite("P_Slot");
                var icon = UiKit.Center(ui.Picture(b.transform, "I_Attack", Color.white), 0f, 8f, 78f, 78f);
                icon.preserveAspect = true;
                var value = ui.Label(b.transform, "", 25, TextAnchor.LowerCenter, UiKit.Ink, true, true);
                UiKit.Stretch(value.rectTransform, 0f, 4f, 4f);
                _worn[i] = new Worn { Back = back, Icon = icon, Value = value };
            }
            _bag = new Grid(ui, _things, 490f, 0f, 760f, 490f, 5, i => { _selected = _selected == i ? -1 : i; _looked = -1; Refresh(); });
            _icon = UiKit.Top(ui.Picture(_things, "Item_Wood", Color.white), 44f, 506f, 112f, 112f);
            _icon.preserveAspect = true;
            _name = UiKit.Top(ui.Label(_things, "", 36, TextAnchor.MiddleLeft, UiKit.Ink, true), 176f, 502f, 560f, 48f);
            _about = UiKit.Top(ui.Label(_things, "", 28, TextAnchor.UpperLeft, UiKit.Dim), 176f, 550f, 560f, 72f);
            _use = UiKit.Top(ui.TextButton(_things, "", Use), 750f, 514f, 245f, 96f);
            _useText = UiKit.Fit(UiKit.TextOf(_use), 18);
            _drop = UiKit.Top(ui.TextButton(_things, "Выбросить", () => { _play.Session.DropSlot(_selected); Refresh(); }), 1005f, 514f, 245f, 96f);

            _store = Area("Хранилище");
            UiKit.Top(ui.Label(_store, "Сумка", 32, TextAnchor.MiddleLeft, UiKit.Dim), 44f, -6f, 300f, 40f);
            UiKit.Top(ui.Label(_store, "Хранилище", 32, TextAnchor.MiddleLeft, UiKit.Dim), 664f, -6f, 300f, 40f);
            _left = new Grid(ui, _store, 40f, 40f, 590f, 580f, 5, i => Move(true, i));
            _right = new Grid(ui, _store, 660f, 40f, 590f, 580f, 5, i => Move(false, i));

            _craft = Area("Ремесло");
            for (int i = 0; i < Kinds.Length; i++)
            {
                int kind = i;
                _kinds[i] = UiKit.Top(ui.TextButton(_craft, Kinds[i], () => { _kind = (RecipeKind)kind; _note.text = ""; Refresh(); }), 40f + i * 304f, 0f, 292f, 82f);
                var list = ui.Scroll(_craft, false, out _lists[i]);
                UiKit.Top(_lists[i], 0f, 94f, 1290f, 536f);
                int n = 0;
                foreach (var recipe in Recipe.All)
                {
                    if (recipe.Kind != (RecipeKind)i) continue;
                    var back = UiKit.Top(ui.Picture(list, "P_Slot", Color.white), 40f, n++ * 168f, 1210f, 154f);
                    var picture = UiKit.Top(ui.Picture(back.transform, Icons.Of(recipe.Result.Item), Color.white), 24f, 17f, 120f, 120f);
                    picture.preserveAspect = true;
                    UiKit.Top(ui.Label(back.transform, Items.Name(recipe.Result.Item) + (recipe.Result.Count > 1 ? " ×" + recipe.Result.Count : "") + (recipe.NeedsWorkbench ? "  (у верстака)" : ""), 36, TextAnchor.MiddleLeft, UiKit.Ink, true), 176f, 10f, 660f, 46f);
                    UiKit.Top(ui.Label(back.transform, About(recipe.Result.Item), 25, TextAnchor.MiddleLeft, UiKit.Dim), 176f, 54f, 670f, 50f);
                    var row = new Row { Recipe = recipe, Cost = UiKit.Top(ui.Label(back.transform, "", 28, TextAnchor.MiddleLeft, UiKit.Dim), 176f, 104f, 670f, 40f) };
                    row.Make = UiKit.Top(ui.TextButton(back.transform, "Сделать", () => Make(row.Recipe), "I_Craft"), 860f, 29f, 320f, 96f);
                    row.Label = UiKit.TextOf(row.Make);
                    _rows.Add(row);
                }
                list.sizeDelta = new Vector2(0f, n * 168f);
            }
            _note = UiKit.Top(ui.Label(Panel, "", 30, TextAnchor.MiddleCenter, UiKit.Amber), 40f, 758f, 1210f, 60f);
        }

        RectTransform Area(string name)
        {
            var r = UiKit.Rect(Panel, name);
            UiKit.Top(r, 0f, 126f, 1290f, 630f);
            return r;
        }

        void Tab(bool crafting) { _crafting = crafting; _note.text = ""; Refresh(); }

        public void OpenBag(Play play) { _play = play; _storage = null; _crafting = false; _selected = _looked = -1; _note.text = ""; _hero.Watch(play.World.Content, play.Session); }
        public void OpenCraft(Play play) { OpenBag(play); _crafting = true; }
        public void OpenStorage(Play play, Building storage) { OpenBag(play); _storage = storage; _note.text = storage.Def.Type == BuildingType.Mine ? "Вагонетка: забери руду. Шахтёр ускоряет добычу днём." : play.Session.WorkshopHint(storage); }

        public override void Refresh()
        {
            if (_play == null) return;
            var s = _play.Session;
            bool store = _storage != null && _storage.IsAlive;
            Title.text = store ? $"{_storage.Name} · ур. {_storage.Level}" : _crafting ? "Ремесло" : "Сумка";
            UiKit.Show(_tabThings, !store);
            UiKit.Show(_tabCraft, !store);
            _tabThings.GetComponent<Image>().color = _crafting ? new Color(0.62f, 0.6f, 0.58f) : new Color(1f, 0.8f, 0.5f);
            _tabCraft.GetComponent<Image>().color = _crafting ? new Color(1f, 0.8f, 0.5f) : new Color(0.62f, 0.6f, 0.58f);
            UiKit.Show(_things, !store && !_crafting);
            UiKit.Show(_store, store);
            UiKit.Show(_craft, !store && _crafting);
            if (store) { _left.Fill(s.Bag, -1); _right.Fill(_storage.Storage, -1); return; }
            if (_crafting)
            {
                for (int i = 0; i < _lists.Length; i++)
                {
                    UiKit.Show(_lists[i], i == (int)_kind);
                    _kinds[i].GetComponent<Image>().color = i == (int)_kind ? new Color(1f, 0.8f, 0.5f) : new Color(0.62f, 0.6f, 0.58f);
                }
                foreach (var r in _rows)
                {
                    bool sharedAmmo = s.Owner is GuestSide && ArmoryRules.IsAmmo(r.Recipe.Result.Item);
                    var pool = sharedAmmo ? s.UpgradeResources(false) : s.Resources();
                    bool can = pool.Has(r.Recipe.Cost);
                    string missing = can ? "" : "   не хватает: " + pool.Missing(r.Recipe.Cost);
                    UiKit.Set(r.Cost, r.Recipe.Cost + (sharedAmmo ? " · из общих запасов" : "") + missing);
                    r.Cost.color = can ? UiKit.Green : UiKit.Red;
                    // Второй такой же меч или доспех не нужен, и хуже надетого — тоже.
                    bool owned = Needless(s, r.Recipe.Result.Item);
                    if (owned) UiKit.Set(r.Cost, "");
                    UiKit.Set(r.Label, owned ? "Есть" : "Сделать");
                    r.Make.interactable = can && !owned;
                }
                return;
            }
            if (_selected >= s.Bag.SlotCount || _selected >= 0 && s.Bag[_selected].IsEmpty) _selected = -1;
            _bag.Fill(s.Bag, _selected);
            Dressed(s);
            bool any = _selected >= 0;
            UiKit.Show(_icon, any || _looked >= 0);
            UiKit.Show(_drop, any);
            var item = any ? s.Bag[_selected] : default;
            UiKit.Show(_use, any && Items.IsUsable(item.Item) && !Items.IsTool(item.Item));
            UiKit.Set(_name, any ? item.ToString() : "");
            UiKit.Set(_about, any ? About(item.Item) : "");
            if (!any) { if (_looked >= 0) Tell(s, _looked); return; }
            _icon.sprite = Ui.Sprite(Icons.Of(item.Item));
            _useText.text = ArmoryRules.Ranged(item.Item) ? (s.Hero.Tool == item.Item ? "Убрать" : "Снарядить") : item.Item == ItemId.Water ? "Выпить" : item.Item == ItemId.Food ? "Съесть" : item.Item == ItemId.RepairKit ? "Починить" : Provision.Of(item.Item) is Provision p ? (p.Drink ? "Выпить" : "Съесть") : "Перевязать";
        }

        /// <summary>Вещь из ремесла, которая уже есть или хуже той, что на герое.</summary>
        static bool Needless(GameSession s, ItemId item)
        {
            if (Items.IsTool(item) || item == ItemId.IronShield) return s.Bag.Count(item) > 0;
            if (Gear.IsBlade(item)) return s.Bag.Count(item) > 0 || Gear.Blade(s.Bag, out _) == ItemId.FireSword || item != ItemId.FireSword && Gear.Blade(s.Bag, out _) == ItemId.KnightSword;
            if (!Gear.IsArmor(item)) return false;
            var worn = Gear.Armor(s.Bag, out _);
            return worn == item || worn == ItemId.DragonArmor || worn == ItemId.Plate && item != ItemId.DragonArmor || worn == ItemId.Mail && item == ItemId.Gambeson;
        }

        static ItemId InSlot(GameSession s, int slot)
        {
            switch (slot)
            {
                case 0: return ArmoryRules.Ranged(s.Hero.Tool) ? s.Hero.Tool : Gear.Blade(s.Bag, out _);
                case 1: return Gear.Blade(s.Bag, out _);
                case 2: return Gear.Shield(s.Bag) ? ItemId.IronShield : ItemId.None;
                default: return Gear.Armor(s.Bag, out _);
            }
        }

        void Dressed(GameSession s)
        {
            for (int i = 0; i < _worn.Length; i++)
            {
                var item = InSlot(s, i);
                var w = _worn[i];
                w.Icon.sprite = Ui.Sprite(item != ItemId.None ? Icons.Of(item) : i < 2 ? "I_Attack" : i == 2 ? "I_Block" : Icons.Of(ItemId.Gambeson));
                w.Icon.color = item == ItemId.None && i == 3 ? new Color(1f, 1f, 1f, .22f) : Color.white;
                Gear.Blade(s.Bag, out float might); Gear.Armor(s.Bag, out float share);
                UiKit.Set(w.Value, i == 0 ? ArmoryRules.Ranged(item) ? s.Ammo(item).ToString() : "в руке" : i == 1 ? might > 1f ? $"+{(might - 1f) * 100f:0}%" : "меч" : i == 2 ? item != ItemId.None ? "×2" : "щит" : share > 0f ? $"−{share * 100f:0}%" : "броня");
                w.Back.color = _looked == i ? new Color(1f, .78f, .45f) : i == 0 ? new Color(1f, .9f, .7f) : Color.white;
            }
        }

        /// <summary>Коснулся ячейки на герое: в руке меняется оружие, остальное показывает, что даёт.</summary>
        void Look(int slot)
        {
            var s = _play.Session;
            if (slot == 0)
            {
                var order = new[] { ItemId.None, ItemId.Bow, ItemId.Crossbow };
                int now = Mathf.Max(0, Array.IndexOf(order, s.Hero.Tool));
                for (int i = 1; i <= order.Length; i++)
                {
                    var next = order[(now + i) % order.Length];
                    if (next != ItemId.None && s.Bag.Count(next) == 0) continue;
                    _play.Arm(next);
                    break;
                }
            }
            _looked = slot;
            _selected = -1;
            Refresh();
        }

        void Tell(GameSession s, int slot)
        {
            var item = InSlot(s, slot);
            _icon.sprite = _worn[slot].Icon.sprite;
            UiKit.Set(_name, item != ItemId.None ? Items.Name(item) : slot < 2 ? "Старый меч" : slot == 2 ? "Старый щит" : "Доспеха нет");
            UiKit.Set(_about, slot == 0 ? s.Bag.Count(ItemId.Bow) + s.Bag.Count(ItemId.Crossbow) > 0 ? "Коснись ещё раз — возьмёт другое." : "Лук и арбалет делают у верстака." : item != ItemId.None ? About(item) : slot == 1 ? "Стальной бьёт на 30% сильнее." : slot == 2 ? "Окованный держит удар вдвое легче." : "С доспехом урона меньше на 12–38%.");
        }

        static string About(ItemId item)
        {
            switch (item)
            {
                case ItemId.DragonHeart: return "Из него делают волшебные вещи у верстака: одну на выбор.";
                case ItemId.DragonPotion: return "Две минуты удары сильнее в 2,2 раза.";
                case ItemId.GuardElixir: return "Две минуты урон по тебе меньше на 65%.";
                case ItemId.LifePotion: return "Всё здоровье и силы сразу, потом ещё минуту лечит.";
                case ItemId.FireSword: return "Удар вдвое сильнее, враги загораются. Берётся в руку сам.";
                case ItemId.DragonArmor: return "Урон меньше на 50%, пламя дракона почти не жжёт. Надевается сам.";
                case ItemId.Bow: return "Зажми атаку, наведи крестик, отпусти. Стреляет чаще арбалета.";
                case ItemId.Crossbow: return "Зажми атаку, наведи крестик, отпусти. Бьёт дальше и сильнее лука.";
                case ItemId.Arrow: return "Для лука и лучников.";
                case ItemId.Bolt: return "Для арбалета.";
                case ItemId.Wood: return "Основа любой постройки. Рубится мечом и топором.";
                case ItemId.Stone: return "Добывается из валунов, быстрее всего киркой.";
                case ItemId.Iron: return "Для ворот, башен и инструментов. Есть в Старом Броде и в камнях, под киркой.";
                case ItemId.Food: return "Возвращает 22 здоровья.";
                case ItemId.Water: return "Возвращает силы и немного здоровья. Нужна ферме.";
                case ItemId.Cloth: return "Хижина и повязки.";
                case ItemId.Crystal: return "Осколок сердца. Пригодится позже.";
                case ItemId.Gold: return "Монеты старого королевства. Пригодятся для торговли.";
                case ItemId.Axe: return "Валит дерево втрое быстрее меча. Герой берёт его сам.";
                case ItemId.StoneAxe: return "Рубит вдвое быстрее меча. Герой берёт его сам.";
                case ItemId.Pickaxe: return "Дробит камень втрое быстрее меча. В каждом третьем находит железо.";
                case ItemId.StonePickaxe: return "Дробит камень вдвое быстрее меча. В каждом третьем находит железо.";
                case ItemId.Bandage: return "Возвращает 45 здоровья.";
                case ItemId.SteelSword: return "Удар мечом сильнее на 30%. Берётся в руку сам.";
                case ItemId.KnightSword: return "Удар мечом сильнее на 65%. Берётся в руку сам.";
                case ItemId.IronShield: return "Блок отнимает вдвое меньше сил. Берётся в руку сам.";
                case ItemId.Gambeson: return "Урон по тебе меньше на 12%. Надевается сама.";
                case ItemId.Mail: return "Урон по тебе меньше на 25%. Надевается сама.";
                case ItemId.Plate: return "Урон по тебе меньше на 38%. Надеваются сами.";
                case ItemId.Stew: return "Возвращает 55 здоровья и все силы.";
                case ItemId.Ration: return "Возвращает 35 здоровья и все силы. Хорош в дороге.";
                case ItemId.HealPotion: return "Возвращает 85 здоровья.";
                case ItemId.VigorPotion: return "Полторы минуты силы уходят втрое медленнее.";
                case ItemId.WrathPotion: return "45 секунд удары сильнее в полтора раза.";
                case ItemId.StonePotion: return "45 секунд урон по тебе меньше на 40%.";
                case ItemId.RepairKit: return "Сразу чинит ближнюю постройку наполовину.";
                default: return "";
            }
        }

        void Use()
        {
            if (_selected < 0) return;
            _play.Use(_play.Session.Bag[_selected].Item, out string problem);
            _note.text = problem ?? "";
            Refresh();
        }

        void Make(Recipe recipe)
        {
            _note.text = _play.Craft(recipe, out string problem) ? Gear.IsArmor(recipe.Result.Item) || Gear.IsBlade(recipe.Result.Item) || recipe.Result.Item == ItemId.IronShield ? $"{Items.Name(recipe.Result.Item)}: уже на тебе" : $"Готово: {recipe.Result}" : problem;
            Refresh();
        }

        void Move(bool toStorage, int slot)
        {
            var from = toStorage ? _play.Session.Bag : _storage.Storage;
            var to = toStorage ? _storage.Storage : _play.Session.Bag;
            if (from[slot].IsEmpty) return;
            if (from.MoveSlotTo(slot, to) == 0) _note.text = to.Accepts != null && !to.Accepts(from[slot].Item) ? "Здесь этому не место: неси в сундук или амбар" : "Нет места";
            Refresh();
        }
    }
}
