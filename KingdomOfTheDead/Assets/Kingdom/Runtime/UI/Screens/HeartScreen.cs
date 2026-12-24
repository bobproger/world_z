using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Сердце поселения: прочность, ремонт и что ждёт этой ночью.</summary>
    public sealed class HeartScreen : Modal
    {
        readonly ProgressBar _health;
        readonly Text _healthText, _night, _note, _repairText, _folkText, _callHint;
        readonly Button _repair, _upgrade, _call;
        readonly Text _upgradeText;
        Play _play;

        public HeartScreen(UiKit ui, System.Action folk) : base(ui, "Сердце поселения", 960f, 900f)
        {
            _health = ui.Bar(Panel, new Color32(236, 128, 56, 255));
            UiKit.Top(_health.Back, 50f, 124f, 860f, 56f);
            _healthText = ui.Label(_health.Back.transform, "", 34, TextAnchor.MiddleCenter, UiKit.Ink, true, true);
            UiKit.Stretch(_healthText.rectTransform);
            _night = UiKit.Top(ui.Label(Panel, "", 34, TextAnchor.UpperLeft, UiKit.Ink), 50f, 206f, 860f, 60f);
            _repair = UiKit.Top(ui.TextButton(Panel, "", Repair, "I_Repair"), 50f, 286f, 860f, 92f);
            _upgrade = UiKit.Top(ui.TextButton(Panel, "", Upgrade, "I_Build"), 50f, 396f, 860f, 92f);
            _upgradeText = UiKit.TextOf(_upgrade);
            _repairText = UiKit.TextOf(_repair);
            _folkText = UiKit.TextOf(UiKit.Top(ui.TextButton(Panel, "", folk, "I_Folk"), 50f, 506f, 860f, 92f));
            _callHint = UiKit.Fit(UiKit.Top(ui.Label(Panel, "", 28, TextAnchor.MiddleCenter, UiKit.Dim), 50f, 606f, 860f, 74f), 22);
            _call = UiKit.Top(ui.TextButton(Panel, "Начать ночь сейчас", Call, "I_Moon"), 50f, 690f, 860f, 92f);
            _note = UiKit.Top(ui.Label(Panel, "", 30, TextAnchor.MiddleCenter, UiKit.Amber), 50f, 814f, 860f, 56f);
        }

        float _again;
        public void Open(Play play) { _play = play; _note.text = ""; _again = 0f; }
        public void Watch(float dt) { _again -= dt; if (_again > 0f) return; _again = 0.4f; Refresh(); }

        public override void Refresh()
        {
            var s = _play?.Session;
            if (s?.Heart == null)
            {
                _call.interactable = _repair.interactable = _upgrade.interactable = false;
                UiKit.Set(_callHint, "Сначала поставь сердце.");
                _callHint.color = UiKit.Dim;
                return;
            }
            var h = s.Heart;
            Title.text = $"{h.Name} · ур. {h.Level}/{h.Def.MaxLevel}";
            _health.Set(h.Health / h.MaxHealth);
            _healthText.text = $"{Mathf.CeilToInt(h.Health)} из {h.MaxHealth:0}";
            string ahead = s.Cycle.Phase == DayPhase.Night ? s.Wave.Active ? $"{s.Wave.Raid.Title}: осталось {s.Wave.Remaining}" : "Тихая ночь" : s.Raids.Warned ? $"Ночью нападут: {s.Raids.Next.Title.ToLowerInvariant()}" : "Нападения не слышно";
            _night.text = $"{ahead} · Отбито {s.Raids.Repelled}{(s.Raids.Repelled < WaveTable.Goal ? " из " + WaveTable.Goal : "")}";
            _call.interactable = s.CanCallNight;
            UiKit.Set(_callHint, s.CallNightNotice(out bool shortage));
            _callHint.color = shortage ? UiKit.Amber : UiKit.Dim;
            bool damaged = h.Health < h.MaxHealth - 0.5f;
            _repair.interactable = damaged;
            _repairText.text = damaged ? "Починить: " + h.RepairCost : "Сердце цело";
            _upgrade.interactable = h.NextTier != null;
            _upgradeText.text = h.NextTier == null ? "Максимальный уровень" : $"{h.NextTier.Name}: {h.NextTier.Cost}";
            int idle = s.Folk.Workers(Job.None);
            _folkText.text = $"Жители: {s.Folk.Count} из {s.Folk.Beds}{(idle > 0 ? $", помощников {idle}" : "")}";
        }

        void Call()
        {
            if (!_play.Session.CallNight()) return;
            Closed?.Invoke();
        }

        void Upgrade()
        {
            var s = _play.Session;
            bool guest = s.Owner != null;
            _note.text = s.Upgrade(s.Heart, out string problem) ? (guest ? "Запрос отправлен хозяину" : "") : problem;
            Refresh();
        }

        void Repair()
        {
            // Чинится четвертями: цена каждой — на кнопке.
            var heart = _play.Session.Heart;
            _note.text = _play.Session.Repair(heart, out string problem) ? "" : problem;
            Refresh();
        }
    }
}
