using System;
using System.IO;
using FlaxEngine;
using FlaxEngine.GUI;
using Shashki.Controls;
using Shashki.Core;
using Shashki.Diagnostics;
using Shashki.Effects;
using Shashki.Platforms;
using Shashki.Rendering;
using Shashki.Sound;
using Shashki.UI;
using Shashki.View;

namespace Shashki.Session
{
    /// <summary>
    /// Точка сборки игры: создаёт системы, водит конечный автомат заезда и раздаёт время. Сама правил не содержит:
    /// физика и очки - в <see cref="RunWorld"/>, рисование экранов - в UI.
    /// </summary>
    public sealed class GameRoot : Script
    {
        private const double CruiseKmh = 70, CountdownRate = 1.35, CrashSeconds = 2.8, MaxFrame = 0.1, HoldBrake = 0.5; // сильнее половины педали стоящая машина поехала бы назад
        private const int StartLane = 2, MaxSteps = 7;

        private readonly SessionStateMachine _state = new();
        private RunWorld _world;
        private CameraRig _rig;
        private PlayerInput _input;
        private ParticlePool _particles;
        private ImpactFeedback _feedback;
        private QualityControl _quality;
        private MirrorView _mirror;
        private AudioRig _audio;
        private Theme _theme;
        private ContainerControl _ui;
        private Hud _hud;
        private MenuScreen _menu;
        private SettingsScreen _settings;
        private PauseScreen _pauseScreen;
        private ResultsScreen _results;
        private Curtain _curtain;
        private DiagnosticsPanel _panel;
        private IDevice _device;
        private SaveStore _store;
        private SaveData _save;
        private Float2 _layoutSize;
        private SafeInsets _layoutInsets;
        private double _accumulator, _countdown, _crashTime, _loadTime;
        private bool _settingsOpen, _settingsDirty, _focused, _starting, _ready;
        private double _bootTime, _lastTime;
        private int _streamPeak;
        private float _alpha;
        private ulong _seed;

        /// <summary>Сцена, к которой привязана камера игры.</summary>
        public Camera View;

        /// <summary>Состояние сессии для остальных систем.</summary>
        public ISessionState State => _state;
        /// <summary>Мир заезда: для проверок и диагностики.</summary>
        public RunWorld World => _world;
        /// <summary>Камера игры.</summary>
        public CameraRig Rig => _rig;
        /// <summary>Касания и клавиши.</summary>
        public PlayerInput Controls => _input;
        /// <summary>Настройки и рекорды.</summary>
        public SaveData Save => _save;
        /// <summary>Частицы: число живых видно в диагностике.</summary>
        public ParticlePool Effects => _particles;
        /// <summary>Звук игры.</summary>
        public AudioRig Sound => _audio;
        /// <summary>Уровень графики.</summary>
        public QualityControl Quality => _quality;
        /// <summary>Другой водитель вместо игрока. Такой заезд не идёт в рекорд.</summary>
        public IInputSource Driver;
        /// <summary>Засчитывать рекорды чужого водителя: только для проверки сохранений в отдельном файле.</summary>
        public bool DriverSetsRecords;
        /// <summary>Постоянная длина кадра для записи видео, с; 0 - настоящее время.</summary>
        public double FixedFrame;

        /// <summary>Длительные проверки: чужое окно, забравшее фокус, не останавливает заезд.</summary>
        public bool IgnoreFocus;
        /// <summary>Номер, из которого получается следующий заезд; 0 - случайный.</summary>
        public ulong SeedOverride;
        /// <summary>Сработала ли пауза от потери фокуса или долгого простоя.</summary>
        public int AutoPauses { get; private set; }

        /// <inheritdoc />
        public override void OnStart()
        {
            try
            {
                Build();
            }
            catch
            {
                Enabled = false; // причина уйдёт в журнал один раз, а не каждый кадр
                throw;
            }
        }

        private void Build()
        {
            GamePhysics.TakeControl();
            _device = DeviceFactory.Create();
            _store = new SaveStore(new DiskSaveFiles(), LaunchArgs.Get("save") ?? StringUtils.CombinePaths(Globals.ProductLocalFolder, "save.json"), message => GameLog.Warning(message));
            Directory.CreateDirectory(Path.GetDirectoryName(LaunchArgs.Get("save") ?? StringUtils.CombinePaths(Globals.ProductLocalFolder, "save.json"))!);
            _save = _store.Load(out var outcome);
            GameLog.Info("Сохранение: " + outcome);

            _world = new RunWorld(Actor.Parent, 7, 7);
            _rig = new CameraRig(View, _world);
            _input = new PlayerInput(_device);
            _particles = new ParticlePool(Actor.Parent);
            _world.Shifted += _particles.ShiftOrigin;
            _feedback = new ImpactFeedback(_world, _rig, _particles, _device, _save.Settings);
            _world.Hit += OnHit;
            _mirror = new MirrorView(_world.Hero);
            _audio = new AudioRig(Actor.Parent, View, _world, _rig, _save.Settings);
            _quality = new QualityControl(Scene, _device.AdaptiveResolution);
            BuildInterface();
            ApplySettings();
            _state.Changed += OnPhase;
            _focused = Engine.HasFocus;
            _state.Go(SessionPhase.Menu);
        }

