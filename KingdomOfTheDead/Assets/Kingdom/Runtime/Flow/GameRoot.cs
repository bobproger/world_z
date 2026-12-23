using System;
using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Точка входа: загрузка острова, меню, партия, пауза, сохранения, итог. Правил игры здесь нет — они в ядре,
    /// а показ партии собирает Play. Работает после системы ввода, поэтому нажатия не теряются.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class GameRoot : MonoBehaviour
    {
        enum Stage { Loading, Menu, Playing }

        public GameContent Content;
        public Camera Camera;
        public Light Sun;
        [Header("Правила")]
        [Tooltip("Длина дня в минутах. Ночь длится, пока жив последний мертвец.")]
        public float DayMinutes = 20f;

        readonly GameConfig _config = new GameConfig();
        readonly List<Modal> _open = new List<Modal>();
        GameSettings _settings;
        World _world;
        UiKit _ui;
        SaveDesk _saves;
        LoadingScreen _loading;
        MenuScreen _menu;
        PauseScreen _pause;
        SettingsScreen _options;
        CreditsScreen _credits;
        ResultScreen _result;
        ConfirmScreen _confirm;
        BagScreen _bag;
        MapScreen _map;
        HeartScreen _heart;
        FolkScreen _folk;
        Stage _stage = Stage.Loading;
        Vec2 _view;
        float _autosave, _ending;
        int _eveningDay;

        public Controls Controls { get; } = new Controls();
        public Play Play { get; private set; }
        public Hud Hud { get; private set; }
        public World World => _world;
        public bool InMenu => _stage == Stage.Menu;
        public bool InGame => _stage == Stage.Playing;
        public Modal Top => _open.Count > 0 ? _open[_open.Count - 1] : null;

        // ---------------------------------------------------------------- загрузка

        void Start()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Application.targetFrameRate = 30;
            if (Content == null || Content.Models == null || Content.Models.Length == 0)
            {
                Debug.LogError("Игра не собрана: выполни в редакторе Kingdom → 1. Собрать проект.");
                enabled = false;
                return;
            }
            Application.logMessageReceived += OnLog;
            StartCoroutine(Load());
            if (AutoPilot.Requested) gameObject.AddComponent<AutoPilot>().Game = this;
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            Time.timeScale = 1f;
            Play?.Release();
        }

        /// <summary>Ошибка при загрузке видна на экране: с телефона её можно прислать снимком.</summary>
        void OnLog(string text, string stack, LogType type)
        {
            if (_stage == Stage.Loading && type == LogType.Exception) _loading?.Set(0f, "Ошибка загрузки: " + text);
        }

        IEnumerator Load()
        {
            _settings = new GameSettings();
            _config.DayLength = Mathf.Max(1f, DayMinutes) * 60f;
            _ui = new UiKit(Content);
            _loading = new LoadingScreen(_ui);
            _loading.Show(true);
            _loading.Set(0f, "");
            yield return null;

            Hud = new Hud(_ui, Controls, _settings) { PausePressed = () => Open(_pause), BagPressed = OpenBag, MapPressed = OpenMap };
            _menu = new MenuScreen(_ui, Continue, AskNew, () => Open(_options), () => Open(_credits));
            _pause = new PauseScreen(_ui, () => Close(_pause), SaveNow, () => Open(_options), LeaveToMenu);
            _options = new SettingsScreen(_ui, _settings, () => _settings.Apply(Content, _world));
            _credits = new CreditsScreen(_ui, Application.version);
            _result = new ResultScreen(_ui, AfterResult, () => StartNew(NewSeed()), LeaveToMenu);
            _confirm = new ConfirmScreen(_ui);
            _bag = new BagScreen(_ui);
            _map = new MapScreen(_ui);
            _heart = new HeartScreen(_ui, () => OpenFolk(null));
            _folk = new FolkScreen(_ui);
            foreach (var m in new Modal[] { _pause, _options, _credits, _result, _confirm, _bag, _map, _heart, _folk }) { var modal = m; m.Closed = () => Close(modal); }
            _loading.Show(true);

            _world = new World(Content, Camera, Sun, transform);
            yield return _world.Load(_loading.Set);
            _settings.Apply(Content, _world);
            _saves = new SaveDesk(Application.persistentDataPath, _config, _world.Map.Grid) { Failed = Debug.LogException };
            _view = _world.Map.Start.Position;
            _world.Camera.Snap((_world.Map.StartLook - _view).Yaw);
            yield return _world.Fill(_view, _loading.Set);
            ShowMenu();
        }

        // ---------------------------------------------------------------- меню и партии

        static int NewSeed() => (int)(DateTime.UtcNow.Ticks / 10000L & 0x7FFFFFFF);

        void ShowMenu(string error = null)
        {
            CloseAll();
            _stage = Stage.Menu;
            Hud.Visible(false);
            string saved = null;
            if (_saves.Load(out var s, out string problem))
                saved = $"День {s.Cycle.Day}, {(int)(s.PlayTime / 3600)}:{(int)(s.PlayTime / 60) % 60:00}, убито мертвецов: {s.Kills}";
            else if (problem != null) error ??= "Сохранение не читается: " + problem;
            _menu.Show(true, saved, error);
            _loading.Show(false);
        }

        void AskNew()
        {
            if (!_saves.Exists) { StartNew(NewSeed()); return; }
            _confirm.Ask("Новая игра", "Прежняя партия будет стёрта.", "Начать", () => StartNew(NewSeed()));
            Open(_confirm);
        }

        public void StartNew(int seed)
        {
            _saves.Clear();
            StartCoroutine(Enter(GameSession.Begin(_config, seed, _world.Map), true));
        }

        public void Continue()
        {
            if (_saves.Load(out var session, out string problem)) StartCoroutine(Enter(session, false));
            else ShowMenu(problem != null ? "Сохранение не читается: " + problem : null);
        }

        IEnumerator Enter(GameSession session, bool fresh)
        {
            CloseAll();
            _stage = Stage.Loading;
            _menu.Show(false);
            Hud.Visible(false);
            _loading.Show(true);
            _loading.Set(0.4f, "Возвращаюсь на остров");
            yield return null;
            Play?.Dispose();
            Play = null;
            // Одно чтение состояния: сначала партия, потом лес, иначе срубленное показалось бы целым.
            Play = new Play(_world, session);
            Play.ScreenWanted += OpenFor;
            session.StatusChanged += OnStatus;
            Hud.Bind(Play);
            yield return _world.Fill(session.Hero.Position, _loading.Set);
            _autosave = _ending = 0f;
            _eveningDay = session.Cycle.IsDusk ? session.Cycle.Day : 0;
            Hud.Visible(true);
            Hud.Layout();
            _loading.Show(false);
            _stage = Stage.Playing;
            if (fresh) SaveNow();
        }

        void LeaveToMenu()
        {
            if (Play == null) { ShowMenu(); return; }
            string problem = null;
            if (Play.Session.Status != SessionStatus.Defeat) _saves.Save(Play.Session, out problem);
            _view = Play.Session.Hero.Position;
            _world.Camera.Snap(_world.Camera.Yaw);
            Hud.Bind(null);
            Play.Dispose();
            Play = null;
            ShowMenu(problem != null ? "Не удалось сохранить: " + problem : null);
        }

        public string SaveNow()
        {
            if (Play == null || Play.Session.Status == SessionStatus.Defeat) return "";
            _autosave = 0f;
            return _saves.Save(Play.Session, out string problem) ? "Сохранено в " + DateTime.Now.ToString("HH:mm") : "Не удалось сохранить: " + problem;
        }

        void OnStatus(SessionStatus status)
        {
            if (status == SessionStatus.Playing) return;
            _ending = status == SessionStatus.Defeat ? 3.5f : 2.5f;
            // Проигранная ночь не остаётся в сохранении: продолжить можно с вечера перед ней.
            if (status == SessionStatus.Defeat) _saves.ReturnToEvening();
        }

        void AfterResult()
        {
            if (Play.Session.Status != SessionStatus.Victory) { Continue(); return; }
            Play.Session.ContinueAfterVictory();
            Close(_result);
        }

        // ---------------------------------------------------------------- экраны

        void Open(Modal modal)
        {
            if (_open.Contains(modal)) return;
            if (Play != null && Play.Build.Active) Play.Build.Close();
            _open.Add(modal);
            modal.Show(true);
            Time.timeScale = 0f;
        }

        void Close(Modal modal)
        {
            modal.Show(false);
            _open.Remove(modal);
            if (Top != null) Top.Refresh();
            else Time.timeScale = 1f;
        }

        void CloseAll() { while (Top != null) Close(Top); }

        void OpenBag() { _bag.OpenBag(Play); Open(_bag); }
        void OpenMap() { _map.Open(Play); Open(_map); }
        void OpenFolk(Villager who) { _folk.Open(Play, who); Open(_folk); }

        void OpenFor(Interaction i)
        {
            switch (i.Kind)
            {
                case InteractionKind.Storage: _bag.OpenStorage(Play, i.Building); Open(_bag); break;
                case InteractionKind.Craft: _bag.OpenCraft(Play); Open(_bag); break;
                case InteractionKind.Heart: _heart.Open(Play); Open(_heart); break;
                case InteractionKind.Villager: OpenFolk(i.Person); break;
            }
        }

        /// <summary>Системная кнопка «Назад»: закрывает верхний экран, потом стройку, потом ставит паузу.</summary>
        void Back()
        {
            if (Top != null) { if (Top.CanClose) Close(Top); return; }
            if (_stage == Stage.Menu) { _confirm.Ask("Выход", "Закрыть игру?", "Выйти", Application.Quit); Open(_confirm); return; }
            if (_stage != Stage.Playing) return;
            if (Play.Build.Active) Play.Build.Close();
            else if (_ending <= 0f) Open(_pause);
        }

        // ---------------------------------------------------------------- кадр

        void Update()
        {
            if (_ui == null || Hud == null) return;
            if (_ui.FitSafeArea()) Hud.Layout();
            if (Input.GetKeyDown(KeyCode.Escape)) Back();
            if (_stage != Stage.Playing) return;
            if (Top != null) { Controls.Clear(); return; }
            // Кадр длиннее 1/20 с замедляет игру, а не бросает героя сквозь стену.
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            DesktopInput.Read(Controls, _settings.Sensitivity);
            Play.Tick(dt, Controls);
            Hud.Tick(dt);
            Keep(dt);
            if (_ending <= 0f) return;
            _ending -= dt;
            if (_ending > 0f) return;
            _result.Set(Play.Session, _saves.Exists);
            Open(_result);
        }

        void Keep(float dt)
        {
            var s = Play.Session;
            if (s.Status == SessionStatus.Defeat) return;
            if (s.Cycle.IsDusk && _eveningDay != s.Cycle.Day && s.Hero.Alive) { _eveningDay = s.Cycle.Day; _saves.SaveEvening(s); }
            _autosave += dt;
            if (_autosave < _config.AutosaveInterval) return;
            _autosave = 0f;
            _saves.SaveLater(s);
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (_stage == Stage.Playing) Play.Show(dt, Controls, _settings.FollowCamera);
            else if (_stage == Stage.Menu)
            {
                _world.Camera.Zoom = 1.7f;
                _world.Camera.Tick(dt, _view.ToWorld(_world.Map.Elevation(_view)), new Vector2(dt * 2.4f, 0f), 0f, false);
                _world.Show(dt, null, _view, 1f, 0.3f);
            }
            Controls.EndFrame();
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused || _stage != Stage.Playing) return;
            SaveNow();
            if (Top == null && _ending <= 0f) Open(_pause);
        }

        void OnApplicationQuit() { if (_stage == Stage.Playing) SaveNow(); }
    }
}
