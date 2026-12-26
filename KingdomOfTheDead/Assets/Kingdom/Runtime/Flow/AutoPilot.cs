using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Kotd.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
// С 6000.2 свой EntityId есть и у Unity: здесь нужен номер предмета карты.
using EntityId = Kotd.Core.EntityId;

namespace Kotd.Game
{
    /// <summary>
    /// Автопрогон сценария приёмки на настоящей сборке. Играет теми же командами, что и палец игрока, и пишет протокол,
    /// кадры и время кадра в папку autopilot рядом с сохранениями. Запуск — меню Kingdom, ключ -kotdAutopilot
    /// или adb shell am start … --ez kotdAutopilot true: на телефоне так же задаются и остальные ключи.
    /// В обычной игре не участвует.
    /// Ключ -kotdFast — для машины без видеокарты: игра идёт равными шагами, а рисуются почти только кадры для протокола.
    /// </summary>
    public sealed partial class AutoPilot : MonoBehaviour
    {
        public const string Flag = "kotd.autopilot";
        public GameRoot Game;

        readonly Stack<IEnumerator> _steps = new Stack<IEnumerator>();
        readonly StringBuilder _log = new StringBuilder();
        readonly List<float> _frames = new List<float>();
        readonly HashSet<ulong> _skip = new HashSet<ulong>();
        string _folder;
        int _passed, _failed, _shots, _errors;
        bool _arrived;

        GameSession S => Game.Play.Session;
        Controls C => Game.Controls;
        HeroState H => S.Hero;
        MapData Map => Game.World.Map;

        public static bool Requested
        {
            get
            {
#if UNITY_EDITOR
                bool asked = PlayerPrefs.GetInt(Flag, 0) == 1;
                PlayerPrefs.DeleteKey(Flag);
                if (asked) return true;
#endif
                return Has("-kotdAutopilot") || Has("-kotdNights") || Has("-kotdFolk") || Has("-kotdWork") || Has("-kotdSteed") || Has("-kotdTour") || Has("-kotdWorld") || Has("-kotdMic") || Has("-kotdFx") || Has("-kotdBuild") || (Has("-kotdHome") || Has("-kotdYard")) || Has("-kotdHost") || Has("-kotdJoin");
            }
        }

        static bool Has(string key)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                return intent.Call<bool>("getBooleanExtra", key.TrimStart('-'), false);
#else
            return Array.IndexOf(Environment.GetCommandLineArgs(), key) >= 0;
#endif
        }

        const float Step = 1f / 30f;
        const int Sparse = 30;
        int _taken;

        /// <summary>Равные шаги времени: итог не зависит от скорости машины.</summary>
        static void RunFast() { Time.captureDeltaTime = Step; OnDemandRendering.renderFrameInterval = Sparse; }

        void Start()
        {
            _folder = Path.Combine(Application.persistentDataPath, "autopilot");
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
            Directory.CreateDirectory(_folder);
            Application.logMessageReceived += OnLog;
            Voices.Said = (line, recorded) => { _said.TryGetValue(line, out int n); _said[line] = n + 1; if (!recorded) _mute.Add(line); };
            Note($"Сборка {Application.version}, Unity {Application.unityVersion}, {SystemInfo.deviceModel}, {SystemInfo.operatingSystem}");
            Note($"{SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}, память {SystemInfo.systemMemorySize} МБ, экран {Screen.width}×{Screen.height}, контент {Game.Content.Stamp}");
            if (Has("-kotdFast") || Has("-kotdNights") || Has("-kotdFolk") || Has("-kotdWork") || Has("-kotdSteed") || Has("-kotdTour") || Has("-kotdWorld") || Has("-kotdBuild") || (Has("-kotdHome") || Has("-kotdYard"))) RunFast();
            _steps.Push(Has("-kotdHost") ? HostStory() : Has("-kotdJoin") ? JoinStory() : Has("-kotdWorld") ? WorldStory() : Has("-kotdTour") ? TourStory() : Has("-kotdMic") ? MicStory() : Has("-kotdFx") ? FxStory() : (Has("-kotdHome") || Has("-kotdYard")) ? HomeStory() : Has("-kotdBuild") ? BuildStory() : Has("-kotdNights") ? (Has("-kotdLate") ? LateNights(5, 8) : Has("-kotdLast") ? LateNights(9, WaveTable.Goal) : TenNights()) : Has("-kotdFolk") ? FolkStory() : Has("-kotdWork") ? WorkStory() : Has("-kotdSteed") ? SteedStory() : Scenario());
        }

