using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Панель стройки: лента построек, поворот, подтверждение. Ресурсы тратятся только по галочке.</summary>
    public sealed class BuildPanel
    {
        sealed class Card { public BuildingDef Def; public Image Back, Icon; public Text Cost; }

        const float CardWidth = 172f;
        readonly UiKit _ui;
        readonly Hud _hud;
        readonly RectTransform _frame, _info;
        readonly Text _title, _reason;
        readonly List<Card> _cards = new List<Card>();
        readonly ActionButton _left, _right;
        readonly Image _confirm;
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
            hud.Button("Demolish", "I_Trash", Demolish, 0.52f);

            var content = ui.Scroll(hud.Root, true, out _frame);
            for (int i = 0; i < BuildingDef.All.Length; i++)
            {
                var def = BuildingDef.All[i];
                var b = ui.TextButton(content, "", () => { if (def.Locked != null) hud.Say(def.Locked); else _play.Build.Select(def); });
                UiKit.Top(b, i * CardWidth, 0f, CardWidth - 10f, 186f);
                var icon = UiKit.Top(ui.Picture(b.transform, Icons.Of(def.Type), def.Locked != null ? new Color(0.4f, 0.4f, 0.4f, 0.7f) : Color.white), 26f, 8f, 110f, 110f);
                icon.preserveAspect = true;
                var name = UiKit.Top(ui.Label(b.transform, def.Name == "Сердце поселения" ? "Сердце" : def.Name == "Сторожевая башня" ? "Башня" : def.Name, 24, TextAnchor.MiddleCenter, UiKit.Ink, true), 4f, 118f, 154f, 30f);
                name.horizontalOverflow = HorizontalWrapMode.Overflow;
                var cost = UiKit.Top(ui.Label(b.transform, "", 22, TextAnchor.MiddleCenter, UiKit.Dim), 4f, 148f, 154f, 30f);
                cost.horizontalOverflow = HorizontalWrapMode.Overflow;
                _cards.Add(new Card { Def = def, Back = b.GetComponent<Image>(), Icon = icon, Cost = cost });
            }
            content.sizeDelta = new Vector2(BuildingDef.All.Length * CardWidth, 0f);

            _info = UiKit.Rect(hud.Root, "Строка стройки");
            var back = ui.Picture(_info, "P_White", UiKit.Shade);
            UiKit.Stretch(back.rectTransform);
            _title = UiKit.Top(ui.Label(_info, "", 32, TextAnchor.MiddleLeft, UiKit.Ink, true), 18f, 8f, 700f, 40f);
            _title.horizontalOverflow = HorizontalWrapMode.Overflow;
            _reason = UiKit.Top(ui.Label(_info, "", 28, TextAnchor.MiddleLeft, UiKit.Dim), 18f, 48f, 700f, 40f);
            _reason.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        public void Bind(Play play) => _play = play;

        public void Layout(float width, float height)
        {
            UiKit.Put(_frame, HudLayout.Palette(width));
            UiKit.Put(_info, HudLayout.PaletteInfo(width));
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
            if (!_play.Build.Confirm(out string problem)) { _hud.Say(problem); return; }
            if (def.Type == BuildingType.Heart) { _play.Build.Close(); _hud.Say("Сердце бьётся. Береги его ночью"); }
        }

        void Demolish()
        {
            var b = _play.Build.Pointed;
            if (b == null) return;
            if (!_play.Session.Demolish(b, out string problem)) _hud.Say(problem);
            else _hud.Say(b.Def.Name + ": разобрано");
        }

        public void Tick(bool on)
        {
            UiKit.Show(_frame, on);
            UiKit.Show(_info, on);
            if (!on) return;
            var build = _play.Build;
            // Короткое нажатие — 15°, удержание — плавный поворот.
            float hold = (_right.Held ? 1f : 0f) - (_left.Held ? 1f : 0f);
            _turn = hold != 0f ? _turn + Time.deltaTime : 0f;
            if (_turn > 0.32f) build.Rotate(hold * 85f * Time.deltaTime);
            if (Time.frameCount % 6 != 0) return;

            var pool = _play.Session.Resources();
            foreach (var c in _cards)
            {
                bool affordable = pool.Has(c.Def.Cost);
                c.Back.color = c.Def == build.Def ? new Color(1f, 0.82f, 0.52f) : Color.white;
                UiKit.Set(c.Cost, c.Def.Locked != null ? "позже" : Short(c.Def.Cost));
                c.Cost.color = c.Def.Locked != null ? UiKit.Dim : affordable ? UiKit.Green : UiKit.Red;
            }
            UiKit.Set(_title, $"{build.Def.Name}: {build.Def.Cost}");
            var pointed = build.Pointed;
            UiKit.Set(_reason, build.Result.Ok ? build.Def.Hint : build.Result.Error == PlacementError.NoResources ? "Не хватает: " + pool.Missing(build.Def.Cost)
                : pointed != null ? $"{pointed.Def.Name}: {pointed.Health:0} из {pointed.Def.MaxHealth:0}" : build.Result.Message);
            _reason.color = build.Result.Ok ? UiKit.Green : UiKit.Red;
            _confirm.color = build.Result.Ok ? new Color(0.72f, 1f, 0.62f) : new Color(1f, 0.62f, 0.55f, 0.75f);
        }

        /// <summary>Цена на карточке: первые буквы материалов, полная цена — в строке выше.</summary>
        static string Short(Cost cost)
        {
            var parts = new List<string>();
            foreach (var p in cost.Parts) parts.Add($"{Items.Name(p.Item).Substring(0, 1).ToLowerInvariant()} {p.Count}");
            return string.Join("  ", parts);
        }
    }
}
