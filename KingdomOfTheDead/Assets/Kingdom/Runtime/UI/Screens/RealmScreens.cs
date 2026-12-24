using System;
using System.Collections.Generic;
using System.Text;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Исследование, снабжение, привычные сделки: разговор читает игровые данные, но ничего не выдаёт.</summary>
    public sealed class HallReadingScreen : Modal
    {
        readonly Text _page;
        public HallReadingScreen(UiKit ui) : base(ui, "Грамота", 1140f, 520f)
        {
            _page = UiKit.Top(ui.Label(Panel, "", 34, TextAnchor.UpperLeft, UiKit.Ink), 55f, 135f, 1030f, 204f);
            _page.horizontalOverflow = HorizontalWrapMode.Wrap;
            UiKit.Top(ui.TextButton(Panel, "Положить на место", () => Closed?.Invoke()), 306f, 365f, 528f, 86f);
        }
        public void Set(string title, string text) { Title.text = title; _page.text = text; }
    }

    public sealed class AudienceScreen : Modal
    {
        readonly Text _words, _state;
        readonly Button _market;
        public Action<Realm> MarketWanted;
        Play _play;
        Realm _realm;
        float _refresh;
        int _topic;
        public AudienceScreen(UiKit ui) : base(ui, "Аудиенция", 1220f, 670f)
        {
            _words = UiKit.Top(ui.Label(Panel, "", 35, TextAnchor.UpperLeft, UiKit.Ink), 52f, 130f, 1110f, 196f);
            _state = UiKit.Top(ui.Label(Panel, "", 29, TextAnchor.UpperLeft, UiKit.Dim), 52f, 330f, 1110f, 106f);
            _words.horizontalOverflow = _state.horizontalOverflow = HorizontalWrapMode.Wrap;
            UiKit.Top(ui.TextButton(Panel, "Окрестности", () => Topic(1)), 52f, 477f, 323f, 100f);
            UiKit.Top(ui.TextButton(Panel, "Снабжение", () => Topic(2)), 393f, 477f, 321f, 100f);
            _market = UiKit.Top(ui.TextButton(Panel, "Торговля и люди", Market, "I_Folk"), 732f, 477f, 436f, 100f);
        }

        public void Open(Play play, Realm realm) { _play = play; _realm = realm; _topic = 0; _refresh = 0f; }
        public void Watch(float dt) { _refresh -= dt; if (_refresh <= 0f) { _refresh = .5f; Refresh(); } }
        void Topic(int topic) { _topic = topic; Refresh(); }
        bool Here => _play != null && _realm != null && _play.Session.Hero.Alive && Vec2.Distance(_play.Session.Hero.Position, _realm.Town.Throne) < 3.2f;
        void Market() { if (Here) MarketWanted?.Invoke(_realm); else Refresh(); }
        public override void Refresh()
        {
            if (_realm == null || _play == null) return;
            var s = _play.Session;
            Title.text = _realm.Def.Ruler + " • " + _realm.Name;
            _market.interactable = Here;
            _words.text = !Here ? "Ты слишком далеко от трона." : _topic == 1 ? AudienceAdvice.Clue(s, _realm) : _topic == 2 ? AudienceAdvice.Supply(_realm) :
                _realm.Def.Key == "North" ? "«Слышишь молоты за стеной? Пока горны горят, Стальгард не пуст. С чем пришёл, путник?»" :
                "«Мельницу заметил ещё с дороги? Зерно у нас есть. Но кое-кто из моих людей хочет перебраться за стены. Чем могу помочь?»";
            if (_realm.Def.Key == "Gold" && _topic == 0 && Here && _realm.Count(ItemId.Food) == 0)
                _words.text = "«Мельница сегодня молчит. Мы ждём караваны. С чем ты пришёл, путник?»";
            if (_topic == 0 && Here) _words.text += "\n" + HeartWatch.Message(HeartWatch.Read(s));
            _state.text = $"Отношения: {_realm.Mood}   •   Готовы к переезду: {(int)_realm.Settlers}\nМест у тебя: {Mathf.Max(0, s.Folk.Beds - s.Folk.Count)}   •   Дорога на одного: {Realms.HirePrice} золотых";
        }
    }

    /// <summary>Торговля на городской площади или с приезжим торговцем.</summary>
    public sealed class TradeScreen : Modal
    {
        const float Width = 1400f, Inner = Width - 100f, RowHeight = 112f;
        sealed class Row { public ItemId Item; public Image Back, Icon; public Text Name, Stock, Label; public Button Deal; }
        static readonly Color Chosen = new Color(1f, 0.8f, 0.5f), Quiet = new Color(0.62f, 0.6f, 0.58f);

        readonly RectTransform _content, _people;
        readonly Text _purse, _realm, _note, _empty, _settlers, _hireText;
        readonly Button _buy, _sell, _folk, _hire;
        readonly List<Row> _rows = new List<Row>();
        readonly List<ItemId> _items = new List<ItemId>();
        Play _play;
        Venue _venue;
        int _tab;
        float _again;

        public TradeScreen(UiKit ui) : base(ui, "Торговля", Width, 900f)
        {
            _buy = UiKit.Top(ui.TextButton(Panel, "Купить", () => Tab(0), "I_Bag"), 50f, 108f, 300f, 88f);
            _sell = UiKit.Top(ui.TextButton(Panel, "Продать", () => Tab(1), "I_Coin"), 366f, 108f, 300f, 88f);
            _folk = UiKit.Top(ui.TextButton(Panel, "Люди", () => Tab(2), "I_Folk"), 682f, 108f, 260f, 88f);
            _purse = UiKit.Top(ui.Label(Panel, "", 36, TextAnchor.MiddleRight, UiKit.Amber, true), 950f, 104f, 400f, 50f);
            _realm = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 27, TextAnchor.MiddleRight, UiKit.Dim), 950f, 154f, 400f, 44f), 18);
            _content = ui.Scroll(Panel, false, out var frame);
            UiKit.Top(frame, 50f, 214f, Inner, 590f);
            _people = UiKit.Rect(Panel, "Переселение");
            UiKit.Top(_people, 50f, 214f, Inner, 590f);
            _settlers = UiKit.Top(ui.Label(_people, "", 34, TextAnchor.UpperLeft, UiKit.Ink), 10f, 20f, Inner - 20f, 300f);
            _settlers.horizontalOverflow = HorizontalWrapMode.Wrap;
            _hire = UiKit.Top(ui.TextButton(_people, "", Hire, "I_Folk"), 10f, 340f, 760f, 104f);
            _hireText = UiKit.Fit(UiKit.TextOf(_hire), 20);
            _empty = UiKit.Top(ui.Label(Panel, "", 34, TextAnchor.MiddleCenter, UiKit.Dim), 50f, 420f, Inner, 100f);
            _note = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 31, TextAnchor.MiddleCenter, UiKit.Amber), 50f, 816f, Inner, 60f), 20);
        }

        public Venue Venue => _venue;
        public void Open(Play play, Venue venue) { _play = play; _venue = venue; _tab = 0; _note.text = ""; _content.anchoredPosition = Vector2.zero; }
        public void Tab(int tab) { _tab = tab; _note.text = ""; _content.anchoredPosition = Vector2.zero; Refresh(); }
        /// <summary>Кнопка сделки по вещи: ею пользуется и автопрогон.</summary>
        public Button Deal(ItemId item) { foreach (var r in _rows) if (r.Item == item && r.Back.gameObject.activeSelf) return r.Deal; return null; }
        public Button HireButton => _hire;

        public void Watch(float dt) { _again -= dt; if (_again > 0f) return; _again = 0.4f; Refresh(); }

        public override void Refresh()
        {
            if (_play == null || !_venue.Exists) return;
            var s = _play.Session;
            var realm = _venue.Realm;
            bool here = _venue.Caravan == null || _venue.Caravan.Trading && s.Realms.Caravans.Contains(_venue.Caravan);
            Title.text = _venue.Caravan != null ? "Торговец " + realm.Def.From : realm.Name;
            _purse.text = "Золото: " + s.Purse;
            _realm.text = (_venue.Caravan != null ? "у него " : realm.Mood + ", в казне ") + _venue.Coins;
            UiKit.Show(_folk, _venue.Caravan == null);
            Paint(_buy, _tab == 0); Paint(_sell, _tab == 1); Paint(_folk, _tab == 2);
            UiKit.Show(_people, _tab == 2);
            _items.Clear();
            var wares = s.Wares();
            if (_tab == 0) { foreach (ItemId id in Enum.GetValues(typeof(ItemId))) if (Trade.Sells(id) && _venue.Count(id) >= Trade.Lot(id)) _items.Add(id); _items.Sort((a, b) => Own(realm, b).CompareTo(Own(realm, a))); }
            else if (_tab == 1) foreach (ItemId id in Enum.GetValues(typeof(ItemId))) if (Trade.Sells(id) && _venue.Bid(id) > 0 && wares.Count(id) >= Trade.Lot(id)) _items.Add(id);
            for (int i = 0; i < _items.Count; i++)
            {
                if (i == _rows.Count) _rows.Add(Make(i));
                var row = _rows[i];
                var id = _items[i];
                int lot = Trade.Lot(id), price = _tab == 0 ? _venue.Ask(id) : _venue.Bid(id);
                row.Item = id;
                row.Icon.sprite = Ui.Sprite(Icons.Of(id));
                row.Deal.name = (_tab == 0 ? "Купить " : "Продать ") + Items.Name(id);
                UiKit.Set(row.Name, Items.Name(id) + (lot > 1 ? " ×" + lot : ""));
                UiKit.Set(row.Stock, $"У тебя {wares.Count(id)}, у них {_venue.Count(id)}");
                UiKit.Set(row.Label, (_tab == 0 ? "Купить: " : "Продать: ") + price);
                row.Deal.interactable = here && (_tab == 0 ? s.Purse >= price : _venue.Coins >= price);
            }
            for (int i = 0; i < _rows.Count; i++) UiKit.Show(_rows[i].Back, i < _items.Count);
            _content.sizeDelta = new Vector2(0f, _items.Count * RowHeight);
            UiKit.Show(_empty, _tab < 2 && _items.Count == 0);
            _empty.text = _tab == 0 ? "Всё распродано" : "Продать нечего";
            if (!here) _note.text = "Торговец уехал";
            if (_tab != 2) return;
            string why = s.Realms.HireProblem(realm);
            _settlers.text = $"Хотят переехать к тебе: {(int)realm.Settlers}\nСвободных мест дома: {Mathf.Max(0, s.Folk.Beds - s.Folk.Count)}\n\nТвои жители тоже могут остаться здесь: привези их в повозке и высади. За каждого {Realms.PartingPrice} золотых.";
            _hire.interactable = why == null;
            _hireText.text = why ?? $"Позвать к себе: {Realms.HirePrice} золотых";
        }

        static int Own(Realm r, ItemId id) => Array.IndexOf(r.Def.Export, id) >= 0 ? 1 : 0;
        static void Paint(Button b, bool on) => b.GetComponent<Image>().color = on ? Chosen : Quiet;

        Row Make(int index)
        {
            var row = new Row { Back = Ui.Picture(_content, "P_Slot", Color.white) };
            UiKit.Top(row.Back, 0f, index * RowHeight, Inner, RowHeight - 8f);
            var t = row.Back.transform;
            row.Icon = UiKit.Top(Ui.Picture(t, "Item_Wood", Color.white), 18f, 10f, 84f, 84f);
            row.Icon.preserveAspect = true;
            row.Name = UiKit.Top(Ui.Label(t, "", 36, TextAnchor.MiddleLeft, UiKit.Ink, true), 126f, 0f, 520f, 104f);
            row.Stock = UiKit.Fit(UiKit.Top(Ui.Label(t, "", 28, TextAnchor.MiddleLeft, UiKit.Dim), 650f, 0f, 300f, 104f), 18);
            row.Deal = UiKit.Top(Ui.TextButton(t, "", () => Do(row), "I_Coin", 32), 960f, 10f, 320f, 84f);
            row.Label = UiKit.TextOf(row.Deal);
            return row;
        }

        void Do(Row row)
        {
            _note.text = _play.Trade(_venue, row.Item, _tab == 0, out string problem) ? "" : problem;
            Refresh();
        }

        void Hire()
        {
            _note.text = _play.Session.Realms.Hire(_venue.Realm, out string problem) ? "Садится в повозку" : problem;
            Refresh();
        }
    }

    /// <summary>Казна: сколько золота, откуда пришло и на что ушло, и чем торгуют соседи.</summary>
    public sealed class VaultScreen : Modal
    {
        const float Width = 1400f, Column = 640f;
        readonly Text _balance, _bag, _book, _news, _note;
        readonly Button _put, _take, _putAll, _takeAll;
        Play _play;
        float _again;

        public VaultScreen(UiKit ui) : base(ui, "Казна", Width, 880f)
        {
            _balance = UiKit.Top(ui.Label(Panel, "", 60, TextAnchor.MiddleLeft, UiKit.Amber, true), 140f, 108f, 560f, 84f);
            var coin = UiKit.Top(ui.Picture(Panel, "I_Coin", new Color(1f, 0.82f, 0.4f)), 50f, 112f, 76f, 76f);
            coin.preserveAspect = true;
            _bag = UiKit.Top(ui.Label(Panel, "", 32, TextAnchor.MiddleLeft, UiKit.Dim), 50f, 196f, Column, 46f);
            _put = UiKit.Top(ui.TextButton(Panel, "Положить 10", () => Move(10)), 710f, 108f, 310f, 80f);
            _putAll = UiKit.Top(ui.TextButton(Panel, "Положить всё", () => Move(int.MaxValue)), 1040f, 108f, 310f, 80f);
            _take = UiKit.Top(ui.TextButton(Panel, "Взять 10", () => Move(-10)), 710f, 198f, 310f, 80f);
            _takeAll = UiKit.Top(ui.TextButton(Panel, "Взять 100", () => Move(-100)), 1040f, 198f, 310f, 80f);
            UiKit.Top(ui.Label(Panel, "Приход и расход", 34, TextAnchor.MiddleLeft, UiKit.Ink, true), 50f, 300f, Column, 46f);
            UiKit.Top(ui.Label(Panel, "Торговля соседей", 34, TextAnchor.MiddleLeft, UiKit.Ink, true), 710f, 300f, Column, 46f);
            _book = UiKit.Top(ui.Label(Panel, "", 28, TextAnchor.UpperLeft, UiKit.Dim), 50f, 354f, Column, 450f);
            _book.supportRichText = true;
            _news = UiKit.Top(ui.Label(Panel, "", 28, TextAnchor.UpperLeft, UiKit.Dim), 710f, 354f, Column, 450f);
            _news.horizontalOverflow = HorizontalWrapMode.Wrap;
            _note = UiKit.Top(ui.Label(Panel, "", 31, TextAnchor.MiddleCenter, UiKit.Amber), 50f, 806f, Width - 100f, 54f);
        }

        public void Open(Play play) { _play = play; _note.text = ""; }
        public void Watch(float dt) { _again -= dt; if (_again > 0f) return; _again = 0.4f; Refresh(); }

        public override void Refresh()
        {
            if (_play == null) return;
            var s = _play.Session;
            int own = s.Bag.Count(ItemId.Gold);
            _balance.text = s.Vault.ToString();
            _bag.text = "В сумке: " + own;
            _put.interactable = _putAll.interactable = own > 0 && s.Vaults > 0;
            _take.interactable = _takeAll.interactable = s.Vault > 0;
            var line = new StringBuilder();
            for (int i = s.Book.Entries.Count - 1; i >= 0; i--)
            {
                var e = s.Book.Entries[i];
                line.Append(e.Amount > 0 ? "<color=#A8E08A>+" : "<color=#FF8A70>").Append(e.Amount).Append("</color>  ").Append(e.Reason).Append("  <color=#8A7C66>день ").Append(e.Day).Append("</color>\n");
            }
            _book.text = line.Length > 0 ? line.ToString() : "Пока пусто";
            line.Length = 0;
            for (int i = s.Realms.News.Count - 1, n = 0; i >= 0 && n < 6; i--, n++) line.Append(s.Realms.News[i]).Append('\n');
            _news.text = line.Length > 0 ? line.ToString() : "Пока тихо";
        }

        void Move(int gold)
        {
            var s = _play.Session;
            int moved = s.Deposit(gold > 0 ? Mathf.Min(gold, s.Bag.Count(ItemId.Gold)) : gold);
            _note.text = moved == 0 ? gold > 0 ? "В казне нет места" : "В сумке нет места" : "";
            if (moved != 0) _play.Coins();
            Refresh();
        }
    }

    /// <summary>Каретный двор: какие телеги можно собрать и чего не хватает.</summary>
    public sealed class YardScreen : Modal
    {
        sealed class Row { public CartDef Def; public Text Cost, Label; public Button Make; }
        readonly List<Row> _rows = new List<Row>();
        readonly Text _note;
        Play _play;
        Building _yard;

        public YardScreen(UiKit ui) : base(ui, "Каретный двор", 1290f, 760f)
        {
            string[] pictures = { "Item_SmallCart", "Item_LargeCart", "Item_PeopleCart" };
            for (int i = 0; i < CartDef.All.Length; i++)
            {
                var def = CartDef.All[i];
                var back = UiKit.Top(ui.Picture(Panel, "P_Slot", Color.white), 40f, 116f + i * 186f, 1210f, 172f);
                UiKit.Top(ui.Picture(back.transform, pictures[i], Color.white), 22f, 18f, 136f, 136f).preserveAspect = true;
                UiKit.Top(ui.Label(back.transform, def.Name, 36, TextAnchor.MiddleLeft, UiKit.Ink, true), 186f, 10f, 640f, 48f);
                UiKit.Top(ui.Label(back.transform, def.Hint, 27, TextAnchor.MiddleLeft, UiKit.Dim), 186f, 58f, 660f, 40f);
                var row = new Row { Def = def, Cost = UiKit.Fit(UiKit.Top(ui.Label(back.transform, "", 28, TextAnchor.MiddleLeft, UiKit.Dim), 186f, 104f, 660f, 54f), 20) };
                row.Make = UiKit.Top(ui.TextButton(back.transform, "Собрать", () => Make(row.Def), "I_Craft"), 870f, 38f, 310f, 96f);
                row.Make.name = "Собрать " + def.Name;
                row.Label = UiKit.TextOf(row.Make);
                _rows.Add(row);
            }
            _note = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 31, TextAnchor.MiddleCenter, UiKit.Amber), 40f, 678f, 1210f, 60f), 20);
        }

        public void Open(Play play, Building yard) { _play = play; _yard = yard; _note.text = ""; }
        public Button MakeButton(CartKind kind) => _rows[(int)kind - 1].Make;

        public override void Refresh()
        {
            if (_play == null || _yard == null) return;
            var s = _play.Session;
            var pool = s.Owner == null ? s.Resources() : s.UpgradeResources(false);
            foreach (var r in _rows)
            {
                bool can = pool.Has(r.Def.Cost);
                UiKit.Set(r.Cost, r.Def.Cost + (can ? "" : "   не хватает: " + pool.Missing(r.Def.Cost)));
                r.Cost.color = can ? UiKit.Green : UiKit.Red;
                r.Make.interactable = can;
            }
        }

        void Make(CartDef def)
        {
            if (_play.Session.Carts.Make(def, _yard, out string problem)) { _play.Built(_yard); Closed?.Invoke(); return; }
            _note.text = problem;
            Refresh();
        }
    }

    /// <summary>Кузов телеги: слева сумка, справа груз; у повозки ещё и люди.</summary>
    public sealed class CartScreen : Modal
    {
        const float RowHeight = 96f;
        sealed class Row { public Villager Who; public Image Back; public Text Name, Label; public Button Call; }
        readonly RectTransform _things, _folk, _content;
        readonly BagScreen.Grid _left, _right;
        readonly Text _bagName, _cargoName, _note, _seats, _scrapText;
        readonly ProgressBar _weight;
        readonly Text _weightText;
        readonly Button _load, _unload, _tabThings, _tabFolk, _alight, _scrap;
        readonly List<Row> _rows = new List<Row>();
        Play _play;
        Cart _cart;
        bool _people, _sure;
        float _again;

        public CartScreen(UiKit ui) : base(ui, "Телега", 1290f, 880f)
        {
            _tabThings = UiKit.Top(ui.TextButton(Panel, "Груз", () => Tab(false)), 640f, 17f, 230f, 90f);
            _tabFolk = UiKit.Top(ui.TextButton(Panel, "Люди", () => Tab(true)), 884f, 17f, 230f, 90f);
            _things = UiKit.Rect(Panel, "Груз");
            UiKit.Top(_things, 0f, 120f, 1290f, 680f);
            _bagName = UiKit.Top(ui.Label(_things, "Сумка", 32, TextAnchor.MiddleLeft, UiKit.Dim), 44f, 0f, 200f, 56f);
            _load = UiKit.Top(ui.TextButton(_things, "Всё в телегу", () => All(true), null, 28), 330f, 0f, 290f, 60f);
            _cargoName = UiKit.Top(ui.Label(_things, "Кузов", 32, TextAnchor.MiddleLeft, UiKit.Dim), 664f, 0f, 200f, 56f);
            _unload = UiKit.Top(ui.TextButton(_things, "Всё в сумку", () => All(false), null, 28), 950f, 0f, 290f, 60f);
            _left = new BagScreen.Grid(ui, _things, 40f, 70f, 590f, 500f, 5, i => Move(true, i));
            _right = new BagScreen.Grid(ui, _things, 660f, 70f, 590f, 500f, 5, i => Move(false, i));
            _weight = ui.Bar(_things, UiKit.Green);
            UiKit.Top(_weight.Back, 660f, 586f, 580f, 48f);
            _weightText = ui.Label(_weight.Back.transform, "", 29, TextAnchor.MiddleCenter, UiKit.Ink, true, true);
            UiKit.Stretch(_weightText.rectTransform);
            _scrap = UiKit.Top(ui.TextButton(_things, "Разобрать", Scrap, "I_Trash", 28), 40f, 582f, 340f, 72f);
            _scrapText = UiKit.TextOf(_scrap);
            _folk = UiKit.Rect(Panel, "Люди");
            UiKit.Top(_folk, 0f, 120f, 1290f, 680f);
            _seats = UiKit.Top(ui.Label(_folk, "", 34, TextAnchor.MiddleLeft, UiKit.Ink, true), 44f, 0f, 560f, 72f);
            _alight = UiKit.Top(ui.TextButton(_folk, "Высадить всех", Alight, "I_Folk", 30), 850f, 0f, 390f, 76f);
            _content = ui.Scroll(_folk, false, out var frame);
            UiKit.Top(frame, 40f, 92f, 1210f, 570f);
            _note = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 31, TextAnchor.MiddleCenter, UiKit.Amber), 40f, 800f, 1210f, 60f), 20);
        }

        public void Open(Play play, Cart cart) { _play = play; _cart = cart; _people = false; _sure = false; _note.text = ""; }
        public void Watch(float dt) { _again -= dt; if (_again > 0f) return; _again = 0.4f; Refresh(); }
        public void Tab(bool people) { _people = people; _note.text = ""; _sure = false; Refresh(); }
        /// <summary>Кнопка «Позвать» у жителя: по ней проверяет автопрогон.</summary>
        public Button Call(Villager v) { foreach (var r in _rows) if (r.Who == v && r.Back.gameObject.activeSelf) return r.Call; return null; }
        public Button LoadAll => _load;
        public Button AlightAll => _alight;

        public override void Refresh()
        {
            if (_play == null || _cart == null) return;
            var s = _play.Session;
            if (!s.Carts.All.Contains(_cart)) { Closed?.Invoke(); return; }
            Title.text = _cart.Def.Name;
            bool seats = _cart.Def.Seats > 0;
            UiKit.Show(_tabThings, seats);
            UiKit.Show(_tabFolk, seats);
            UiKit.Show(_things, !_people);
            UiKit.Show(_folk, _people);
            _tabThings.GetComponent<Image>().color = _people ? new Color(0.62f, 0.6f, 0.58f) : new Color(1f, 0.8f, 0.5f);
            _tabFolk.GetComponent<Image>().color = _people ? new Color(1f, 0.8f, 0.5f) : new Color(0.62f, 0.6f, 0.58f);
            if (!_people)
            {
                _left.Fill(s.Bag, -1);
                _right.Fill(_cart.Cargo, -1);
                float kg = _cart.Weight;
                _weight.Set(kg / _cart.Def.Room);
                bool heavy = _cart.Horse != null && s.Carts.Strain(_cart, _cart.Horse) > 1f;
                _weight.Fill.color = heavy ? UiKit.Red : kg > _cart.Def.Room * 0.8f ? UiKit.Amber : UiKit.Green;
                _weightText.text = heavy ? $"{kg:0} из {_cart.Def.Room} кг: коню тяжело" : $"{kg:0} из {_cart.Def.Room} кг";
                _scrapText.text = _sure ? "Точно разобрать?" : "Разобрать";
                return;
            }
            int aboard = s.Carts.Aboard(_cart), n = 0;
            _seats.text = $"Едут {aboard} из {_cart.Def.Seats}";
            _alight.interactable = aboard > 0;
            for (int group = 0; group < 2; group++)
                foreach (var v in s.Folk.People)
                {
                    bool rides = v.Riding && v.Cart == _cart;
                    if (!v.Ours || (group == 0) != rides || !rides && (v.Riding || v.Soldier || v.Training)) continue;
                    if (n == _rows.Count) _rows.Add(Make(n));
                    var row = _rows[n++];
                    row.Who = v;
                    row.Call.name = "Позвать " + v.Name;
                    row.Name.text = v.Name + (rides ? "" : "  <size=26>" + Jobs.Name(v.Job).ToLowerInvariant() + "</size>");
                    string why = rides ? "В повозке" : s.Carts.BoardProblem(v, _cart);
                    row.Call.interactable = why == null;
                    row.Label.text = why ?? "Позвать";
                }
            for (int i = 0; i < _rows.Count; i++) UiKit.Show(_rows[i].Back, i < n);
            _content.sizeDelta = new Vector2(0f, n * RowHeight);
        }

        Row Make(int index)
        {
            var row = new Row { Back = Ui.Picture(_content, "P_Slot", Color.white) };
            UiKit.Top(row.Back, 0f, index * RowHeight, 1200f, RowHeight - 8f);
            row.Name = UiKit.Top(Ui.Label(row.Back.transform, "", 34, TextAnchor.MiddleLeft, UiKit.Ink, true), 24f, 0f, 640f, 88f);
            row.Name.supportRichText = true;
            row.Call = UiKit.Top(Ui.TextButton(row.Back.transform, "", () => { _note.text = _play.Session.Carts.Board(row.Who, _cart, out string why) ? row.Who.Name + " идёт к повозке" : why; Refresh(); }, null, 28), 690f, 8f, 490f, 72f);
            row.Label = UiKit.Fit(UiKit.TextOf(row.Call), 18);
            return row;
        }

        void Move(bool load, int slot)
        {
            _note.text = "";
            _sure = false;
            if (!Shift(load, slot)) _note.text = load ? _cart.Weight + 1f > _cart.Def.Room ? "Больше телега не выдержит" : "Нет места" : "В сумке нет места";
            Refresh();
        }

        bool Shift(bool load, int slot)
        {
            var bag = _play.Session.Bag;
            if (!load) return _cart.Cargo[slot].IsEmpty || _cart.Cargo.MoveSlotTo(slot, bag) > 0;
            var stack = bag[slot];
            if (stack.IsEmpty) return true;
            int left = _cart.Load(stack.Item, stack.Count);
            if (left == stack.Count) return false;
            bag.ClearSlot(slot);
            if (left > 0) bag.Add(stack.Item, left);
            return true;
        }

        /// <summary>Разом: материалы и еда едут в телегу, а оружие, броня и зелья остаются при герое.</summary>
        void All(bool load)
        {
            var from = load ? _play.Session.Bag : _cart.Cargo;
            bool full = false;
            for (int i = 0; i < from.SlotCount; i++)
                if (!from[i].IsEmpty && (!load || Trade.Lot(from[i].Item) > 1 && !ArmoryRules.IsAmmo(from[i].Item))) full |= !Shift(load, i);
            _note.text = full ? load ? "Больше не влезает" : "В сумке нет места" : "";
            Refresh();
        }

        void Alight()
        {
            _note.text = _play.Session.Carts.Alight(_cart, out string problem) ? "Все вышли" : problem;
            Refresh();
        }

        void Scrap()
        {
            if (!_sure) { _sure = true; _note.text = "Половина материалов вернётся"; Refresh(); return; }
            _sure = false;
            if (_play.Session.Carts.Scrap(_cart, out string problem)) { Closed?.Invoke(); return; }
            _note.text = problem;
            Refresh();
        }
    }
}
