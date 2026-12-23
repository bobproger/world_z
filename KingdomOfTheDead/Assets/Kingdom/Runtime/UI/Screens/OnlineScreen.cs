using System;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>«Играть онлайн»: слева создать комнату и отправить ID, справа войти к другу по его ID.</summary>
    public sealed class OnlineScreen : Modal
    {
        const string Last = "online.last";
        readonly RectTransform _closed, _opened, _join;
        readonly Text _id, _state, _typed, _entering;
        readonly Button _resume, _fresh, _enter;
        string _digits;

        public Action Create, Drop, Resume, Fresh;
        public Action<string> Enter;
        public Func<bool> Playing, Saved;

        public OnlineScreen(UiKit ui) : base(ui, "Играть онлайн", 1500f, 960f)
        {
            UiKit.Top(ui.Label(Panel, "Создать комнату", 40, TextAnchor.UpperLeft, UiKit.Amber, true), 50f, 112f, 640f, 56f);
            _closed = UiKit.Top(UiKit.Rect(Panel, "Комнаты нет"), 50f, 176f, 650f, 740f);
            UiKit.Top(ui.Label(_closed, "Создай комнату и отправь другу её ID. Друг введёт его у себя в «Присоединиться», и вы окажетесь в одном мире. Говорить можно прямо в игре.", 32, TextAnchor.UpperLeft, UiKit.Ink), 0f, 0f, 630f, 250f);
            UiKit.Top(ui.TextButton(_closed, "Создать комнату", () => { Create(); Refresh(); }, "I_Plus", 40), 0f, 270f, 620f, 116f);

            _opened = UiKit.Top(UiKit.Rect(Panel, "Комната"), 50f, 176f, 650f, 740f);
            UiKit.Top(ui.Label(_opened, "ID комнаты", 30, TextAnchor.UpperLeft, UiKit.Dim), 0f, 0f, 630f, 44f);
            _id = UiKit.Top(ui.Label(_opened, "", 92, TextAnchor.MiddleLeft, UiKit.Ink, true, true), 0f, 40f, 640f, 116f);
            _state = UiKit.Top(ui.Label(_opened, "", 27, TextAnchor.UpperLeft, UiKit.Amber), 0f, 162f, 636f, 92f);
            UiKit.Top(ui.TextButton(_opened, "Скопировать ID", Copy, "I_Save", 38), 0f, 254f, 620f, 106f);
            _resume = UiKit.Top(ui.TextButton(_opened, "Продолжить мир", () => Resume(), "I_Arrow", 38), 0f, 374f, 620f, 106f);
            _fresh = UiKit.Top(ui.TextButton(_opened, "Новый мир", () => Fresh(), "I_Heart", 38), 0f, 494f, 620f, 106f);
            UiKit.Top(ui.TextButton(_opened, "Закрыть комнату", () => { Drop(); Refresh(); }, "I_Close", 34), 0f, 614f, 620f, 100f);

            _join = UiKit.Top(UiKit.Rect(Panel, "Войти"), 770f, 112f, 690f, 820f);
            UiKit.Top(ui.Label(_join, "Присоединиться", 40, TextAnchor.UpperLeft, UiKit.Amber, true), 0f, 0f, 640f, 56f);
            var field = UiKit.Top(ui.Picture(_join, "P_White", new Color(0f, 0f, 0f, 0.45f)), 0f, 66f, 660f, 100f);
            _typed = ui.Label(field.transform, "", 66, TextAnchor.MiddleCenter, UiKit.Ink, true);
            UiKit.Stretch(_typed.rectTransform);
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "Вставить", "0", "Стереть" };
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                UiKit.Top(ui.TextButton(_join, key, () => Press(key), null, key.Length > 1 ? 32 : 44), i % 3 * 224f, 180f + i / 3 * 108f, 212f, 98f);
            }
            _enter = UiKit.Top(ui.TextButton(_join, "Войти к другу", () => { PlayerPrefs.SetString(Last, _digits); Enter(_digits); Refresh(); }, "I_Door", 40), 0f, 618f, 660f, 110f);
            _entering = UiKit.Top(ui.Label(_join, "", 27, TextAnchor.UpperCenter, UiKit.Amber), 0f, 738f, 660f, 80f);
            _digits = PlayerPrefs.GetString(Last, "");
        }

        /// <summary>Цифры из любого текста: ID можно вставить вместе с сообщением друга.</summary>
        public static string Digits(string text) { var b = new System.Text.StringBuilder(); foreach (char c in text ?? "") if (c >= '0' && c <= '9' && b.Length < 8) b.Append(c); return b.ToString(); }
        static string Pretty(string id) => id.Length > 4 ? id.Substring(0, 4) + " " + id.Substring(4) : id;

        void Press(string key)
        {
            if (key == "Вставить") _digits = Digits(GUIUtility.systemCopyBuffer);
            else if (key == "Стереть") _digits = _digits.Length > 0 ? _digits.Substring(0, _digits.Length - 1) : "";
            else _digits = Digits((_digits.Length >= 8 ? "" : _digits) + key);
            Refresh();
        }

        string _shown = "";
        void Copy() { if (_shown.Length == 0) return; GUIUtility.systemCopyBuffer = _shown; _copied = Time.unscaledTime; }
        float _copied = -9f;

        /// <summary>Состояние связи: вызывается каждый кадр, пока экран открыт. id — null, если своей комнаты нет.</summary>
        public void Set(string id, string state, string entering)
        {
            UiKit.Show(_closed, id == null);
            UiKit.Show(_opened, id != null);
            _shown = id ?? "";
            UiKit.Set(_id, _shown.Length > 0 ? Pretty(_shown) : "…");
            UiKit.Set(_state, Time.unscaledTime - _copied < 2f ? "ID скопирован. Отправь его другу" : state ?? "");
            UiKit.Set(_entering, entering ?? "");
        }

        public override void Refresh()
        {
            bool playing = Playing(), saved = Saved();
            UiKit.Show(_join, !playing);
            UiKit.Show(_resume, !playing && saved);
            UiKit.Show(_fresh, !playing);
            _typed.text = _digits.Length > 0 ? Pretty(_digits) : "ID друга";
            _typed.color = _digits.Length > 0 ? UiKit.Ink : UiKit.Dim;
            _enter.interactable = _digits.Length == 8;
        }
    }

    /// <summary>Связь пропала или друг свернул игру: мир гостя ждёт.</summary>
    public sealed class WaitScreen : Modal
    {
        readonly Text _text;
        public override bool CanClose => false;
        public WaitScreen(UiKit ui, Action menu) : base(ui, "Мир друга", 860f, 420f, false)
        {
            _text = UiKit.Top(ui.Label(Panel, "", 36, TextAnchor.MiddleCenter, UiKit.Ink), 50f, 104f, 760f, 160f);
            UiKit.Top(ui.TextButton(Panel, "Главное меню", menu, "I_Door"), 190f, 288f, 480f, 98f);
        }
        public void Set(string text) => UiKit.Set(_text, text);
    }
}
