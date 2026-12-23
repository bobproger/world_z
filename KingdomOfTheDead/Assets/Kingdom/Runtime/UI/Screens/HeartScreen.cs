using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Сердце поселения: прочность, ремонт и что ждёт этой ночью.</summary>
    public sealed class HeartScreen : Modal
    {
        readonly ProgressBar _health;
        readonly Text _healthText, _night, _note, _repairText, _folkText;
        readonly Button _repair, _upgrade;
        readonly Text _upgradeText;
        Play _play;

        public HeartScreen(UiKit ui, System.Action folk) : base(ui, "Сердце поселения", 960f, 850f)
        {
            _health = ui.Bar(Panel, new Color32(236, 128, 56, 255));
            UiKit.Top(_health.Back, 50f, 124f, 860f, 56f);
            _healthText = ui.Label(_health.Back.transform, "", 34, TextAnchor.MiddleCenter, UiKit.Ink, true, true);
            UiKit.Stretch(_healthText.rectTransform);
            _night = UiKit.Top(ui.Label(Panel, "", 34, TextAnchor.UpperLeft, UiKit.Ink), 50f, 206f, 860f, 210f);
            _repair = UiKit.Top(ui.TextButton(Panel, "", Repair, "I_Repair"), 50f, 432f, 860f, 92f);
            _upgrade = UiKit.Top(ui.TextButton(Panel, "", Upgrade, "I_Build"), 50f, 534f, 860f, 92f);
            _upgradeText = UiKit.TextOf(_upgrade);
            _repairText = UiKit.TextOf(_repair);
            _folkText = UiKit.TextOf(UiKit.Top(ui.TextButton(Panel, "", folk, "I_Folk"), 50f, 636f, 860f, 92f));
            _note = UiKit.Top(ui.Label(Panel, "", 30, TextAnchor.MiddleCenter, UiKit.Amber), 50f, 744f, 860f, 56f);
        }

        public void Open(Play play) { _play = play; _note.text = ""; }

        public override void Refresh()
        {
            var s = _play?.Session;
            if (s?.Heart == null) return;
            var h = s.Heart;
            Title.text = $"{h.Name} · ур. {h.Level}/{h.Def.MaxLevel}";
            _health.Set(h.Health / h.MaxHealth);
            _healthText.text = $"{Mathf.CeilToInt(h.Health)} из {h.MaxHealth:0}";
            int walls = 0, towers = 0;
            foreach (var b in s.Buildings) { if (b.Def.IsWall) walls++; if (b.Def.Type == BuildingType.Tower) towers++; }
            string ahead = s.Cycle.Phase == DayPhase.Day ? $"Этой ночью придут: {WaveTable.Compose(s.Cycle.Day, s.Seed).Count}" + (Skies.Count(s.Cycle.Day, h.Level) is int fly && fly > 0 ? $", драконов: {fly}" : "") : $"Врагов осталось: {s.Wave.Remaining}";
            _night.text = $"{ahead}\nСтен и ворот: {walls}, башен: {towers}\nПока оно бьётся, павший герой возвращается.\nЕсли его разрушат — поражение.";
            bool damaged = h.Health < h.MaxHealth - 0.5f;
            _repair.interactable = damaged;
            _repairText.text = damaged ? "Починить: " + h.RepairCost : "Сердце цело";
            _upgrade.interactable = h.NextTier != null;
            _upgradeText.text = h.NextTier == null ? "Максимальный уровень" : $"{h.NextTier.Name}: {h.NextTier.Cost}";
            int idle = s.Folk.Workers(Job.None);
            _folkText.text = $"Жители: {s.Folk.Count} из {s.Folk.Beds}{(idle > 0 ? $", помощников {idle}" : "")}";
        }

        void Upgrade()
        {
            var s = _play.Session;
            bool guest = s.Owner != null;
            _note.text = s.Upgrade(s.Heart, out string problem) ? (guest ? "Запрос отправлен хозяину" : "Сердце улучшено") : problem;
            Refresh();
        }

        void Repair()
        {
            // Чинится четвертями: цена каждой — на кнопке.
            var heart = _play.Session.Heart;
            _note.text = !_play.Session.Repair(heart, out string problem) ? problem : heart.Health < heart.MaxHealth - 0.5f ? "Стало крепче, можно чинить дальше" : "Прочность восстановлена";
            Refresh();
        }
    }
}
