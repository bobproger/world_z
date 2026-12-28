using System;
using FlaxEngine;
using FlaxEngine.GUI;
using Shashki.Controls;
using Shashki.Core;
using Shashki.Session;

namespace Shashki.UI
{
    /// <summary>
    /// Экран заезда: очки и серия слева сверху, скорость справа, органы управления внизу по краям. Середина экрана с дорогой свободна.
    /// Рисуется прямо из состояния игры, строк на кадр не создаёт.
    /// </summary>
    public sealed class Hud : ContainerControl
    {
        private const float ToastLife = 1.25f;

        private struct Toast
        {
            public int Points, Multiplier;
            public bool Close, Weave, On;
            public float Age;
        }

        private readonly Theme _theme;
        private readonly RunWorld _world;
        private readonly PlayerInput _input;
        private readonly PushButton _pause, _camera;
        private readonly Toast[] _toasts = new Toast[3];
        private Rectangle _safe;
        private int _nextToast;
        private float _shownScore, _lost, _damageFlash, _time;

        /// <summary>Создаёт экран заезда с кнопками паузы и камеры.</summary>
        public Hud(Theme theme, RunWorld world, PlayerInput input, Action pause, Action camera)
        {
            _theme = theme;
            _world = world;
            _input = input;
            AutoFocus = false;
            ClipChildren = false;
            _pause = new PushButton(theme, null, Icon.Pause, false, pause) { Parent = this };
            _camera = new PushButton(theme, null, Icon.Camera, false, camera) { Parent = this };
            world.Score.Overtaken += OnOvertaken;
            world.Score.ChainLost += () => _lost = 1;
            world.Hit += (report, _, _, _) => _damageFlash = report.Class >= ImpactClass.Light ? 1 : _damageFlash;
        }

        /// <summary>Секунды до старта; 0 - отсчёта нет.</summary>
        public float Countdown;
        /// <summary>Педали и руль на экране; после аварии управлять уже нечем.</summary>
        public bool ShowControls = true;
        /// <summary>Показывать подписи к органам управления: первые заезды.</summary>
        public bool Hints;

        /// <summary>Чистит всплывающие сообщения перед новым заездом.</summary>
        public void ResetRun()
        {
            Array.Clear(_toasts, 0, _toasts.Length);
            _shownScore = _lost = _damageFlash = 0;
        }

        /// <summary>Расставляет кнопки и сообщает зоны касаний. Зоны считаются в пикселях экрана.</summary>
        /// <param name="safe">Безопасная область в пикселях интерфейса.</param>
        /// <param name="pixels">Пикселей экрана в пикселе интерфейса.</param>
        public void Arrange(Rectangle safe, float pixels)
        {
            _safe = safe;
            _theme.Cache("+", 44, true);
            _theme.Cache("ОБГОНВПРИТИРКУШАШКИ", 19, false);
            _theme.Cache("×R", 26, true);
            _theme.Cache("R", 22, true);
            _theme.Cache("×", 32, true);
            _theme.Cache("×", 20, true);
            _theme.Cache("×", 104, true);
            float u = _theme.Unit, b = 76 * u;
            _pause.Bounds = new Rectangle(safe.Right - b, safe.Y, b, b);
            _camera.Bounds = new Rectangle(safe.Right - 2 * b - 12 * u, safe.Y, b, b);
            var touch = _input.Touch;
            touch.SliderRadiusPx = SliderHalf * pixels;
            Zone(TouchZone.Steer, new Rectangle(0, safe.Y + safe.Height * 0.30f, safe.X + safe.Width * 0.45f, Height), pixels);
            Zone(TouchZone.Left, ButtonRect(0), pixels, 14 * u);
            Zone(TouchZone.Right, ButtonRect(1), pixels, 14 * u);
            Zone(TouchZone.Gas, GasRect, pixels, 22 * u);
            Zone(TouchZone.Brake, BrakeRect, pixels, 14 * u);
        }

        /// <inheritdoc />
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            float dt = Time.UnscaledDeltaTime;
            _time += dt;
            float total = _world.Score.Total;
            _shownScore = total < _shownScore ? total : Mathf.Min(total, _shownScore + Mathf.Max(60, (total - _shownScore) * 7) * dt);
            _lost = Mathf.MoveTowards(_lost, 0, dt * 1.6f);
            _damageFlash = Mathf.MoveTowards(_damageFlash, 0, dt * 1.2f);
            for (int i = 0; i < _toasts.Length; i++)
            {
                _toasts[i].Age += dt;
                if (_toasts[i].Age > ToastLife)
                    _toasts[i].On = false;
            }
        }

