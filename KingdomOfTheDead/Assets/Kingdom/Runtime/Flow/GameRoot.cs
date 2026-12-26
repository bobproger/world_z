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
        public float DayMinutes = GameConfig.DefaultDayLength / 60f;

        readonly GameConfig _config = new GameConfig();
        readonly List<Modal> _open = new List<Modal>();
        GameSettings _settings;
        public GameSettings Settings => _settings;
        World _world;
        UiKit _ui;
        SaveDesk _saves;
        LoadingScreen _loading;
        MenuScreen _menu;
        PauseScreen _pause;
        SettingsScreen _options;
        CreditsScreen _credits;
        ResultScreen _result;
        /// <summary>В этой партии побит рекорд отбитых нападений.</summary>
        bool _fresh;
        ConfirmScreen _confirm;
        BeginScreen _begin;
        BagScreen _bag;
        MapScreen _map;
        HeartScreen _heart;
        BuildingScreen _card;
        FolkScreen _folk;
        CampScreen _camp;
        TradeScreen _trade;
        AudienceScreen _audience;
        HallReadingScreen _hallReading;
        VaultScreen _vault;
        YardScreen _yard;
        CartScreen _cargo;
        OnlineScreen _online;
        WaitScreen _wait;
        Stage _stage = Stage.Loading;
        Vec2 _view;
        float _autosave, _ending;
        int _eveningDay;

        public Controls Controls { get; } = new Controls();
        public Play Play { get; private set; }
        public Hud Hud { get; private set; }
        public World World => _world;
        /// <summary>Комната, пока открыта, и моя сторона в ней: хозяин или гость.</summary>
        public RoomLink Room { get; private set; }
        public VoiceChat Voice { get; private set; }
        HostSide _host;
        GuestSide _guest;
        float _stuck;
        string _refused;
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
            _measured = AutoPilot.Requested;
            if (_measured) gameObject.AddComponent<AutoPilot>().Game = this;
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            Time.timeScale = 1f;
            Room?.Dispose();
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
            _menu = new MenuScreen(_ui, Continue, AskNew, StartTrial, () => Open(_online), () => Open(_options), () => Open(_credits));
            _pause = new PauseScreen(_ui, () => Close(_pause), SaveNow, () => Open(_online), () => Open(_options), LeaveToMenu);
            _options = new SettingsScreen(_ui, _settings, () => _settings.Apply(Content, _world));
            _credits = new CreditsScreen(_ui, Application.version);
            _result = new ResultScreen(_ui, AfterResult, () => StartNew(NewSeed(), Play.Session.Raids.Hard), LeaveToMenu);
            _confirm = new ConfirmScreen(_ui);
            _begin = new BeginScreen(_ui, hard => StartNew(NewSeed(), hard));
            _bag = new BagScreen(_ui);
            _map = new MapScreen(_ui);
            _heart = new HeartScreen(_ui, () => OpenFolk(null));
            _folk = new FolkScreen(_ui) { CampWanted = b => { Close(_folk); OpenCamp(b); } };
            _camp = new CampScreen(_ui) { Managing = b => { Close(_camp); _card.Open(Play, b); Open(_card); } };
            _card = new BuildingScreen(_ui)
            {
                Moving = b => { Close(_card); Play.Build.Move(b); },
                Using = b => { Close(_card); if (Hearth.Is(b) || b.Def.Type == BuildingType.FishTrap || Garden.Is(b)) { Play.Tend(b); return; } OpenFor(new Interaction(b.Def.Type == BuildingType.Camp ? InteractionKind.Camp : b.Def.Type == BuildingType.Treasury ? InteractionKind.Vault : b.Def.Type == BuildingType.CartYard ? InteractionKind.Yard : b.Storage != null ? InteractionKind.Storage : InteractionKind.Craft, b.Name, "", b.Position, b.Elevation, building: b)); }
            };
            _trade = new TradeScreen(_ui);
            _hallReading = new HallReadingScreen(_ui);
            _audience = new AudienceScreen(_ui) { MarketWanted = r => { _trade.Open(Play, new Venue(r)); Open(_trade); } };
            _vault = new VaultScreen(_ui);
            _yard = new YardScreen(_ui);
            _cargo = new CartScreen(_ui);
            _wait = new WaitScreen(_ui, LeaveToMenu);
            _online = new OnlineScreen(_ui) { Create = CreateRoom, Drop = CloseRoom, Resume = Continue, Fresh = AskNew, Enter = JoinRoom, Playing = () => _stage == Stage.Playing, Saved = () => _saves != null && _saves.Exists };
            foreach (var m in new Modal[] { _pause, _options, _credits, _result, _confirm, _begin, _bag, _map, _heart, _folk, _camp, _card, _trade, _audience, _hallReading, _vault, _yard, _cargo, _online, _wait }) { var modal = m; m.Closed = () => Close(modal); }
            _loading.Show(true);

            _world = new World(Content, Camera, Sun, transform);
            yield return _world.Load(_loading.Set);
            _settings.Apply(Content, _world);
            _saves = new SaveDesk(Application.persistentDataPath, _config, _world.Map.Grid) { Failed = Debug.LogException };
            _view = _world.Map.Start.Position;
            _world.Camera.Snap((_world.Map.StartLook - _view).Yaw);
            yield return _world.Fill(_view, _loading.Set);
            _world.Camera.Tick(0.02f, _view.ToWorld(_world.Map.Elevation(_view)), Vector2.zero, 0f, false);
            _world.Show(0.02f, null, _view, 1f, 0.3f);
            yield return Rehearsal.Run(_world, _loading.Set);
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
            _menu.Show(true, saved, error, GameSettings.Best);
            _loading.Show(false);
        }

        void AskNew()
        {
            _begin.Loses = _saves.Exists;
            Open(_begin);
        }

        public void StartNew(int seed, bool hard = false)
        {
            _saves.Clear();
            StartCoroutine(Enter(GameSession.Begin(_config, seed, _world.Map, hard), true));
        }

        /// <summary>Быстрая проба идёт отдельно: сохранение прежней партии не трогает и сама не сохраняется.</summary>
        public void StartTrial()
        {
            CloseRoom();
            StartCoroutine(Enter(GameSession.Begin(GameConfig.Trial(), NewSeed(), _world.Map), true));
        }
        bool Trial => Play != null && Play.Session.Config.Endless;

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
            Play.HallReading += (title, body) => { _hallReading.Set(title, body); Open(_hallReading); };
            Play.CardWanted += OpenCard;
            _fresh = false;
            session.StatusChanged += OnStatus;
            _pause.Guest = _guest != null;
            _pause.Trial = Trial;
            _host?.Bind(session);
            Hud.Bind(Play);
            yield return _world.Fill(session.Hero.Position, _loading.Set);
            _autosave = _ending = 0f;
            _eveningDay = session.Cycle.IsDusk ? session.Cycle.Day : 0;
            Hud.Visible(true);
            Hud.Layout();
            _stage = Stage.Playing;
            _stuck = 0f;
            if (Trial) Hud.Say("Проба: припасы бесконечны, ночь через минуту");
            else if (fresh) SaveNow();
            // Кнопки узнают, кому из них быть на экране, в первом кадре игры: до него видны все сразу.
            yield return null;
            _loading.Show(false);
        }

        public void LeaveToMenu()
        {
            bool guest = _guest != null;
            _host?.Bind(null);
            CloseRoom();
            if (Play == null) { ShowMenu(); return; }
            string problem = null;
            if (!guest && !Trial && Play.Session.Status != SessionStatus.Defeat) _saves.Save(Play.Session, out problem);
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
            if (_guest != null) return "Мир сохраняет друг";
            if (Trial) return "Проба не сохраняется";
            _autosave = 0f;
            return _saves.Save(Play.Session, out string problem) ? "Сохранено в " + DateTime.Now.ToString("HH:mm") : "Не удалось сохранить: " + problem;
        }

        void OnStatus(SessionStatus status)
        {
            if (status == SessionStatus.Playing) return;
            _ending = status == SessionStatus.Defeat ? 3.5f : 2.5f;
            // Проигранная ночь не остаётся в сохранении: продолжить можно с вечера перед ней.
            if (status == SessionStatus.Defeat && _guest == null && !Trial) _saves.ReturnToEvening();
        }

        void AfterResult()
        {
            if (Play.Session.Status != SessionStatus.Victory) { if (Trial) StartTrial(); else Continue(); return; }
            if (_guest == null) Play.Session.ContinueAfterVictory();
            Close(_result);
        }

        // ---------------------------------------------------------------- экраны

        void Open(Modal modal)
        {
            if (_open.Contains(modal)) return;
            if (Play != null) { Play.Hero.CancelArmory(); if (Play.Build.Active) Play.Build.Close(); }
            _open.Add(modal);
            modal.Show(true);
            Clock();
        }

        void Close(Modal modal)
        {
            modal.Show(false);
            _open.Remove(modal);
            if (Top != null) Top.Refresh();
            Clock();
        }

        /// <summary>Общий мир идёт и тогда, когда открыта сумка: остановить его для друга нельзя.</summary>
        bool Together => _guest != null || _host != null && _host.Count > 0;
        void Clock() => Time.timeScale = Top != null && !Together ? 0f : 1f;

        void CloseAll() { while (Top != null) Close(Top); }

        // ---------------------------------------------------------------- вместе с другом

        const string Device = "online.device", OwnId = "online.room", OwnKey = "online.key";
        /// <summary>Другой адрес сервера — только для проверки на своём компьютере.</summary>
        public string Server = RoomLink.Server;

        static string DeviceId()
        {
            string id = PlayerPrefs.GetString(Device, "");
            if (id.Length < 8) { id = Guid.NewGuid().ToString("N"); PlayerPrefs.SetString(Device, id); PlayerPrefs.Save(); }
            return id;
        }

        /// <summary>Комната хозяина: прежний ID, если он уже был.</summary>
        public void CreateRoom()
        {
            CloseRoom();
            Room = RoomLink.Host(Server, "Друг", PlayerPrefs.GetString(OwnId, ""), PlayerPrefs.GetString(OwnKey, ""));
            _host = new HostSide(Room, _world.Map, _world.Map, "Друг");
            _host.Notice += Hud.Say;
            _host.Heard += OnVoice;
            Speaker(p => _host?.Speak(p));
            if (Play != null) _host.Bind(Play.Session);
        }

        public void JoinRoom(string id)
        {
            CloseRoom();
            Room = RoomLink.Join(Server, "Друг", id, DeviceId());
            _guest = new GuestSide(Room, new GameConfig(), _world.Map, DeviceId(), "Друг");
            _guest.Entered += s => StartCoroutine(Enter(s, false));
            _guest.Heard += OnVoice;
            Speaker(p => _guest?.Speak(p));
        }

        void OnVoice(int who, byte[] speech) { try { Voice?.Heard(who, speech); } catch (FormatException) { } }

        void Speaker(Action<byte[]> spoken)
        {
            Voice = new GameObject("Голос").AddComponent<VoiceChat>();
            Voice.transform.SetParent(transform, false);
            Voice.Spoken = spoken;
            Voice.Notice = Hud.Say;
            Hud.Voice = Voice;
            // Телефон спросит про микрофон здесь, а не посреди боя.
            if (!Voice.Muted) Voice.Ask();
        }

        public void CloseRoom()
        {
            _refused = null;
            _stuck = 0f;
            if (Room == null) return;
            _guest?.Goodbye();
            _host?.Bind(null);
            Room.Dispose();
            Room = null;
            _host = null;
            _guest = null;
            Hud.Voice = null;
            if (Voice != null) Destroy(Voice.gameObject);
            Voice = null;
        }

        string RoomState()
        {
            if (Room.State == LinkState.Refused) return Room.Problem;
            if (_guest?.Refused != null) return _guest.Refused;
            if (Room.State != LinkState.Open) return Room.Problem ?? (Room.State == LinkState.Lost ? "Возвращаюсь в комнату…" : "Подключаюсь к серверу…");
            if (_host != null) return _host.Count > 0 ? "Друг в игре" : _stage == Stage.Playing ? "Комната открыта: друг может входить" : "Отправь ID другу и заходи в мир";
            return !_guest.HostHere ? "Друга сейчас нет в комнате. Жду его…" : "Комната найдена. Жду, пока друг зайдёт в мир…";
        }

        /// <summary>До шага игры. Время здесь настоящее: оно идёт и на паузе.</summary>
        void Hear(float dt)
        {
            if (Room == null) return;
            _host?.Receive(dt);
            _guest?.Receive(dt);
            if (_host != null && Room.Open && Room.Id != null && Room.Id != PlayerPrefs.GetString(OwnId, "")) { PlayerPrefs.SetString(OwnId, Room.Id); PlayerPrefs.SetString(OwnKey, Room.Key); PlayerPrefs.Save(); }
            bool weak = _host != null ? _host.Weak : _guest.Weak;
            Hud.WeakLink = weak;
            Voice.Tick(dt, _stage == Stage.Playing && Together, weak);
        }

        /// <summary>Мир друга молчит: стоим на месте, пока он не вернётся.</summary>
        bool Stuck(float dt)
        {
            if (_guest == null) return false;
            bool quiet = !_guest.Ready || _guest.Silent;
            _stuck = quiet ? _stuck + dt : 0f;
            if (_stuck > 0.6f)
            {
                _wait.Set(_guest.Ready ? "Друг свернул игру. Жду, когда он вернётся…" : !Room.Open && Room.State != LinkState.Refused ? (Room.Problem ?? "Связь пропала. Возвращаюсь…") : RoomState());
                if (!_open.Contains(_wait)) Open(_wait);
            }
            else if (!quiet && _open.Contains(_wait)) Close(_wait);
            return quiet;
        }

        // ---------------------------------------------------------------- экраны игры

        void OpenBag() { _bag.OpenBag(Play); Open(_bag); }
        internal void OpenMapNow() => OpenMap();
        void OpenMap() { _map.Open(Play); Open(_map); }
        void OpenFolk(Villager who) { _folk.Open(Play, who); Open(_folk); }

        void OpenCamp(Building b) { _camp.Open(Play, b); Open(_camp); }

        void OpenCard(Building b)
        {
            if (b.Def.Type == BuildingType.Camp) { OpenCamp(b); return; }
            if (b == Play.Session.Heart) { _heart.Open(Play); Open(_heart); return; }
            _card.Open(Play, b);
            Open(_card);
        }

        void OpenFor(Interaction i)
        {
            switch (i.Kind)
            {
                case InteractionKind.Storage: _bag.OpenStorage(Play, i.Building); Open(_bag); break;
                case InteractionKind.Craft: _bag.OpenCraft(Play); Open(_bag); break;
                case InteractionKind.Heart: _heart.Open(Play); Open(_heart); break;
                case InteractionKind.Camp: OpenCamp(i.Building); break;
                case InteractionKind.Audience: _audience.Open(Play, i.Venue.Realm); Open(_audience); break;
                case InteractionKind.Trade: _trade.Open(Play, i.Venue); Open(_trade); break;
                case InteractionKind.Vault: _vault.Open(Play); Open(_vault); break;
                case InteractionKind.Yard: _yard.Open(Play, i.Building); Open(_yard); break;
                case InteractionKind.Cargo: _cargo.Open(Play, i.Cart); Open(_cargo); break;
                case InteractionKind.Villager: if (i.Person.Camp != null) OpenCamp(i.Person.Camp); else OpenFolk(i.Person); break;
            }
        }

        /// <summary>Экраны, которые нажимает автопрогон.</summary>
        internal TradeScreen Trade => _trade;
        internal YardScreen Yard => _yard;
        internal CartScreen Cargo => _cargo;

        /// <summary>Системная кнопка «Назад»: закрывает верхний экран, потом стройку, потом ставит паузу.</summary>
        internal void Back()
        {
            if (Top != null) { if (Top.CanClose) Close(Top); return; }
            if (_stage == Stage.Menu) { _confirm.Ask("Выход", "Закрыть игру?", "Выйти", Application.Quit); Open(_confirm); return; }
            if (_stage != Stage.Playing) return;
            if (Play.Build.Active) Play.Build.Close();
            else if (_ending <= 0f) Open(_pause);
        }

        // ---------------------------------------------------------------- кадр

        /// <summary>Автопрогон меряет кадры сам: чёткость под него не подстраивается.</summary>
        bool _measured;

        void Update()
        {
            if (_ui == null || Hud == null) return;
            if (_ui.FitSafeArea()) Hud.Layout();
            if (Input.GetKeyDown(KeyCode.Escape)) Back();
            float real = Mathf.Min(Time.unscaledDeltaTime, 0.5f);
            Hear(real);
            if (_online.Visible) _online.Set(_host != null ? Room.Id ?? "" : null, _host != null ? RoomState() : "", _guest != null ? RoomState() : "");
            if (_stage != Stage.Playing) return;
            Clock();
            _settings.Prove(Time.unscaledDeltaTime);
            if (Top == null && !_measured) _settings.Pace.Tick(Time.unscaledDeltaTime, _settings.Profile);
            if (Stuck(real)) { Play.Hero.CancelArmory(); Controls.Clear(); return; }
            if (Top == _heart && Together) _heart.Watch(real);
            if (Top == _card && Together) _card.Watch(real);
            if (Top == _camp && Together) _camp.Watch(real);
            if (Top == _trade && Together) _trade.Watch(real);
            if (Top == _audience && Together) _audience.Watch(real);
            if (Top == _vault && Together) _vault.Watch(real);
            if (Top == _cargo && Together) _cargo.Watch(real);
            if (Top != null) { Play.Hero.CancelArmory(); Controls.Clear(); if (!Together) { _host?.Send(real, Play.Hero.Pose()); return; } }
            // Кадр длиннее 1/20 с замедляет игру, а не бросает героя сквозь стену.
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (Top == null) DesktopInput.Read(Controls, _settings.Sensitivity);
            dt = Play.Flow(dt, Together);
            Play.Tick(dt, Controls);
            _host?.Send(real, Play.Hero.Pose());
            _guest?.Send(real, Play.Hero.Pose(), Play.Steed.Pose());
            Meter.Start();
            Hud.Tick(dt);
            Meter.Lap("надписи");
            Keep(dt);
            if (_ending <= 0f) return;
            _ending -= dt;
            if (_ending > 0f) return;
            _result.Set(Play.Session, Trial || _saves.Exists, _guest != null, !Trial && _fresh | GameSettings.Beat(Play.Session.Raids.Repelled));
            _fresh = false;
            Open(_result);
        }

        void Keep(float dt)
        {
            var s = Play.Session;
            if (!Trial && GameSettings.Beat(s.Raids.Repelled)) _fresh = true;
            if (s.Status == SessionStatus.Defeat || _guest != null || Trial) return;
            if (s.Cycle.IsDusk && _eveningDay != s.Cycle.Day && s.Hero.Alive) { _eveningDay = s.Cycle.Day; _saves.SaveEvening(s); }
            _autosave += dt;
            if (_autosave < _config.AutosaveInterval) return;
            _autosave = 0f;
            _saves.SaveLater(s);
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (_stage == Stage.Playing) { Play.Show(dt, Controls, _settings.FollowCamera); _settings.Eye = _world.Camera.WalkDistance; }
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
            if (!paused) { Room?.Wake(); return; }
            if (_stage != Stage.Playing) return;
            _settings.Save();
            SaveNow();
            if (Top == null && _ending <= 0f) Open(_pause);
        }

        void OnApplicationQuit() { if (_stage != Stage.Playing) return; _settings.Save(); SaveNow(); }
    }
}
