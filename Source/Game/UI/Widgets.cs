using System;
using FlaxEngine;
using FlaxEngine.GUI;

namespace Shashki.UI
{
    /// <summary>Основа всех нажимаемых элементов: один палец или мышь, отмена при уходе за край.</summary>
    public abstract class Widget : Control
    {
        /// <summary>Рисование и шрифты.</summary>
        protected readonly Theme Theme;
        private int _pointer = -1;
        private float _press;

        /// <summary>Нажимаемая область прозрачна для фокуса клавиатуры, чтобы пробел не жал кнопки в заезде.</summary>
        protected Widget(Theme theme)
        {
            Theme = theme;
            AutoFocus = false;
        }

        /// <summary>Звук нажатия подключает хозяин экрана.</summary>
        public static event Action Tapped;

        /// <summary>Держит ли палец элемент.</summary>
        protected bool Held => _pointer >= 0;

        /// <summary>Плавное нажатие 0..1 для рисования.</summary>
        protected float Press => _press;

        /// <summary>Одна условная единица в пикселях интерфейса.</summary>
        protected float U => Theme.Unit;

        /// <inheritdoc />
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            _press = Mathf.MoveTowards(_press, Held ? 1 : 0, Time.UnscaledDeltaTime * 9);
        }

        /// <inheritdoc />
        public override bool OnTouchDown(Float2 location, int pointerId) => Begin(location, pointerId);

        /// <inheritdoc />
        public override void OnTouchMove(Float2 location, int pointerId) => Continue(location, pointerId);

        /// <inheritdoc />
        public override bool OnTouchUp(Float2 location, int pointerId) => End(location, pointerId);

        /// <inheritdoc />
        public override void OnTouchLeave(int pointerId)
        {
            if (pointerId == _pointer)
                _pointer = -1;
            base.OnTouchLeave(pointerId);
        }

        /// <inheritdoc />
        public override bool OnMouseDown(Float2 location, MouseButton button) => button == MouseButton.Left && Begin(location, 1000);

        /// <inheritdoc />
        public override void OnMouseMove(Float2 location)
        {
            base.OnMouseMove(location);
            Continue(location, 1000);
        }

        /// <inheritdoc />
        public override bool OnMouseUp(Float2 location, MouseButton button) => button == MouseButton.Left && End(location, 1000);

        /// <inheritdoc />
        public override void OnMouseLeave()
        {
            base.OnMouseLeave();
            if (_pointer == 1000)
                _pointer = -1;
        }

        /// <summary>Палец опустился.</summary>
        protected virtual void OnPress(Float2 at) { }
        /// <summary>Палец движется.</summary>
        protected virtual void OnDrag(Float2 at) { }
        /// <summary>Палец отпущен внутри элемента.</summary>
        protected virtual void OnTap(Float2 at) { }

        /// <summary>Сообщает о полезном нажатии.</summary>
        protected static void Click() => Tapped?.Invoke();

        private bool Begin(Float2 at, int pointer)
        {
            if (_pointer >= 0 || !Enabled)
                return false;
            _pointer = pointer;
            OnPress(at);
            return true;
        }

        private void Continue(Float2 at, int pointer)
        {
            if (pointer == _pointer)
                OnDrag(at);
        }

