using FlaxEngine;
using Shashki.Vehicle;

namespace Shashki.Diagnostics
{
    /// <summary>
    /// Нейтральная сцена для проверки моделей и материалов: машина рядом с шаром и плоскостью из того же материала краски.
    /// Ключи: <c>-car=hero|hatch|sedan|cross|van</c>, <c>-cabin</c>, <c>-brake</c>; точки съёмки - у <see cref="ShotCamera"/>.
    /// </summary>
    public sealed class Studio : Script
    {
        private HeroVisual _hero;

        /// <inheritdoc />
        public override void OnStart()
        {
            var car = LaunchArgs.Get("car") ?? "hero";
            if (car != "hero")
            {
                new StaticModel { Model = GameAssets.Load<Model>("Game/Cars/car_" + car), Parent = Actor.Parent };
                return;
            }
            _hero = new HeroVisual(Actor.Parent, GameLayers.Default);
            _hero.SetGauges(87, 3200);
            _hero.SetCabinView(LaunchArgs.Has("cabin"));
            if (LaunchArgs.Has("brake"))
                _hero.SetLamps(new CarLamps { Brake = 1, Daytime = 1, Tail = 0.5f, Left = 1 });
        }

        /// <inheritdoc />
        public override void OnDestroy() => _hero?.Dispose();
    }
}
