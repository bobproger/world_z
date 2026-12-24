using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>
    /// Карточка своей постройки: улучшить, починить, переставить, снести. Открывается нажатием на саму постройку
    /// или кнопкой рядом с ней — и в обычной игре, и во время стройки.
    /// </summary>
    public sealed class BuildingScreen : Modal
    {
        const float Width = 1180f, Inner = Width - 100f, Half = (Inner - 20f) * 0.5f;
        readonly Image _icon;
        readonly ProgressBar _health;
        readonly Text _healthText, _level, _next, _price, _note, _upgradeText, _allText, _repairText, _demolishText;
        readonly Button _upgrade, _all, _repair, _move, _demolish, _use;
        readonly Text _useText, _buyText;
        readonly Button _buy;
        /// <summary>Переставить: экран закрывается, начинается расстановка.</summary>
        public System.Action<Building> Moving;
        /// <summary>Открыть сундук, верстак или то, что есть внутри.</summary>
        public System.Action<Building> Using;
        Play _play;
        Building _building;
        bool _sure;

        public BuildingScreen(UiKit ui) : base(ui, "Постройка", Width, 900f)
        {
            _icon = UiKit.Top(ui.Picture(Panel, "I_Build", Color.white), 50f, 116f, 170f, 170f);
            _icon.preserveAspect = true;
            _level = UiKit.Top(ui.Label(Panel, "", 36, TextAnchor.MiddleLeft, UiKit.Ink, true), 246f, 116f, Inner - 196f, 52f);
            _health = ui.Bar(Panel, UiKit.Green);
            UiKit.Top(_health.Back, 246f, 178f, Inner - 196f, 50f);
            _healthText = ui.Label(_health.Back.transform, "", 31, TextAnchor.MiddleCenter, UiKit.Ink, true, true);
            UiKit.Stretch(_healthText.rectTransform);
            _next = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 33, TextAnchor.UpperLeft, UiKit.Dim), 246f, 240f, Inner - 196f, 84f), 24);
            _price = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 34, TextAnchor.MiddleLeft, UiKit.Ink, true), 50f, 330f, Inner, 60f), 24);
            _price.supportRichText = true;

            _buy = UiKit.Top(ui.TextButton(Panel, "", Buy, "I_Coin", 28), 50f + Inner - 380f, 326f, 380f, 72f);
            _buyText = UiKit.Fit(UiKit.TextOf(_buy), 18);
            _upgrade = UiKit.Top(ui.TextButton(Panel, "", () => Upgrade(false), "I_Plus"), 50f, 404f, Inner, 104f);
            _upgradeText = UiKit.TextOf(_upgrade);
            _all = UiKit.Top(ui.TextButton(Panel, "", () => Upgrade(true), "I_Build"), 50f, 518f, Inner, 92f);
            _allText = UiKit.TextOf(_all);
            _repair = UiKit.Top(ui.TextButton(Panel, "", Repair, "I_Repair", 32), 50f, 620f, Half, 92f);
            _repairText = UiKit.TextOf(_repair);
            _move = UiKit.Top(ui.TextButton(Panel, "Переставить", Move, "I_Hand", 34), 70f + Half, 620f, Half, 92f);
            _demolish = UiKit.Top(ui.TextButton(Panel, "", Demolish, "I_Trash", 30), 50f, 722f, Half, 92f);
            _demolishText = UiKit.TextOf(_demolish);
            _use = UiKit.Top(ui.TextButton(Panel, "", () => Using?.Invoke(_building), "I_Bag", 34), 70f + Half, 722f, Half, 92f);
            _useText = UiKit.TextOf(_use);
            _note = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 31, TextAnchor.MiddleCenter, UiKit.Amber), 50f, 826f, Inner, 54f), 22);
        }

        public Building Building => _building;
        /// <summary>Кнопки карточки: по ним проверяет автопрогон.</summary>
        public Button[] Buttons => new[] { _upgrade, _all, _repair, _move, _demolish, _use };
        public void Open(Play play, Building b) { _play = play; _building = b; _sure = false; _note.text = ""; }

        public override void Refresh()
        {
            var b = _building;
            if (_play == null || b == null) return;
            var s = _play.Session;
            // Пока карточка открыта, в общей игре постройку мог сломать мертвец или снести друг.
            if (!b.IsAlive || !s.Buildings.Contains(b)) { _note.text = "Постройки больше нет"; Lock(); return; }
            Title.text = b.Name;
            _icon.sprite = Ui.Sprite(Icons.Of(b.Def.Type));
            _level.text = b.Def.MaxLevel > 1 ? $"Уровень {b.Level} из {b.Def.MaxLevel}" : b.Def.Hint;
            if (Garden.Is(b)) _level.text += ", " + Garden.State(b);
            _health.Set(b.Health / b.MaxHealth);
            _healthText.text = $"Прочность {Mathf.CeilToInt(b.Health)} из {b.MaxHealth:0}";

            var next = b.NextTier;
            bool owner = s.Owner == null;
            string problem = next == null ? null : s.UpgradeProblem(b, s.Hero.Position, owner);
            _next.text = next == null ? (b.Def.MaxLevel > 1 ? "Лучше уже некуда: последний уровень." : "Эту постройку не улучшают.")
                : $"Дальше: {next.Name}. {next.Gain}.\nПрочность {b.MaxHealth:0} → {next.Health:0}";
            _price.text = next == null ? "" : "Нужно: " + Price(next.Cost, s.UpgradeResources(owner));
            // Чего не хватает, можно докупить за золото, если в поселении есть рынок.
            bool market = s.Buildings.Exists(x => x.IsAlive && x.Def.Type == BuildingType.Market);
            string supply = null;
            int buy = next != null && market && s.Owner == null ? s.Shortfall(b, out supply) : 0;
            bool unavailable = supply != null && supply.StartsWith("Нет у соседей:", System.StringComparison.Ordinal);
            UiKit.Show(_buy, buy > 0 || unavailable);
            _buy.interactable = buy > 0 && s.Purse >= buy;
            _buyText.text = unavailable ? supply : $"Докупить: {buy} золотых";
            var box = _price.rectTransform;
            box.sizeDelta = new Vector2(buy > 0 || unavailable ? Inner - 400f : Inner, box.sizeDelta.y);
            _upgrade.interactable = next != null && problem == null;
            _upgradeText.text = next == null ? "Максимальный уровень" : problem ?? $"Улучшить до уровня {b.Level + 1}";
            int twins = next == null ? 0 : s.Twins(b).Count;
            UiKit.Show(_all, twins > 1);
            _all.interactable = _upgrade.interactable;
            _allText.text = $"Улучшить все такие рядом: {twins} шт.";

            bool damaged = b.Health < b.MaxHealth - 0.5f;
            _repair.interactable = damaged;
            _repairText.text = damaged ? "Починить: " + b.RepairCost : "Починка не нужна";
            bool heart = b == s.Heart;
            _move.interactable = _demolish.interactable = !heart;
            var refund = GameSession.Refund(b);
            _demolishText.text = heart ? "Сердце не сносят" : _sure ? "Точно снести?" : refund.Parts.Length == 0 ? "Снести" : "Снести, вернётся " + refund;
            _demolishText.color = _sure ? UiKit.Red : UiKit.Ink;
            string use = Hearth.Is(b) ? Hearth.Verb(s.HearthNext(b)) : b.Def.Type == BuildingType.FishTrap ? (b.Storage.Count(ItemId.Food) > 0 ? "Забрать рыбу" : null) : Garden.Is(b) ? (Garden.Ripe(b) ? "Собрать урожай" : null) : b.Def.Type == BuildingType.CartYard ? "Собрать телегу" : b.Storage != null ? "Открыть" : b.Def.Type == BuildingType.Workbench ? "Работать" : b.Def.Type == BuildingType.Camp ? "Обучение и приказы" : null;
            UiKit.Show(_use, use != null);
            // Открыть сундук издалека нельзя: до вещей надо дойти.
            _use.interactable = use != null && (b.Def.Type == BuildingType.Camp || b.Footprint.Distance(s.Hero.Position) < 3f);
            if (use != null) _useText.text = _use.interactable ? use : use + ": подойди";
        }

        float _again;
        /// <summary>В общей игре мир идёт и под открытой карточкой: прочность, уровень и цены обновляются сами.</summary>
        public void Watch(float dt) { _again -= dt; if (_again > 0f) return; _again = 0.4f; Refresh(); }

        void Lock() { foreach (var x in Buttons) x.interactable = false; }

        /// <summary>«Дерево 12/10»: сколько есть и сколько нужно; чего не хватает — красным.</summary>
        static string Price(Cost cost, ResourcePool pool)
        {
            var line = new System.Text.StringBuilder();
            foreach (var p in cost.Parts)
            {
                int have = pool.Count(p.Item);
                if (line.Length > 0) line.Append("   ");
                line.Append(have >= p.Count ? "<color=#A8E08A>" : "<color=#FF8A70>").Append(Items.Name(p.Item)).Append(' ').Append(have).Append('/').Append(p.Count).Append("</color>");
            }
            return line.ToString();
        }

        void Upgrade(bool all)
        {
            var s = _play.Session;
            _sure = false;
            string problem;
            int done = all ? s.UpgradeTwins(_building, out problem) : s.Upgrade(_building, out problem) ? 1 : 0;
            if (done > 0) _play.Built(_building);
            _note.text = done == 0 ? problem : s.Owner != null ? "Запрос отправлен хозяину мира" : all ? $"Улучшено: {done}" + (problem != null ? ". " + problem : "") : "Готово";
            Refresh();
        }

        void Buy()
        {
            _sure = false;
            if (_play.Session.BuyMissing(_building, out string problem)) { _play.Coins(); _note.text = "Материалы привезли"; }
            else _note.text = problem;
            Refresh();
        }

        void Repair()
        {
            _sure = false;
            if (!_play.Session.Repair(_building, out string problem)) _note.text = problem;
            else
            {
                _play.Built(_building);
                _note.text = _building.Health < _building.MaxHealth - 0.5f ? "Стало крепче, можно чинить дальше" : "Как новая";
            }
            Refresh();
        }

        void Move()
        {
            _sure = false;
            var why = _play.Session.CheckMove(_building, _building.Position, _building.Yaw, _play.World.Map);
            if (why.Error == PlacementError.Locked) { _note.text = why.Message; Refresh(); return; }
            Moving?.Invoke(_building);
        }

        void Demolish()
        {
            if (!_sure) { _sure = true; _note.text = _building.Storage != null && !_building.Storage.IsEmpty ? "Вещи изнутри вернутся тебе" : ""; Refresh(); return; }
            _sure = false;
            if (_play.Session.Demolish(_building, out string problem)) { Closed?.Invoke(); return; }
            _note.text = problem;
            Refresh();
        }
    }
}