        /// <inheritdoc />
        public override void Draw()
        {
            DrawScore();
            DrawSpeed();
            DrawToasts();
            if (ShowControls)
                DrawControls();
            DrawCountdown();
            base.Draw();
        }

        private float SliderHalf => Mathf.Min(150 * _theme.Unit, _safe.Width * 0.20f);
        private Rectangle GasRect => new(_safe.Right - 142 * _theme.Unit, _safe.Bottom - 236 * _theme.Unit, 142 * _theme.Unit, 236 * _theme.Unit);
        private Rectangle BrakeRect => new(_safe.Right - 312 * _theme.Unit, _safe.Bottom - 152 * _theme.Unit, 152 * _theme.Unit, 152 * _theme.Unit);
        private Rectangle ButtonRect(int i) => new(_safe.X + i * 176 * _theme.Unit, _safe.Bottom - 160 * _theme.Unit, 160 * _theme.Unit, 160 * _theme.Unit);

        private void Zone(TouchZone zone, Rectangle rect, float pixels, float grow = 0) =>
            _input.Touch.SetZone(zone, new ZoneRect((rect.X - grow) * pixels, (rect.Y - grow) * pixels, (rect.Width + 2 * grow) * pixels, (rect.Height + 2 * grow) * pixels));

        private void DrawScore()
        {
            float u = _theme.Unit, x = _safe.X, y = _safe.Y, wide = Mathf.Min(286 * u, _camera.X - 238 * u - x), bar = wide - 40 * u;
            var score = _world.Score;
            _theme.Panel(new Rectangle(x, y, wide, 118 * u), new Color(0.05f, 0.06f, 0.07f, 0.50f), 18);
            _theme.Number((long)_shownScore, new Float2(x + 20 * u, y + 36 * u), 46, Theme.White);
            // Километры с десятыми
            long tenths = (long)(score.DistanceCm / 10000.0);
            float w = _theme.Number(tenths / 10, new Float2(x + 20 * u, y + 80 * u), 22, Theme.Muted);
            _theme.Text(",", new Rectangle(x + 20 * u + w, y + 66 * u, 10 * u, 28 * u), 22, Theme.Muted, TextAlignment.Near, true);
            w += 7 * u + _theme.Number(tenths % 10, new Float2(x + 27 * u + w, y + 80 * u), 22, Theme.Muted);
            _theme.Text("км", new Rectangle(x + 26 * u + w, y + 66 * u, 40 * u, 28 * u), 18, Theme.Muted);

            // Серия: множитель и сколько времени осталось на следующий обгон
            if (score.Chain > 0 || _lost > 0)
            {
                var color = score.Chain > 0 ? Theme.Taxi : new Color(Theme.Danger.R, Theme.Danger.G, Theme.Danger.B, _lost);
                _theme.Text("×", new Rectangle(x + wide - 100 * u, y + 62 * u, 24 * u, 36 * u), 26, color, TextAlignment.Near, true);
                _theme.Number(score.Multiplier, new Float2(x + wide - 80 * u, y + 81 * u), 32, color);
                _theme.Number(score.Chain, new Float2(x + wide - 16 * u, y + 81 * u), 20, Theme.White, 1);
            }
            float fill = (float)score.ChainFraction * bar;
            Render2D.FillRectangle(new Rectangle(x + 20 * u, y + 99 * u, bar, 10 * u), new Color(0, 0, 0, 0.35f));
            if (fill > 1)
                _theme.Checker(new Rectangle(x + 20 * u, y + 99 * u, fill, 10 * u), Theme.Taxi);

            double damage = _world.Judge.DamageFraction;
            if (damage <= 0)
                return;
            var tone = Color.Lerp(Theme.Good, Theme.Danger, Mathf.Saturate((float)damage * 1.4f));
            var box = new Rectangle(x, y + 128 * u, 176 * u, 44 * u);
            _theme.Panel(box, Color.Lerp(new Color(0.05f, 0.06f, 0.07f, 0.50f), new Color(0.5f, 0.05f, 0.03f, 0.8f), _damageFlash), 14);
            _theme.Draw(Icon.Car, new Rectangle(x + 10 * u, y + 134 * u, 32 * u, 32 * u), tone);
            Render2D.FillRectangle(new Rectangle(x + 52 * u, y + 146 * u, 108 * u, 8 * u), new Color(0, 0, 0, 0.4f));
            Render2D.FillRectangle(new Rectangle(x + 52 * u, y + 146 * u, 108 * u * (1 - (float)damage), 8 * u), tone);
        }

