using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Панель стройки: лента построек, поворот, подтверждение. Ресурсы тратятся только по галочке.</summary>
    public sealed class BuildPanel
    {
        sealed class Card { public BuildingDef Def; public Image Back, Icon; public Text Locked; public Text[] Counts; }

        const float CardWidth = 188f;
        readonly UiKit _ui;
        readonly Hud _hud;
        readonly RectTransform _frame, _info;
        readonly Text _title, _reason;
        readonly Button _upgrade;
        readonly Text _upgradeText;
        readonly List<Card> _cards = new List<Card>();
        readonly ActionButton _left, _right;
        readonly Image _confirm, _plan;
        Play _play;
        float _turn;

        public BuildPanel(UiKit ui, Hud hud, Controls controls)
        {
            _ui = ui;
            _hud = hud;
            var confirm = hud.Button("Confirm", "I_Check", Confirm, 0.56f);
            _confirm = confirm.GetComponent<Image>();
            hud.Button("Cancel", "I_Close", () => _play.Build.Close(), 0.5f);
            _left = hud.Button("RotateLeft", "I_RotateLeft", () => _play.Build.Rotate(-15f), 0.56f);
            _right = hud.Button("RotateRight", "I_RotateRight", () => _play.Build.Rotate(15f), 0.56f);
            hud.Button("Edit", "I_Settings", () => _play.Manage(), 0.54f);
            _plan = hud.Button("Plan", "I_Folk", Plan, 0.6f).GetComponent<Image>();

            var content = ui.Scroll(hud.Root, true, out _frame);
            int shown = 0;
            foreach (var def in BuildingDef.All)
            {
                // Мебель мастерят жители, в списке героя её нет.
                if (def.Furniture) continue;
                var b = ui.TextButton(content, "", () => { var why=def.Locked ?? _play?.Session.ResearchProblem(def.Type);if (why != null) hud.Say(why); else _play.Build.Select(def); });
                UiKit.Top(b, shown++ * CardWidth, 0f, CardWidth - 10f, 204f);
                var icon = UiKit.Top(ui.Picture(b.transform, Icons.Of(def.Type), def.Locked != null ? new Color(0.4f, 0.4f, 0.4f, 0.7f) : Color.white), 32f, 6f, 114f, 114f);
                icon.preserveAspect = true;
                var name = UiKit.Top(ui.Label(b.transform, def.Name == "Сердце поселения" ? "Сердце" : def.Name == "Сторожевая башня" ? "Башня" : def.Type == BuildingType.Camp ? "Лагерь" : def.Name, 28, TextAnchor.MiddleCenter, UiKit.Ink, true), 4f, 120f, 170f, 38f);
                // Длинное имя («Каменная стена») ужимается под карточку, а не вылезает на соседнюю.
                name.resizeTextForBestFit = true; name.resizeTextMinSize = 18; name.resizeTextMaxSize = 28; name.verticalOverflow = VerticalWrapMode.Truncate;
                // Цена картинками: материал и сколько его нужно.
                var parts = def.Cost.Parts;
                var counts = new Text[parts.Length];
                float slot = 170f / Mathf.Max(1, parts.Length), size = parts.Length > 3 ? 24f : 30f;
                for (int i = 0; i < parts.Length; i++)
                {
                    float wide = size + 30f, left = 4f + slot * i + Mathf.Max(0f, slot - wide) * 0.5f;
                    var part = UiKit.Top(ui.Picture(b.transform, Icons.Of(parts[i].Item), Color.white), left, 160f + (30f - size) * 0.5f, size, size);
                    part.preserveAspect = true;
                    counts[i] = UiKit.Top(ui.Label(b.transform, parts[i].Count.ToString(), parts.Length > 3 ? 20 : 25, TextAnchor.MiddleLeft, UiKit.Ink, true), left + size + 1f, 157f, 34f, 36f);
                    counts[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                }
                var shut = UiKit.Top(ui.Label(b.transform, "чертёж", 25, TextAnchor.MiddleCenter, UiKit.Amber, true, true), 4f, 66f, 170f, 38f);
                _cards.Add(new Card { Def = def, Back = b.GetComponent<Image>(), Icon = icon, Locked = shut, Counts = counts });
            }
            content.sizeDelta = new Vector2(shown * CardWidth, 0f);

            _info = UiKit.Rect(hud.Root, "Строка стройки");
            var back = ui.Picture(_info, "P_White", UiKit.Shade);
            UiKit.Stretch(back.rectTransform);
            _title = UiKit.Fit(ui.Label(_info, "", 34, TextAnchor.MiddleLeft, UiKit.Ink, true), 18);
            _reason = UiKit.Fit(ui.Label(_info, "", 31, TextAnchor.MiddleLeft, UiKit.Dim), 16);
            _upgrade = ui.TextButton(_info, "Улучшить", Upgrade, "I_Build");
            _upgradeText = UiKit.Fit(UiKit.TextOf(_upgrade), 18);
            UiKit.Show(_upgrade, false);
        }

        public void Bind(Play play) => _play = play;

        public void Layout(float width, float height)
        {
            UiKit.Put(_frame, HudLayout.Palette(width));
            var info = HudLayout.PaletteInfo(width);
            UiKit.Put(_info, info);
                        UiKit.Top(_title, 18f, 5f, Mathf.Max(100f, info.W - 236f), 48f);
            UiKit.Top(_reason, 18f, 54f, Mathf.Max(100f, info.W - 236f), 44f);
            UiKit.Top(_upgrade, Mathf.Max(120f, info.W - 210f), 8f, 198f, 88f);
        }

        /// <summary>Открывается на том, что нужно сейчас: без сердца — сердце, иначе частокол.</summary>
        public void Open()
        {
            if (_play == null || !_play.Session.Hero.Alive) return;
            _play.Build.Open(BuildingDef.Get(_play.Session.Heart == null ? BuildingType.Heart : BuildingType.Palisade));
        }

        void Confirm()
        {
            var def = _play.Build.Def;
            var moving = _play.Build.Moving;
            if (!_play.Build.Confirm(out string problem)) { _hud.Say(problem); return; }
            if (moving != null) { if (_play.Session.Owner != null) _hud.Say("Запрос отправлен хозяину"); return; }
            if (def.Type == BuildingType.Heart) { _play.Build.Close(); }
        }

        void Plan()
        {
            string name = _play.Build.Def.Name;
            if (_play.Build.Plan(out string problem)) _hud.Say($"Поручено строителю: {name.ToLowerInvariant()}");
            else _hud.Say(problem);
        }

        void Upgrade()
        {
            var b = _play.Build.Pointed;
            if (b == null) return;
            bool guest = _play.Session.Owner != null;
            if (!_play.Session.Upgrade(b, out string problem)) _hud.Say(problem);
            else
            {
                _play.Built(b);
                if (guest) _hud.Say("Запрос отправлен хозяину");
            }
        }

        public void Tick(bool on)
        {
            var build = _play.Build;
            // Пока переставляют готовое, лента новых построек только мешает.
            UiKit.Show(_frame, on && build.Moving == null);
            UiKit.Show(_info, on);
            if (!on) return;
            // Короткое нажатие — 15°, удержание — плавный поворот.
            float hold = (_right.Held ? 1f : 0f) - (_left.Held ? 1f : 0f);
            _turn = hold != 0f ? _turn + Time.deltaTime : 0f;
            if (_turn > 0.32f) build.Rotate(hold * 85f * Time.deltaTime);
            if (Time.frameCount % 6 != 0) return;
            if (build.Moving != null)
            {
                UiKit.Show(_upgrade, false);
                UiKit.Set(_title, "Переставить: " + build.Moving.Name);
                UiKit.Set(_reason, build.Result.Ok ? "Здесь можно" : build.Result.Message);
                _reason.color = build.Result.Ok ? UiKit.Green : UiKit.Red;
                _confirm.color = build.Result.Ok ? new Color(0.72f, 1f, 0.62f) : new Color(1f, 0.62f, 0.55f, 0.75f);
                return;
            }

            var pool = _play.Session.Resources();
            foreach (var c in _cards)
            {
                bool locked = c.Def.Locked != null || _play.Session.ResearchProblem(c.Def.Type)!=null;
                c.Icon.color=locked?new Color(.4f,.4f,.4f,.7f):Color.white;
                c.Back.color = c.Def == build.Def ? new Color(1f, 0.82f, 0.52f) : Color.white;
                UiKit.Show(c.Locked, locked);
                for (int i = 0; i < c.Counts.Length; i++) c.Counts[i].color = pool.Count(c.Def.Cost.Parts[i].Item) >= c.Def.Cost.Parts[i].Count ? UiKit.Green : UiKit.Red;
            }
            UiKit.Set(_title, build.Def.Name);
            var pointed = build.Pointed;
            UiKit.Set(_reason, build.Result.Ok ? build.Def.Hint : build.Result.Error == PlacementError.NoResources ? "Не хватает: " + pool.Missing(build.Def.Cost) + (build.CanPlan ? ". Можно поручить строителю" : "")
                : pointed != null ? $"{pointed.Def.Name}: {pointed.Health:0} из {pointed.MaxHealth:0}" : build.Result.Message);
            bool upgradable = pointed != null && pointed.NextTier != null;
            UiKit.Show(_upgrade, upgradable);
            if (pointed != null)
            {
                UiKit.Set(_title, $"{pointed.Name} · ур. {pointed.Level}/{pointed.Def.MaxLevel} · {pointed.Health:0}/{pointed.MaxHealth:0}");
                if (upgradable)
                {
                    var next = pointed.NextTier;
                    string problem = _play.Session.UpgradeProblem(pointed, _play.Session.Hero.Position, _play.Session.Owner == null);
                    UiKit.Set(_reason, problem ?? $"След.: {next.Name} — {next.Cost}");
                    _upgradeText.text = $"Улучшить {pointed.Level + 1}";
                    _reason.color = problem == null ? UiKit.Green : UiKit.Amber;
                }
                else UiKit.Set(_reason, pointed.Def.MaxLevel > 1 ? "Максимальный уровень" : pointed.Def.Hint);
            }
            else _reason.color = build.Result.Ok ? UiKit.Green : build.CanPlan ? UiKit.Amber : UiKit.Red;
            _plan.color = build.CanPlan ? new Color(1f, 0.86f, 0.55f) : new Color(1f, 0.62f, 0.55f, 0.75f);
            _confirm.color = build.Result.Ok ? new Color(0.72f, 1f, 0.62f) : new Color(1f, 0.62f, 0.55f, 0.75f);
        }
    }
}
