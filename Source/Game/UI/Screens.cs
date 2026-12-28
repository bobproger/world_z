using System;
using FlaxEngine;
using FlaxEngine.GUI;
using Shashki.Core;

namespace Shashki.UI
{
    /// <summary>Полноэкранный экран поверх игры.</summary>
    public abstract class Overlay : ContainerControl
    {
        /// <summary>Рисование.</summary>
        protected readonly Theme Theme;
        /// <summary>Безопасная область в пикселях интерфейса.</summary>
        protected Rectangle Safe;
        private float _show;

        /// <summary>Создаёт экран скрытым.</summary>
        protected Overlay(Theme theme)
        {
            Theme = theme;
            AutoFocus = false;
            ClipChildren = false;
            Visible = false;
        }

        /// <summary>Одна условная единица.</summary>
        protected float U => Theme.Unit;

        /// <summary>Показывает или прячет экран.</summary>
        public virtual void Show(bool on)
        {
            Visible = on;
            _show = 0;
        }

        /// <summary>Расставляет элементы внутри безопасной области.</summary>
        public void Arrange(Rectangle safe)
        {
            Safe = safe;
            Layout();
        }

        /// <inheritdoc />
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            _show = Mathf.MoveTowards(_show, 1, Time.UnscaledDeltaTime * 5);
        }

        /// <inheritdoc />
        public sealed override void Draw()
        {
            // Экран проявляется целиком: подложка, текст и кнопки вместе
            var tint = new Color(1, 1, 1, _show);
            Render2D.PushTint(ref tint);
            Paint();
            base.Draw();
            Render2D.PopTint();
        }

        /// <summary>Рисует подложку и текст под кнопками.</summary>
        protected abstract void Paint();

