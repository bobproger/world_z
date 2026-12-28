using System;
using System.Globalization;
using FlaxEngine;
using Shashki.Vehicle;

namespace Shashki.Diagnostics
{
    /// <summary>
    /// Нейтральная сцена для проверки моделей и материалов: герой, шар и плоскость с тем же материалом краски.
    /// Ключи: <c>-shots=папка -views=имя:глазX,Y,Z:цельX,Y,Z:угол;...</c>, <c>-car=hero|hatch|sedan|cross|van</c>, <c>-cabin</c>.
    /// </summary>
    public sealed class Studio : Script
    {
        /// <summary>Кадры ожидания перед первым снимком.</summary>
        public int WarmupFrames = 45;

        private HeroVisual _hero;
        private Camera _camera;
        private string _folder;
        private string[] _views;
        private int _frame, _view = -1, _next;

        /// <inheritdoc />
        public override void OnStart()
        {
            _camera = Actor.As<Camera>();
            _folder = LaunchArgs.Get("shots");
            _views = (LaunchArgs.Get("views") ?? "q:330,150,520:0,62,20:30").Split(';');
            var car = LaunchArgs.Get("car") ?? "hero";
            if (car == "hero")
            {
                _hero = new HeroVisual(Actor.Parent, GameLayers.Default);
                _hero.SetGauges(87, 3200);
                _hero.SetCabinView(LaunchArgs.Has("cabin"));
                if (LaunchArgs.Has("brake"))
                    _hero.SetLamps(new CarLamps { Brake = 1, Daytime = 1, Tail = 0.5f, Left = 1 });
            }
            else
            {
                new StaticModel { Model = GameAssets.Load<Model>("Game/Cars/car_" + car), Parent = Actor.Parent };
            }
            _next = WarmupFrames;
        }

        /// <inheritdoc />
        public override void OnUpdate()
        {
            if (_folder == null || ++_frame < _next)
                return;
            _view++;
            if (_view == _views.Length)
            {
                Engine.RequestExit();
                return;
            }
            var parts = _views[_view].Split(':');
            var eye = Vector(parts[1]);
            _camera.Position = eye;
            _camera.Direction = Float3.Normalize(Vector(parts[2]) - eye);
            _camera.FieldOfView = float.Parse(parts[3], CultureInfo.InvariantCulture);
            _camera.NearPlane = 5;
            _next = _frame + 14;
            Scripting.InvokeOnUpdate(() => { });
            _capture = parts[0];
            _captureAt = _frame + 6;
        }

        private string _capture;
        private int _captureAt;

        /// <inheritdoc />
        public override void OnLateUpdate()
        {
            if (_capture == null || _frame < _captureAt)
                return;
            Screenshot.Capture(_folder + "/" + _capture + ".png");
            _capture = null;
        }

        /// <inheritdoc />
        public override void OnDestroy() => _hero?.Dispose();

        private static Float3 Vector(string text)
        {
            var p = text.Split(',');
            if (p.Length != 3)
                throw new FormatException("Ожидалось X,Y,Z вместо '" + text + "'");
            return new Float3(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture));
        }
    }
}