        private void DrawSpeed()
        {
            float u = _theme.Unit, w = 214 * u, x = _camera.X - w - 12 * u, y = _safe.Y;
            var t = _world.Car.Telemetry;
            _theme.Panel(new Rectangle(x, y, w, 76 * u), new Color(0.05f, 0.06f, 0.07f, 0.50f), 18);
            _theme.Number((long)Math.Round(Math.Abs(t.SpeedKmh)), new Float2(x + 122 * u, y + 34 * u), 50, Theme.White, 1, false);
            _theme.Text("км/ч", new Rectangle(x + 130 * u, y + 26 * u, 60 * u, 26 * u), 18, Theme.Muted);
            float rpm = Mathf.Saturate((float)((t.Rpm - 700) / 6100));
            Render2D.FillRectangle(new Rectangle(x + 18 * u, y + 62 * u, w - 36 * u, 6 * u), new Color(0, 0, 0, 0.4f));
            Render2D.FillRectangle(new Rectangle(x + 18 * u, y + 62 * u, (w - 36 * u) * rpm, 6 * u), rpm > 0.9f ? Theme.Danger : Theme.White);
            if (t.Gear < 0)
                _theme.Text("R", new Rectangle(x + w - 40 * u, y + 8 * u, 24 * u, 26 * u), 22, Theme.Taxi, TextAlignment.Far, true);
            else
                _theme.Number(t.Gear, new Float2(x + w - 18 * u, y + 20 * u), 22, Theme.Taxi, 1);
        }

        private void DrawToasts()
        {
            float u = _theme.Unit, cx = _safe.X + _safe.Width * 0.5f, y = Height * 0.20f;
            foreach (ref readonly var toast in _toasts.AsSpan())
            {
                if (!toast.On)
                    continue;
                float t = toast.Age / ToastLife, a = Mathf.Saturate((1 - t) * 3), rise = (1 - Mathf.Pow(1 - t, 3)) * 74 * u;
                var color = toast.Close || toast.Weave ? Theme.Taxi : Theme.White;
                color.A = a;
                string label = toast.Weave ? "ШАШКИ" : toast.Close ? "ВПРИТИРКУ" : "ОБГОН";
                const float size = 44;
                Theme.BeginScale(new Float2(cx, y - rise), 0.92f + 0.4f * Mathf.Saturate(1 - toast.Age * 7));
                float w = _theme.Number(toast.Points, new Float2(cx + 10 * u, y - rise), size, color, 0.5f, true, true);
                _theme.Text("+", new Rectangle(cx + 10 * u - w * 0.5f - size * 0.62f * u, y - rise - 30 * u, size * u, 60 * u), size, color, TextAlignment.Near, true, true);
                _theme.Text(label, new Rectangle(cx - 200 * u, y - rise + 24 * u, 400 * u, 28 * u), 19, new Color(1, 1, 1, a), TextAlignment.Center, false, true);
                Theme.EndScale();
            }
        }