        /// <summary>Места элементов для текущего размера.</summary>
        protected abstract void Layout();
    }

    /// <summary>Главное меню: название, рекорд, «Играть» и настройки. Справа видна машина на улице.</summary>
    public sealed class MenuScreen : Overlay
    {
        private readonly PushButton _play, _settings;
        private readonly GameRecords _records;

        /// <summary>Создаёт меню.</summary>
        public MenuScreen(Theme theme, GameRecords records, Action play, Action settings) : base(theme)
        {
            _records = records;
            _play = new PushButton(theme, "ИГРАТЬ", Icon.Play, true, play) { Parent = this, FontSize = 40 };
            _settings = new PushButton(theme, "НАСТРОЙКИ", Icon.Gear, false, settings) { Parent = this, FontSize = 25 };
        }

        /// <inheritdoc />
        protected override void Paint()
        {
            float x = Safe.X, y = Safe.Y + Safe.Height * 0.12f;
            // Подложка слева: текст читается и на светлом небе
            Render2D.FillRectangle(new Rectangle(0, 0, Width * 0.62f, Height), new Color(0.02f, 0.025f, 0.03f, 0.74f), Color.Transparent, Color.Transparent, new Color(0.02f, 0.025f, 0.03f, 0.74f));
            Theme.Text("ШАШКИ", new Rectangle(x, y, 620 * U, 92 * U), 92, Theme.White, TextAlignment.Near, true);
            Theme.Text("ПО ГОРОДУ", new Rectangle(x, y + 86 * U, 620 * U, 62 * U), 55, Theme.White, TextAlignment.Near, true);
            Theme.Checker(new Rectangle(x, y + 162 * U, 322 * U, 20 * U), Theme.Taxi);
            if (_records.BestScore > 0)
            {
                float ry = Safe.Bottom - 74 * U;
                Theme.Text("РЕКОРД", new Rectangle(x, ry - 22 * U, 200 * U, 24 * U), 17, Theme.Muted);
                float w = Theme.Number(_records.BestScore, new Float2(x, ry + 22 * U), 34, Theme.White);
                Theme.Text("лучшая серия", new Rectangle(x + w + 40 * U, ry - 22 * U, 240 * U, 24 * U), 17, Theme.Muted);
                Theme.Number(_records.BestChain, new Float2(x + w + 40 * U, ry + 22 * U), 34, Theme.White);
            }
        }

        /// <inheritdoc />
        protected override void Layout()
        {
            float x = Safe.X, y = Safe.Y + Safe.Height * 0.12f + 214 * U;
            _play.Bounds = new Rectangle(x, y, 340 * U, 104 * U);
            _settings.Bounds = new Rectangle(x, y + 122 * U, 340 * U, 74 * U);
        }
    }

    /// <summary>Настройки в две колонки; на узком экране - в одну. Каждое изменение действует сразу.</summary>
    public sealed class SettingsScreen : Overlay
    {
        private static readonly string[] Labels = { "Руль", "Чувствительность", "Газ автоматически", "Вид", "Вибрация", "Звук", "Общая громкость", "Двигатель", "Эффекты", "Графика" };
        private readonly Control[] _controls;
        private readonly PushButton _back;
        private readonly Float2[] _places = new Float2[Labels.Length];
        private float _column;

        /// <summary>Создаёт экран для набора настроек. tilt - есть ли датчик наклона, changed вызывается после каждой правки.</summary>
        public SettingsScreen(Theme theme, GameSettings s, bool tilt, Action changed, Action back) : base(theme)
        {
            _controls = new Control[]
            {
                new Segments(theme, tilt ? new[] { "Ползунок", "Кнопки", "Наклон" } : new[] { "Ползунок", "Кнопки" }, Math.Min((int)s.Scheme, tilt ? 2 : 1), i => { s.Scheme = (SteeringScheme)i; changed(); }),
                new ValueSlider(theme, 0.5f, 1.6f, 0.05f, (float)s.Sensitivity, v => { s.Sensitivity = v; changed(); }),
                new Toggle(theme, s.AutoThrottle, v => { s.AutoThrottle = v; changed(); }),
                new Segments(theme, new[] { "Погоня", "Капот", "Салон" }, (int)s.Camera, i => { s.Camera = (CameraMode)i; changed(); }),
                new Toggle(theme, s.Vibration, v => { s.Vibration = v; changed(); }),
                new Toggle(theme, s.Sound, v => { s.Sound = v; changed(); }),
                new ValueSlider(theme, 0, 1, 0.05f, (float)s.MasterVolume, v => { s.MasterVolume = v; changed(); }),
                new ValueSlider(theme, 0, 1, 0.05f, (float)s.EngineVolume, v => { s.EngineVolume = v; changed(); }),
                new ValueSlider(theme, 0, 1, 0.05f, (float)s.EffectsVolume, v => { s.EffectsVolume = v; changed(); }),
                new Segments(theme, new[] { "Низкая", "Средняя", "Высокая" }, (int)s.Quality, i => { s.Quality = (GraphicsQualityLevel)i; changed(); }),
            };
            foreach (var control in _controls)
                control.Parent = this;
            _back = new PushButton(theme, "ГОТОВО", null, true, back) { Parent = this, FontSize = 28 };
        }

        /// <summary>Вид меняется и кнопкой в заезде: экран показывает настоящее значение.</summary>
        public void Refresh(GameSettings s) => ((Segments)_controls[3]).Selected = (int)s.Camera;

        /// <inheritdoc />
        protected override void Paint()
        {
            Render2D.FillRectangle(new Rectangle(Float2.Zero, Size), new Color(0.03f, 0.036f, 0.044f, 0.90f));
            Theme.Text("НАСТРОЙКИ", new Rectangle(Safe.X, Safe.Y, 500 * U, 52 * U), 42, Theme.White, TextAlignment.Near, true);
            Theme.Checker(new Rectangle(Safe.X, Safe.Y + 60 * U, 176 * U, 12 * U), Theme.Taxi);
            for (int i = 0; i < Labels.Length; i++)
            {
                bool inline = _controls[i] is Toggle;
                Theme.Text(Labels[i], new Rectangle(_places[i].X, _places[i].Y, _column, inline ? 48 * U : 30 * U), 20, inline ? Theme.White : Theme.Muted);
            }
        }

        /// <inheritdoc />
        protected override void Layout()
        {
            bool wide = Safe.Width > 900 * U;
            float gap = 64 * U, top = Safe.Y + 92 * U;
            _column = wide ? Mathf.Min(520 * U, (Safe.Width - gap) * 0.5f) : Safe.Width;
            float x = Safe.X, y = top, squeeze = wide ? 1 : Mathf.Min(1, (Safe.Height - 190 * U) / (900 * U));
            for (int i = 0; i < _controls.Length; i++)
            {
                if (wide && i == 5)
                {
                    x = Safe.X + _column + gap;
                    y = top;
                }
                _places[i] = new Float2(x, y);
                bool toggle = _controls[i] is Toggle;
                float h = (toggle ? 48 : 52) * U, label = toggle ? 0 : 32 * U * squeeze;
                _controls[i].Bounds = toggle ? new Rectangle(x + _column - 120 * U, y, 120 * U, h) : new Rectangle(x, y + label, _column, h);
                y += (label + h) + 20 * U * squeeze;
            }
            _back.Bounds = new Rectangle(Safe.Right - 240 * U, Safe.Y - 4 * U, 240 * U, 72 * U);
        }
    }

    /// <summary>Пауза: продолжить, начать заново, настройки, выход в меню.</summary>
    public sealed class PauseScreen : Overlay
    {
        private readonly PushButton[] _buttons;

        /// <summary>Создаёт экран паузы.</summary>
        public PauseScreen(Theme theme, Action resume, Action restart, Action settings, Action menu) : base(theme)
        {
            _buttons = new[]
            {
                new PushButton(theme, "ПРОДОЛЖИТЬ", Icon.Play, true, resume) { Parent = this, FontSize = 32 },
                new PushButton(theme, "ЗАНОВО", Icon.Again, false, restart) { Parent = this, FontSize = 25 },
                new PushButton(theme, "НАСТРОЙКИ", Icon.Gear, false, settings) { Parent = this, FontSize = 25 },
                new PushButton(theme, "В МЕНЮ", Icon.Home, false, menu) { Parent = this, FontSize = 25 },
            };
        }

        /// <inheritdoc />
        protected override void Paint()
        {
            Render2D.FillRectangle(new Rectangle(Float2.Zero, Size), new Color(0.03f, 0.036f, 0.044f, 0.66f));
            var first = _buttons[0].Bounds;
            Theme.Text("ПАУЗА", new Rectangle(first.X, first.Y - 112 * U, first.Width, 70 * U), 58, Theme.White, TextAlignment.Center, true);
            Theme.Checker(new Rectangle(first.X + first.Width * 0.5f - 80 * U, first.Y - 34 * U, 160 * U, 12 * U), Theme.Taxi);
        }

        /// <inheritdoc />
        protected override void Layout()
        {
            float w = Mathf.Min(400 * U, Safe.Width), x = Safe.X + (Safe.Width - w) * 0.5f, y = Safe.Y + Safe.Height * 0.5f - 130 * U;
            for (int i = 0; i < _buttons.Length; i++)
            {
                float h = (i == 0 ? 92 : 70) * U;
                _buttons[i].Bounds = new Rectangle(x, y, w, h);
                y += h + 14 * U;
            }
        }
    }

    /// <summary>Итоги заезда. Числа приходят один раз при показе.</summary>
    public sealed class ResultsScreen : Overlay
    {
        private readonly PushButton _again, _menu;
        private long _score, _best;
        private double _km, _top;
        private int _overtakes, _close, _chain;
        private bool _record, _valid;
        private float _count;

        /// <summary>Создаёт экран итогов.</summary>
        public ResultsScreen(Theme theme, Action again, Action menu) : base(theme)
        {
            _again = new PushButton(theme, "ЕЩЁ РАЗ", Icon.Again, true, again) { Parent = this, FontSize = 34 };
            _menu = new PushButton(theme, "В МЕНЮ", Icon.Home, false, menu) { Parent = this, FontSize = 25 };
        }

        /// <summary>Запоминает итоги перед показом.</summary>
        public void Set(ScoreSystem run, GameRecords records, bool record)
        {
            _score = run.Total;
            _best = records.BestScore;
            _km = run.DistanceCm / 100000.0;
            _top = Units.CmsToKmh(run.TopSpeedCms);
            _overtakes = run.Overtakes;
            _close = run.CloseOvertakes;
            _chain = run.BestChain;
            _record = record;
            _valid = run.IsValidForRecord;
            _count = 0;
        }

        /// <inheritdoc />
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            _count = Mathf.MoveTowards(_count, 1, Time.UnscaledDeltaTime / 0.9f);
        }

        /// <inheritdoc />
        protected override void Paint()
        {
            // На широком экране текст стоит слева, справа видна разбитая машина; на узком - по центру поверх затемнения
            var dark = new Color(0.02f, 0.025f, 0.03f, 0.86f);
            if (Wide)
            {
                Render2D.FillRectangle(new Rectangle(0, 0, Width * 0.30f, Height), dark);
                Render2D.FillRectangle(new Rectangle(Width * 0.30f, 0, Width * 0.38f, Height), dark, Color.Transparent, Color.Transparent, dark);
            }
            else
                Render2D.FillRectangle(new Rectangle(Float2.Zero, Size), dark);
            float w = Column, x = Safe.X + (Wide ? 0 : (Safe.Width - w) * 0.5f), y = Top;
            float ease = 1 - Mathf.Pow(1 - _count, 3);
            Theme.Text(_record ? "НОВЫЙ РЕКОРД" : "ЗАЕЗД ОКОНЧЕН", new Rectangle(x, y, w, 40 * U), 32, _record ? Theme.Taxi : Theme.White, TextAlignment.Near, true);
            Theme.Number((long)(_score * ease), new Float2(x, y + 106 * U), 112, Theme.White);
            Theme.Checker(new Rectangle(x, y + 176 * U, 320 * U * ease, 16 * U), Theme.Taxi);
            if (!_record && _best > 0)
            {
                Theme.Text("рекорд", new Rectangle(x, y + 202 * U, 80 * U, 26 * U), 19, Theme.Muted);
                Theme.Number(_best, new Float2(x + 84 * U, y + 215 * U), 22, Theme.White);
            }
            else if (!_valid)
                Theme.Text("слишком короткий заезд для рекорда", new Rectangle(x, y + 202 * U, w, 26 * U), 19, Theme.Muted);

            float cy = y + 256 * U, cw = w / 5;
            Cell(x, cy, cw, "км", _km, 1);
            Cell(x + cw, cy, cw, "обгонов", _overtakes, 0);
            Cell(x + cw * 2, cy, cw, "впритирку", _close, 0);
            Cell(x + cw * 3, cy, cw, "серия", _chain, 0);
            Cell(x + cw * 4, cy, cw, "км/ч макс.", _top, 0);
        }

        /// <inheritdoc />
        protected override void Layout()
        {
            float w = Mathf.Min(610 * U, Column), x = Safe.X + (Wide ? 0 : (Safe.Width - Column) * 0.5f), y = Top + 378 * U, g = 16 * U;
            _again.Bounds = new Rectangle(x, y, w * 0.6f - g, 92 * U);
            _menu.Bounds = new Rectangle(x + w * 0.6f, y, w * 0.4f, 92 * U);
        }

        private bool Wide => Safe.Width > 1100 * U;

        private float Column => Mathf.Min(680 * U, Safe.Width);

        private float Top => Safe.Y + Mathf.Max(0, (Safe.Height - 470 * U) * 0.45f);

        private void Cell(float x, float y, float w, string label, double value, int decimals)
        {
            if (decimals == 0)
                Theme.Number((long)Math.Round(value), new Float2(x, y + 26 * U), 40, Theme.White);
            else
            {
                long tenths = (long)Math.Round(value * 10);
                float end = Theme.Number(tenths / 10, new Float2(x, y + 26 * U), 40, Theme.White);
                Theme.Text(",", new Rectangle(x + end + 1 * U, y + 4 * U, 14 * U, 44 * U), 40, Theme.White, TextAlignment.Near, true);
                Theme.Number(tenths % 10, new Float2(x + end + 12 * U, y + 26 * U), 40, Theme.White);
            }
            Theme.Text(label, new Rectangle(x, y + 56 * U, w, 28 * U), 19, Theme.Muted);
        }
    }

    /// <summary>Затемнение при загрузке и смене сцен с полосой шашечек.</summary>
    public sealed class Curtain : Control
    {
        private readonly Theme _theme;

        /// <summary>Создаёт закрытый занавес.</summary>
        public Curtain(Theme theme)
        {
            _theme = theme;
            AutoFocus = false;
            Alpha = 1;
        }

        /// <summary>Непрозрачность 0..1.</summary>
        public float Alpha;
        /// <summary>Ход загрузки 0..1; отрицательный - полосы нет.</summary>
        public float Progress = -1;

        /// <summary>Закрытый занавес не пропускает касания к экранам под ним.</summary>
        public override bool ContainsPoint(ref Float2 location, bool precise = false) => Alpha > 0.5f && base.ContainsPoint(ref location, precise);

        /// <inheritdoc />
        public override bool OnMouseDown(Float2 location, MouseButton button) => true;

        /// <inheritdoc />
        public override bool OnTouchDown(Float2 location, int pointerId) => true;

        /// <inheritdoc />
        public override void Draw()
        {
            if (Alpha <= 0)
                return;
            float u = _theme.Unit;
            Render2D.FillRectangle(new Rectangle(Float2.Zero, Size), new Color(Theme.Ink.R, Theme.Ink.G, Theme.Ink.B, Alpha));
            if (Progress < 0)
                return;
            float w = 360 * u, x = (Width - w) * 0.5f, y = Height * 0.5f;
            Render2D.FillRectangle(new Rectangle(x, y, w, 24 * u), new Color(1, 1, 1, 0.07f * Alpha));
            _theme.Checker(new Rectangle(x, y, w * Mathf.Saturate(Progress), 24 * u), new Color(Theme.Taxi.R, Theme.Taxi.G, Theme.Taxi.B, Alpha));
        }
    }
}