        /// <inheritdoc />
        public override void OnUpdate()
        {
            // Движок урезает длину кадра до 0,1 с, поэтому настоящее время идёт с часов
            double now = Platform.TimeSeconds, real = _lastTime > 0 ? now - _lastTime : 0, dt = FixedFrame > 0 ? FixedFrame : Math.Min(real, MaxFrame);
            _lastTime = now;
            Arrange();
            WatchFocus(real);
            HandleKeys();
            UpdateLoading(dt);
            _quality.Measure(real, _state.Phase == SessionPhase.Running);

            // В меню и за экраном итогов улица живёт дальше, но очки там не идут
            double sim = 0;
            if (WorldRuns)
            {
                // После аварии короткое замедление: видно, что произошло
                double pace = _state.Phase == SessionPhase.Crashed && _crashTime < 0.55 ? 0.35 : 1;
                sim = dt * pace;
                _accumulator += sim;
                int steps = 0;
                while (_accumulator >= GamePhysics.Step && steps++ < MaxSteps && WorldRuns)
                {
                    _accumulator -= GamePhysics.Step;
                    Step();
                }
                if (_accumulator > GamePhysics.Step)
                    _accumulator %= GamePhysics.Step; // телефон не успевает: время замедляется, а не копит долг
            }
            _alpha = (float)Math.Clamp(_accumulator / GamePhysics.Step, 0, 1);
            Present(sim);
            _audio.Update((float)dt, _state.Phase, _hud.Countdown);
            bool closed = _state.Phase == SessionPhase.Loading || _starting || !_ready;
            _curtain.Alpha = Mathf.MoveTowards(_curtain.Alpha, closed ? 1 : 0, (float)dt * 4.5f);
        }

        /// <inheritdoc />
        public override void OnDestroy()
        {
            if (_world == null)
                return;
            SaveIfDirty();
            _state.Changed -= OnPhase;
            _input?.Dispose();
            _feedback?.Dispose();
            _mirror?.Dispose();
            _audio?.Dispose();
            _particles?.Dispose();
            _world.Dispose();
            _ui?.Dispose();
        }

        /// <summary>Начинает заезд из меню, паузы или итогов.</summary>
        public void Play()
        {
            if (!_starting && _state.CanGo(SessionPhase.Loading))
                _starting = true;
        }

        /// <summary>Ставит заезд на паузу. Повторный вызов ничего не меняет.</summary>
        public void Pause() => _state.Pause();

        /// <summary>Возвращает в заезд.</summary>
        public void Resume() => _state.Resume();

        /// <summary>Выход в главное меню.</summary>
        public void ToMenu()
        {
            if (_state.CanGo(SessionPhase.Menu))
                _state.Go(SessionPhase.Menu);
        }

        /// <summary>Следующий вид камеры; выбор запоминается.</summary>
        public void NextCamera()
        {
            _save.Settings.Camera = (CameraMode)(((int)_save.Settings.Camera + 1) % 3);
            _settingsDirty = true;
            ApplySettings();
        }

        /// <summary>Применяет настройки ко всем системам.</summary>
        public void ApplySettings()
        {
            var s = _save.Settings;
            _input.SetScheme(s.Scheme);
            _input.AutoThrottle = s.AutoThrottle;
            _world.Car.Steering.Sensitivity = s.Sensitivity;
            if (_rig.Mode != s.Camera)
                _rig.SetMode(s.Camera);
            if (_quality.Level != s.Quality || !_quality.Applied)
                _quality.Apply(s.Quality);
            _settings.Refresh(s);
        }

        private bool WorldRuns => _state.SimulationActive || _state.Phase is SessionPhase.Menu or SessionPhase.Results;

