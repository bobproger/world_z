using System;
using FlaxEngine;
using Shashki.Core;
using Shashki.Platforms;

namespace Shashki.Controls
{
    /// <summary>
    /// Собирает управление с экрана, клавиатуры и геймпада. Касания приходят событиями движка и попадают в зоны <see cref="TouchControls"/>;
    /// мышь на компьютере ведёт себя как один палец. При паузе, потере фокуса и отключении всё отпускается.
    /// </summary>
    public sealed class PlayerInput : IInputSource, IDisposable
    {
        private const int MouseId = 1000;
        private readonly TouchControls _touch = new();
        private double _keySteer;
        private readonly IDevice _device;
        private bool _mouse, _subscribed, _tracking;

        /// <summary>Создаёт управление. Датчик наклона берётся у телефона.</summary>
        public PlayerInput(IDevice device) => _device = device;

        /// <summary>Зоны экрана, схема и ползунок - для отрисовки и настройки.</summary>
        public TouchControls Touch => _touch;

        /// <summary>Меняет способ руления. Наклон без датчика заменяется ползунком: иначе машина осталась бы без руля.</summary>
        public void SetScheme(SteeringScheme scheme)
        {
            _touch.SetScheme(scheme == SteeringScheme.Tilt && !_device.HasTilt ? SteeringScheme.Slider : scheme);
            TrackTilt();
        }

        /// <summary>Держать газ автоматически, пока не нажат тормоз.</summary>
        public bool AutoThrottle { get; set; }

        /// <summary>Нажата ли кнопка паузы на клавиатуре, геймпаде или системная «Назад».</summary>
        public static bool PausePressed => Input.GetKeyDown(KeyboardKeys.Escape) || Input.GetKeyDown(KeyboardKeys.P) || Input.GetGamepadButtonDown(InputGamepadIndex.All, GamepadButton.Start);

        /// <summary>Нажата ли смена камеры на клавиатуре или геймпаде.</summary>
        public static bool CameraPressed => Input.GetKeyDown(KeyboardKeys.C) || Input.GetGamepadButtonDown(InputGamepadIndex.All, GamepadButton.Y);

        /// <summary>Начинает принимать касания.</summary>
        public void Enable()
        {
            if (_subscribed)
                return;
            _subscribed = true;
            TrackTilt();
            Input.TouchDown += OnTouchDown;
            Input.TouchMove += OnTouchMove;
            Input.TouchUp += OnTouchUp;
            Input.MouseDown += OnMouseDown;
            Input.MouseMove += OnMouseMove;
            Input.MouseUp += OnMouseUp;
        }

        /// <summary>Перестаёт принимать касания и отпускает всё.</summary>
        public void Disable()
        {
            Release();
            if (!_subscribed)
                return;
            _subscribed = false;
            TrackTilt();
            Input.TouchDown -= OnTouchDown;
            Input.TouchMove -= OnTouchMove;
            Input.TouchUp -= OnTouchUp;
            Input.MouseDown -= OnMouseDown;
            Input.MouseMove -= OnMouseMove;
            Input.MouseUp -= OnMouseUp;
        }

        /// <inheritdoc />
        public DriverInput Read(double dt)
        {
            if (_tracking)
                _touch.SetTilt(_device.ReadTilt());
            var result = _touch.Read(dt);
            double keys = (Down(KeyboardKeys.D, KeyboardKeys.ArrowRight) ? 1 : 0) - (Down(KeyboardKeys.A, KeyboardKeys.ArrowLeft) ? 1 : 0);
            _keySteer += Math.Clamp(keys - _keySteer, -7 * dt, 7 * dt);
            double pad = TouchControls.DeadZone(Input.GetGamepadAxis(InputGamepadIndex.All, GamepadAxis.LeftStickX), 0.12);
            result.Steer += _keySteer + pad;
            result.Throttle = Math.Max(result.Throttle, Math.Max(Down(KeyboardKeys.W, KeyboardKeys.ArrowUp) ? 1 : 0, Input.GetGamepadAxis(InputGamepadIndex.All, GamepadAxis.RightTrigger)));
            result.Brake = Math.Max(result.Brake, Math.Max(Down(KeyboardKeys.S, KeyboardKeys.ArrowDown) || Input.GetKey(KeyboardKeys.Spacebar) ? 1 : 0, Input.GetGamepadAxis(InputGamepadIndex.All, GamepadAxis.LeftTrigger)));
            if (AutoThrottle && result.Brake < 0.05)
                result.Throttle = 1;
            return result.Clamped();
        }

        /// <inheritdoc />
        public void Release()
        {
            _touch.Release();
            _keySteer = 0;
            _mouse = false;
        }

        /// <inheritdoc />
        public void Dispose() => Disable();

        /// <summary>Датчик работает только во время заезда с управлением наклоном.</summary>
        private void TrackTilt()
        {
            bool wanted = _subscribed && _touch.Scheme == SteeringScheme.Tilt;
            if (wanted == _tracking)
                return;
            _tracking = wanted;
            _device.TrackTilt(wanted);
        }

        private static bool Down(KeyboardKeys a, KeyboardKeys b) => Input.GetKey(a) || Input.GetKey(b);

        private void OnTouchDown(Float2 p, int id) => _touch.Down(id, p.X, p.Y);
        private void OnTouchMove(Float2 p, int id) => _touch.Move(id, p.X, p.Y);
        private void OnTouchUp(Float2 p, int id) => _touch.Up(id);

        private void OnMouseDown(Float2 p, MouseButton button)
        {
            if (button != MouseButton.Left)
                return;
            _mouse = true;
            _touch.Down(MouseId, p.X, p.Y);
        }

        private void OnMouseMove(Float2 p)
        {
            if (_mouse)
                _touch.Move(MouseId, p.X, p.Y);
        }

        private void OnMouseUp(Float2 p, MouseButton button)
        {
            if (button != MouseButton.Left || !_mouse)
                return;
            _mouse = false;
            _touch.Up(MouseId);
        }
    }
}