        private void DrawControls()
        {
            float u = _theme.Unit;
            var touch = _input.Touch;
            var quiet = new Color(0.05f, 0.06f, 0.07f, 0.36f);
            if (touch.Scheme == SteeringScheme.Slider)
            {
                float half = SliderHalf, cx = _safe.X + half + 34 * u, cy = _safe.Bottom - 84 * u, knob = 92 * u;
                _theme.Panel(new Rectangle(cx - half - knob * 0.5f, cy - 34 * u, 2 * half + knob, 68 * u), quiet, 34);
                Render2D.FillRectangle(new Rectangle(cx - 1.5f * u, cy - 14 * u, 3 * u, 28 * u), new Color(1, 1, 1, 0.35f));
                float x = cx + (float)touch.SliderValue * half;
                _theme.Draw(Icon.Disc, new Rectangle(x - knob * 0.5f, cy - knob * 0.5f, knob, knob), touch.IsHeld(TouchZone.Steer) ? Theme.Taxi : new Color(1, 1, 1, 0.62f));
                _theme.Draw(Icon.Wheel, new Rectangle(x - 27 * u, cy - 27 * u, 54 * u, 54 * u), Theme.Ink);
                Hint("Веди пальцем", new Rectangle(cx - half - knob * 0.5f, cy - 92 * u, 2 * half + knob, 40 * u));
            }
            else if (touch.Scheme == SteeringScheme.Buttons)
            {
                Pedal(ButtonRect(0), Icon.Left, touch.IsHeld(TouchZone.Left), 0.52f);
                Pedal(ButtonRect(1), Icon.Right, touch.IsHeld(TouchZone.Right), 0.52f);
                Hint("Руль", new Rectangle(_safe.X, ButtonRect(0).Y - 46 * u, 336 * u, 40 * u));
            }
            else
            {
                float cx = _safe.X + 70 * u, cy = _safe.Bottom - 70 * u;
                _theme.Draw(Icon.Disc, new Rectangle(cx - 46 * u, cy - 46 * u, 92 * u, 92 * u), quiet);
                Render2D.PushTransform(Matrix3x3.Translation2D(-cx, -cy) * Matrix3x3.RotationZ((float)_world.Car.Steering.Filtered * 1.6f) * Matrix3x3.Translation2D(cx, cy));
                _theme.Draw(Icon.Wheel, new Rectangle(cx - 34 * u, cy - 34 * u, 68 * u, 68 * u), new Color(1, 1, 1, 0.8f));
                Render2D.PopTransform();
                Hint("Наклоняй телефон", new Rectangle(_safe.X, cy - 98 * u, 260 * u, 40 * u));
            }
            if (!_input.AutoThrottle)
            {
                Pedal(GasRect, Icon.Gas, touch.IsHeld(TouchZone.Gas), 0.62f);
                Hint("Газ", new Rectangle(GasRect.X, GasRect.Y - 46 * u, GasRect.Width, 40 * u));
            }
            Pedal(BrakeRect, Icon.Brake, touch.IsHeld(TouchZone.Brake), 0.62f);
            if (_world.Car.Telemetry.Stuck)
                DrawReverseHint();
            else
                Hint("Тормоз", new Rectangle(BrakeRect.X, BrakeRect.Y - 46 * u, BrakeRect.Width, 40 * u));
        }

        private void Pedal(Rectangle rect, Icon icon, bool held, float share)
        {
            _theme.Panel(rect, held ? new Color(Theme.Taxi.R, Theme.Taxi.G, Theme.Taxi.B, 0.88f) : new Color(0.05f, 0.06f, 0.07f, 0.36f), 26);
            float side = Mathf.Min(rect.Width, rect.Height) * share;
            _theme.Draw(icon, new Rectangle(rect.Center.X - side * 0.5f, rect.Center.Y - side * 0.5f, side, side), held ? Theme.Ink : new Color(1, 1, 1, 0.78f));
        }

        /// <summary>Машина упёрлась: подсказывает единственный способ выехать и подсвечивает педаль.</summary>
        private void DrawReverseHint()
        {
            float u = _theme.Unit, pulse = 0.5f + 0.5f * Mathf.Sin(_time * 7);
            var rect = BrakeRect;
            _theme.Panel(rect, new Color(Theme.Taxi.R, Theme.Taxi.G, Theme.Taxi.B, 0.15f + 0.35f * pulse), 26);
            var box = new Rectangle(rect.Right - 300 * u, rect.Y - 66 * u, 300 * u, 50 * u);
            if (!_input.AutoThrottle)
                box.X = GasRect.X - 12 * u - box.Width; // не заезжаем на педаль газа
            _theme.Panel(box, new Color(0.05f, 0.06f, 0.07f, 0.72f), 18);
            _theme.Text("Держи тормоз: назад", box, 21, Theme.Taxi, TextAlignment.Center);
        }

        private void Hint(string text, Rectangle rect)
        {
            if (Hints)
                _theme.Text(text, rect, 21, Theme.White, TextAlignment.Center, false, true);
        }

        private void DrawCountdown()
        {
            if (Countdown <= 0)
                return;
            int n = (int)Mathf.Ceil(Countdown);
            float pulse = 1 + 0.25f * Mathf.Pow(Countdown % 1, 3);
            var at = new Float2(_safe.X + _safe.Width * 0.5f, Height * 0.28f);
            Theme.BeginScale(at, pulse * 1.3f);
            _theme.Number(n, at, 104, Theme.Taxi, 0.5f, false, true);
            Theme.EndScale();
        }

        private void OnOvertaken(OvertakeEvent e)
        {
            _toasts[_nextToast] = new Toast { On = true, Points = e.Points, Multiplier = e.Multiplier, Close = e.Close, Weave = e.Weave };
            _nextToast = (_nextToast + 1) % _toasts.Length;
            // Прежние сообщения уходят быстрее, чтобы не накладываться
            for (int i = 0; i < _toasts.Length; i++)
                if (_toasts[i].On && _toasts[i].Age > 0)
                    _toasts[i].Age = Mathf.Max(_toasts[i].Age, ToastLife * 0.55f);
        }
    }
}
