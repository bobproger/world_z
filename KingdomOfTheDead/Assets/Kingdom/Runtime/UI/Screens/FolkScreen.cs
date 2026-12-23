using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Жители: кто чем занят и какую работу кому дать. Работа меняется одним касанием значка.</summary>
    public sealed class FolkScreen : Modal
    {
        const float Width = 1320f, Inner = Width - 100f, RowHeight = 128f, Cell = 88f;
        static readonly Job[] Choice = { Job.None, Job.Woodcutter, Job.Builder, Job.Farmer, Job.WaterCarrier, Job.Miner };
        static readonly string[] Icons = { "I_Wait", "Item_Axe", "I_Build", "Build_Farm", "I_Water", "Item_Pickaxe" };

        sealed class Row
        {
            public Villager Who;
            public Image Back;
            public Text Name, Status;
            public Button Camp;
            public readonly Image[] Cells = new Image[Choice.Length];
        }

        readonly RectTransform _content;
        readonly Text _places, _empty, _note;
        readonly List<Row> _rows = new List<Row>();
        /// <summary>Бойцами распоряжаются в их лагере.</summary>
        public System.Action<Building> CampWanted;
        Play _play;
        Villager _chosen;

        public FolkScreen(UiKit ui) : base(ui, "Жители", Width, 900f)
        {
            _places = UiKit.Top(ui.Label(Panel, "", 32, TextAnchor.MiddleRight, UiKit.Dim), 420f, 28f, Width - 420f - 150f, 60f);
            _content = ui.Scroll(Panel, false, out var frame);
            UiKit.Top(frame, 50f, 112f, Inner, 676f);
            _empty = UiKit.Top(ui.Label(Panel, "", 36, TextAnchor.MiddleCenter, UiKit.Ink), 150f, 250f, Width - 300f, 330f);
            _note = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 31, TextAnchor.MiddleCenter, UiKit.Amber), 50f, 806f, Inner, 60f), 22);
        }

        /// <summary>chosen — с кем заговорил герой: его строка выделена и видна сразу.</summary>
        public void Open(Play play, Villager chosen)
        {
            _play = play;
            _chosen = chosen;
            _note.text = chosen != null ? $"{chosen.Name}: {Jobs.Hint(chosen.Job).ToLowerInvariant()}" : "";
        }

        public override void Refresh()
        {
            if (_play == null) return;
            var folk = _play.Session.Folk;
            int n = 0;
            foreach (var v in folk.People)
            {
                if (v.Stage == VillagerStage.Hidden) continue;
                if (n == _rows.Count) _rows.Add(Make(n));
                Fill(_rows[n++], v);
            }
            for (int i = 0; i < _rows.Count; i++) UiKit.Show(_rows[i].Back, i < n);
            _content.sizeDelta = new Vector2(0f, n * RowHeight);
            _places.text = $"Живут {folk.Count}, мест {folk.Beds}";
            UiKit.Show(_empty, n == 0);
            if (n == 0) _empty.text = "Пока никого.\n\nВыжившие прячутся в домах Старого Брода: зайди днём в дом и позови. Двоих приютит само сердце, ещё по трое живут в каждой хижине.";
            if (_chosen == null) return;
            int row = _rows.FindIndex(r => r.Who == _chosen);
            _chosen = null;
            if (row >= 0) _content.anchoredPosition = new Vector2(0f, Mathf.Clamp((row - 2) * RowHeight, 0f, Mathf.Max(0f, n * RowHeight - 676f)));
        }

        Row Make(int index)
        {
            var row = new Row { Back = Ui.Picture(_content, "P_Slot", Color.white) };
            UiKit.Top(row.Back, 0f, index * RowHeight, Inner, RowHeight - 10f);
            float names = Inner - Choice.Length * (Cell + 6f) - 30f;
            row.Name = UiKit.Top(Ui.Label(row.Back.transform, "", 36, TextAnchor.MiddleLeft, UiKit.Ink, true), 20f, 8f, names, 48f);
            row.Status = UiKit.Fit(UiKit.Top(Ui.Label(row.Back.transform, "", 28, TextAnchor.MiddleLeft, UiKit.Dim), 20f, 58f, names, 46f), 20);
            for (int i = 0; i < Choice.Length; i++)
            {
                int k = i;
                var b = Ui.TextButton(row.Back.transform, "", () => Give(row, Choice[k]));
                UiKit.Top(b, Inner - (Choice.Length - i) * (Cell + 6f) - 4f, 7f, Cell, Cell);
                var icon = UiKit.Center(Ui.Picture(b.transform, Icons[i], Icons[i].StartsWith("I_", System.StringComparison.Ordinal) ? UiKit.Ink : Color.white), 0f, 0f, 72f, 72f);
                icon.preserveAspect = true;
                row.Cells[i] = b.GetComponent<Image>();
            }
            row.Camp = UiKit.Top(Ui.TextButton(row.Back.transform, "Открыть лагерь", () => { if (row.Who.Camp != null) CampWanted?.Invoke(row.Who.Camp); }, "I_Block", 30), Inner - 430f, 12f, 410f, 92f);
            return row;
        }

        void Fill(Row row, Villager v)
        {
            row.Who = v;
            row.Name.text = $"{v.Name}  <size=28>{(v.Wounded ? v.Def.Woman ? "ранена" : "ранен" : v.Training ? "учится: " + Jobs.Name(v.Trade).ToLowerInvariant() : Jobs.Name(v.Job).ToLowerInvariant())}</size>";
            row.Status.text = v.Status;
            row.Status.color = v.Wounded ? UiKit.Red : v.Hungry ? UiKit.Amber : UiKit.Dim;
            // По этим именам автопрогон находит кнопку, как палец — значок.
            for (int i = 0; i < Choice.Length; i++) row.Cells[i].name = v.Name + " " + Choice[i];
            // Бойца и ученика к мирной работе не приставить: ими распоряжаются в лагере.
            bool army = v.Soldier || v.Training;
            for (int i = 0; i < Choice.Length; i++) UiKit.Show(row.Cells[i], !army);
            UiKit.Show(row.Camp, army && v.Camp != null);
            for (int i = 0; i < Choice.Length; i++) row.Cells[i].color = Choice[i] == v.Job ? new Color(1f, 0.82f, 0.52f) : new Color(0.62f, 0.62f, 0.62f, 0.85f);
        }

        void Give(Row row, Job job)
        {
            var v = row.Who;
            var old = v.Job;
            _play.Session.Folk.Assign(v, job);
            if (old != v.Job && v.Job == job) _play.OrderSpoken(v, job);
            _note.text = $"{v.Name}, {Jobs.Name(job).ToLowerInvariant()}: {Jobs.Hint(job).ToLowerInvariant()}";
            Refresh();
        }
    }
}
