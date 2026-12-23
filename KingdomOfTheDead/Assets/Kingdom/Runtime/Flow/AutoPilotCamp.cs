using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>
    /// Военный лагерь на настоящей сборке, ключ -kotdHome -kotdArmy: построить, отдать пятерых в обучение кнопками на экране, посмотреть на занятия,
    /// выпуск в доспехах, приказ «за мной», лучников на башне, бой ночью, сломанную башню и беженца. Обучение ускорено втрое, материалы выдаются.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator ArmyStory(Vec2 middle)
        {
            S.Config.Refugees = false;
            // -kotdQuick: занятия почти мгновенные, без их съёмки — чтобы быстро дойти до вечера и боя.
            bool quick = Has("-kotdQuick");
            S.Config.Haste = quick ? 0.02f : 0.34f;
            Building Grant(BuildingType type, float distance, float from) { Give(BuildingDef.Get(type).Cost); return Put(type, middle, distance, from); }
            for (int i = 0; i < 2; i++) Grant(BuildingType.Hut, 12f, 120f + i * 90f);
            var tower = Grant(BuildingType.Tower, 8f, 0f);
            var yard = Grant(BuildingType.Camp, 13f, 200f);
            Check("Лагерь, башня и хижины стоят", yard != null && tower != null && S.Folk.Beds >= 5, $"мест {S.Folk.Beds}, лагерь {yard != null}, башня {tower != null}: {S.CheckPlacement(BuildingDef.Get(BuildingType.Camp), middle + Vec2.FromYaw(200f) * 13f, 200f, Map).Message}");
            if (yard == null || tower == null) yield break;
            for (int id = 1; id <= 5; id++) Hire(id, Job.None, middle + Vec2.FromYaw(id * 60f) * 4.5f);
            yield return Wait(2f);

            // Вид лагеря целиком и по уровням.
            yield return Around(yard, "camp_1");
            var inside = CampRules.Place(yard, new Vec2(-1.3f, 1.2f));
            Stand(inside);
            yield return Wait(0.5f);
            Check("По площадке ходят ногами", Mathf.Abs(H.Elevation - yard.Elevation) < 0.25f, $"герой на {H.Elevation - yard.Elevation:0.00} м от площадки");
            yield return Face(CampRules.Place(yard, CampRules.TentAt));
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Camp, 3f);
            Check("Кнопка «Командовать» у палатки", Game.Play.Current.Kind == InteractionKind.Camp, Game.Play.Current.Kind.ToString());
            C.Interact = true;
            yield return Until(() => Game.Top is CampScreen, 2f);
            Check("Экран лагеря открыт", Game.Top is CampScreen);
            if (!(Game.Top is CampScreen)) yield break;
            yield return Drawn();
            yield return Shot("camp_screen_empty");
            string wrong = "";
            for (int id = 1; id <= 5; id++)
            {
                Supply();
                Give(CampRules.Price(Job.Archer)); Give(CampRules.Price(Job.Swordsman));
                var v = S.Folk.Get(id);
                var trade = id <= 2 ? Job.Archer : Job.Swordsman;
                yield return Pick(b => b.name == v.Name + " " + trade);
                yield return Drawn();
                if (v.Trade != trade) wrong += $" {v.Name}";
            }
            Check("Пятеро отданы в обучение касанием", wrong.Length == 0 && S.Folk.Enlisted(yard) == 5, $"учатся {S.Folk.Enlisted(yard)}{wrong}");
            yield return Shot("camp_screen_training");
            // Отмена и обратно: материалы возвращаются.
            var third = S.Folk.Get(3);
            int iron = S.Bag.Count(ItemId.Iron);
            yield return Pick(b => b.name == third.Name + " Отменить");
            yield return Drawn();
            Check("Обучение отменяется, железо вернулось", !third.Training && third.Camp == null, $"железа {iron}→{S.Bag.Count(ItemId.Iron)}");
            yield return Pick(b => b.name == third.Name + " " + Job.Swordsman);
            yield return Drawn();
            while (Game.Top != null) Game.Top.Closed();
            yield return Wait(0.3f);

            // Занятия.
            wrong = "";
            bool Busy(Villager v) => Game.Play.People.Find(v) is VillagerActor a && (a.Act == VillagerAct.Shoot || a.Act == VillagerAct.Strike);
            if (!quick)
            {
                yield return Until(() => { int n = 0; for (int id = 1; id <= 5; id++) if (Busy(S.Folk.Get(id))) n++; return n >= 2; }, 60f);
                yield return Around(yard, "camp_drill");
                var pupil = S.Folk.Get(1);
                yield return Until(() => Busy(pupil), 40f);
                yield return Film(pupil, "drill_archer", 0.42f);
                var blade = S.Folk.Get(4);
                yield return Until(() => Busy(blade), 60f);
                yield return Film(blade, "drill_sword", 0.5f);
                foreach (var v in S.Folk.People) if (Busy(v)) { CampRules.Post(yard, v.Trade, 0, out _, out _); wrong += Vec2.Distance(v.Position, yard.Position) > 6.5f ? " " + v.Name : ""; }
                Check("Учатся на площадке", wrong.Length == 0, wrong);
            }
            float start = _clock;
            S.Config.Haste = quick ? 0.02f : 0.34f;
            yield return Until(() => { for (int id = 1; id <= 5; id++) if (!S.Folk.Get(id).Soldier) return false; return true; }, 260f);
            yield return Wait(1.2f);
            string who = "";
            bool dressed = true;
            for (int id = 1; id <= 5; id++)
            {
                var v = S.Folk.Get(id);
                var a = Game.Play.People.Find(v);
                who += $" {v.Name}: {Jobs.Name(v.Job)}, {a?.Uniform};";
                dressed &= v.Soldier && a != null && a.Uniform == VillagerActor.BodyName(v) && a.Uniform.StartsWith("Soldier_", System.StringComparison.Ordinal);
            }
            Check("Все пятеро выучились и в доспехах", dressed, $"за {_clock - start:0} с после первых занятий.{who}");

            S.Config.Haste = 1f;
            // Приказ идти за героем.
            S.Folk.Command(yard, CampOrder.Stay);
            yield return Until(() => { foreach (var v in S.Folk.People) if (v.Soldier && !(v.Brain.Errand is Parade)) return false; return true; }, 8f);
            yield return Wait(12f);
            yield return Around(yard, "camp_parade");
            Game.Play.Interact();
            if (Game.Top != null) Game.Top.Closed();
            S.Folk.Command(yard, CampOrder.Follow);
            Stand(middle + new Vec2(3f, 3f));
            yield return Wait(14f);
            float far = 0f;
            foreach (var v in S.Folk.People) if (v.Job == Job.Swordsman) far = Mathf.Max(far, Vec2.Distance(v.Position, H.Position));
            Check("Мечники идут за героем", far < 6f, $"дальний в {far:0.0} м");
            H.Yaw = 0f;
            Game.World.Camera.Snap(200f);
            yield return Wait(0.4f);
            yield return Shot("army_escort");
            S.Folk.Command(yard, CampOrder.Guard);

            // Лучники вечером занимают башню.
            S.Cycle.SkipTo(12f);
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            var post = S.Folk.People.FindAll(v => v.Job == Job.Archer);
            Stand(S.Anchor(tower).Entry + (S.Anchor(tower).Entry - tower.Position).Normalized * 4f);
            string told = "";
            var door = S.Anchor(tower);
            foreach (var c in Physics.OverlapCapsule(door.Entry.ToWorld(door.Floor + .4f), door.Entry.ToWorld(door.Floor + 1.45f), .31f, Layers.BarrierMask, QueryTriggerInteraction.Ignore))
                Note($"  у входа в башню мешает {c.name} ({c.GetType().Name}, слой {LayerMask.LayerToName(c.gameObject.layer)}, родитель {c.transform.parent?.name}), пол {door.Floor:0.00}, башня {tower.Elevation:0.00}");
            foreach (var o in S.Buildings) if (o != tower && o.Footprint.Distance(door.Entry) < 1.2f) Note($"  рядом со входом {o.Name}, {o.Footprint.Distance(door.Entry):0.00} м");
            for (float t = 0f; t < 60f && !post.Exists(v => v.Brain.OnLadder); t += Frame)
            {
                string now = string.Join("; ", post.ConvertAll(v => $"{v.Name}: {v.Status}, до входа {Vec2.Distance(v.Position, S.Anchor(tower).Entry):0} м, отказ {v.Brain.Refuses(tower)}, вход {S.Anchor(tower).Valid}"));
                string key = string.Join(";", post.ConvertAll(v => v.Status + v.Brain.Refuses(tower))) + S.Anchor(tower).Valid;
                if (key != told) { told = key; Note("  " + now); }
                yield return null;
            }
            var climber = post.Find(v => v.Brain.OnLadder);
            if (climber != null) { yield return Wait(1.4f); yield return Film(climber, "ladder", -1f); }
            bool Up(Villager v) => v.Perch == tower && !v.Brain.OnLadder;
            yield return Until(() => post.TrueForAll(Up), 90f);
            Check("Оба лучника на башне, места разные", post.TrueForAll(Up) && post[0].Seat != post[1].Seat, string.Join(", ", post.ConvertAll(v => $"{v.Name} {v.Elevation - tower.Elevation:0.0} м, место {v.Seat}, {v.Status}")));
            wrong = "";
            foreach (var v in post) if (Game.Play.People.Find(v) is VillagerActor a && Vector3.Distance(a.Transform.position, v.Position.ToWorld(v.Elevation)) > 0.05f) wrong += " " + v.Name;
            Check("Тела стоят там же, где правила", wrong.Length == 0, wrong);
            yield return Film(post[0], "tower_archers", -1f);

            // Ночь: армия бьётся сама, герой только смотрит.
            int kills = S.Kills, shots = 0, cuts = 0;
            S.ArmoryLaunched += shot => shots++;
            S.Folk.GuardStruck += (v, e, r) => { if (r.Landed) cuts++; };
            yield return Until(() => S.Cycle.Phase == DayPhase.Night && S.Enemies.Count > 0, 90f);
            Stand(S.Heart.Position + new Vec2(-2.8f, 0f));
            bool seenShot = false, seenCut = false;
            for (float t = 0f; t < 200f && S.Cycle.Phase == DayPhase.Night; t += Frame)
            {
                if (!seenShot && post.Find(v => Game.Play.People.Find(v)?.Act == VillagerAct.Shoot && Up(v)) is Villager archer) { seenShot = true; yield return Film(archer, "tower_shoot", 0.4f); }
                if (!seenCut && S.Folk.People.Find(v => v.Job == Job.Swordsman && v.Brain.Errand is Fight && Game.Play.People.Find(v)?.Act == VillagerAct.Strike) is Villager knight) { seenCut = true; yield return Film(knight, "sword_fight", 0.45f); }
                yield return null;
            }
            Check("Первую ночь армия выстояла без героя", S.Kills > kills && S.Status == SessionStatus.Playing && S.Heart != null, $"убито {S.Kills - kills}, выстрелов {shots}, ударов меча {cuts}, ранено {S.Folk.People.FindAll(v => v.Wounded).Count}, сердце {S.Heart?.Health:0}");

            // Башню сломали: лучники внизу, а не в воздухе.
            var perched = post.FindAll(v => v.Perch != null);
            if (perched.Count > 0)
            {
                S.Demolish(tower, out string why);
                yield return Wait(1.5f);
                bool down = true;
                foreach (var v in perched) down &= v.Perch == null && Mathf.Abs(v.Elevation - Map.Elevation(v.Position)) < 1f;
                Check("Башни нет — лучники на земле", down, why ?? string.Join(", ", perched.ConvertAll(v => $"{v.Name} {v.Elevation - Map.Elevation(v.Position):0.0} м")));
            }

            // Уровни лагеря и второй лагерь.
            // Чертёж сердца 4 лежит на другом конце острова: здесь проверяется сам лагерь, а не поиск чертежа.
            S.Config.Endless = true;
            for (int level = 2; level <= yard.Def.MaxLevel; level++)
            {
                if (!Promote(S.Heart, level) || !Promote(yard, level)) break;
                yield return Wait(0.6f);
                yield return Around(yard, "camp_" + level);
            }
            S.Config.Endless = false;
            Check("Лагерь улучшен до пятого уровня", yard.Level == yard.Def.MaxLevel, $"уровень {yard.Level}, мест {CampRules.Capacity(yard.Level)}");

            // Беженцы: есть место и еда — приходят сами.
            if (S.Cycle.Phase != DayPhase.Day) yield return Until(() => S.Cycle.Phase == DayPhase.Day, 60f);
            Grant(BuildingType.Hut, 16f, 40f);
            Give(Cost.Of(ItemId.Food, 40));
            S.Config.Refugees = true;
            int people = S.Folk.Count;
            yield return Until(() => S.Folk.Count > people, 90f);
            var guest = S.Folk.People.Find(v => v.Def.Stranger);
            Check("Беженец идёт сам", guest != null, guest != null ? $"{guest.Name}, до сердца {Vec2.Distance(guest.Position, S.Heart.Position):0} м, мест {S.Folk.Beds}, людей {S.Folk.Count}" : $"мест {S.Folk.Beds}, людей {S.Folk.Count}");
            if (guest == null) yield break;
            yield return Until(() => guest.Settled, 160f);
            Check("Беженец дошёл и живёт в поселении", guest.Settled, $"{guest.Status}, до сердца {Vec2.Distance(guest.Position, S.Heart.Position):0} м");
            yield return Film(guest, "refugee", -1f);
        }

        void Give(Cost cost) { foreach (var p in cost.Parts) if (S.Bag.Count(p.Item) < p.Count * 2) S.Bag.Add(p.Item, p.Count * 2); }

        /// <summary>Снимок постройки сверху и спереди: камера стоит сама по себе.</summary>
        IEnumerator Around(Building b, string name)
        {
            var eye = Game.World.Camera;
            var was = eye.Watch;
            Stand(b.Position + Vec2.FromYaw(b.Yaw + 24f) * (b.Def.Depth * 0.5f + 5.5f));
            var middle = b.Position.ToWorld(b.Elevation + 0.7f);
            var from = (b.Position + Vec2.FromYaw(b.Yaw - 22f) * 10.5f).ToWorld(b.Elevation + 5.2f);
            eye.Watch = () => (from, middle);
            yield return Wait(0.5f);
            yield return Shot(name);
            eye.Watch = was;
            yield return Wait(0.1f);
        }

        /// <summary>Снимок человека сбоку. beat — на какой доле движения снять, меньше нуля — сразу.</summary>
        IEnumerator Film(Villager v, string name, float beat)
        {
            var actor = Game.Play.People.Find(v);
            if (actor == null) yield break;
            var eye = Game.World.Camera;
            var was = eye.Watch;
            // Герой рядом, но не в кадре: вдали тела людей упрощены.
            if (v.Perch == null) Stand(v.Position + Vec2.FromYaw(v.Yaw + 170f) * 3.2f);
            eye.Watch = () => (actor.Transform.position + Quaternion.Euler(0f, actor.Transform.eulerAngles.y + 62f, 0f) * new Vector3(0f, 1.9f, 4.3f), actor.Transform.position + Vector3.up * 1f);
            yield return Wait(0.3f);
            if (beat >= 0f) yield return Until(() => actor.Beat >= beat && actor.Beat < beat + 0.12f && (actor.Act == VillagerAct.Shoot || actor.Act == VillagerAct.Strike), 6f);
            yield return Shot(name);
            eye.Watch = was;
            yield return null;
        }
    }
}
