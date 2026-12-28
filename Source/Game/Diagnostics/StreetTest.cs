using FlaxEngine;
using Shashki.Core;
using Shashki.Road;

namespace Shashki.Diagnostics
{
    /// <summary>Тестовая сцена улицы: настоящее кольцо сегментов на дистанции <c>-at=метры</c> с начальным числом <c>-seed=</c>.</summary>
    public sealed class StreetTest : Script
    {
        private RoadView _view;

        /// <inheritdoc />
        public override void OnStart()
        {
            double s = LaunchArgs.Number("at", 0) * Units.CmPerMeter;
            _view = new RoadView(Actor.Parent, new RoadSpec().Validate(), (ulong)LaunchArgs.Number("seed", 7), 7, 1);
            _view.SetOrigin(s);
            _view.Reset(s);
        }

        /// <inheritdoc />
        public override void OnDestroy() => _view?.Dispose();
    }
}
