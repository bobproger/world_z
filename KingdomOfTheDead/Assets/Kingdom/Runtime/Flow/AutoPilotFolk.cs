using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>
    /// Жители на настоящей сборке, ключ -kotdFolk: найти в доме и позвать, дойти до поселения за стеной с воротами, раздать работы
    /// на экране, поручить стройку, сохранить и загрузить, пережить ночь и встретить утро. Добыча и дорога героя проверены в основном
    /// сценарии, поэтому материалы выдаются, а герой переносится.
    /// </summary>
    public sealed partial class AutoPilot
    {
        readonly Dictionary<Villager, Watch> _folk = new Dictionary<Villager, Watch>();
        readonly List<VhmpRecord> _trunks = new List<VhmpRecord>();
        string _broken = "";

        IEnumerator FolkStory()
        {
            yield return Until(() => Game.InMenu, 180f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 60f);
            S.Config.Refugees = false;
            Note("Материалы выданы, герой переносится: проверяются только жители");
            var camp = Map.Camps[0].Position;
            Stand(camp + new Vec2(4f, 0f));
            Supply();
            yield return Wait(1f);
            Clear(camp, 10.5f);
            Raise(BuildingType.Heart, camp, 0f);
            Check("Сердце поставлено", S.Heart != null);
            if (S.Heart == null) yield break;
            // Замкнутый частокол с закрытыми воротами: створку люди открывают сами.
            int walls = 0;
            foreach (var (type, at, yaw) in Fortress()) if (type != BuildingType.Tower && Raise(type, camp + at, yaw) != null) walls++;
            var hut = Raise(BuildingType.Hut, camp + new Vec2(-5.2f, 5.2f), 180f);
            var chest = Raise(BuildingType.Chest, camp + new Vec2(4.6f, -3.4f), 0f);
            S.Bag.Add(ItemId.Food, 2);
            S.Bag.Add(ItemId.Water, 2);
            var farm = Raise(BuildingType.Farm, camp + new Vec2(-5.6f, -5.6f), 0f);
            Check("Поселение поставлено", walls == 24 && hut != null && chest != null && farm != null, $"стен и ворот {walls} из 24, хижина {hut != null}, сундук {chest != null}, ферма {farm != null}");
            if (hut == null || chest == null || farm == null) yield break;
            chest.Storage.Add(ItemId.Food, 8);
            chest.Storage.Add(ItemId.Water, 8);

            yield return Find(S.Folk.Get(1));
            string refused = "";
            for (int id = 2; id <= 5; id++) if (!S.Folk.Call(S.Folk.Get(id), out string problem)) refused += $" {S.Folk.Get(id).Name}: {problem};";
            Check("Остальные позваны", refused.Length == 0, refused);
            Check("Шестому места нет", !S.Folk.Call(S.Folk.Get(7), out string why), why ?? "");
            yield return Arrive();
            yield return Assign();
            yield return Plans(camp);
            yield return Work(chest);
            yield return Climbs();
            yield return Reload();
            yield return Evening(hut);
            yield return Dawn();
        }

        Building Raise(BuildingType type, Vec2 at, float yaw)
        {
            Supply();
            var built = S.Build(BuildingDef.Get(type), at, yaw, Map, out var how);
            if (built == null) Note($"  {type} в {at}: {how.Message}");
            return built;
        }

        // ---------------------------------------------------------------- шаги

        /// <summary>Как игрок: подойти к дому, открыть дверь, войти, увидеть человека и позвать.</summary>
        IEnumerator Find(Villager v)
        {
            var path = v.Hideout.Path;
            Stand(path[path.Length - 1]);
            Game.World.Camera.Yaw = (path[path.Length - 2] - H.Position).Yaw;
            yield return Wait(2f);
            yield return Face(path[path.Length - 2]);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Door, 3f);
            C.Interact = true;
            yield return Wait(1.4f);
            Check("Дверь дома с выжившими открыта", S.Opened.Contains(v.Def.House), v.Def.House);
            for (int i = path.Length - 2; i > 0; i--) yield return Walk(path[i], 0.5f, 8f);
            yield return Walk(v.Position, 1.7f, 8f);
            yield return Face(v.Position);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Survivor, 3f);
            var who = Game.Play.Current.Person;
            Check("Выживший найден в доме", who != null && Game.Play.People.Find(who) != null, who?.Name ?? $"никого: герой {H.Position} высота {H.Elevation:0.00}, до него {Vec2.Distance(H.Position, v.Position):0.0} м, высота {v.Elevation:0.00}, под рукой {Game.Play.Current.Kind} {Game.Play.Current.Title}");
            yield return Shot("survivor");
            if (who == null) yield break;
            C.Interact = true;
            yield return Wait(1.6f);
            Check("Выживший позван и идёт", who.Stage == VillagerStage.Travelling, who.Status);
            yield return Shot("called");
        }

        IEnumerator Arrive()
        {
            float start = _clock;
            bool shown = false;
            while (Settled() < 5 && _clock - start < 260f)
            {
                Observe();
                if (!shown && _clock - start > 16f) { shown = true; yield return See(S.Folk.Get(3), "travel"); yield return Stroll(S.Folk.Get(3), "walk_travel"); }
                yield return null;
            }
            Check("Все дошли до сердца", Settled() == 5, $"{Settled()} из 5 за {_clock - start:0} с");
            Walkers("дорога");
        }

        int Settled() { int n = 0; foreach (var v in S.Folk.People) if (v.Settled) n++; return n; }

        /// <summary>Работы раздаются теми же касаниями, что у игрока: сердце → «Жители» → значок в строке.</summary>
        IEnumerator Assign()
        {
            Stand(S.Heart.Position + new Vec2(0f, -2.7f));
            yield return Wait(0.6f);
            yield return Face(S.Heart.Position);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Heart, 3f);
            C.Interact = true;
            yield return Until(() => Game.Top is HeartScreen, 2f);
            Check("Экран сердца открыт", Game.Top is HeartScreen);
            yield return Shot("heart_screen");
            Tap(b => UiKit.TextOf(b) != null && UiKit.TextOf(b).text.StartsWith("Жители", System.StringComparison.Ordinal));
            yield return Until(() => Game.Top is FolkScreen, 2f);
            Check("Экран жителей открыт", Game.Top is FolkScreen);
            yield return Drawn();
            var jobs = new[] { Job.Woodcutter, Job.Builder, Job.Farmer, Job.WaterCarrier };
            string wrong = "";
            for (int i = 0; i < jobs.Length; i++)
            {
                var v = S.Folk.Get(i + 1);
                string cell = v.Name + " " + jobs[i];
                Tap(b => b.name == cell);
                yield return Drawn();
                if (v.Job != jobs[i]) wrong += $" {cell}";
            }
            Check("Работы розданы касанием", wrong.Length == 0, wrong);
            // Стражник без обучения остался только в старых сохранениях: здесь он нужен, чтобы проверить их.
            S.Folk.Assign(S.Folk.Get(5), Job.Guard);
            yield return Shot("folk_screen");
            while (Game.Top != null) Game.Top.Closed();
            yield return Wait(0.3f);
        }

        /// <summary>Пока экран не нарисован, Unity не видит его кнопок под пальцем, а в этом режиме рисуется не каждый кадр.</summary>
        static IEnumerator Drawn()
        {
            int before = OnDemandRendering.renderFrameInterval;
            OnDemandRendering.renderFrameInterval = 1;
            for (int i = 0; i < 3; i++) yield return null;
            OnDemandRendering.renderFrameInterval = before;
        }

        /// <summary>Касание кнопки в списке: сперва палец пролистывает до её строки.</summary>
        IEnumerator Pick(System.Predicate<Button> which)
        {
            foreach (var b in Game.Hud.Root.root.GetComponentsInChildren<Button>())
            {
                if (!which(b)) continue;
                var list = b.GetComponentInParent<ScrollRect>();
                if (list == null) break;
                var r = (RectTransform)b.transform;
                var window = list.viewport != null ? list.viewport : (RectTransform)list.transform;
                var c = window.InverseTransformPoint(r.TransformPoint(r.rect.center));
                float half = r.rect.height * 0.6f, low = window.rect.yMin + half - c.y, high = c.y - (window.rect.yMax - half);
                if (low > 0f) list.content.anchoredPosition += new Vector2(0f, low);
                else if (high > 0f) list.content.anchoredPosition -= new Vector2(0f, high);
                break;
            }
            yield return Drawn();
            Tap(which);
        }

        /// <summary>Касание кнопки экрана: до неё должен доставать палец.</summary>
        void Tap(System.Predicate<Button> which)
        {
            var hits = new List<RaycastResult>();
            foreach (var b in Game.Hud.Root.root.GetComponentsInChildren<Button>())
            {
                if (!which(b)) continue;
                var r = (RectTransform)b.transform;
                var e = Finger(r.TransformPoint(r.rect.center), 5);
                EventSystem.current.RaycastAll(e, hits);
                if (hits.Count == 0 || !hits[0].gameObject.transform.IsChildOf(b.transform)) { Note($"  кнопку {b.name} накрывает {(hits.Count > 0 ? hits[0].gameObject.name : "ничего")}"); return; }
                ExecuteEvents.Execute(b.gameObject, e, ExecuteEvents.pointerClickHandler);
                return;
            }
        }

        /// <summary>Поручить строителю три звена второй стены за воротами.</summary>
        IEnumerator Plans(Vec2 camp)
        {
            Stand(camp + new Vec2(12.5f, 0f));
            Game.World.Camera.Yaw = 90f;
            yield return Wait(0.5f);
            var build = Game.Play.Build;
            build.Open(BuildingDef.Get(BuildingType.Palisade));
            for (int i = 0; i < 3; i++)
            {
                build.Override = camp + new Vec2(17f, -3f + i * 3f);
                build.Yaw = 90f;
                yield return Wait(0.4f);
                if (i == 1) yield return Shot("plan_mode");
                foreach (var b in Game.Hud.Root.GetComponentsInChildren<ActionButton>())
                {
                    if (b.name != "Plan") continue;
                    var tap = Finger(b.transform.position, 6);
                    ExecuteEvents.Execute(b.gameObject, tap, ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.Execute(b.gameObject, tap, ExecuteEvents.pointerUpHandler);
                }
                yield return Wait(0.2f);
            }
            build.Override = null;
            build.Close();
            yield return Wait(0.6f);
            Check("Планы намечены", S.Folk.Plans.Count == 3, S.Folk.Plans.Count.ToString());
            yield return Shot("plans");
        }

        /// <summary>Каждый занят своим делом, и дело видно по запасам.</summary>
        IEnumerator Work(Building chest)
        {
            int Stock(ItemId item) { int n = chest.Storage.Count(item); foreach (var p in S.Piles) foreach (var i in p.Items) if (i.Item == item) n += i.Count; return n; }
            int wood = Stock(ItemId.Wood), food = Stock(ItemId.Food), water = Stock(ItemId.Water), walls = S.Buildings.Count, felled = 0;
            S.Folk.TreeStruck += (v, tree, r) => { if (r.Finished) felled++; };
            float start = _clock, dry = 99f;
            var acts = new Dictionary<VillagerAct, string> { [VillagerAct.Chop] = "woodcutter", [VillagerAct.Hammer] = "builder", [VillagerAct.Dig] = "farmer", [VillagerAct.Draw] = "water" };
            _always = () => { foreach (var v in S.Folk.People) if (v.Settled && v.Brain.Doing == VillagerAct.Draw) dry = Mathf.Min(dry, Shore(v.Position)); };
            string done = "";
            bool Ready(ref string text, string name, bool ok) { if (ok && !text.Contains(name)) text += $" {name} {_clock - start:0} с;"; return ok; }
            while (_clock - start < 330f)
            {
                Observe();
                foreach (var v in S.Folk.People)
                {
                    // Вдали тело не анимируется, поэтому спрашиваем о самом деле, а не о движении.
                    var act = v.Settled ? v.Brain.Doing : VillagerAct.None;
                    if (!acts.TryGetValue(act, out string name)) continue;
                    acts.Remove(act);
                    yield return See(v, name);
                    break;
                }
                bool all = Ready(ref done, "дерево срублено", felled > 0);
                all &= Ready(ref done, "дрова на складе", Stock(ItemId.Wood) >= wood + Settlement.WoodLoad);
                all &= Ready(ref done, "стена достроена", S.Folk.Plans.Count == 0 && S.Buildings.Count == walls + 3);
                all &= Ready(ref done, "еда на складе", Stock(ItemId.Food) > food);
                all &= Ready(ref done, "вода на складе", Stock(ItemId.Water) > water);
                if (all && acts.Count == 0) break;
                yield return null;
            }
            _always = null;
            Check("Лесоруб валит лес и носит дрова", done.Contains("дерево") && done.Contains("дрова"), $"деревьев {felled}, дров {wood}→{Stock(ItemId.Wood)}");
            Check("Строитель поставил намеченное", done.Contains("стена"), $"планов осталось {S.Folk.Plans.Count}, построек {walls}→{S.Buildings.Count}");
            Check("Фермер собрал урожай", done.Contains("еда"), $"еды {food}→{Stock(ItemId.Food)}");
            Check("Водонос принёс воду с настоящего берега", done.Contains("вода") && dry < 1.6f, $"воды {water}→{Stock(ItemId.Water)}, до воды {dry:0.0} м");
            Note("Готово:" + done);
            Roll();
            Walkers("работа");
            yield return See(S.Folk.Get(4), "carrier");
            // Походка у самого поселения: здесь людей ведёт NavMesh, а не тропа.
            foreach (var v in S.Folk.People)
            {
                if (!v.Settled || Vec2.Distance(v.Position, S.Heart.Position) > 60f || v.Job == Job.Guard) continue;
                yield return Until(() => Game.Play.People.Find(v) is { } a && a.Moving, 12f);
                yield return Stroll(v, "walk_" + v.Job);
            }
            Speed("поселение за работой");
        }

        /// <summary>Походка сбоку, кадр за кадром: ноги обязаны переступать, пока тело движется.</summary>
        IEnumerator Stroll(Villager v, string name)
        {
            var actor = Game.Play.People.Find(v);
            if (actor == null) yield break;
            // Герой рядом: вдали тело не считает анимацию.
            Stand(v.Position + Vec2.FromYaw(v.Yaw + 160f) * 3.4f);
            float side = Side(v.Position + Vec2.FromYaw(v.Yaw) * 1.5f, v.Elevation + 0.95f, v.Yaw, 3.6f);
            var left = actor.Transform.GetComponentsInChildren<Transform>();
            var foot = System.Array.Find(left, t => t.name == "Left_Foot");
            var from = v.Position;
            float min = 9f, max = -9f;
            yield return Film(name, 16, 2, () =>
            {
                var at = v.Position.ToWorld(v.Elevation + 0.95f);
                return (at + Vec2.FromYaw(v.Yaw + side).ToWorld(0.1f) * 3.6f, at);
            }, () =>
            {
                if (!actor.Moving || foot == null) return;
                float ahead = Vector3.Dot(foot.position - actor.Transform.position, actor.Transform.forward);
                min = Mathf.Min(min, ahead);
                max = Mathf.Max(max, ahead);
            });
            Game.World.Camera.Watch = null;
            if (Vec2.Distance(from, v.Position) < 0.8f) { Note($"  {name}: {v.Name} никуда не идёт, {v.Status}"); yield break; }
            // Без видеокарты кости не двигаются: там походку не проверить.
            Check($"Ноги переступают, {name}", max - min > 0.35f || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null, $"{v.Name}: прошёл {Vec2.Distance(from, v.Position):0.0} м, шаг стопы {max - min:0.00} м, скорость {actor.Speed:0.0} м/с, {v.Status}");
        }

        /// <summary>С какой стороны от идущего видно лучше: угол от направления yaw, при котором между камерой и точкой ничего нет.</summary>
        float Side(Vec2 at, float height, float yaw, float distance) => Side(at, height, yaw, distance, 90f, -90f, 60f, -60f, 120f, -120f, 35f, -35f, 150f, -150f);

        float Side(Vec2 at, float height, float yaw, float distance, params float[] sides)
        {
            var target = at.ToWorld(height);
            foreach (float side in sides)
            {
                var eye = target + Vec2.FromYaw(yaw + side).ToWorld(0.1f) * distance;
                if (!Physics.Linecast(eye, target, Layers.BarrierMask) && !Physics.CheckSphere(eye, 0.3f, Layers.BarrierMask)) return side;
            }
            return sides[0];
        }

        /// <summary>Глухой частокол без ворот: выйти наружу и вернуться можно только через верх. Раньше люди здесь вставали навсегда.</summary>
        IEnumerator Climbs()
        {
            foreach (var gate in S.Buildings.FindAll(b => b.Def.Type == BuildingType.Gate))
            {
                S.Demolish(gate, out _);
                Raise(BuildingType.Palisade, gate.Position, gate.Yaw);
            }
            yield return Wait(1.5f);
            int gates = S.Buildings.FindAll(b => b.Def.Type == BuildingType.Gate).Count, over = 0;
            var on = new HashSet<Villager>();
            VillagerActor film = null;
            float start = _clock;
            while (_clock - start < 150f && (over < 4 || film == null))
            {
                Observe();
                foreach (var v in S.Folk.People)
                {
                    var actor = Game.Play.People.Find(v);
                    if (actor == null || (v.Landing != null) == on.Contains(v)) continue;
                    if (v.Landing == null) { on.Remove(v); over++; continue; }
                    on.Add(v);
                    if (film != null) continue;
                    film = actor;
                    yield return ClimbFilm(actor);
                }
                yield return null;
            }
            Check("Через глухую стену перелезают", gates == 0 && over >= 2 && film != null, $"ворот {gates}, перелезли {over} раз за {_clock - start:0} с");
            Roll();
            Walkers("глухая стена");
        }

        /// <summary>Весь перелаз сбоку: ладони лежат на верху стены, ноги её не задевают.</summary>
        IEnumerator ClimbFilm(VillagerActor actor)
        {
            var v = actor.Villager;
            var to = v.Landing.Value;
            var middle = (v.Position + to) * 0.5f;
            float yaw = (to - v.Position).Yaw, ground = v.Elevation;
            // Пока лезет — вид сзади наискось, перевалил — спереди: стена не закрывает человека.
            float rear = Side(v.Position, ground + 1.8f, yaw, 4.4f, 145f, -145f, 165f, -165f, 125f, -125f), front = Side(to, ground + 1.8f, yaw, 4.4f, 35f, -35f, 15f, -15f, 55f, -55f);
            Stand(v.Position + Vec2.FromYaw(yaw + rear) * 7f);
            var hand = System.Array.Find(actor.Transform.GetComponentsInChildren<Transform>(), t => t.name == "Right_Hand");
            float high = 0f;
            yield return Film("climb", 24, 4, () =>
            {
                var at = middle.ToWorld(ground + 1.6f);
                bool over = Vec2.Dot(v.Position - middle, Vec2.FromYaw(yaw)) > 0.05f;
                return (at + Vec2.FromYaw(yaw + (over ? front : rear)).ToWorld(0.16f) * 4.8f, at);
            }, () => { if (hand != null && v.Landing != null) high = Mathf.Max(high, hand.position.y - ground); });
            Game.World.Camera.Watch = null;
            Note($"  {v.Name}: перелез {(v.Landing == null ? "до конца" : "ещё лезет")}, ладонь поднималась на {high:0.00} м, стоит {v.Position}, цель {to}");
        }

        void Roll() { foreach (var v in S.Folk.People) if (v.Settled) Note($"  {v.Name}, {Jobs.Name(v.Job)}: {v.Status}, несёт {v.Carried.Count} {v.Carried.Item}, {v.Position}, до сердца {Vec2.Distance(v.Position, S.Heart.Position):0} м"); }

        /// <summary>Сколько от человека до ближайшей пресной воды или колодца.</summary>
        float Shore(Vec2 p)
        {
            foreach (var w in Map.Props) if (MapData.KindOf(w) == PropKind.Water && Vec2.Distance(w.Position, p) < 3f) return Mathf.Max(0f, Vec2.Distance(w.Position, p) - MapData.SolidRadius(w.Model) * w.Scale);
            for (float r = 0f; r < 6f; r += 0.2f) for (int a = 0; a < 360; a += 15) if (Map.WaterDepth(p + Vec2.FromYaw(a) * r) > 0.05f) return r;
            return 99f;
        }

        IEnumerator Reload()
        {
            string Digest()
            {
                string t = $"планов {S.Folk.Plans.Count};";
                foreach (var v in S.Folk.People) if (v.Ours) t += $" {v.Name} {v.Stage} {v.Job} {v.Carried.Count} {v.Carried.Item} {v.Health:0} ({v.Position.X:0.0}; {v.Position.Z:0.0});";
                return t;
            }
            string before = Digest();
            Game.SaveNow();
            Game.Continue();
            yield return Until(() => Game.InGame, 60f);
            string after = Digest();
            Check("Загрузка вернула жителей на места", before == after, before == after ? before : $"было {before} стало {after}");
            _folk.Clear();
            for (float t = 0f; t < 12f; t += Frame) { Observe(); yield return null; }
            string idle = "";
            foreach (var v in S.Folk.People) if (v.Settled && v.Brain.Errand == null) idle += $" {v.Name}: {v.Status};";
            Check("После загрузки все снова при деле", idle.Length == 0, idle);
            Walkers("после загрузки");
        }

        IEnumerator Evening(Building hut)
        {
            hut = S.Buildings.Find(b => b.Def.Type == BuildingType.Hut);
            Stand(S.Heart.Position + new Vec2(2.6f, 2.6f));
            Game.World.Camera.Yaw = 300f;
            // Времени оставлено на самый долгий поход за водой: в игре он к ночи тоже заканчивается.
            Dusk(170f);
            bool door = false;
            while (S.Cycle.Phase == DayPhase.Day && S.Cycle.TimeToNight > 2f)
            {
                Observe();
                if (!door && Inside() == 1) { door = true; yield return Shot("evening"); }
                yield return null;
            }
            int guests = Inside(), near = 0;
            foreach (var v in S.Folk.People) if (v.Settled && v.Inside == null && Vec2.Distance(v.Position, S.Heart.Position) < 9.5f) near++;
            Check("К ночи мирные в укрытии", guests == 3 && near == 2, $"в хижине {guests}, у сердца {near}");
            Roll();
            Walkers("вечер");
            // Заглянуть в хижину: люди сидят внутри, а не сквозь стены.
            var inward = Vec2.FromYaw(hut.Yaw) * -1f;
            Stand(hut.Door + inward * 0.9f);
            H.Yaw = Game.World.Camera.Yaw = inward.Yaw;
            yield return Wait(0.8f);
            yield return Shot("hut_inside");
            Stand(S.Heart.Position + new Vec2(-2.6f, 0f));

            bool struck = false, hurt = false;
            var guard = S.Folk.Get(5);
            S.Folk.GuardStruck += (v, e, r) => struck |= r.Landed;
            S.Folk.Hurt += v => hurt |= v == guard;
            yield return Until(() => S.Cycle.Phase == DayPhase.Night && S.Enemies.Count > 0, 40f);
            bool shown = false;
            string prey = "";
            int kills = S.Kills;
            for (float t = 0f; t < 240f && S.Cycle.Phase == DayPhase.Night && !(t > 40f && shown && S.Kills > kills); t += Frame)
            {
                H.Health = 100f;
                Observe();
                foreach (var e in S.Enemies) if (e.Alive && e.Brain.State == ZombieState.Attack && !prey.Contains(e.Brain.Target.ToString())) prey += " " + e.Brain.Target;
                if (!shown && struck) { shown = true; yield return See(guard, "guard"); }
                yield return null;
            }
            Check("Стражник сам убил мертвеца", struck && S.Kills > kills, $"здоровье {guard.Health:0}, мертвец бил:{prey}, ранил {hurt}");
            Walkers("ночь");
            Note("Для проверки раны стражник получает смертельный удар");
            S.Folk.Wound(guard, 9999f);
            yield return Wait(0.4f);
            yield return See(guard, "wounded");
            Check("Раненый лежит, но жив", guard.Wounded && guard.Stage == VillagerStage.Settled, guard.Status);
        }

        int Inside() { int n = 0; foreach (var v in S.Folk.People) if (v.Inside != null && !v.Brain.InDoorway) n++; return n; }

        IEnumerator Dawn()
        {
            yield return Sweep();
            yield return Until(() => S.Cycle.Day == 2, 30f);
            int hungry = 0, down = 0;
            foreach (var v in S.Folk.People) if (v.Settled) { if (v.Hungry) hungry++; if (v.Wounded) down++; }
            Check("Утром все поели и встали", S.Cycle.Day == 2 && hungry == 0 && down == 0, $"голодных {hungry}, лежит {down}");
            for (float t = 0f; t < 25f; t += Frame) { Observe(); yield return null; }
            string idle = "";
            foreach (var v in S.Folk.People) if (v.Settled && v.Brain.Doing != VillagerAct.Hammer && (v.Inside != null || v.Brain.Errand == null)) idle += $" {v.Name}: {v.Status};";
            Check("Утром вышли на работу", idle.Length == 0, idle);
            Walkers("утро");
            Stand(S.Heart.Position + new Vec2(3.4f, -3.4f));
            Game.World.Camera.Yaw = 315f;
            yield return Wait(0.6f);
            yield return Shot("morning");
        }

        // ---------------------------------------------------------------- наблюдение

        /// <summary>Житель не прыгает, не застревает, не ходит сквозь стены, стволы и глубокую воду.</summary>
        void Observe()
        {
            foreach (var v in S.Folk.People)
            {
                if (!v.Ours) continue;
                if (!_folk.TryGetValue(v, out var w)) { _folk[v] = w = new Watch { Last = v.Position, Mark = v.Position, Seen = _clock }; continue; }
                // Между наблюдениями мог сниматься кадр: сравнивать нужно с прошедшим временем, а не с одним шагом.
                float leap = Vec2.Distance(v.Position, w.Last) - Villager.RunPace * 1.6f * Mathf.Max(Frame, _clock - w.Seen);
                w.Seen = _clock;
                if (leap > w.Jump) { w.Jump = leap; w.Leap = $"({v.Name} {w.Last} → {v.Position}, {v.Status})"; }
                w.Last = v.Position;
                var actor = Game.Play.People.Find(v);
                bool idle = actor != null && actor.Wants && Vec2.Distance(v.Position, w.Mark) < 0.5f;
                if (!idle) { w.Mark = v.Position; w.Idle = 0f; }
                else if ((w.Idle += Frame) > w.Longest) { w.Longest = w.Idle; w.Where = $"({v.Name} {v.Position}, {v.Status})"; }
                if (w.Broke.Length > 0 || v.Brain.InDoorway || v.Inside != null || v.Landing != null) continue;
                foreach (var b in S.Buildings) if (b.BlocksPath && b.Def.Type != BuildingType.Gate && b.Footprint.Grow(-0.15f).Contains(v.Position) && !Indoors(v, b)) w.Broke = $"; {v.Name} внутри «{b.Def.Name}» {v.Position}, от середины ({Vec2.Dot(v.Position - b.Position, b.Footprint.Right):0.00}; {Vec2.Dot(v.Position - b.Position, b.Footprint.Forward):0.00}), цель {v.Brain.Errand?.Spot}, {v.Status}";
                foreach (var h in Map.Village) if (h.Id != v.Def.House && h.Footprint.Grow(-0.3f).Contains(v.Position)) w.Broke = $"; {v.Name} сквозь дом {h.Id} {v.Position}, {v.Status}";
                _trunks.Clear();
                Map.Nearby(v.Position, 1.5f, _trunks, null);
                foreach (var t in _trunks) if (S.Harvest.StateOf(t.Id) == HarvestState.Intact && Vec2.Distance(t.Position, v.Position) < Map.SpeciesOf(t).Trunk * t.Scale * 0.8f) w.Broke = $"; {v.Name} внутри ствола {v.Position}, {v.Status}";
                if (Map.WaterDepth(v.Position) > MapData.WadeDepth + 0.15f) w.Broke = $"; {v.Name} на глубине {Map.WaterDepth(v.Position):0.0} м {v.Position}";
                _broken += w.Broke;
            }
        }

        /// <summary>В комнате или в проёме двери: к полке в доме ходят ногами, это не сквозь стену.</summary>
        bool Indoors(Villager v, Building hut) => hut.Def.Type == BuildingType.Hut && (HutRoom.Around(v.Position, S.Buildings) == hut || Vec2.Distance(v.Position, hut.Door) < 0.8f);

        void Walkers(string when)
        {
            float jump = 0f, longest = 0f;
            string where = "", leap = "";
            foreach (var w in _folk.Values) { if (w.Jump > jump) { jump = w.Jump; leap = w.Leap; } if (w.Longest > longest) { longest = w.Longest; where = w.Where; } }
            Check($"Жители, {when}: ходят честно", jump < 0.6f && longest < 12f && _broken.Length == 0, $"лишний скачок {jump:0.00} м {(jump > 0.3f ? leap : "")}, дольше всего топтался {longest:0.0} с {where}{_broken}");
            _folk.Clear();
            _broken = "";
        }

        /// <summary>Ставит героя рядом с жителем так, чтобы того было видно, и снимает кадр на середине движения.</summary>
        IEnumerator See(Villager v, string name)
        {
            float best = float.MaxValue, look = 0f;
            var spot = v.Position;
            for (int a = 0; a < 24; a++)
            {
                // Лучше всего сбоку и чуть спереди.
                float side = v.Yaw + a * 15f;
                var out1 = Vec2.FromYaw(side);
                var hero = v.Position + out1 * 2.5f + Vec2.FromYaw(side + 90f) * 0.9f;
                float score = Mathf.Abs(Mathf.Abs(Angles.Delta(0f, a * 15f)) - 70f);
                var eye = (hero + out1 * 4.6f).ToWorld(Map.Elevation(hero) + 2.3f);
                if (Physics.CheckSphere(hero.ToWorld(Map.Elevation(hero) + 1f), 0.45f, Layers.SolidMask)) score += 300f;
                if (Physics.Linecast(eye, v.Position.ToWorld(v.Elevation + 1.1f), Layers.SolidMask)) score += 200f;
                _trunks.Clear();
                Map.Nearby(hero + out1 * 2f, 5f, _trunks, null);
                foreach (var t in _trunks)
                {
                    if (S.Harvest.StateOf(t.Id) != HarvestState.Intact) continue;
                    if (Vec2.Distance(t.Position, hero) < 1.1f) score += 300f;
                    for (float k = 0f; k <= 1f; k += 0.1f) if (Vec2.Distance(t.Position, v.Position + (hero + out1 * 4.6f - v.Position) * k) < 0.7f) { score += 60f; break; }
                }
                if (score >= best) continue;
                best = score;
                spot = hero;
                look = (out1 * -1f).Yaw;
            }
            Stand(spot);
            H.Yaw = look;
            Game.World.Camera.Snap(look);
            Game.World.Camera.Pitch = 16f;
            yield return null;
            var actor = Game.Play.People.Find(v);
            var act = actor?.Act ?? VillagerAct.None;
            yield return Until(() => act == VillagerAct.None || actor.Act != act || actor.Beat > 0.42f && actor.Beat < 0.6f, 4f);
            yield return Shot(name);
        }
    }
}
