using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Kotd.Game
{
    /// <summary>
    /// Плавность важнее чёткости: когда телефон не успевает, мир рисуется в меньшем числе точек, а надписи и кнопки остаются чёткими.
    /// Если это не помогло, дело не в картинке: чёткость возвращается, а кадры идут ровными тридцатью вместо рваных сорока.
    /// </summary>
    public sealed class Pace
    {
        const float Window = 2f;
        static readonly float[] Steps = { 1f, 0.88f, 0.77f, 0.68f, 0.6f };
        float _time, _before, _good, _patience = 25f, _rest;
        int _frames, _step, _asked;
        bool _probing;
        /// <summary>Доля точек от выбранного качества.</summary>
        public float Scale => Steps[_step];
        /// <summary>Доля дальности живого луга: когда телефон не успевает, трава отступает раньше, чем лес и враги.</summary>
        public static float Lush { get; private set; } = 1f;
        /// <summary>Сменили качество или частоту: всё сначала.</summary>
        public void Reset(LodProfile p, int asked)
        {
            _step = 0; _time = _good = _rest = 0f; _frames = 0; _patience = 25f; _probing = false; _asked = Mathf.Max(30, asked);
            Application.targetFrameRate = _asked;
            Set(p);
        }

        public void Tick(float real, LodProfile p)
        {
            // Долгий кадр — загрузка или возвращение в игру, по нему не судят.
            if (real > 0.25f) { _time = 0f; _frames = 0; return; }
            _time += real; _frames++;
            if (_time < Window) return;
            float mean = _time / _frames, budget = 1f / Application.targetFrameRate;
            _time = 0f; _frames = 0;
            Judge(mean, budget, p);
        }

        void Judge(float mean, float budget, LodProfile p)
        {
            if (_probing)
            {
                _probing = false;
                // Точек меньше, а быстрее не стало: упирается процессор.
                if (mean > _before * 0.96f)
                {
                    _step--; Set(p);
                    if (Application.targetFrameRate > 30 && mean > 1f / 46f) Application.targetFrameRate = 30;
                    _rest = 40f;
                    return;
                }
            }
            if (_rest > 0f) { _rest -= Window; return; }
            if (mean > budget * 1.14f)
            {
                _good = 0f;
                if (_step < Steps.Length - 1) { _before = mean; _step++; _probing = true; Set(p); }
                else if (Application.targetFrameRate > 30) { Application.targetFrameRate = 30; _rest = 60f; }
                return;
            }
            _good += Window;
            if (_good < _patience) return;
            _good = 0f;
            // Долго всё ровно: пробуем вернуть чёткость, но с каждым разом осторожнее.
            _patience = Mathf.Min(240f, _patience * 2f);
            if (_step > 0) { _step--; Set(p); }
            else if (Application.targetFrameRate < _asked) Application.targetFrameRate = _asked;
        }

        void Set(LodProfile p)
        {
            Lush = 1f - 0.15f * _step;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) urp.renderScale = p.RenderScale * Scale;
        }
    }
}
