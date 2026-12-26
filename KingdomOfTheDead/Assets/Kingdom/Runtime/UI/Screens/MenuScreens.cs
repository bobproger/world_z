using System;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Главное меню поверх живого острова.</summary>
    public sealed class MenuScreen
    {
        readonly RectTransform _root;
        readonly Button _continue;
        readonly Text _saved, _error, _place;
        readonly UiKit _ui;
        readonly RectTransform _body;

        public MenuScreen(UiKit ui, Action resume, Action fresh, Action trial, Action online, Action settings, Action credits)
        {
            _ui = ui;
            _root = UiKit.Rect(ui.Canvas, "Главное меню");
            UiKit.Stretch(_root);
            var shade = ui.Picture(_root, "C_Vignette", new Color(0f, 0f, 0f, 0.78f));
            UiKit.Stretch(shade.rectTransform, -60f, -60f, -60f, -60f);
            var column = ui.Picture(_root, "P_White", new Color(0.03f, 0.025f, 0.025f, 0.55f));
            var r = column.rectTransform;
            r.anchorMin = new Vector2(0f, 0f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0f, 0.5f);
            r.sizeDelta = new Vector2(810f, 40f);
            var body = _body = UiKit.Rect(_root, "Колонка");
            body.anchorMin = body.anchorMax = body.pivot = new Vector2(0f, 0.5f);
            body.sizeDelta = new Vector2(560f, 900f);
            UiKit.Top(ui.Label(body, "KINGDOM\nOF THE DEAD", 86, TextAnchor.UpperLeft, UiKit.Ink, true, true), 0f, 0f, 640f, 220f).horizontalOverflow = HorizontalWrapMode.Overflow;
            _place = UiKit.Top(ui.Label(body, "", 38, TextAnchor.UpperLeft, UiKit.Amber), 4f, 232f, 720f, 54f);
            _continue = UiKit.Top(ui.TextButton(body, "Продолжить", resume, "I_Arrow", 42), 0f, 306f, 520f, 92f);
            _saved = UiKit.Top(ui.Label(body, "", 30, TextAnchor.UpperLeft, UiKit.Dim), 6f, 402f, 620f, 40f);
            UiKit.Top(ui.TextButton(body, "Новая игра", fresh, "I_Heart", 42), 0f, 446f, 520f, 92f);
            UiKit.Top(ui.TextButton(body, "Быстрая проба", trial, "I_Craft", 42), 0f, 550f, 520f, 92f);
            UiKit.Top(ui.TextButton(body, "Играть онлайн", online, "I_Folk", 42), 0f, 654f, 520f, 92f);
            UiKit.Top(ui.TextButton(body, "Настройки", settings, null, 34), 0f, 758f, 254f, 88f);
            UiKit.Top(ui.TextButton(body, "Об игре", credits, null, 34), 266f, 758f, 254f, 88f);
            _error = UiKit.Top(ui.Label(body, "", 28, TextAnchor.UpperLeft, UiKit.Red), 6f, 854f, 620f, 60f);
            UiKit.Show(_root, false);
        }

        public void Show(bool on, string saved = null, string error = null, int best = 0)
        {
            UiKit.Show(_root, on);
            if (!on) return;
            // Вырез камеры слева не должен съедать кнопки.
            _body.anchoredPosition = new Vector2(Mathf.Max(130f, Screen.safeArea.xMin / _ui.Scale + 50f), 0f);
            _continue.interactable = saved != null;
            _saved.text = saved ?? "Сохранений пока нет";
            _place.text = best > 0 ? "Остров Вейрхольм · рекорд " + best : "Остров Вейрхольм";
            _error.text = error ?? "";
        }
    }

    public sealed class PauseScreen : Modal
    {
        readonly Text _saved;
        readonly Button _online;
        /// <summary>В мире друга: сохраняет он, и звать некого.</summary>
        public bool Guest;
        /// <summary>Быстрая проба: не сохраняется, звать в неё нельзя.</summary>
        public bool Trial;

        public PauseScreen(UiKit ui, Action resume, Func<string> save, Action online, Action settings, Action menu) : base(ui, "Пауза", 700f, 830f)
        {
            UiKit.Top(ui.TextButton(Panel, "Продолжить", resume, "I_Arrow"), 60f, 126f, 580f, 100f);
            UiKit.Top(ui.TextButton(Panel, "Сохранить", () => _saved.text = save(), "I_Save"), 60f, 242f, 580f, 100f);
            _online = UiKit.Top(ui.TextButton(Panel, "Позвать друга", online, "I_Folk"), 60f, 358f, 580f, 100f);
            UiKit.Top(ui.TextButton(Panel, "Настройки", settings, "I_Settings"), 60f, 474f, 580f, 100f);
            UiKit.Top(ui.TextButton(Panel, "Главное меню", menu, "I_Door"), 60f, 590f, 580f, 100f);
            _saved = UiKit.Top(ui.Label(Panel, "", 29, TextAnchor.MiddleCenter, UiKit.Dim), 60f, 708f, 580f, 90f);
        }

        public override void Refresh() { _online.interactable = !Guest && !Trial; _saved.text = Trial ? "Проба не сохраняется" : Guest ? "Мир хранится у друга, твоя сумка тоже" : "Игра сохраняется сама каждую минуту"; }
    }

    public sealed class SettingsScreen : Modal
    {
        readonly GameSettings _settings;
        readonly Action _apply;
        readonly System.Collections.Generic.List<Action> _refresh = new System.Collections.Generic.List<Action>();
        float _row = 124f;

        public SettingsScreen(UiKit ui, GameSettings settings, Action apply) : base(ui, "Настройки", 1220f, 930f)
        {
            _settings = settings;
            _apply = apply;
            Choice("Качество", GameSettings.UltraFits ? new[] { "Низкое", "Среднее", "Высокое", "Максимум" } : new[] { "Низкое", "Среднее", "Высокое" }, () => settings.Quality, v => settings.Quality = v);
            Choice("Кадров в секунду", new[] { "30", "60" }, () => settings.FrameRate <= 30 ? 0 : 1, v => settings.FrameRate = v == 0 ? 30 : 60);
            Choice("Чувствительность", new[] { "0,6", "0,8", "1", "1,3", "1,7" }, () => Index(settings.Sensitivity), v => settings.Sensitivity = Levels[v]);
            Choice("Камера", new[] { "Близко", "Средне", "Далеко" }, () => settings.Eye < 2.5f ? 0 : settings.Eye < 3.4f ? 1 : 2, v => settings.Eye = v == 0 ? OrbitCamera.CloseWalk : v == 1 ? 2.9f : 3.85f);
            Choice("Камера вслед за бегом", new[] { "Нет", "Да" }, () => settings.FollowCamera ? 1 : 0, v => settings.FollowCamera = v == 1);
            Choice("Звуки и речь", new[] { "Выкл", "Тише", "Норм" }, () => settings.SoundLevel, v => settings.SoundLevel = v);
            Choice("Вибрация", new[] { "Нет", "Да" }, () => settings.Haptics ? 1 : 0, v => { settings.Haptics = Buzz.On = v == 1; Buzz.Tap(30, .7f); });
            Choice("Счётчик кадров", new[] { "Нет", "Да" }, () => settings.ShowFrames ? 1 : 0, v => settings.ShowFrames = v == 1);
        }

        static readonly float[] Levels = { 0.6f, 0.8f, 1f, 1.3f, 1.7f };
        static int Index(float v) { int best = 0; for (int i = 1; i < Levels.Length; i++) if (Mathf.Abs(Levels[i] - v) < Mathf.Abs(Levels[best] - v)) best = i; return best; }

        void Choice(string name, string[] options, Func<int> get, Action<int> set)
        {
            UiKit.Top(Ui.Label(Panel, name, 36, TextAnchor.MiddleLeft, UiKit.Ink), 50f, _row, 460f, 84f);
            float width = 640f / options.Length;
            var buttons = new Image[options.Length];
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                var b = UiKit.Top(Ui.TextButton(Panel, options[i], () => { set(index); _settings.Save(); _apply(); Refresh(); }, null, options.Length > 3 ? 32 : 36), 520f + i * width, _row, width - 12f, 84f);
                buttons[i] = b.GetComponent<Image>();
            }
            _refresh.Add(() => { int now = get(); for (int i = 0; i < buttons.Length; i++) buttons[i].color = i == now ? new Color(1f, 0.8f, 0.5f) : new Color(0.62f, 0.6f, 0.58f); });
            _row += 98f;
        }

        public override void Refresh() { foreach (var r in _refresh) r(); }
    }

    /// <summary>Источники и лицензии: CC BY требует указания авторства внутри игры.</summary>
    public sealed class CreditsScreen : Modal
    {
        readonly RectTransform _content;
        readonly Text _text;

        public CreditsScreen(UiKit ui, string version) : base(ui, "Об игре", 1240f, 860f)
        {
            _content = ui.Scroll(Panel, false, out var frame);
            UiKit.Top(frame, 50f, 116f, 1140f, 700f);
            _text = UiKit.Top(ui.Label(_content, Text(version), 30, TextAnchor.UpperLeft, UiKit.Ink), 0f, 0f, 1120f, 700f);
            _text.lineSpacing = 1.08f;
        }

        public override void Refresh()
        {
            float height = _text.preferredHeight + 30f;
            UiKit.Top(_text, 0f, 0f, 1120f, height);
            _content.sizeDelta = new Vector2(0f, height);
        }

        static string Text(string version) =>
            $"KINGDOM OF THE DEAD, версия {version}. Можно играть одному без сети или с другом по ID комнаты.\n\n" +
            "<b>Мир, герой и враги</b>\nРыцарь, мертвецы, остров Вейрхольм, дома и предметы изготовлены для этой игры.\n\n" +
            "<b>Движения</b>\n" +
            "The 100STYLE Dataset — Ian Mason (Mason, Starke, Komura, 2022): ходьба и бег мертвецов. Лицензия CC BY 4.0, https://creativecommons.org/licenses/by/4.0/. Источник: https://www.ianxmason.com/100style/. Циклы обрезаны, перенесены на модели игры и обработаны.\n" +
            "Quaternius, Universal Animation Library 1 и 2: все движения героя, удары и гибель мертвецов, шаг короля. CC0 1.0, https://quaternius.com/\n" +
            "KinemIQ, Free Animation Pack: подготовка клипов Quaternius. CC0 1.0, https://kinemiq.app/free-game-animations/\n" +
            "AFK.ai, Dragon: полёт дракона. CC0 1.0. Огонь, рёв и падение доделаны для этой игры.\n" +
            "Model by Sleipner (https://3d.sleipner.ai): конь, изменён для игры. Sleipner Free Library Licence v1.0, https://3d.sleipner.ai/legal/licence\n" +
            "Quaternius, Ultimate Animated Animals: скелет и движения коня. CC0 1.0, https://quaternius.com/packs/ultimateanimatedanimals.html\n" +
            "creatureanimator, «Horse Walk», «Horse Trot», «Horse Run Cycle On Place»: шаг, рысь и галоп коня, бег оленя и кабана. Лицензия CC BY 4.0, https://sketchfab.com/creatureanimator. Перенесены на модели игры, длина шага изменена.\n\n" +
            "<b>Звери и оружие</b>\nEseyeyo, «Walk Deer»: олень и его шаг, https://sketchfab.com/3d-models/7d988ce63dae499297bc2c46007240f0. bokadigimon, «Pig»: основа кабана, https://sketchfab.com/3d-models/6d78fe9cec03483ba6d3e4ff30dc6265. " +
            "makivic, «Medieval Bow (Game Model)» и «Medieval Crossbow (Game Model)»: лук и арбалет, https://sketchfab.com/makivic. Лицензия CC BY 4.0, https://creativecommons.org/licenses/by/4.0/. Форма, окраска и скелет переделаны для игры.\n\n" +
            "<b>Природа</b>\nPoly Haven: земля, кора и хвоя (Leafy Grass, Forest Ground 04, River Small Rocks, Rock Ground 02, Damp Beach Sand, Pine Bark, Pine Sapling). CC0 1.0, https://polyhaven.com/\n" +
            "Grab3D: медведь (Grizzly Bear) и конь. CC0 1.0, https://grab3d.com/\n\n" +
            "<b>Люди</b>\nMakeHuman Community: основа лиц, рук, глаз и причёсок короля, королевы, стражи и горожан. CC0 1.0, https://static.makehumancommunity.org/\n\n" +
            "<b>Голос</b>\nРеплики рыцаря и жителей — придуманные голоса, созданы моделью Qwen3-TTS, лицензия Apache 2.0, https://github.com/QwenLM/Qwen3-TTS. Живых актёров не копировали.\nРазговор — Concentus, Copyright © Logan Stromberg, Xiph.Org, Skype Limited и другие авторы Opus, лицензия BSD, https://github.com/lostromb/concentus\n\n" +
            "<b>Звуки</b>\nНастоящие записи участников Freesound из набора FSD50K, все CC0 1.0. https://freesound.org, https://zenodo.org/records/4060432. Нарезаны, сведены и выровнены по громкости для игры.\n\n" +
            "<b>Шрифт</b>\nLora — The Lora Project Authors, SIL Open Font License 1.1, https://openfontlicense.org/\n\n" +
            "<b>Управление</b>\n" +
            "Левый палец — движение; потяни дальше края, чтобы бежать изо всех сил. Правый палец — камера. " +
            "Меч рубит и врагов, и деревья, и камни: удерживай кнопку для серии ударов. Щит держит удар, пока хватает сил. " +
            "Молот открывает стройку: камера выбирает место, галочка подтверждает.\n\n" +
            "<b>Цель</b>\nНайди место, поставь сердце поселения и отбей двенадцать нападений мертвецов. Приходят они не каждую ночь: вой в сумерках — к бою. Сердце разрушено — поражение.";
    }

    public sealed class ResultScreen : Modal
    {
        readonly Text _text;
        readonly Button _first, _second, _menu;
        readonly Text _firstText;
        public override bool CanClose => false;

        public ResultScreen(UiKit ui, Action first, Action second, Action menu) : base(ui, "", 940f, 750f, false, 0.72f)
        {
            _text = UiKit.Top(ui.Label(Panel, "", 36, TextAnchor.UpperCenter, UiKit.Ink), 60f, 114f, 820f, 250f);
            _first = UiKit.Top(ui.TextButton(Panel, "", first), 170f, 384f, 600f, 98f);
            _firstText = UiKit.TextOf(_first);
            _second = UiKit.Top(ui.TextButton(Panel, "Новая игра", second), 170f, 496f, 600f, 98f);
            _menu = ui.TextButton(Panel, "Главное меню", menu);
        }

        public void Set(GameSession s, bool canRetry, bool guest, bool record)
        {
            bool win = s.Status == SessionStatus.Victory;
            Title.text = win ? "Двенадцать нападений отбито" : "Королевство пало";
            Title.color = win ? UiKit.Amber : UiKit.Red;
            int nights = win ? s.Cycle.Day : Mathf.Max(0, s.Cycle.Day - 1);
            var time = TimeSpan.FromSeconds(s.PlayTime);
            string reason = win ? "Вейрхольм снова принадлежит живым." : s.Hero.Alive ? "Сердце поселения разрушено." : "Герой пал, и возвращаться ему некуда.";
            _text.text = $"{reason}\n\nПрожито дней: {nights}\nОтбито нападений: {s.Raids.Repelled}{(record ? " — рекорд!" : "")}\nУбито мертвецов: {s.Kills}\nВремя: {(int)time.TotalHours}:{time.Minutes:00}";
            if (record && GameSettings.Opened != null) _text.text += "\n" + GameSettings.Opened;
            _firstText.text = win ? "Играть дальше" : s.Config.Endless ? "Ещё раз" : "Вернуться к вечеру";
            _first.interactable = win || canRetry;
            // Чужой мир возвращает к вечеру его хозяин.
            if (guest && !win) _text.text += "\n\nПодожди: друг может вернуться к вечеру.";
            UiKit.Show(_first, win || !guest);
            UiKit.Show(_second, !win && !guest && !s.Config.Endless);
            UiKit.Top(_menu, 170f, win || s.Config.Endless ? 496f : 608f, 600f, 98f);
        }
    }
}