        private void BuildInterface()
        {
            _theme = new Theme();
            _ui = new ContainerControl { AutoFocus = false, ClipChildren = false, Parent = RootControl.GameRoot };
            _hud = new Hud(_theme, _world, _input, Pause, NextCamera) { Parent = _ui, Visible = false };
            _menu = new MenuScreen(_theme, _save.Records, Play, () => OpenSettings(true)) { Parent = _ui };
            _results = new ResultsScreen(_theme, Play, ToMenu) { Parent = _ui };
            _pauseScreen = new PauseScreen(_theme, Resume, Play, () => OpenSettings(true), ToMenu) { Parent = _ui };
            _settings = new SettingsScreen(_theme, _save.Settings, _device.HasTilt, () => { _settingsDirty = true; ApplySettings(); }, () => OpenSettings(false)) { Parent = _ui };
            _curtain = new Curtain(_theme) { Parent = _ui, Alpha = 1 };
            if (LaunchArgs.Has("diag"))
                _panel = new DiagnosticsPanel(_theme, this, LaunchArgs.Get("diag")) { Parent = _ui };
        }

        private void Arrange()
        {
            var size = RootControl.GameRoot.Size;
            var insets = _device.Insets;
            if (size == _layoutSize && insets.Equals(_layoutInsets))
                return;
            _layoutSize = size;
            _layoutInsets = insets;
            _theme.Resize(size);
            float pixels = size.X > 1 ? Screen.Size.X / size.X : 1, m = 26 * _theme.Unit;
            var all = new Rectangle(Float2.Zero, size);
            // Вырез и поля: важное не ближе поля к краю и не под вырезом
            float l = Mathf.Max(m, insets.Left / pixels + m * 0.4f), t = Mathf.Max(m, insets.Top / pixels + m * 0.4f);
            float r = Mathf.Max(m, insets.Right / pixels + m * 0.4f), b = Mathf.Max(m, insets.Bottom / pixels + m * 0.4f);
            var safe = new Rectangle(l, t, size.X - l - r, size.Y - t - b);
            _ui.Bounds = _hud.Bounds = _curtain.Bounds = all;
            if (_panel != null)
                _panel.Bounds = all;
            _hud.Arrange(safe, pixels);
            foreach (var screen in new Overlay[] { _menu, _settings, _pauseScreen, _results })
            {
                screen.Bounds = all;
                screen.Arrange(safe);
            }
            _input.Release();
        }

        private void WatchFocus(double real)
        {
            bool focus = Engine.HasFocus || IgnoreFocus;
            // Долгий кадр во время заезда - приложение было свёрнуто или телефон завис: продолжать без игрока нельзя
            bool stalled = real > 1.5 && _state.Phase == SessionPhase.Running && Driver == null;
            if ((_focused && !focus) || stalled)
            {
                _input.Release();
                SaveIfDirty();
                if (_state.Pause())
                    AutoPauses++;
            }
            _focused = focus;
        }

        private void HandleKeys()
        {
            if (PlayerInput.PausePressed)
            {
                if (_settingsOpen)
                    OpenSettings(false);
                else if (_state.Phase == SessionPhase.Paused)
                    Resume();
                else if (_state.Phase == SessionPhase.Results)
                    ToMenu();
                else
                    Pause();
            }
            if (PlayerInput.CameraPressed && _state.SimulationActive)
                NextCamera();
            if (Input.GetKeyDown(KeyboardKeys.Return) && !_settingsOpen && (_state.Phase == SessionPhase.Menu || _state.Phase == SessionPhase.Results))
                Play();
        }

        /// <summary>Открывает или закрывает настройки поверх меню и паузы.</summary>
        public void OpenSettings(bool on)
        {
            _settingsOpen = on;
            _settings.Show(on);
            _menu.Visible = !on && _state.Phase == SessionPhase.Menu;
            _pauseScreen.Visible = !on && _state.Phase == SessionPhase.Paused;
            if (!on)
                SaveIfDirty();
        }

        private void UpdateLoading(double dt)
        {
            if (_starting && _curtain.Alpha >= 1)
            {
                _starting = false;
                _state.Go(SessionPhase.Loading);
                _seed = SeedOverride != 0 ? SeedOverride : (ulong)DateTime.UtcNow.Ticks;
                _world.Restart(_seed, CruiseKmh, StartLane);
                _world.Hero.Repair();
                _particles.Clear();
                _hud.ResetRun();
                _rig.Snap();
                _accumulator = 0;
                _loadTime = 0;
                _streamPeak = 0;
                _curtain.Progress = 0;
                if (Driver != null && !DriverSetsRecords)
                    _world.Score.MarkTainted();
            }
            if (!_ready)
            {
                // Первый показ: занавес открывается, когда текстуры меню догрузились
                // Под закрытым занавесом один раз рисуются все экраны: буквы попадают в атлас заранее и потом не мигают
                _bootTime += dt;
                _ready = Streamed(_bootTime, 0.3, 6);
                foreach (var screen in new Overlay[] { _settings, _pauseScreen, _results })
                    screen.Show(!_ready);
                _hud.Visible = !_ready;
            }
            if (_state.Phase != SessionPhase.Loading)
                return;
            _loadTime += dt;
            if (!Streamed(_loadTime, 0.4, 5))
                return;
            _streamPeak = 0;
            _curtain.Progress = -1;
            _state.Go(SessionPhase.Countdown);
        }

