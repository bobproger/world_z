using FlaxEngine;

namespace Shashki.Diagnostics
{
    /// <summary>Снимок тестовой сцены по ключу <c>-shot=путь.png</c>. Стоит только в сценах Content/Test.</summary>
    public sealed class ProbeCapture : Script
    {
        /// <summary>Сколько кадров ждать: тени, зонд неба и потоковая загрузка должны устояться.</summary>
        public int WarmupFrames = 40;

        private string _path;
        private int _frame;

        /// <inheritdoc />
        public override void OnStart()
        {
            _path = LaunchArgs.Get("shot");
            Enabled = _path != null;
        }

        /// <inheritdoc />
        public override void OnUpdate()
        {
            _frame++;
            if (_frame == WarmupFrames)
                Screenshot.Capture(_path);
            else if (_frame == WarmupFrames + 12)
                Engine.RequestExit();
        }
    }
}
