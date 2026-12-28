using System;
using FlaxEngine;
using Shashki.Core;

namespace Shashki.Rendering
{
    /// <summary>Уровни графики. Меняют только стоимость кадра: физика, поток и очки одинаковы на всех.</summary>
    public sealed class QualityControl
    {
        private readonly DirectionalLight _sun;
        private readonly PostFxVolume _post;
        private readonly ResolutionGovernor _governor;

        /// <summary>Запоминает солнце и постобработку сцены.</summary>
        /// <param name="scene">Сцена заезда.</param>
        /// <param name="adaptive">Снижать разрешение картинки, если телефон не держит частоту кадров.</param>
        public QualityControl(Scene scene, bool adaptive)
        {
            if (adaptive)
                _governor = new ResolutionGovernor(1000.0 / Math.Max(Time.DrawFPS, 24), 0.6);
            _sun = scene.GetChild<DirectionalLight>();
            _post = scene.GetChild<PostFxVolume>();
        }

        /// <summary>Применённый уровень.</summary>
        public GraphicsQualityLevel Level { get; private set; } = GraphicsQualityLevel.High;

        /// <summary>Применялся ли уровень хоть раз.</summary>
        public bool Applied { get; private set; }

        /// <summary>Доля разрешения трёхмерной картинки; интерфейс всегда в полном.</summary>
        public float RenderScale { get; private set; } = 1;

        /// <summary>Переключает уровень на ходу.</summary>
        public void Apply(GraphicsQualityLevel level)
        {
            Level = level;
            Applied = true;
            bool low = level == GraphicsQualityLevel.Low, high = level == GraphicsQualityLevel.High;
            RenderScale = low ? 0.70f : high ? 1.0f : 0.85f;
            _governor?.Reset(RenderScale);
            ApplyScale();
            Graphics.ShadowsQuality = low ? Quality.Low : Quality.Medium;
            Graphics.ShadowMapsQuality = low ? Quality.Low : high ? Quality.High : Quality.Medium;
            Graphics.AAQuality = high ? Quality.High : Quality.Medium;
            Graphics.SSAOQuality = Quality.Low;
            Graphics.VolumetricFogQuality = Quality.Low;
            if (_sun)
            {
                _sun.ShadowsDistance = low ? 4000 : high ? 9000 : 6500;
                _sun.CascadeCount = low ? 1 : high ? 3 : 2;
            }
            if (_post)
            {
                var ao = _post.AmbientOcclusion;
                ao.Enabled = high;
                _post.AmbientOcclusion = ao;
                var bloom = _post.Bloom;
                bloom.Enabled = !low;
                _post.Bloom = bloom;
            }
        }

        /// <summary>Учитывает длину кадра заезда и при нехватке мощности меняет разрешение картинки.</summary>
        public void Measure(double seconds, bool driving)
        {
            if (_governor == null)
                return;
            if (!driving)
            {
                _governor.Interrupt();
                return;
            }
            if (!_governor.Add(seconds * 1000))
                return;
            RenderScale = (float)_governor.Scale;
            ApplyScale();
            GameLog.Info(FormattableString.Invariant($"Разрешение картинки {RenderScale:F2}"));
        }

        private void ApplyScale()
        {
            var task = MainRenderTask.Instance;
            if (task != null)
                task.RenderingPercentage = RenderScale;
        }
    }
}
