using System;
using System.Globalization;
using FlaxEngine;

namespace Shashki.Diagnostics
{
    /// <summary>
    /// Снимает кадры запущенной игры с заданных точек и завершает её.
    /// Ключи: <c>-shots=папка -views=имя:глазX,Y,Z:цельX,Y,Z:угол;...</c>. Без <c>-shots</c> камера стоит на месте.
    /// <c>-hide=Шар,Плоскость</c> прячет объекты сцены.
    /// </summary>
    public sealed class ShotCamera : Script
    {
        /// <summary>Кадры ожидания перед первым снимком: догрузка текстур и уровней детализации.</summary>
        public int WarmupFrames = 45;
        /// <summary>Точки, если ключ <c>-views</c> не задан.</summary>
        public string DefaultViews = "q:330,150,520:0,62,20:30";

        private Camera _camera;
        private string _folder, _capture;
        private string[] _views;
        private int _frame, _view = -1, _next, _captureAt;

        /// <inheritdoc />
        public override void OnStart()
        {
            _camera = Actor.As<Camera>();
            _folder = LaunchArgs.Get("shots");
            _views = (LaunchArgs.Get("views") ?? DefaultViews).Split(';');
            _next = WarmupFrames;
            foreach (var name in (LaunchArgs.Get("hide") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var actor = Actor.Scene.FindActor(name) ?? throw new ArgumentException("-hide: в сцене нет объекта '" + name + "'");
                actor.IsActive = false;
            }
        }

        /// <inheritdoc />
        public override void OnUpdate()
        {
            if (_folder == null || ++_frame < _next)
                return;
            if (++_view == _views.Length)
            {
                Engine.RequestExit();
                return;
            }
            var parts = _views[_view].Split(':');
            if (parts.Length != 4)
                throw new FormatException("Ожидалось имя:X,Y,Z:X,Y,Z:угол вместо '" + _views[_view] + "'");
            var eye = Vector(parts[1]);
            _camera.Position = eye;
            _camera.Direction = Float3.Normalize(Vector(parts[2]) - eye);
            _camera.FieldOfView = float.Parse(parts[3], CultureInfo.InvariantCulture);
            _capture = parts[0];
            _captureAt = _frame + 6;
            _next = _frame + 14;
        }

        /// <inheritdoc />
        public override void OnLateUpdate()
        {
            if (_capture == null || _frame < _captureAt)
                return;
            Screenshot.Capture(_folder + "/" + _capture + ".png");
            _capture = null;
        }

        private static Float3 Vector(string text)
        {
            var p = text.Split(',');
            if (p.Length != 3)
                throw new FormatException("Ожидалось X,Y,Z вместо '" + text + "'");
            return new Float3(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture));
        }
    }
}
