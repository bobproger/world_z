using System;
using FlaxEngine;
using FlaxEngine.GUI;
using Shashki.Core;
using Shashki.Session;
using Shashki.UI;

namespace Shashki.Diagnostics
{
    /// <summary>
    /// Измерения поверх игры: ключ <c>-diag</c> или <c>-diag=файл.csv</c>. Время кадра, логики, физики, отрисовки CPU и GPU, треугольники,
    /// вызовы, память, машины. Раз в 10 с строка уходит в журнал и в файл. В обычной игре панели нет.
    /// </summary>
    public sealed class DiagnosticsPanel : ContainerControl
    {
        private const float Period = 10;
        private readonly Theme _theme;
        private readonly GameRoot _game;
        private readonly FrameStats _frames = new(4096), _gpu = new(4096), _logic = new(4096), _draw = new(4096);
        private readonly string _file;
        private string _text = "";
        private double _last;
        private float _time, _next = 1, _write = Period;

        /// <summary>Создаёт панель и включает профилировщик движка.</summary>
        public DiagnosticsPanel(Theme theme, GameRoot game, string file)
        {
            _theme = theme;
            _game = game;
            _file = file;
            AutoFocus = false;
            ProfilingTools.Enabled = true;
            if (!string.IsNullOrEmpty(_file))
                System.IO.File.WriteAllText(_file, "time_s,phase,frames,frame_mean_ms,frame_median_ms,frame_p95_ms,frame_p99_ms,frame_max_ms,gpu_median_ms,gpu_p95_ms,update_median_ms,update_p95_ms,drawcpu_median_ms,drawcpu_p95_ms,triangles,draw_calls,process_mb,gpu_mb,managed_mb,traffic,bodies,particles,distance_m,origin_shifts\n");
        }

        /// <inheritdoc />
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            var s = ProfilingTools.Stats;
            double now = Platform.TimeSeconds;
            float dt = _last > 0 ? (float)(now - _last) : 0;
            _last = now;
            _time += dt;
            _frames.Add(dt * 1000);
            _gpu.Add(s.DrawGPUTimeMs);
            _logic.Add(s.UpdateTimeMs);
            _draw.Add(s.DrawCPUTimeMs);
            if (_time < _next)
                return;
            _next = _time + 0.5f; // текст обновляется дважды в секунду: измерение не должно само создавать мусор каждый кадр
            var f = _frames.Summarize();
            var g = _gpu.Summarize();
            var u = _logic.Summarize();
            var d = _draw.Summarize();
            var w = _game.World;
            const double mb = 1.0 / 1048576;
            double process = Environment.WorkingSet * mb, gpuMemory = s.MemoryGPU.Used * mb, managed = GC.GetTotalMemory(false) * mb;
            _text = FormattableString.Invariant($"кадр  {f.Median:F1} / p95 {f.P95:F1} / p99 {f.P99:F1} мс\nGPU  {g.Median:F1} / p95 {g.P95:F1} мс   рендер CPU {d.Median:F1} мс\nлогика  {u.Median:F1} / p95 {u.P95:F1} мс\n{s.DrawStats.Triangles / 1000} тыс. тр.   {s.DrawStats.DrawCalls} вызовов\nпамять  {process:F0} МБ, GPU {gpuMemory:F0}, C# {managed:F1}\nмашин {w.Traffic.ActiveCount}, тел {w.Bodies.LiveCount}, частиц {_game.Effects.Alive}\nмасштаб {_game.Quality.RenderScale:F2}, {_game.Quality.Level}, {GPUDevice.Instance.RendererType}");
            if (_time < _write)
                return;
            _write = _time + Period;
            var line = FormattableString.Invariant($"{_time:F1},{_game.State.Phase},{f.Count},{f.Mean:F2},{f.Median:F2},{f.P95:F2},{f.P99:F2},{f.Max:F2},{g.Median:F2},{g.P95:F2},{u.Median:F2},{u.P95:F2},{d.Median:F2},{d.P95:F2},{s.DrawStats.Triangles},{s.DrawStats.DrawCalls},{process:F1},{gpuMemory:F1},{managed:F2},{w.Traffic.ActiveCount},{w.Bodies.LiveCount},{_game.Effects.Alive},{w.Score.DistanceCm / 100:F0},{w.OriginShifts}");
            GameLog.Info("DIAG " + line);
            if (!string.IsNullOrEmpty(_file))
                System.IO.File.AppendAllText(_file, line + "\n");
            _frames.Clear();
            _gpu.Clear();
            _logic.Clear();
            _draw.Clear();
        }

        /// <inheritdoc />
        public override void Draw()
        {
            float u = _theme.Unit;
            var box = new Rectangle(Width * 0.5f - 230 * u, 150 * u, 460 * u, 190 * u);
            _theme.Panel(box, new Color(0, 0, 0, 0.66f), 12);
            _theme.Text(_text, new Rectangle(box.X + 16 * u, box.Y + 8 * u, box.Width - 32 * u, box.Height - 16 * u), 18, Theme.White);
            base.Draw();
        }
    }
}