        /// <summary>Догрузились ли текстуры и модели. Полоса загрузки показывает настоящую долю, ожидание ограничено.</summary>
        private bool Streamed(double time, double least, double most)
        {
            int left = Streaming.Stats.StreamingResourcesCount;
            _streamPeak = Math.Max(_streamPeak, left);
            float share = _streamPeak > 0 ? 1 - (float)left / _streamPeak : 0;
            _curtain.Progress = Mathf.Max(_curtain.Progress, Mathf.Min(share, (float)(time / least)));
            return time >= most || (time >= least && left == 0);
        }

        private void Step()
        {
            switch (_state.Phase)
            {
            case SessionPhase.Menu:
                _world.Step(new DriverInput { Brake = 0.4 }, false);
                break;
            case SessionPhase.Countdown:
                _world.Step(_world.Cruise(CruiseKmh), false);
                _countdown -= GamePhysics.Step * CountdownRate;
                if (_countdown <= 0)
                    _state.Go(SessionPhase.Running);
                break;
            case SessionPhase.Running:
                _world.Step((Driver ?? _input).Read(GamePhysics.Step), true);
                if (_world.Judge.RunEnded)
                    _state.Go(SessionPhase.Crashed);
                break;
            case SessionPhase.Crashed:
                _crashTime += GamePhysics.Step;
                _world.Step(new DriverInput { Brake = HoldBrake }, false);
                if (_crashTime >= CrashSeconds)
                    _state.Go(SessionPhase.Results);
                break;
            case SessionPhase.Results:
                _world.Step(new DriverInput { Brake = HoldBrake }, false);
                break;
            }
        }

        private void Present(double dt)
        {
            _world.Present(_alpha, (float)dt, _rig.EyeS);
            var scene = _state.Phase == SessionPhase.Menu || (_state.Phase == SessionPhase.Loading && _loadTime == 0) ? CameraScene.Menu
                : _state.Phase == SessionPhase.Crashed || _state.Phase == SessionPhase.Results ? CameraScene.Crash : CameraScene.Drive;
            _rig.Aside = _state.Phase == SessionPhase.Results;
            _rig.Update(scene, _alpha, dt);
            _feedback.Update((float)dt, _state.Phase);
            _particles.Update((float)dt, _rig.Eye);
            _mirror.Update(_world.Hero.CabinView && _state.SimulationActive);
            _hud.Countdown = _state.Phase == SessionPhase.Countdown ? (float)_countdown : 0;
        }

        private void OnHit(ImpactReport report, Vector3 point, Vector3 normal, double closing) => _feedback.OnHit(report, point, normal, closing);

        private void OnPhase(SessionPhase from, SessionPhase to)
        {
            GameLog.Info("Сессия: " + from + " -> " + to);
            bool drive = to is SessionPhase.Countdown or SessionPhase.Running;
            _hud.Visible = drive || to == SessionPhase.Crashed;
            _hud.ShowControls = drive;
            _menu.Show(to == SessionPhase.Menu);
            _pauseScreen.Show(to == SessionPhase.Paused);
            _results.Show(to == SessionPhase.Results);
            _settings.Show(false);
            _settingsOpen = false;
            if (drive)
                _input.Enable();
            else
                _input.Disable();
            switch (to)
            {
            case SessionPhase.Menu:
                _world.Park(11);
                _world.Hero.Repair();
                _particles.Clear();
                _accumulator = 0;
                break;
            case SessionPhase.Countdown when from == SessionPhase.Loading:
                _countdown = 3;
                _hud.Hints = _save.Records.Runs < 3;
                _input.Touch.CalibrateTilt();
                break;
            case SessionPhase.Crashed:
                _crashTime = 0;
                _rig.BeginCrash();
                break;
            case SessionPhase.Results:
                bool record = _save.Records.Apply(_world.Score);
                _results.Set(_world.Score, _save.Records, record);
                _audio.PlayResult(record);
                _settingsDirty = true;
                SaveIfDirty();
                break;
            }
        }

        private void SaveIfDirty()
        {
            if (!_settingsDirty)
                return;
            _settingsDirty = false;
            try
            {
                _store.Save(_save);
            }
            catch (IOException e)
            {
                GameLog.Error("Не удалось записать сохранение: " + e.Message);
            }
        }
    }
}
