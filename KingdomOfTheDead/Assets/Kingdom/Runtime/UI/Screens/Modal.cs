using System;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Экран поверх игры: затемнение, рамка, заголовок и крестик. Содержимое добавляют наследники.</summary>
    public abstract class Modal
    {
        protected readonly UiKit Ui;
        protected readonly RectTransform Panel;
        protected readonly Text Title;
        readonly RectTransform _root;
        /// <summary>Крестик и кнопка «Назад» телефона.</summary>
        public Action Closed;
        public virtual bool CanClose => true;
        public bool Visible { get; private set; }

        protected Modal(UiKit ui, string title, float width, float height, bool closable = true, float dim = 0.6f)
        {
            Ui = ui;
            _root = UiKit.Rect(ui.Canvas, title);
            UiKit.Stretch(_root);
            var shade = ui.Picture(_root, "P_White", new Color(0.02f, 0.015f, 0.015f, dim), true);
            UiKit.Stretch(shade.rectTransform, -20f, -20f, -20f, -20f);
            var frame = ui.Picture(_root, "P_Panel", Color.white, true);
            UiKit.Center(frame, 0f, 0f, width, height);
            Panel = frame.rectTransform;
            Title = UiKit.Top(ui.Label(Panel, title, 48, TextAnchor.MiddleLeft, UiKit.Amber, true), 44f, 22f, width - 190f, 70f);
            Title.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (closable) UiKit.Top(ui.IconButton(Panel, "I_Close", () => Closed?.Invoke(), 46f), width - 124f, 20f, 100f, 86f);
            _root.gameObject.SetActive(false);
        }

        public void Show(bool on)
        {
            Visible = on;
            UiKit.Show(_root, on);
            if (!on) return;
            _root.SetAsLastSibling();
            Refresh();
        }

        /// <summary>Перечитать состояние: при открытии и после действий.</summary>
        public virtual void Refresh() { }
    }

    /// <summary>Вопрос с двумя ответами.</summary>
    public sealed class ConfirmScreen : Modal
    {
        readonly Text _text, _yes;
        Action _action;

        public ConfirmScreen(UiKit ui) : base(ui, "Подтверди", 860f, 440f, false)
        {
            _text = UiKit.Top(ui.Label(Panel, "", 36, TextAnchor.MiddleCenter, UiKit.Ink), 50f, 104f, 760f, 170f);
            var yes = UiKit.Top(ui.TextButton(Panel, "", () => { Closed?.Invoke(); _action?.Invoke(); }), 50f, 304f, 370f, 96f);
            _yes = UiKit.TextOf(yes);
            UiKit.Top(ui.TextButton(Panel, "Отмена", () => Closed?.Invoke()), 440f, 304f, 370f, 96f);
        }

        public void Ask(string title, string text, string yes, Action action) { Title.text = title; _text.text = text; _yes.text = yes; _action = action; }
    }

    /// <summary>Новая игра: насколько сильны мертвецы. Выбирают один раз, в начале.</summary>
    public sealed class BeginScreen : Modal
    {
        readonly Text _lost;
        /// <summary>Есть прежняя партия, и новая её сотрёт.</summary>
        public bool Loses;

        public BeginScreen(UiKit ui, Action<bool> start) : base(ui, "Новая игра", 860f, 560f)
        {
            Button("Обычно", "Нападения как есть", 126f, false);
            Button("Тяжело", "Мертвецов на треть больше", 286f, true);
            _lost = UiKit.Top(ui.Label(Panel, "", 30, TextAnchor.MiddleCenter, UiKit.Red), 50f, 452f, 760f, 60f);
            void Button(string name, string about, float top, bool hard)
            {
                UiKit.Top(ui.TextButton(Panel, name, () => { Closed?.Invoke(); start(hard); }, hard ? "I_Skull" : "I_Heart", 42), 50f, top, 330f, 120f);
                UiKit.Top(ui.Label(Panel, about, 32, TextAnchor.MiddleLeft, UiKit.Ink), 410f, top, 410f, 120f);
            }
        }

        public override void Refresh() => _lost.text = Loses ? "Прежняя партия будет стёрта" : "";
    }

    public sealed class LoadingScreen
    {
        readonly RectTransform _root;
        readonly ProgressBar _bar;
        readonly Text _step, _tip;
        static readonly string[] Tips =
        {
            "Мечом дерево рубится долго. Топор делают на верстаке.",
            "Нападают не каждую ночь. Но каждое новое нападение сильнее прежнего.",
            "Дикую лошадь подманивают едой. Подходи шагом: бега она боится.",
            "На востоке два королевства. Лишнее там продают, нужное покупают.",
            "Щит держит удар спереди и слева. За спиной он бесполезен.",
            "Речку можно перейти где угодно, но в глубокой воде тратятся силы. Мертвецы туда не идут.",
            "Нажми на свою постройку: её можно улучшить, починить, переставить или снести.",
            "Доспех врага защищает его лишь спереди: заходи со спины.",
            "Ворота можно закрыть, но мертвецы умеют их ломать."
        };

        public LoadingScreen(UiKit ui)
        {
            _root = UiKit.Rect(ui.Canvas, "Загрузка");
            UiKit.Stretch(_root);
            var back = ui.Picture(_root, "P_White", new Color(0.05f, 0.045f, 0.045f, 1f), true);
            UiKit.Stretch(back.rectTransform, -20f, -20f, -20f, -20f);
            UiKit.Center(ui.Label(_root, "KINGDOM OF THE DEAD", 88, TextAnchor.MiddleCenter, UiKit.Ink, true), 0f, 130f, 1500f, 120f).horizontalOverflow = HorizontalWrapMode.Overflow;
            _bar = ui.Bar(_root, UiKit.Amber);
            UiKit.Center(_bar.Back, 0f, -70f, 760f, 26f);
            _step = UiKit.Center(ui.Label(_root, "", 32, TextAnchor.MiddleCenter, UiKit.Dim), 0f, -120f, 900f, 50f);
            _tip = UiKit.Center(ui.Label(_root, "", 34, TextAnchor.MiddleCenter, UiKit.Ink), 0f, -300f, 1100f, 100f);
        }

        public void Show(bool on)
        {
            if (on && !_root.gameObject.activeSelf) _tip.text = Tips[UnityEngine.Random.Range(0, Tips.Length)];
            UiKit.Show(_root, on);
            if (on) _root.SetAsLastSibling();
        }

        public void Set(float progress, string step) { _bar.Set(progress); UiKit.Set(_step, step); }
    }
}
