using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Игровой экран: джойстик, камера, кнопки действий, здоровье, день и ночь, подсказки. Места кнопок — HudLayout.</summary>
    public sealed class Hud
    {
        sealed class Toast { public Caption Line; public float Life; }
        sealed class Gain { public RectTransform Root; public Image Icon; public Text Text; public float Life; public ItemId Item; public int Count; }
        sealed class HealthBar { public ProgressBar Bar; public ZombieActor Actor; public DragonActor Dragon; public float Life; }

        readonly UiKit _ui;
        readonly Controls _controls;
        readonly GameSettings _settings;
        readonly Dictionary<string, RectTransform> _slots = new Dictionary<string, RectTransform>();
        readonly Dictionary<string, ActionButton> _buttons = new Dictionary<string, ActionButton>();
        readonly List<Toast> _toasts = new List<Toast>();
        readonly List<Gain> _gains = new List<Gain>();
        readonly List<HealthBar> _bars = new List<HealthBar>();
        public readonly RectTransform Root;
        readonly RectTransform _overlay;
        readonly Stick _stick;
        readonly ProgressBar _health, _stamina, _heart, _work;
        readonly Text _reticle, _ammo, _healthText, _day, _dayHint, _heartText, _healCount, _frames, _workText;
        readonly Caption _objective, _prompt;
        readonly Image _dayIcon, _interactIcon, _healIcon, _arrow, _hurt, _black, _staminaFill;
        public readonly BuildPanel Build;
        Play _play;
        float _slow, _hurtPower, _tired, _frameTime = 0.02f, _worst, _workLife;
        Vector3 _workAt;
        string _lastNotice;
        float _lastNoticeTime;

        public System.Action PausePressed, BagPressed, MapPressed;
        /// <summary>Пикселей экрана в единице интерфейса.</summary>
        public float Scale => _ui.Scale;

        public Hud(UiKit ui, Controls controls, GameSettings settings)
        {
            _ui = ui; _controls = controls; _settings = settings;
            _overlay = UiKit.Rect(ui.Canvas, "Поверх мира");
            UiKit.Stretch(_overlay);
            _overlay.SetAsFirstSibling();
            _hurt = ui.Picture(_overlay, "C_Vignette", new Color(0.62f, 0.05f, 0.03f, 0f));
            UiKit.Stretch(_hurt.rectTransform);
            _black = ui.Picture(_overlay, "P_White", new Color(0f, 0f, 0f, 0f));
            UiKit.Stretch(_black.rectTransform, -20f, -20f, -20f, -20f);

            _reticle = UiKit.Center(ui.Label(_overlay, "+", 41, TextAnchor.MiddleCenter, UiKit.Ink, true, true), 0f, 0f, 90f, 60f);
            _ammo = UiKit.Center(ui.Label(_overlay, "", 29, TextAnchor.MiddleCenter, UiKit.Ink, true, true), 0f, -55f, 300f, 50f);
            UiKit.Show(_reticle, false);
            UiKit.Show(_ammo, false);
            _work = ui.Bar(_overlay, UiKit.Amber);
            _workText = ui.Label(_work.Back.transform, "", 28, TextAnchor.LowerCenter, UiKit.Ink, true, true);
            UiKit.Center(_workText, 0f, 30f, 220f, 36f);
            UiKit.Show(_work.Back, false);

            Root = UiKit.Rect(ui.Safe, "Игровой экран");
            UiKit.Stretch(Root);
            var pad = UiKit.Rect(Root, "Камера").gameObject.AddComponent<TouchZone>();
            UiKit.Stretch(pad.rectTransform, -200f, -200f, -200f, -200f);
            var look = pad.gameObject.AddComponent<LookPad>();
            look.Look = d => Look(d, 1f);
            look.Tapped = at => _play?.Tap(at);

            _stick = MakeStick();

            // Здоровье и силы
            var vitals = Slot("Vitals");
            var heartIcon = UiKit.Top(ui.Picture(vitals, "I_Heart", UiKit.Red), 0f, 4f, 48f, 48f);
            heartIcon.preserveAspect = true;
            _health = ui.Bar(vitals, UiKit.Red);
            UiKit.Top(_health.Back, 58f, 8f, 376f, 40f);
            _healthText = ui.Label(_health.Back.transform, "", 28, TextAnchor.MiddleCenter, UiKit.Ink, true, true);
            UiKit.Stretch(_healthText.rectTransform);
            var bolt = UiKit.Top(ui.Picture(vitals, "I_Stamina", UiKit.Amber), 6f, 60f, 36f, 36f);
            bolt.preserveAspect = true;
            _stamina = ui.Bar(vitals, UiKit.Amber);
            _staminaFill = _stamina.Fill;
            UiKit.Top(_stamina.Back, 58f, 64f, 300f, 26f);

            _objective = new Caption(ui, Slot("Objective"), 32, HudLayout.Get("Objective").W, 52f, false, false);

            // День, ночь, враги
            var cycle = Slot("Cycle");
            var back = ui.Picture(cycle, "P_White", UiKit.Shade);
            UiKit.Stretch(back.rectTransform);
            _dayIcon = UiKit.Top(ui.Picture(cycle, "I_Sun", UiKit.Amber), 14f, 14f, 60f, 60f);
            _day = UiKit.Top(ui.Label(cycle, "", 38, TextAnchor.MiddleLeft, UiKit.Ink, true), 90f, 4f, 280f, 48f);
            _dayHint = UiKit.Top(ui.Label(cycle, "", 28, TextAnchor.MiddleLeft, UiKit.Dim), 90f, 48f, 280f, 36f);
            var heart = Slot("HeartBar");
            _heart = ui.Bar(heart, new Color32(236, 128, 56, 255));
            UiKit.Stretch(_heart.Back.rectTransform);
            _heartText = ui.Label(heart, "", 28, TextAnchor.MiddleCenter, UiKit.Ink, true, true);
            UiKit.Stretch(_heartText.rectTransform);
            _arrow = ui.Picture(heart, "I_Arrow", UiKit.Amber);
            UiKit.Center(_arrow, 190f, 0f, 44f, 44f);

            Button("Pause", "I_Pause", () => PausePressed?.Invoke(), 0.5f);
            Button("Bag", "I_Bag", () => BagPressed?.Invoke(), 0.56f);
            Button("Map", "I_Map", () => MapPressed?.Invoke(), 0.56f);
            _micIcon = Button("Mic", "I_Mic", () => Voice?.Toggle(), 0.56f).transform.GetChild(0).GetComponent<Image>();
            Button("Steed", "I_Horse", () => _controls.CallSteed = true, 0.62f);

            var attack = Button("Attack", "I_Attack", () => _controls.Attack = true, 0.52f);
            attack.Holding = on => _controls.AttackHeld = on;
            attack.Released = () => _controls.AttackReleased = true;
            attack.Cancelled = () => _controls.AttackCancelled = true;
            attack.Look = d => Look(d, 0.8f);
            var block = Button("Block", "I_Block", null, 0.52f);
            block.Holding = on => _controls.Block = on;
            block.Look = d => Look(d, 0.8f);
            Button("Jump", "I_Jump", () => _controls.Jump = true, 0.5f);
            Button("Dismount", "I_Dismount", () => _controls.Dismount = true, 0.56f);
            Button("Build", "I_Build", () => Build.Open(), 0.56f);
            _interactIcon = Button("Interact", "I_Hand", () => _controls.Interact = true, 0.54f).transform.GetChild(0).GetComponent<Image>();
            _healIcon = Button("Heal", "Item_Food", () => _controls.Heal = true, 0.66f).transform.GetChild(0).GetComponent<Image>();
            _healCount = ui.Label(_slots["Heal"], "", 30, TextAnchor.LowerRight, UiKit.Ink, true, true);
            UiKit.Stretch(_healCount.rectTransform, 0f, 6f, 12f);
            Button("Repair", "I_Repair", () => _controls.Repair = true, 0.52f);
            Button("Manage", "I_Settings", () => _play.Manage(), 0.54f);
            _prompt = new Caption(ui, Slot("Prompt"), 31, HudLayout.Get("Prompt").W, 48f, true, true) { Tall = true };

            Slot("Toasts");
            Slot("Gains");
            _frames = ui.Label(Root, "", 24, TextAnchor.UpperRight, UiKit.Ink, false, true);

            Build = new BuildPanel(ui, this, controls);
            Layout();
            Visible(false);
        }

        // ---------------------------------------------------------------- сборка

        RectTransform Slot(string id) { var r = UiKit.Rect(Root, id); _slots[id] = r; return r; }

        public ActionButton Button(string id, string icon, System.Action press, float iconShare)
        {
            var r = Slot(id);
            var back = r.gameObject.AddComponent<Image>();
            back.sprite = _ui.Sprite("C_Button");
            back.color = new Color(1f, 1f, 1f, 0.86f);
            var i = _ui.Picture(r, icon, icon.StartsWith("Item_", System.StringComparison.Ordinal) ? Color.white : UiKit.Ink);
            i.preserveAspect = true;
            var ir = i.rectTransform;
            float inset = (1f - iconShare) * 0.5f;
            ir.anchorMin = new Vector2(inset, inset);
            ir.anchorMax = new Vector2(1f - inset, 1f - inset);
            ir.offsetMin = ir.offsetMax = Vector2.zero;
            var b = r.gameObject.AddComponent<ActionButton>();
            b.Pressed = press;
            _buttons[id] = b;
            return b;
        }

        Stick MakeStick()
        {
            var zone = UiKit.Rect(Root, "Зона джойстика");
            zone.anchorMin = zone.anchorMax = zone.pivot = Vector2.zero;
            zone.sizeDelta = new Vector2(620f, 600f);
            zone.gameObject.AddComponent<TouchZone>();
            var r = UiKit.Rect(zone, "Джойстик");
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.sizeDelta = new Vector2(290f, 290f);
            var disc = _ui.Picture(r, "C_Disc", new Color(0f, 0f, 0f, 0.26f));
            UiKit.Stretch(disc.rectTransform);
            var ring = _ui.Picture(r, "C_Ring", Color.white);
            UiKit.Stretch(ring.rectTransform);
            var knob = UiKit.Center(_ui.Picture(r, "C_Button", new Color(1f, 1f, 1f, 0.95f)), 0f, 0f, 124f, 124f);
            zone.gameObject.SetActive(false);
            var s = zone.gameObject.AddComponent<Stick>();
            s.Controls = _controls;
            s.Base = r;
            s.Knob = knob.rectTransform;
            s.Ring = ring;
            zone.gameObject.SetActive(true);
            return s;
        }

        /// <summary>Расставляет элементы по текущему размеру безопасной области.</summary>
        public void Layout()
        {
            float w = Root.rect.width, h = Root.rect.height;
            if (w < 10f) return;
            foreach (var kv in _slots) UiKit.Put(kv.Value, HudLayout.Get(kv.Key).Resolve(w, h));
            var stick = HudLayout.Get("Stick").Resolve(w, h);
            _stick.Home = new Vector2(stick.CenterX, stick.CenterY);
            _stick.Rest();
            UiKit.Put(_frames.rectTransform, new HudRect(w - 560f, h - 270f, 540f, 100f));
            Build.Layout(w, h);
        }

        public void Visible(bool on)
        {
            UiKit.Show(Root, on);
            if (on) return;
            _controls.Clear();
        }

        void Look(Vector2 pixels, float k)
        {
            // Полный мах через экран по высоте — около 170°: одинаково на телефоне любой плотности.
            float scale = 170f / Mathf.Max(320, Screen.height) * _settings.Sensitivity * k;
            _controls.Look += new Vector2(pixels.x * scale, -pixels.y * scale * 0.72f);
        }

        public void Bind(Play play)
        {
            _play = play;
            Build.Bind(play);
            foreach (var t in _toasts) { t.Life = 0f; UiKit.Show(t.Line.Root, false); }
            foreach (var g in _gains) { g.Life = 0f; UiKit.Show(g.Root, false); }
            foreach (var b in _bars) { b.Actor = null; b.Dragon = null; UiKit.Show(b.Bar.Back, false); }
            _hurtPower = 0f;
            _slow = 0f;
            _workLife = 0f;
            UiKit.Show(_work.Back, false);
            // Затемнение от гибели не должно перейти в меню или в следующую партию.
            Fade(_hurt, 0f);
            Fade(_black, 0f);
            if (play == null) return;
            play.Session.Message += Say;
            play.Session.ItemGained += Gained;
            play.Notice += Say;
            play.Notice += text => { if (text == "Нет сил") _tired = 1f; };
            play.HeroStruck += (power, blocked) => { if (!blocked) _hurtPower = Mathf.Max(_hurtPower, 0.35f + power * 0.6f); };
            play.EnemyHurt += actor => ShowBar(actor, null);
            play.DragonHurt += dragon => ShowBar(null, dragon);
            play.WorkShown += ShowWork;
        }

        // ---------------------------------------------------------------- сообщения

        public void Say(string text)
        {
            if (string.IsNullOrEmpty(text) || text == _lastNotice && Time.unscaledTime - _lastNoticeTime < 1.6f) return;
            _lastNotice = text;
            _lastNoticeTime = Time.unscaledTime;
            Toast free = null;
            foreach (var t in _toasts) if (t.Life <= 0f) free = t;
            if (free == null && _toasts.Count < 3)
            {
                free = new Toast { Line = new Caption(_ui, _slots["Toasts"], 36, HudLayout.Get("Toasts").W, 50f, true, true) };
                _toasts.Add(free);
            }
            if (free == null) { free = _toasts[0]; foreach (var t in _toasts) if (t.Life < free.Life) free = t; }
            _toasts.Remove(free);
            _toasts.Insert(0, free);
            free.Line.Set(text);
            free.Life = 3.2f;
            UiKit.Show(free.Line.Root, true);
        }

        void Gained(ItemStack s)
        {
            Gain g = null;
            foreach (var x in _gains) if (x.Life > 0.4f && x.Item == s.Item) g = x;
            if (g == null) foreach (var x in _gains) if (x.Life <= 0f) g = x;
            if (g == null && _gains.Count < 5)
            {
                var r = UiKit.Rect(_slots["Gains"], "Добыча");
                var back = _ui.Picture(r, "P_White", UiKit.Shade);
                UiKit.Stretch(back.rectTransform);
                g = new Gain { Root = r, Icon = UiKit.Top(_ui.Picture(r, "Item_Wood", Color.white), 6f, 2f, 48f, 48f), Text = _ui.Label(r, "", 29, TextAnchor.MiddleLeft, UiKit.Ink, true) };
                g.Icon.preserveAspect = true;
                UiKit.Stretch(g.Text.rectTransform, 64f);
                _gains.Add(g);
            }
            if (g == null) g = _gains[0];
            if (g.Life <= 0f || g.Item != s.Item) g.Count = 0;
            g.Item = s.Item;
            g.Count += s.Count;
            g.Life = 2.6f;
            g.Icon.sprite = _ui.Sprite(Icons.Of(s.Item));
            g.Text.text = $"+{g.Count}  {Items.Name(s.Item)}";
            UiKit.Show(g.Root, true);
        }

        void ShowBar(ZombieActor actor, DragonActor dragon)
        {
            HealthBar bar = null;
            foreach (var b in _bars) if (b.Actor == actor && b.Dragon == dragon) bar = b;
            if (bar == null) foreach (var b in _bars) if (b.Life <= 0f) bar = b;
            if (bar == null && _bars.Count < 6)
            {
                bar = new HealthBar { Bar = _ui.Bar(_overlay, UiKit.Red) };
                _bars.Add(bar);
            }
            if (bar == null) bar = _bars[0];
            bar.Actor = actor;
            bar.Dragon = dragon;
            bar.Life = 4f;
        }

        static readonly Color WoodBar = new Color32(214, 160, 92, 255), RockBar = new Color32(176, 188, 194, 255);

        /// <summary>Над местом удара — сколько ещё осталось: полоска и число таких же ударов.</summary>
        void ShowWork(Vector3 at, bool rock, HarvestResult r)
        {
            _workAt = at;
            _workLife = r.Finished ? 0.35f : 2.6f;
            _work.Fill.color = rock ? RockBar : WoodBar;
            _work.Set(1f - r.After);
            UiKit.Set(_workText, r.Finished ? "" : "ещё " + r.HitsLeft);
        }

        // ---------------------------------------------------------------- кадр

        public void Tick(float dt)
        {
            if (_play == null) return;
            var s = _play.Session;
            var h = s.Hero;
            bool building = _play.Build.Active, riding = s.Steed.Ridden;
            bool station = s.HeroStation != null;
            bool ballista = s.HeroStation?.Def.Type == BuildingType.Ballista;
            var rangedTool = ballista ? ItemId.Crossbow : h.Tool;
            bool equipped = !building && h.Alive && !riding && ArmoryRules.Ranged(rangedTool);
            bool aiming = equipped && _play.Hero.Aiming;
            UiKit.Show(_reticle, aiming);
            UiKit.Show(_ammo, equipped);
            if (equipped)
            {
                int left = s.Ammo(rangedTool);
                bool ready = _play.Hero.AimCharge >= 1f;
                UiKit.Set(_ammo, Items.Name(ArmoryRules.Ammunition(rangedTool)) + ": " + left +
                    (aiming ? (ready ? " · Готово" : " · Прицеливание") : left == 0 ? " · Сделай в сумке" : ""));
                _reticle.color = ready ? UiKit.Amber : UiKit.Ink;
            }
            _health.Set(h.Health / HeroState.MaxHealth);
            _stamina.Set(h.Stamina / HeroState.MaxStamina);
            _tired = Mathf.Max(0f, _tired - dt * 1.8f);
            _staminaFill.color = Color.Lerp(UiKit.Amber, UiKit.Red, Mathf.PingPong(_tired * 4f, 1f) * (_tired > 0f ? 1f : 0f));

            foreach (var kv in _slots)
            {
                var mode = HudLayout.Get(kv.Key).Mode;
                bool on = (mode & (building ? HudMode.Build : HudMode.Play)) != 0 && h.Alive;
                switch (kv.Key)
                {
                    case "Interact": on &= _play.Current.Exists; break;
                    case "Prompt": on &= _play.Current.Exists || _play.Damaged != null || _play.Own != null; break;
                    case "Manage": on &= _play.Own != null; break;
                    case "Repair": on &= _play.Damaged != null; break;
                    case "Heal": on &= s.BestHeal() != ItemId.None; break;
                    case "HeartBar": on = s.Heart != null; break;
                    case "Build": on &= s.Status != SessionStatus.Defeat && !riding && !station; break;
                    case "Block": on &= !riding && !station; break;
                    case "Dismount": on &= riding; break;
                    case "Steed": on &= s.Steed.Owned && !riding && s.Steed.Errand != SteedErrand.Come && Vec2.Distance(s.Steed.Position, h.Position) > 4f; break;
                    case "Mic": on = Voice != null && s.Friends.Count > 0 && !building; break;
                    case "Edit": on &= _play.Build.Pointed != null; break;
                    case "Plan": on &= s.Folk.CanPlan && _play.Build.Moving == null; break;
                    case "Vitals": case "Objective": case "Cycle": case "Toasts": case "Gains": case "Pause": on = true; break;
                }
                UiKit.Show(kv.Value, on);
            }
            bool movement = h.Alive && !station && !_play.Hero.StationTransition;
            if (movement != _stick.gameObject.activeSelf) _stick.gameObject.SetActive(movement);
            Build.Tick(building);

            _slow -= dt;
            if (_slow <= 0f) { _slow = 0.15f; Texts(s, h); }
            Messages(dt);
            Bars(dt);
            Names(s);

            _hurtPower = Mathf.Max(0f, _hurtPower - dt * 1.7f);
            float low = h.Alive ? Mathf.InverseLerp(38f, 6f, h.Health) * (0.34f + 0.1f * Mathf.Sin(Time.time * 4.5f)) : 0.5f;
            Fade(_hurt, _hurtPower + low);
            Fade(_black, Mathf.MoveTowards(_black.color.a, h.Alive ? 0f : 0.72f, dt * (h.Alive ? 1.6f : 0.45f)));
            Frames();
        }

        /// <summary>Прозрачная картинка во весь экран всё равно стоила бы слабому телефону целого слоя, поэтому она выключается.</summary>
        static void Fade(Image image, float alpha)
        {
            var c = image.color;
            c.a = Mathf.Clamp01(alpha);
            image.color = c;
            image.enabled = c.a > 0.004f;
        }

        void Texts(GameSession s, HeroState h)
        {
            var c = s.Cycle;
            UiKit.Set(_healthText, Mathf.CeilToInt(h.Health).ToString());
            bool night = c.IsNight;
            var icon = _ui.Sprite(night ? "I_Moon" : "I_Sun");
            if (_dayIcon.sprite != icon) { _dayIcon.sprite = icon; _dayIcon.color = night ? new Color32(170, 190, 235, 255) : (Color32)UiKit.Amber; }
            UiKit.Set(_day, (night ? "Ночь " : "День ") + c.Day);
            if (c.Phase == DayPhase.Night) UiKit.Set(_dayHint, s.Sky.Left > 0 ? $"врагов: {s.Wave.Remaining}, в небе: {s.Sky.Left}" : $"врагов: {s.Wave.Remaining} из {s.Wave.Total}");
            else if (c.Phase == DayPhase.Day)
            {
                int left = Mathf.CeilToInt(c.TimeToNight);
                UiKit.Set(_dayHint, $"до ночи {left / 60}:{left % 60:00}");
            }
            else UiKit.Set(_dayHint, c.Phase == DayPhase.Dawn ? "рассвет" : "тишина");
            _dayHint.color = c.IsDusk ? UiKit.Amber : UiKit.Dim;
            _objective.Set(s.Objective);

            if (s.Heart != null)
            {
                _heart.Set(s.Heart.Health / s.Heart.MaxHealth);
                float d = Vec2.Distance(s.Heart.Position, h.Position);
                UiKit.Set(_heartText, d > 30f ? $"Сердце — {d:0} м" : "Сердце");
                UiKit.Show(_arrow, d > 30f);
                _arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -Angles.Delta(_play.World.Camera.Yaw, (s.Heart.Position - h.Position).Yaw));
            }

            var i = _play.Current;
            if (i.Exists)
            {
                _prompt.Set($"{i.Verb}: {i.Title}");
                string sprite = i.Kind == InteractionKind.Door ? "I_Door" : i.Kind == InteractionKind.Water ? "I_Water" : i.Kind == InteractionKind.Craft ? "I_Craft" : i.Kind == InteractionKind.Storage ? "I_Bag" : i.Kind == InteractionKind.Heart ? "I_Heart" : i.Kind == InteractionKind.Camp ? "I_Block" :
                    i.Kind == InteractionKind.Survivor || i.Kind == InteractionKind.Villager ? "I_Folk" : i.Kind == InteractionKind.Plan ? "I_Close" : i.Kind == InteractionKind.Steed ? "I_Horse" : "I_Hand";
                _interactIcon.sprite = _ui.Sprite(sprite);
            }
            else if (_play.Damaged != null) _prompt.Set("Ремонт: " + _play.Damaged.RepairCost);
            else if (_play.Own != null) _prompt.Set(_play.Own.Name + (_play.Own.Def.MaxLevel > 1 ? $", ур. {_play.Own.Level} из {_play.Own.Def.MaxLevel}" : ""));

            var heal = s.BestHeal();
            if (heal != ItemId.None) { _healIcon.sprite = _ui.Sprite(Icons.Of(heal)); UiKit.Set(_healCount, s.Bag.Count(heal).ToString()); }
        }

        void Messages(float dt)
        {
            int row = 0;
            foreach (var t in _toasts)
            {
                if (t.Life <= 0f) continue;
                t.Life -= dt;
                if (t.Life <= 0f) { UiKit.Show(t.Line.Root, false); continue; }
                UiKit.Top(t.Line.Root, 0f, row * 56f, HudLayout.Get("Toasts").W, 54f);
                t.Line.Alpha = Mathf.Clamp01(t.Life * 1.6f) * (row == 0 ? 1f : 0.72f);
                row++;
            }
            int line = 0;
            foreach (var g in _gains)
            {
                if (g.Life <= 0f) continue;
                g.Life -= dt;
                if (g.Life <= 0f) { UiKit.Show(g.Root, false); continue; }
                UiKit.Top(g.Root, 0f, line++ * 58f, 300f, 52f);
            }
        }

        void Bars(float dt)
        {
            var camera = _play.World.Camera.Camera;
            _workLife -= dt;
            var work = _workLife > 0f ? camera.WorldToScreenPoint(_workAt + Vector3.up * 0.62f) : default;
            UiKit.Show(_work.Back, _workLife > 0f && work.z > 0.5f);
            if (_workLife > 0f) UiKit.Put(_work.Back.rectTransform, new HudRect(work.x / _ui.Scale - 80f, work.y / _ui.Scale, 160f, 18f));
            // Полоска над драконом не гаснет: на тёмном небе по ней его и находят.
            foreach (var a in _play.Flock.Actors) if (a.Dragon.Alive && a.Dragon.State != DragonState.Leave) ShowBar(null, a);
            foreach (var b in _bars)
            {
                if (b.Life > 0f) b.Life -= dt;
                var wyrm = b.Dragon?.Dragon;
                bool on = b.Life > 0f && (wyrm != null ? wyrm.Alive : b.Actor != null && b.Actor.Enemy != null && b.Actor.Enemy.Alive);
                Vector3 p = default;
                if (on) { p = camera.WorldToScreenPoint(wyrm != null ? b.Dragon.Above : b.Actor.Head); on = p.z > 0.5f && p.z < (wyrm != null ? 90f : 45f); }
                UiKit.Show(b.Bar.Back, on);
                if (!on) continue;
                float k = 1f / _ui.Scale;
                UiKit.Put(b.Bar.Back.rectTransform, new HudRect(p.x * k - 62f, p.y * k, 124f, 16f));
                b.Bar.Set(wyrm != null ? wyrm.Health / Dragon.MaxHealth : b.Actor.Enemy.Health / b.Actor.Enemy.Def.Health);
            }
        }

        /// <summary>Микрофон и голоса: есть только в игре с другом.</summary>
        public VoiceChat Voice;
        /// <summary>Сеть сейчас не успевает: игрок видит, почему друг движется неровно.</summary>
        public bool WeakLink;
        Image _micIcon;
        readonly List<Text> _names = new List<Text>();

        /// <summary>Имя над головой друга, вдали — с расстоянием. Пока он говорит, имя светится.</summary>
        void Names(GameSession s)
        {
            if (Voice != null)
            {
                string icon = Voice.Muted ? "I_MicOff" : "I_Mic";
                var sprite = _ui.Sprite(icon);
                if (_micIcon.sprite != sprite) _micIcon.sprite = sprite;
                _micIcon.color = Voice.Muted ? UiKit.Red : Voice.Talking ? UiKit.Amber : UiKit.Ink;
            }
            var friends = _play.Friends;
            while (_names.Count < friends.Count)
            {
                var t = _ui.Label(Root, "", 32, TextAnchor.MiddleCenter, UiKit.Ink, true, true);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.transform.SetAsFirstSibling();
                _names.Add(t);
            }
            var camera = _play.World.Camera.Camera;
            for (int i = 0; i < _names.Count; i++)
            {
                var f = i < friends.Count ? friends[i] : null;
                var p = f != null && f.Friend.Here ? camera.WorldToScreenPoint(f.Head) : default;
                bool on = p.z > 0.5f;
                UiKit.Show(_names[i], on);
                if (!on) continue;
                float d = Vec2.Distance(f.Friend.Position, s.Hero.Position), k = 1f / _ui.Scale;
                bool talks = Voice != null && Voice.Speaking(f.Friend.Number);
                UiKit.Set(_names[i], f.Friend.Name + (f.Friend.Alive ? "" : " пал") + (d > 15f ? $", {d:0} м" : "") + (WeakLink ? ", слабая связь" : ""));
                _names[i].color = talks ? UiKit.Amber : UiKit.Ink;
                UiKit.Put(_names[i].rectTransform, new HudRect(p.x * k - 150f, p.y * k, 300f, 44f));
            }
        }

        /// <summary>Счётчик кадров для замеров на настоящем телефоне: включается в настройках.</summary>
        void Frames()
        {
            float ms = Time.unscaledDeltaTime;
            _frameTime = Mathf.Lerp(_frameTime, ms, 0.05f);
            _worst = Mathf.Max(_worst * 0.995f, ms);
            UiKit.Show(_frames, _settings.ShowFrames);
            if (!_settings.ShowFrames || Time.frameCount % 15 != 0) return;
            long memory = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            _frames.text = $"{1f / _frameTime:0} к/с   {_frameTime * 1000f:0.0} мс   худший {_worst * 1000f:0} мс\nобъектов {_play.World.Field.Drawn}, пачек {_play.World.Field.Calls}, память {memory} МБ";
        }
    }
}
