using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>
    /// Военный лагерь: сколько мест занято, кто учится и кто уже служит, кого отдать в лучники или мечники и что делать мечникам.
    /// Обучают только здесь: в списке жителей такой работы нет.
    /// </summary>
    public sealed class CampScreen : Modal
    {
        const float Width = 1400f, Inner = Width - 100f, RowHeight = 118f, ListTop = 352f, ListHeight = 446f;
        static readonly CampOrder[] Orders = { CampOrder.Guard, CampOrder.Stay, CampOrder.Follow };
        static readonly string[] OrderNames = { "Охранять поселение", "Ждать в лагере", "Идти за мной" };
        static readonly Color Chosen = new Color(1f, 0.82f, 0.52f), Quiet = new Color(0.62f, 0.62f, 0.62f, 0.85f);

        sealed class Row
        {
            public Villager Who;
            public Image Back;
            public Text Name, Status, Percent;
            public ProgressBar Bar;
            public Button Archer, Sword, Cancel;
        }

        readonly RectTransform _content;
        readonly Text _places, _price, _note, _empty, _upgradeText;
        readonly Button _upgrade;
        readonly Image[] _orders = new Image[Orders.Length];
        readonly List<Row> _rows = new List<Row>();
        /// <summary>Открыть карточку постройки: там улучшение, ремонт и перенос.</summary>
        public System.Action<Building> Managing;
        Play _play;
        Building _camp;
        float _again;

        public CampScreen(UiKit ui) : base(ui, "Военный лагерь", Width, 900f)
        {
            _places = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 34, TextAnchor.MiddleLeft, UiKit.Ink, true), 50f, 108f, 760f, 56f), 22);
            _upgrade = UiKit.Top(ui.TextButton(Panel, "", () => Managing?.Invoke(_camp), "I_Plus", 30), Width - 50f - 480f, 104f, 480f, 72f);
            _upgradeText = UiKit.TextOf(_upgrade);
            float part = (Inner - 40f) / Orders.Length;
            for (int i = 0; i < Orders.Length; i++)
            {
                var order = Orders[i];
                var b = UiKit.Top(ui.TextButton(Panel, "Мечники: " + OrderNames[i].ToLowerInvariant(), () => Command(order), null, 30), 50f + i * (part + 20f), 190f, part, 84f);
                _orders[i] = b.GetComponent<Image>();
            }
            _price = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 30, TextAnchor.MiddleLeft, UiKit.Dim), 50f, 286f, Inner, 54f), 20);
            _price.supportRichText = true;
            _content = ui.Scroll(Panel, false, out var frame);
            UiKit.Top(frame, 50f, ListTop, Inner, ListHeight);
            _empty = UiKit.Top(ui.Label(Panel, "Учить пока некого: в поселении нет жителей.\nПозови выживших или построй хижину и запаси еду — люди придут сами.", 34, TextAnchor.MiddleCenter, UiKit.Ink), 100f, ListTop + 90f, Width - 200f, 220f);
            _note = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 31, TextAnchor.MiddleCenter, UiKit.Amber), 50f, 812f, Inner, 58f), 22);
        }

        public Building Camp => _camp;
        public void Open(Play play, Building camp) { _play = play; _camp = camp; _note.text = ""; _content.anchoredPosition = Vector2.zero; }

        /// <summary>Обучение в общей игре идёт и под открытым экраном.</summary>
        public void Watch(float dt) { _again -= dt; if (_again > 0f) return; _again = 0.4f; Refresh(); }

        /// <summary>Сперва ученики, потом бойцы этого лагеря, потом мирные жители, которых ещё можно отдать.</summary>
        static int Order(Villager v, Building camp) => v.Training && v.Camp == camp ? 0 : v.Soldier && v.Camp == camp ? 1 : !v.Soldier && !v.Training && v.Settled ? 2 : 3;

        public override void Refresh()
        {
            if (_play == null || _camp == null) return;
            var s = _play.Session;
            if (!_camp.IsAlive || !s.Buildings.Contains(_camp)) { _note.text = "Лагеря больше нет"; for (int i = 0; i < _rows.Count; i++) UiKit.Show(_rows[i].Back, false); return; }
            var folk = s.Folk;
            int room = CampRules.Capacity(_camp.Level), taken = folk.Enlisted(_camp), archers = 0, swords = 0, pupils = 0;
            foreach (var v in folk.People)
            {
                if (v.Camp != _camp) continue;
                if (v.Training) pupils++; else if (v.Job == Job.Archer) archers++; else if (v.Job == Job.Swordsman) swords++;
            }
            Title.text = $"Военный лагерь · ур. {_camp.Level}/{_camp.Def.MaxLevel}";
            _places.text = $"Места: {taken} из {room}, свободно {Mathf.Max(0, room - taken)}   Лучников {archers}, мечников {swords}, учатся {pupils}";
            _upgradeText.text = _camp.NextTier == null ? "Ремонт и перенос" : $"Улучшить: мест {CampRules.Capacity(_camp.Level + 1)}";
            for (int i = 0; i < Orders.Length; i++) _orders[i].color = _camp.Order == Orders[i] ? Chosen : Quiet;
            var pool = s.UpgradeResources(s.Owner == null);
            _price.text = $"Лучник: {Price(CampRules.Price(Job.Archer), pool)}      Мечник: {Price(CampRules.Price(Job.Swordsman), pool)}      Учатся сразу: {CampRules.Posts(_camp.Level)}";

            int n = 0;
            for (int group = 0; group < 3; group++)
                foreach (var v in folk.People)
                {
                    if (v.Stage == VillagerStage.Hidden || Order(v, _camp) != group) continue;
                    if (n == _rows.Count) _rows.Add(Make(n));
                    Fill(_rows[n++], v, group, folk, taken >= room);
                }
            for (int i = 0; i < _rows.Count; i++) UiKit.Show(_rows[i].Back, i < n);
            _content.sizeDelta = new Vector2(0f, n * RowHeight);
            UiKit.Show(_empty, n == 0);
        }

        Row Make(int index)
        {
            var row = new Row { Back = Ui.Picture(_content, "P_Slot", Color.white) };
            UiKit.Top(row.Back, 0f, index * RowHeight, Inner, RowHeight - 10f);
            var t = row.Back.transform;
            row.Name = UiKit.Top(Ui.Label(t, "", 34, TextAnchor.MiddleLeft, UiKit.Ink, true), 20f, 6f, 620f, 46f);
            row.Name.supportRichText = true;
            row.Status = UiKit.Fit(UiKit.Top(Ui.Label(t, "", 27, TextAnchor.MiddleLeft, UiKit.Dim), 20f, 54f, 620f, 44f), 20);
            row.Bar = Ui.Bar(t, UiKit.Amber);
            UiKit.Top(row.Bar.Back, 660f, 34f, 380f, 42f);
            row.Percent = Ui.Label(row.Bar.Back.transform, "", 27, TextAnchor.MiddleCenter, UiKit.Ink, true, true);
            UiKit.Stretch(row.Percent.rectTransform);
            row.Archer = UiKit.Top(Ui.TextButton(t, "В лучники", () => Train(row, Job.Archer), null, 30), 660f, 14f, 300f, 80f);
            row.Sword = UiKit.Top(Ui.TextButton(t, "В мечники", () => Train(row, Job.Swordsman), null, 30), 976f, 14f, 300f, 80f);
            row.Cancel = UiKit.Top(Ui.TextButton(t, "Отменить", () => Cancel(row), null, 30), 1056f, 14f, 220f, 80f);
            return row;
        }

        void Fill(Row row, Villager v, int group, Settlement folk, bool full)
        {
            row.Who = v;
            string what = group == 0 ? "учится: " + Jobs.Name(v.Trade).ToLowerInvariant() : v.Wounded ? v.Def.Woman ? "ранена" : "ранен" : Jobs.Name(v.Job).ToLowerInvariant();
            row.Name.text = $"{v.Name}  <size=27>{what}</size>";
            row.Status.text = v.Status;
            row.Status.color = v.Wounded ? UiKit.Red : v.Hungry ? UiKit.Amber : UiKit.Dim;
            // По этим именам автопрогон находит кнопку, как палец — надпись.
            row.Archer.name = v.Name + " " + Job.Archer;
            row.Sword.name = v.Name + " " + Job.Swordsman;
            row.Cancel.name = v.Name + " Отменить";
            UiKit.Show(row.Archer, group == 2);
            UiKit.Show(row.Sword, group == 2);
            UiKit.Show(row.Cancel, group == 0);
            UiKit.Show(row.Bar.Back, group < 2);
            if (group == 2) { row.Archer.interactable = row.Sword.interactable = !full && !v.Wounded; return; }
            row.Bar.Fill.color = group == 0 ? UiKit.Amber : UiKit.Green;
            row.Bar.Set(group == 0 ? v.Drill : v.Health / v.MaxHealth);
            row.Percent.text = group == 0 ? $"Обучение {v.Drill * 100f:0}%" : $"Здоровье {Mathf.CeilToInt(v.Health)} из {v.MaxHealth:0}";
        }

        static string Price(Cost cost, ResourcePool pool)
        {
            var line = new System.Text.StringBuilder();
            foreach (var p in cost.Parts)
            {
                int have = pool.Count(p.Item);
                if (line.Length > 0) line.Append(", ");
                line.Append(have >= p.Count ? "<color=#A8E08A>" : "<color=#FF8A70>").Append(Items.Name(p.Item).ToLowerInvariant()).Append(' ').Append(p.Count).Append(" (есть ").Append(have).Append(")</color>");
            }
            return line.ToString();
        }

        void Train(Row row, Job trade)
        {
            var v = row.Who;
            _note.text = _play.Session.Folk.Train(_camp, v, trade, out string problem) ? Guest ? "Запрос отправлен хозяину мира" : $"{v.Name}: обучение началось. Пока оно идёт, его можно отменить" : problem;
            Refresh();
        }

        void Cancel(Row row)
        {
            var v = row.Who;
            _note.text = _play.Session.Folk.CancelTraining(v, out string problem) ? Guest ? "Запрос отправлен хозяину мира" : $"{v.Name} снова мирный житель, материалы вернулись" : problem;
            Refresh();
        }

        void Command(CampOrder order)
        {
            _play.Session.Folk.Command(_camp, order);
            _note.text = order == CampOrder.Guard ? "Мечники бьют мертвецов у стен поселения" : order == CampOrder.Stay ? "Мечники стоят в строю и не отходят от лагеря" : "Мечники идут за тобой. Лучники остаются на башнях";
            Refresh();
        }

        bool Guest => _play.Session.Owner != null;
    }
}
