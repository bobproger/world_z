using System;
using System.Collections.Generic;
using System.Globalization;
using FlaxEngine;
using FlaxEngine.GUI;
using Shashki.Core;
using Shashki.Session;

namespace Shashki.Diagnostics
{
    /// <summary>
    /// Проверки настоящей игры по ключам запуска. Без ключа <c>-play=</c> ничего не делает.
    /// <c>-play=0.5:play;4:shot,name;9:pause;...</c> - действия по времени игры в секундах; <c>-pilot=км/ч</c> сажает за руль автопилот;
    /// <c>-loop</c> - начинать заезд заново после каждой аварии; <c>-size=1600x720</c>, <c>-quality=Low|Medium|High</c>, <c>-view=Chase|Hood|Cabin</c>;
    /// <c>-film=папка -fps=30</c> пишет каждый кадр с постоянным шагом.
    /// </summary>
    public sealed class PlayTest : Script
    {
        private readonly List<(double Time, string Action, string Value)> _script = new();
        private GameRoot _game;
        private Autopilot _pilot;
        private string _folder, _film;
        private double _time, _frame;
        private int _next, _shot, _stops, _hits;
        private double _hitShot;
        private bool _stuck;
        private Float2 _size;

        private bool _loop;
        private CameraTrack _track;
        private double _again;
        private int _runs;

        /// <inheritdoc />
        public override void OnStart()
        {
            _game = Actor.GetScript<GameRoot>();
            var script = LaunchArgs.Get("play");
            _folder = LaunchArgs.Get("shots") ?? ".";
            _film = LaunchArgs.Get("film");
            if (LaunchArgs.Has("step") || _film != null)
                _game.FixedFrame = _frame = 1.0 / LaunchArgs.Number("fps", 30);
            _game.SeedOverride = (ulong)LaunchArgs.Number("seed", 0);
            if (LaunchArgs.Has("pilot"))
                _game.Driver = _pilot = new Autopilot(_game.World, LaunchArgs.Number("pilot", 120)) { Mode = LaunchArgs.Get("pilotmode") };
            _loop = _game.IgnoreFocus = LaunchArgs.Has("loop");
            _game.DriverSetsRecords = LaunchArgs.Has("pilotrecord") && LaunchArgs.Get("save") != null;
            if (LaunchArgs.Has("hitshots"))
                _game.World.Hit += (report, _, _, _) =>
                {
                    if (report.Class >= ImpactClass.Light && _hits < 4 && _time > _hitShot)
                        _hitShot = _time + 0.4; // вмятина уже видна, искры ещё летят
                };
            if (LaunchArgs.Get("track") is { } track)
                _track = new CameraTrack(_game, track);
            var size = LaunchArgs.Get("size")?.Split('x');
            if (size != null)
                Screen.Size = _size = new Float2(int.Parse(size[0]), int.Parse(size[1]));
            if (Enum.TryParse<GraphicsQualityLevel>(LaunchArgs.Get("quality"), true, out var level))
            {
                _game.Save.Settings.Quality = level;
                _game.ApplySettings();
            }
            if (Enum.TryParse<CameraMode>(LaunchArgs.Get("view"), true, out var view))
            {
                _game.Save.Settings.Camera = view;
                _game.ApplySettings();
            }
            if (script == null)
            {
                Enabled = size != null;
                return;
            }
            ProfilingTools.Enabled = true;
            foreach (var item in script.Split(';'))
            {
                var parts = item.Split(':');
                var action = parts[1].Split(',');
                _script.Add((double.Parse(parts[0], CultureInfo.InvariantCulture), action[0], action.Length > 1 ? action[1] : null));
            }
        }

        /// <inheritdoc />
        public override void OnLateUpdate()
        {
            _time += _frame > 0 ? _frame : Time.UnscaledDeltaTime;
            // Окно X11 иногда не сообщает интерфейсу о смене размера из кода: событие приходит, когда движок уже запомнил новый размер
            if (_size.X > 0 && Screen.Size == _size && RootControl.GameRoot.Size != _size / Platform.DpiScale)
                RootControl.GameRoot.Size = _size / Platform.DpiScale;
            // Длительная проверка: после аварии заезд начинается снова сам
            if (_loop && _game.State.Phase == SessionPhase.Results && _time > _again)
            {
                if (_again > 0)
                {
                    GameLog.Info("LOOP " + ++_runs);
                    _game.Play();
                }
                _again = _again > 0 ? 0 : _time + 3;
            }
            _track?.Add(_time);
            if (_hitShot > 0 && _time >= _hitShot)
            {
                _hitShot = 0;
                Screenshot.Capture(_folder + "/hit_" + ++_hits + ".png");
            }
            if (_game.World.Car.Telemetry.Stuck != _stuck)
            {
                _stuck = !_stuck;
                GameLog.Info(FormattableString.Invariant($"STUCK {_stuck} t={_time:F1}"));
                Report();
                if (_stuck && _folder != null && _stops++ < 6)
                    Screenshot.Capture(_folder + "/stuck_" + _stops + ".png");
            }
            if (_film != null)
                Screenshot.Capture(_film + "/" + (_shot++).ToString("D5") + ".png");
            while (_next < _script.Count && _time >= _script[_next].Time)
                Run(_script[_next++]);
        }