        private bool End(Float2 at, int pointer)
        {
            if (pointer != _pointer)
                return false;
            _pointer = -1;
            if (new Rectangle(Float2.Zero, Size).Contains(at))
                OnTap(at);
            return true;
        }
    }

    /// <summary>Кнопка с подписью и необязательной картинкой.</summary>
    public sealed class PushButton : Widget
    {
        private readonly string _text;
        private readonly Icon? _icon;
        private readonly bool _primary;

        /// <summary>Создаёт кнопку. Главная кнопка экрана - жёлтая, остальные тёмные.</summary>
        public PushButton(Theme theme, string text, Icon? icon, bool primary, Action click) : base(theme)
        {
            _text = text;
            _icon = icon;
            _primary = primary;
            Clicked = click;
        }

        /// <summary>Действие кнопки.</summary>
        public Action Clicked;

        /// <summary>Размер подписи в условных единицах.</summary>
        public float FontSize = 28;

        /// <inheritdoc />
        public override void Draw()
        {
            float p = Press * 3 * U;
            var rect = new Rectangle(p, p, Width - 2 * p, Height - 2 * p);
            var back = _primary ? Color.Lerp(Theme.Taxi, Color.White, Press * 0.25f) : new Color(0.10f, 0.115f, 0.135f, 0.86f + Press * 0.14f);
            var ink = _primary ? Theme.Ink : Theme.White;
            Theme.Panel(rect, back, 18, _primary);
            float side = _icon.HasValue ? Height * (_text == null ? 0.56f : 0.44f) : 0;
            float text = _text == null ? 0 : Theme.Measure(_text, FontSize, true), gap = _icon.HasValue && _text != null ? 14 * U : 0;
            float x = (Width - side - gap - text) * 0.5f;
            if (_icon.HasValue)
                Theme.Draw(_icon.Value, new Rectangle(x, (Height - side) * 0.5f, side, side), ink);
            if (_text != null)
                Theme.Text(_text, new Rectangle(x + side + gap, 0, text + 4, Height), FontSize, ink, TextAlignment.Near, true);
        }

        /// <inheritdoc />
        protected override void OnTap(Float2 at)
        {
            Click();
            Clicked?.Invoke();
        }
    }

    /// <summary>Выбор одного из нескольких вариантов в ряд.</summary>
    public sealed class Segments : Widget
    {
        private readonly string[] _options;
        private readonly Action<int> _changed;

        /// <summary>Создаёт переключатель.</summary>
        public Segments(Theme theme, string[] options, int selected, Action<int> changed) : base(theme)
        {
            _options = options;
            Selected = selected;
            _changed = changed;
        }

        /// <summary>Номер выбранного варианта.</summary>
        public int Selected { get; set; }

        /// <inheritdoc />
        public override void Draw()
        {
            Theme.Panel(new Rectangle(Float2.Zero, Size), new Color(0, 0, 0, 0.34f), 14);
            float w = Width / _options.Length, m = 4 * U;
            for (int i = 0; i < _options.Length; i++)
            {
                var rect = new Rectangle(i * w + m, m, w - 2 * m, Height - 2 * m);
                if (i == Selected)
                    Theme.Panel(rect, Theme.Taxi, 11);
                Theme.Text(_options[i], rect, 20, i == Selected ? Theme.Ink : Theme.White, TextAlignment.Center);
            }
        }

        /// <inheritdoc />
        protected override void OnTap(Float2 at)
        {
            int next = Mathf.Clamp((int)(at.X / Width * _options.Length), 0, _options.Length - 1);
            if (next == Selected)
                return;
            Selected = next;
            Click();
            _changed(next);
        }
    }

    /// <summary>Выключатель.</summary>
    public sealed class Toggle : Widget
    {
        private readonly Action<bool> _changed;
        private float _slide;

        /// <summary>Создаёт выключатель.</summary>
        public Toggle(Theme theme, bool on, Action<bool> changed) : base(theme)
        {
            On = on;
            _slide = on ? 1 : 0;
            _changed = changed;
        }

        /// <summary>Включено ли.</summary>
        public bool On { get; private set; }

        /// <inheritdoc />
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            _slide = Mathf.MoveTowards(_slide, On ? 1 : 0, Time.UnscaledDeltaTime * 8);
        }

        /// <inheritdoc />
        public override void Draw()
        {
            float h = Mathf.Min(Height, 40 * U), w = h * 1.85f, x = Width - w, y = (Height - h) * 0.5f, m = 4 * U;
            Theme.Panel(new Rectangle(x, y, w, h), Color.Lerp(new Color(1, 1, 1, 0.16f), Theme.Taxi, _slide), 20);
            Theme.Draw(Icon.Disc, new Rectangle(x + m + (w - h) * _slide, y + m, h - 2 * m, h - 2 * m), Color.Lerp(Theme.Muted, Theme.Ink, _slide));
        }

        /// <inheritdoc />
        protected override void OnTap(Float2 at)
        {
            On = !On;
            Click();
            _changed(On);
        }
    }

    /// <summary>Ползунок с числом. Значение меняется сразу, сохраняет его хозяин при отпускании.</summary>
    public sealed class ValueSlider : Widget
    {
        private readonly float _min, _max, _step;
        private readonly Action<float> _changed;

        /// <summary>Создаёт ползунок. Показывается процент от единицы.</summary>
        public ValueSlider(Theme theme, float min, float max, float step, float value, Action<float> changed) : base(theme)
        {
            _min = min;
            _max = max;
            _step = step;
            Value = value;
            _changed = changed;
        }

        /// <summary>Текущее значение.</summary>
        public float Value { get; private set; }

        private float TrackWidth => Width - 74 * U;

        /// <inheritdoc />
        public override void Draw()
        {
            float y = Height * 0.5f, h = 10 * U, knob = (34 + 5 * Press) * U, t = (Value - _min) / (_max - _min), track = TrackWidth, x = knob * 0.5f + t * (track - knob);
            Theme.Panel(new Rectangle(0, y - h * 0.5f, track, h), new Color(0, 0, 0, 0.42f), 5);
            if (x > h)
                Theme.Panel(new Rectangle(0, y - h * 0.5f, x, h), Theme.Taxi, 5);
            Theme.Draw(Icon.Disc, new Rectangle(x - knob * 0.5f, y - knob * 0.5f, knob, knob), Theme.White);
            Theme.Number((long)Math.Round(Value * 100), new Float2(Width - 20 * U, y), 21, Theme.White, 1);
            Theme.Text("%", new Rectangle(Width - 18 * U, 0, 20 * U, Height), 18, Theme.Muted);
        }

        /// <inheritdoc />
        protected override void OnPress(Float2 at) => Set(at.X);
        /// <inheritdoc />
        protected override void OnDrag(Float2 at) => Set(at.X);

        private void Set(float x)
        {
            float knob = 34 * U, t = Mathf.Saturate((x - knob * 0.5f) / Mathf.Max(1, TrackWidth - knob));
            float value = Mathf.Clamp(Mathf.Round((_min + t * (_max - _min)) / _step) * _step, _min, _max);
            if (Mathf.Abs(value - Value) < 1e-4f)
                return;
            Value = value;
            _changed(value);
        }
    }
}