        readonly System.Collections.Generic.SortedDictionary<string, int> _said = new System.Collections.Generic.SortedDictionary<string, int>();
        readonly System.Collections.Generic.HashSet<string> _mute = new System.Collections.Generic.HashSet<string>();

        void OnDestroy() { Application.logMessageReceived -= OnLog; Voices.Said = null; }

        void OnLog(string text, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert || ++_errors > 20) return;
            _log.AppendLine($"[{Time.realtimeSinceStartup,6:0.0}] ОШИБКА UNITY: {text}\n{stack}");
        }

        /// <summary>Сценарий шагает до GameRoot: команда, отданная в этом кадре, в нём же и выполняется.</summary>
        void Update()
        {
            _clock += Frame;
            _frames.Add(Time.unscaledDeltaTime);
            _always?.Invoke();
            // Другим проверкам мертвецы на местах мешали бы: у них своя, -kotdHome -kotdLair.
            if (Game != null && Game.InGame && !Has("-kotdLair")) S.Lairs.Enabled = false;
            while (_steps.Count > 0)
            {
                bool more;
                try { more = _steps.Peek().MoveNext(); }
                catch (Exception e) { Debug.LogException(e); Check("Сценарий дошёл до конца", false, e.Message); _steps.Clear(); Finish(); return; }
                if (!more) { _steps.Pop(); if (_steps.Count == 0) Finish(); continue; }
                if (!(_steps.Peek().Current is IEnumerator inner)) return;
                _steps.Push(inner);
            }
        }

        // ---------------------------------------------------------------- протокол

        void Note(string text)
        {
            _log.AppendLine($"[{Time.realtimeSinceStartup,6:0.0}] {text}");
            Debug.Log("АВТОПРОГОН " + text);
            File.WriteAllText(Path.Combine(_folder, "log.txt"), _log.ToString());
        }

        void Check(string name, bool ok, string detail = "")
        {
            if (ok) _passed++; else _failed++;
            Note($"{(ok ? "ПРОШЛО " : "НЕ ПРОШЛО")} {name}{(detail.Length > 0 ? ": " + detail : "")}");
        }

        /// <summary>Время кадра с прошлой отметки.</summary>
        void Speed(string where)
        {
            if (_frames.Count < 10) { _frames.Clear(); return; }
            _frames.Sort();
            float sum = 0f;
            foreach (float f in _frames) sum += f;
            Note($"Кадры, {where}: в среднем {_frames.Count / sum:0} к/с, 95% кадров быстрее {_frames[_frames.Count * 95 / 100] * 1000f:0} мс, худший {_frames[_frames.Count - 1] * 1000f:0} мс, объектов {Game.World.Field.Drawn}, пачек {Game.World.Field.Calls}");
            _frames.Clear();
        }

        /// <summary>Снимает кадр и ждёт, пока он готов: иначе на нём окажется то, что сценарий сделал следом.</summary>
        IEnumerator Shot(string name)
        {
            int before = _taken;
            StartCoroutine(Capture($"{++_shots:00}_{name}.png"));
            while (_taken == before) yield return null;
        }

        IEnumerator Capture(string file)
        {
            bool sparse = Time.captureDeltaTime > 0f;
            if (sparse)
            {
                // Кадр для протокола рисуется целиком, вместе с тенями и интерфейсом, поэтому перед ним идут ещё два.
                OnDemandRendering.renderFrameInterval = 1;
                yield return null;
                yield return null;
            }
            yield return new WaitForEndOfFrame();
            var t = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_folder, file), t.EncodeToPNG());
            Destroy(t);
            if (sparse) OnDemandRendering.renderFrameInterval = Sparse;
            _taken++;
        }

        void Finish()
        {
            C.Clear();
            if (_said.Count > 0)
            {
                var lines = new System.Collections.Generic.List<string>();
                foreach (var p in _said) lines.Add($"{p.Key} ×{p.Value}");
                Note("Сказано вслух: " + string.Join(", ", lines));
                Check("У каждой реплики есть запись", _mute.Count == 0, string.Join(", ", _mute));
            }
            Check("Без ошибок Unity в журнале", _errors == 0, _errors.ToString());
            Note($"ИТОГ: прошло {_passed}, не прошло {_failed}. Папка {_folder}");
#if !UNITY_EDITOR && !UNITY_ANDROID
            Application.Quit(_failed);
#endif
        }

        // ---------------------------------------------------------------- движение

        static IEnumerator Wait(float seconds) { for (float t = 0f; t < seconds; t += Frame) yield return null; }

        /// <summary>Кадр в счёте игры: длинный кадр она замедляет, а не прыгает через него. На медленном телефоне настоящих секунд уходит больше.</summary>
        static float Frame => Mathf.Min(Time.timeScale > 0f ? Time.deltaTime : Time.unscaledDeltaTime, 0.05f);
        float _clock;

        /// <summary>Замер на каждом кадре, чем бы ни был занят сценарий: пока снимается один житель, другой успевает сделать дело.</summary>
        Action _always;

        /// <summary>Ждёт условия не дольше limit секунд игры.</summary>
        static IEnumerator Until(Func<bool> done, float limit) { for (float t = 0f; t < limit && !done(); t += Frame) yield return null; }

        void Steer(float yaw, float tilt, bool sprint)
        {
            var camera = Game.World.Camera;
            C.Look = new Vector2(Mathf.Clamp(Angles.Delta(camera.Yaw, yaw), -260f * Frame, 260f * Frame), Mathf.Clamp(13f - camera.Pitch, -1f, 1f));
            float a = (yaw - camera.Yaw) * Mathf.Deg2Rad;
            C.Move = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * tilt;
            C.Sprint = sprint;
        }

        void Halt() { C.Move = Vector2.zero; C.Sprint = false; }

        List<Vec2> Route(Vec2 to)
        {
            var from = H.Position;
            var walls = new List<Obb>();
            foreach (var h in Map.Village) walls.Add(h.Footprint.Grow(0.6f));
            foreach (var b in S.Buildings) if (b.BlocksPath) walls.Add(b.Footprint.Grow(0.6f));
            var nav = new GridNav((from + to) * 0.5f, Vec2.Distance(from, to) * 0.5f + 70f, 1f, p =>
            {
                if (!PlanningGrid.InBounds(p) || Map.Grid.SlopeDegrees(p) > 38f || Map.Grid.IsWater(p) && Map.WaterDepth(p) > MapData.WadeDepth * 0.95f) return false;
                foreach (var w in walls) if (w.Contains(p)) return false;
                return true;
            });
            return nav.Find(from, to, out _);
        }

        /// <summary>Идёт к точке, как игрок: видит впереди дома, стволы, камни и ящики и огибает их. Упёрся — берёт в сторону и смотрит заново.</summary>
        IEnumerator Go(Vec2 target, float near, float limit, bool sprint = false)
        {
            var trail = new Trail(Map, S.Buildings, 0.36f, false);
            trail.Go(H.Position, target);
            yield return Until(trail.Poll, 8f);
            var path = trail.Ready ? null : Route(target);
            int next = 0;
            float stuck = 0f, side = 1f;
            var mark = H.Position;
            _arrived = false;
            for (float t = 0f; t < limit; t += Frame)
            {
                var at = H.Position;
                if (Vec2.Distance(at, target) <= near) { _arrived = true; break; }
                Vec2 to;
                if (path == null) { to = trail.Walk(at, 1.5f) - at; if (to.Length < 0.3f) to = target - at; }
                else
                {
                    while (next < path.Count - 1 && Vec2.Distance(at, path[next]) < 2.4f) next++;
                    to = (next < path.Count - 1 ? path[next] : target) - at;
                }
                stuck += Frame;
                if (Vec2.Distance(at, mark) > 1.2f) { mark = at; stuck = 0f; }
                if (stuck > 2.4f) { stuck = 0.7f; side = -side; trail.Rest(); }
                Steer(to.Yaw + (stuck > 0.7f ? side * 75f : 0f), 1f, sprint && stuck < 0.7f);
                yield return null;
            }
            Halt();
        }

        IEnumerator Face(Vec2 target) { for (float t = 0f; t < 0.5f; t += Frame) { Steer((target - H.Position).Yaw, 0.16f, false); yield return null; } Halt(); }

        // ---------------------------------------------------------------- сценарий

        IEnumerator Scenario()
        {
            yield return Until(() => Game.InMenu, 180f);
            Check("Остров загружен, меню открыто", Game.InMenu, $"с запуска {Time.realtimeSinceStartup:0.0} с, из них подготовка вида {Rehearsal.Took:0.0} с");
            if (!Game.InMenu) yield break;
            yield return Wait(1.5f);
            yield return Shot("menu");
            Speed("меню");

            Game.StartNew(7);
            yield return Until(() => Game.InGame, 60f);
            yield return Wait(1f);
            float ground = Map.Elevation(H.Position);
            Check("Герой стоит на земле", Mathf.Abs(H.Elevation - ground) < 0.35f, $"герой {H.Elevation:0.00}, рельеф {ground:0.00}");
            Check("Начало с нуля", S.Heart == null && S.Buildings.Count == 0 && S.Bag.IsEmpty && Vec2.Distance(H.Position, Map.Start.Position) < 2f);
            yield return Shot("spawn");
            yield return Touches();
            yield return Moves();
            yield return Wait(1f);
            Check("Новичку показано ближайшее дерево", Game.Hud.Lesson.HasValue, Game.Hud.Lesson.HasValue ? $"до него {Vector3.Distance(Game.Hud.Lesson.Value, Game.Play.Hero.Position):0} м" : "знака нет");
            yield return Shot("lesson");
            yield return Gather(ItemId.Wood, 12, true);
            yield return Gather(ItemId.Stone, 6, false);
            Speed("лес, рубка");
            yield return Village();
            yield return Settle();
            yield return SaveAndLoad();
            yield return Night();
            yield return Defeat();
        }

        /// <summary>Каждая видимая кнопка доступна пальцу, а касание доходит до героя.</summary>
        IEnumerator Touches()
        {
            var hits = new List<RaycastResult>();
            string covered = "";
            int count = 0;
            foreach (var b in Game.Hud.Root.GetComponentsInChildren<ActionButton>())
            {
                count++;
                var e = Finger(b.transform.position, 1);
                EventSystem.current.RaycastAll(e, hits);
                if (hits.Count == 0 || !hits[0].gameObject.transform.IsChildOf(b.transform)) covered += $" {b.name}({(hits.Count > 0 ? hits[0].gameObject.name : "ничего")})";
            }
            Check("Кнопки не перекрыты", covered.Length == 0 && count >= 7, count + " кнопок" + covered);

            var stick = Game.Hud.Root.GetComponentInChildren<Stick>();
            var push = Finger(stick.Base.position, 2);
            var from = H.Position;
            ExecuteEvents.Execute(stick.gameObject, push, ExecuteEvents.pointerDownHandler);
            push.position += Vector2.up * stick.Radius * Game.Hud.Scale;
            ExecuteEvents.Execute(stick.gameObject, push, ExecuteEvents.dragHandler);
            float yaw = Game.World.Camera.Yaw;
            var swipe = Finger(new Vector2(Screen.width * 0.6f, Screen.height * 0.6f), 3);
            var pad = Game.Hud.Root.GetComponentInChildren<LookPad>().gameObject;
            ExecuteEvents.Execute(pad, swipe, ExecuteEvents.pointerDownHandler);
            for (float t = 0f; t < 0.8f; t += Frame)
            {
                swipe.delta = new Vector2(Screen.height * 0.25f * Frame, 0f);
                swipe.position += swipe.delta;
                ExecuteEvents.Execute(pad, swipe, ExecuteEvents.dragHandler);
                yield return null;
            }
            ExecuteEvents.Execute(pad, swipe, ExecuteEvents.pointerUpHandler);
            float moved = Vec2.Distance(H.Position, from), turned = Mathf.Abs(Angles.Delta(yaw, Game.World.Camera.Yaw));
            ExecuteEvents.Execute(stick.gameObject, push, ExecuteEvents.pointerUpHandler);
            Check("Джойстик и камера двумя пальцами сразу", moved > 1.5f && turned > 10f, $"прошёл {moved:0.0} м, камера {turned:0}°");
            yield return Until(() => Game.Play.Hero.Speed < 0.3f, 2f);
            Check("Отпустил джойстик — герой встал", Game.Play.Hero.Speed < 0.3f && C.Move == Vector2.zero);

            foreach (var b in Game.Hud.Root.GetComponentsInChildren<ActionButton>())
            {
                if (b.name != "Attack") continue;
                var tap = Finger(b.transform.position, 4);
                ExecuteEvents.Execute(b.gameObject, tap, ExecuteEvents.pointerDownHandler);
                yield return null;
                yield return null;
                Check("Кнопка удара", Game.Play.Hero.Attacking);
                ExecuteEvents.Execute(b.gameObject, tap, ExecuteEvents.pointerUpHandler);
            }
            yield return Until(() => !Game.Play.Hero.Busy, 3f);
        }

        static PointerEventData Finger(Vector2 at, int id) => new PointerEventData(EventSystem.current) { position = at, pressPosition = at, pointerId = id };

        IEnumerator Moves()
        {
            float floor = H.Elevation, top = floor, time = 0f;
            C.Jump = true;
            yield return null;
            for (; time < 3f && Game.Play.Hero.Busy; time += Frame) { top = Mathf.Max(top, H.Elevation); yield return null; }
            Check("Прыжок с места", time > 0.9f && time < 1.9f && top - floor > 0.65f, $"{time:0.00} с, высота {top - floor:0.00} м");

            C.Block = true;
            yield return Wait(0.3f);
            Check("Щит поднимается", H.Blocking);
            yield return Shot("shield");
            C.Block = false;
            yield return Wait(0.3f);
        }

        IEnumerator Gather(ItemId item, int need, bool trees)
        {
            var found = new List<VhmpRecord>();
            float begin = _clock;
            int felled = 0;
            while (S.Bag.Count(item) < need && _clock - begin < 300f)
            {
                found.Clear();
                if (trees) Map.Nearby(H.Position, 60f, found, null); else Map.Nearby(H.Position, 160f, null, found);
                found.RemoveAll(r => S.Harvest.StateOf(r.Id) != HarvestState.Intact || _skip.Contains(r.Id.Key));
                if (found.Count == 0) break;
                found.Sort((a, b) => Vec2.SqrDistance(a.Position, H.Position).CompareTo(Vec2.SqrDistance(b.Position, H.Position)));
                var r0 = found[0];
                float radius = trees ? Map.SpeciesOf(r0).Trunk * r0.Scale : MapData.RockRadius(Map.NameOf(r0)) * r0.Scale;
                yield return Go(r0.Position, radius + 1.25f, 60f);
                if (!_arrived) { _skip.Add(r0.Id.Key); continue; }
                yield return Face(r0.Position);
                C.AttackHeld = true;
                yield return Until(() => S.Harvest.StateOf(r0.Id) != HarvestState.Intact, 40f);
                C.AttackHeld = false;
                if (S.Harvest.StateOf(r0.Id) == HarvestState.Intact) { _skip.Add(r0.Id.Key); continue; }
                if (++felled == 1 && trees)
                {
                    yield return Wait(0.8f);
                    yield return Shot("tree_falls");
                    yield return Wait(2f);
                    Check("Дерево упало, остался пень", S.Harvest.StateOf(r0.Id) == HarvestState.Felled, Map.NameOf(r0));
                    yield return Shot("stump");
                }
                yield return Until(() => !Game.Play.Hero.Busy, 3f);
            }
            Check(trees ? "Добыта древесина" : "Добыт камень", S.Bag.Count(item) >= need, $"{S.Bag.Count(item)} из {need} за {_clock - begin:0} с");
        }

        /// <summary>Контрольный маршрут из задания: лес → брод → Старый Брод, дом и лут внутри.</summary>
        IEnumerator Village()
        {
            yield return Go(new Vec2(-92f, 38f), 4f, 90f, true);
            Check("Лес → брод", _arrived, H.Position.ToString());
            float deepest = 0f;
            var crossing = Go(new Vec2(-74f, 20f), 3f, 40f);
            bool shown = false;
            while (crossing.MoveNext()) { deepest = Mathf.Max(deepest, Map.WaterDepth(H.Position)); if (deepest > 0.3f && !shown) { shown = true; yield return Shot("ford"); } yield return null; }
            Check("Брод перейдён", _arrived, $"глубже всего {deepest:0.00} м");

            SettlementBuilding house = null;
            PropPlacement loot = null;
            foreach (var h in Map.Village)
                foreach (var p in Map.Furniture)
                    if (house == null && Interactor.HasDoor(h.Model) && p.ParentBuildingId == h.Id && p.HasLoot) { house = h; loot = p; }
            if (house == null) { Check("В деревне есть дом с лутом", false); yield break; }
            var outside = house.Door + (house.Door - house.Position).Normalized * 1.3f;
            yield return Go(outside, 0.7f, 120f, true);
            Check("Брод → Старый Брод", _arrived, house.Id);
            Speed("дорога и деревня");
            yield return Shot("village");
            yield return Face(house.Door);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Door, 2f);
            C.Interact = true;
            yield return Wait(1.4f);
            Check("Дверь открылась", S.Opened.Contains(house.Id));
            var inside = house.Door + (house.Position - house.Door).Normalized * 1.4f;
            yield return Walk(inside, 0.5f, 8f);
            Check("Вошёл в дом", house.Footprint.Contains(H.Position), $"{Vec2.Distance(H.Position, house.Position):0.0} м до середины");
            yield return Shot("interior");
            yield return Walk(loot.Position, 1.25f, 10f);
            yield return Face(loot.Position);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Loot, 2f);
            var prop = Game.Play.Current.Prop;
            int before = Items();
            C.Interact = true;
            yield return Wait(1.3f);
            Check("Лут попал в сумку", prop != null && Items() > before && S.Loot.IsOpened(prop.Id), prop != null ? $"{prop.Model}: +{Items() - before}" : "предмета под рукой нет");
            yield return Shot("loot");
            // Обратно тем же путём: сначала к двери, потом наружу.
            yield return Walk(inside, 0.6f, 10f);
            yield return Walk(outside, 0.8f, 12f);
            Check("Вышел из дома", _arrived);
        }

        int Items() { int n = 0; foreach (var s in S.Bag.Snapshot()) n += s.Count; return n; }

        /// <summary>Короткий путь напрямую: внутри домов сетка маршрута не нужна.</summary>
        IEnumerator Walk(Vec2 target, float near, float limit)
        {
            _arrived = false;
            for (float t = 0f; t < limit && !_arrived; t += Frame)
            {
                _arrived = Vec2.Distance(H.Position, target) <= near;
                if (!_arrived) Steer((target - H.Position).Yaw, 0.5f, false);
                yield return null;
            }
            Halt();
        }

        IEnumerator Settle()
        {
            yield return Gather(ItemId.Wood, 40, true);
            var camp = Map.Camps[0].Position;
            yield return Go(camp + new Vec2(4f, 0f), 1.5f, 200f, true);
            Check("Пришёл на участок", _arrived, Map.Camps[0].Name);
            int wood = S.Bag.Count(ItemId.Wood), stone = S.Bag.Count(ItemId.Stone);
            yield return Place(BuildingType.Heart, camp, 0f);
            yield return null;
            Check("Сердце стоит — знак новичка убран", !Game.Hud.Lesson.HasValue);
            Check("Сердце поставлено, цена списана", S.Heart != null && wood - S.Bag.Count(ItemId.Wood) == 12 && stone - S.Bag.Count(ItemId.Stone) == 6);
            yield return Shot("heart");
            if (S.Heart == null) yield break;
            int before = S.Buildings.Count;
            for (int i = 0; i < 3; i++) yield return Place(i == 1 ? BuildingType.Fence : BuildingType.Palisade, camp + new Vec2(-3f + 3f * i, 6.5f), 0f);
            Check("Стены поставлены", S.Buildings.Count > before, $"{S.Buildings.Count - before} из 3");
            yield return Shot("walls");
            yield return Until(() => Game.Play.Nav.IsReady(ZombieDef.Get(ZombieType.Ordinary)), 25f);
            Check("NavMesh построен", Game.Play.Nav.IsReady(ZombieDef.Get(ZombieType.Ordinary)));
            Speed("стройка");
        }

        IEnumerator Place(BuildingType type, Vec2 at, float yaw)
        {
            var build = Game.Play.Build;
            build.Open(BuildingDef.Get(type));
            build.Override = at;
            build.Yaw = yaw;
            yield return Wait(0.6f);
            if (type == BuildingType.Heart) { yield return Shot("preview"); yield return Wait(0.2f); }
            if (!build.Confirm(out string problem)) Note($"{type}: {problem}");
            build.Override = null;
            build.Close();
            yield return Wait(0.6f);
        }

        IEnumerator SaveAndLoad()
        {
            if (S.Heart == null) yield break;
            string Digest() => $"построек {S.Buildings.Count}, сердце {S.Heart?.Health:0}, вещей {Items()}, вырублено {S.Harvest.ChangedCount}, вскрыто {S.Loot.OpenedCount}, кучек {S.Piles.Count}, дверей {S.Opened.Count}, день {S.Cycle.Day}";
            string before = Digest();
            var at = H.Position;
            Note(Game.SaveNow());
            Game.Continue();
            yield return Until(() => Game.InGame, 60f);
            yield return Wait(0.5f);
            Check("Загрузка вернула то же состояние", before == Digest() && Vec2.Distance(at, H.Position) < 0.5f, before == Digest() ? before : $"было: {before}; стало: {Digest()}");
        }

        IEnumerator Night()
        {
            if (S.Heart == null) yield break;
            Note("Закат приближен только для проверки: SkipTo(5)");
            Dusk(5f);
            yield return Go(S.Heart.Position + new Vec2(3.5f, 0f), 1f, 20f);
            yield return Until(() => S.Enemies.Count > 0, 40f);
            Check("В первое нападение идут обычные зомби", S.Wave.Total == WaveTable.Compose(1, S.Seed).Count && S.Enemies.Count > 0 && S.Enemies[0].Def.Type == ZombieType.Ordinary, $"{S.Wave.Total}");
            if (S.Enemies.Count == 0) yield break;
            yield return Shot("night");
            var e = S.Enemies[0];
            var last = e.Position;
            float jump = 0f, far = Vec2.Distance(e.Position, H.Position);
            bool struck = false, blocked = false;
            Game.Play.HeroStruck += (power, shield) => { struck = true; blocked |= shield; };
            for (float t = 0f; t < 200f && e.Alive && Vec2.Distance(e.Position, H.Position) > 4f; t += Frame)
            {
                jump = Mathf.Max(jump, Vec2.Distance(e.Position, last) - e.Def.RunPace * 1.6f * Frame);
                last = e.Position;
                yield return null;
            }
            Check("Зомби дошёл сам, без телепортов", Vec2.Distance(e.Position, H.Position) <= 4f && jump < 0.6f, $"с {far:0} м, лишний скачок {jump:0.00} м");
            yield return Shot("zombie");
            float facing = Mathf.Abs(Angles.Delta(e.Yaw, (H.Position - e.Position).Yaw));
            Check("Зомби смотрит на цель", facing < 60f, $"{facing:0}°");
            C.Block = true;
            for (float t = 0f; t < 25f && !struck; t += Frame) { if (Vec2.Distance(e.Position, H.Position) < 6f) Game.World.Camera.Yaw = (e.Position - H.Position).Yaw; yield return null; }
            C.Block = false;
            Check("Щит принял удар", struck && blocked);
            yield return Wait(0.4f);
            for (float t = 0f; t < 60f && e.Alive && H.Alive; t += Frame)
            {
                var to = e.Position - H.Position;
                if (to.Length > 1.7f) { C.AttackHeld = false; Steer(to.Yaw, 1f, false); } else { Halt(); C.AttackHeld = true; }
                yield return null;
            }
            C.AttackHeld = false;
            Halt();
            Check("Зомби убит", !e.Alive && S.Kills == 1, $"здоровье героя {H.Health:0}");
            yield return Wait(1.2f);
            yield return Shot("killed");
            Speed("ночь и бой");
            // Ночь длится до последнего мертвеца: добиваем остальных. Здесь проверяют рассвет, а не сложность, поэтому герой не гибнет.
            for (float t = 0f; t < 400f && S.Cycle.Day < 2 && S.Status == SessionStatus.Playing; t += Frame) { H.Heal(HeroState.MaxHealth); H.Stamina = 100f; Fight(); yield return null; }
            Halt();
            Check("Рассвет, день 2", S.Cycle.Day == 2 && S.Cycle.Phase == DayPhase.Day);
            yield return Shot("dawn");
        }

        IEnumerator Defeat()
        {
            if (S.Heart == null) yield break;
            Note("Для проверки поражения прочность сердца снижена до 25, герой уходит");
            var heart = S.Heart;
            heart.Health = 25f;
            foreach (var b in S.Buildings.ToArray()) if (b.Def.IsWall) S.Demolish(b, out _);
            Dusk(2f);
            yield return Go(heart.Position + new Vec2(-34f, 18f), 4f, 40f);
            yield return Until(() => S.Status == SessionStatus.Defeat, 260f);
            Check("Зомби разрушил сердце — поражение", S.Status == SessionStatus.Defeat && S.Heart == null, $"врагов {S.Enemies.Count}");
            yield return Until(() => Game.Top is ResultScreen, 8f);
            Check("Экран поражения открыт", Game.Top is ResultScreen);
            yield return Until(() => false, 0.5f);
            yield return Shot("defeat");
            yield return Until(() => false, 0.5f);
        }
    }
}