        private void Run((double Time, string Action, string Value) item)
        {
            GameLog.Info(FormattableString.Invariant($"PLAY {item.Time:F2} {item.Action} {item.Value}"));
            switch (item.Action)
            {
            case "play": _game.Play(); break;
            case "pause": _game.Pause(); break;
            case "resume": _game.Resume(); break;
            case "menu": _game.ToMenu(); break;
            case "camera": _game.NextCamera(); break;
            case "settings": _game.OpenSettings(item.Value != "off"); break;
            case "mode": _pilot.Mode = item.Value; break;
            case "speed": _pilot.SpeedKmh = double.Parse(item.Value, CultureInfo.InvariantCulture); break;
            case "shot": Screenshot.Capture(_folder + "/" + item.Value + ".png"); break;
            case "state": Report(); break;
            case "census": Census(); break;
            case "passes": Passes(); break;
            case "freeze": _game.FixedFrame = item.Value == "off" ? _frame : 1e-6; break;
            case "post": SetPost(item.Value != "off"); break;
            case "exit": _track?.Save(); Engine.RequestExit(); break;
            default: throw new ArgumentException("Неизвестное действие " + item.Action);
            }
        }

        /// <summary>Кадры для сравнения: без AO, bloom, сглаживания и тональной кривой видно, что эти эффекты ничего не прячут.</summary>
        private static void SetPost(bool on)
        {
            const ViewFlags Post = ViewFlags.AO | ViewFlags.Bloom | ViewFlags.AntiAliasing | ViewFlags.ToneMapping | ViewFlags.CameraArtifacts | ViewFlags.LensFlares | ViewFlags.CustomPostProcess;
            var task = MainRenderTask.Instance;
            task.ViewFlags = on ? task.ViewFlags | Post : task.ViewFlags & ~Post;
        }

        /// <summary>Сколько треугольников даёт каждая модель в кадре: тот же выбор уровня, что в RenderTools::ComputeModelLOD.</summary>
        private void Census()
        {
            var view = MainRenderTask.Instance.View;
            var projection = view.Projection;
            float multiple = 0.5f * Mathf.Max(projection.M11, projection.M22);
            var frustum = _game.View.Frustum;
            var sums = new Dictionary<string, (long Tris, int Count)>();
            long total = 0;
            foreach (var actor in Level.GetActors<StaticModel>(true))
            {
                var sphere = actor.Sphere;
                if (!actor.Model || (actor.DrawModes & DrawPass.GBuffer) == 0 || !frustum.Intersects(ref sphere))
                    continue;
                var lods = actor.Model.LODs;
                float size = multiple * (float)sphere.Radius / Mathf.Max(1, (float)Vector3.Distance(sphere.Center, _game.View.Position));
                int lod = lods.Length - 1;
                while (lod > 0 && lods[lod].ScreenSize * 0.5f < size)
                    lod--;
                if (actor.ForcedLOD >= 0)
                    lod = Mathf.Min(actor.ForcedLOD, lods.Length - 1);
                int tris = 0;
                foreach (var mesh in lods[lod].Meshes)
                    tris += mesh.TriangleCount;
                var key = System.IO.Path.GetFileNameWithoutExtension(actor.Model.Path) + "/" + lod;
                sums.TryGetValue(key, out var old);
                sums[key] = (old.Tris + tris, old.Count + 1);
                total += tris;
            }
            GameLog.Info("CENSUS total " + total);
            foreach (var pair in System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(sums, p => p.Value.Tris), 26))
                GameLog.Info("CENSUS " + pair.Key + " x" + pair.Value.Count + " = " + pair.Value.Tris);
        }

        /// <summary>Время и нагрузка проходов видеокарты в этом кадре.</summary>
        private static unsafe void Passes()
        {
            foreach (var e in ProfilingTools.EventsGPU)
                if (e.Time >= 0.05f)
                    GameLog.Info(FormattableString.Invariant($"PASS {e.Depth}|{new string(e.Name)}|{e.Time:F2}|{e.Stats.DrawCalls}|{e.Stats.Triangles}"));
        }

        private void Report()
        {
            var w = _game.World;
            var stats = ProfilingTools.Stats;
            var gpu = stats.DrawStats;
            GameLog.Info(FormattableString.Invariant($"STATE phase={_game.State.Phase} score={w.Score.Total} overtakes={w.Score.Overtakes} chain={w.Score.Chain} dist={w.Score.DistanceCm / 100:F0} m speed={w.Car.Telemetry.SpeedKmh:F1} x={w.Player.X:F0} damage={w.Judge.DamageFraction:F2} traffic={w.Traffic.ActiveCount} bodies={w.Bodies.LiveCount} shifts={w.OriginShifts} steps={w.Steps} tris={gpu.Triangles} draws={gpu.DrawCalls} gpu={stats.DrawGPUTimeMs:F1} ms particles={_game.Effects.Alive} voices={_game.Sound.Voices}"));
        }
    }
}
