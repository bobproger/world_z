using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// «Что будет, если не…» на настоящей сборке. Ключ -kotdHome -kotdHunted: ночь без сердца — холод, охота, погоня, голод.
    /// Ключ -kotdHome -kotdLegion: древний против армии. Ключ -kotdHome -kotdGreat: тень накануне и древний дракон двенадцатого дня. Дни пропущены правкой сохранения.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator HuntedStory(Vec2 camp)
        {
            Game.Play.Notice += text => Note("  на экране: " + text);
            Check("Сердца нет", S.Heart == null);
            S.Cycle.SkipTo(S.Config.DuskWarning * 0.5f);
            yield return Wait(0.6f);
            Check("До темноты предупредили", S.Objective.Contains("Без сердца"), S.Objective);
            yield return Shot("hunt_warning");
            S.Cycle.SkipTo(1f);
            yield return Until(() => S.Cycle.Phase == DayPhase.Night, 20f);
            Check("Началась охота", S.Wave.Active && S.Wave.Raid.Kind == RaidKind.Hunt, $"мертвецов {S.Wave.Total}");
            Stand(camp + new Vec2(3f, 0f));
            yield return Until(() => S.Freezing, 30f);
            Check("Без огня холодно", S.Freezing, $"здоровье {H.Health:0.0}");
            yield return Wait(4f);
            Check("Холод отнимает здоровье", H.Health < 99.5f, $"здоровье {H.Health:0.0}");
            yield return Shot("hunt_cold");
            Enemy Near() => S.Enemies.Where(e => e.Alive).OrderBy(e => Vec2.Distance(e.Position, H.Position)).FirstOrDefault();
            _always = () => H.Health = Mathf.Max(H.Health, 60f);
            yield return Until(() => Near() is Enemy e && Vec2.Distance(e.Position, H.Position) < 9f, 120f);
            var first = Near();
            Check("Мертвец пришёл к герою", first != null && Vec2.Distance(first.Position, H.Position) < 9f);
            if (first != null)
            {
                H.Yaw = (first.Position - H.Position).Yaw;
                Game.World.Camera.Snap(H.Yaw);
                yield return Wait(0.5f);
                yield return Shot("hunt_comes");
            }
            // Убежал далеко: охота находит и там.
            Stand(Map.Camps[1].Position + new Vec2(3f, 0f));
            yield return Wait(1f);
            yield return Until(() => S.Enemies.Count(e => e.Alive && Vec2.Distance(e.Position, H.Position) < 75f) >= 2, 90f);
            Check("От охоты не убежать", S.Enemies.Count(e => e.Alive && Vec2.Distance(e.Position, H.Position) < 75f) >= 2, $"вышло снова рядом: {S.Enemies.Count(e => e.Alive)} из {S.Wave.Total}");
            Check("Каждый охотник виден на своём месте", S.Enemies.Where(e => e.Alive).All(e => Game.Play.Crowd.Find(e) != null));
            _always = () => { H.Health = Mathf.Max(H.Health, 60f); foreach (var e in S.Enemies.ToArray()) if (e.Alive) S.StrikeEnemy(e, 99999f, e.Position); };
            Supply();
            var fire = Put(BuildingType.Campfire, H.Position, 3f, 0f);
            Check("Костёр разожжён", fire != null);
            yield return Wait(1f);
            Check("У костра тепло", !S.Freezing);
            if (fire != null) { H.Yaw = (fire.Position - H.Position).Yaw; Game.World.Camera.Snap(H.Yaw); yield return Wait(0.5f); }
            yield return Shot("hunt_campfire");
            foreach (var item in new[] { ItemId.Food, ItemId.Stew, ItemId.Ration }) S.Bag.Remove(item, S.Bag.Count(item));
            yield return Until(() => S.Cycle.Phase == DayPhase.Day, 150f);
            _always = null;
            yield return Wait(1f);
            Check("Охота в счёт побед не идёт", S.Raids.Repelled == 0 && S.HomelessNights == 1, $"отбито {S.Raids.Repelled}, ночей без сердца {S.HomelessNights}");
            Check("Утром без еды герой голоден", H.Hunger == 1 && H.Stamina <= H.StaminaRoom + 0.1f, $"голод {H.Hunger}, силы {H.Stamina:0}");
            yield return Shot("hunt_hungry");
            S.Bag.Add(ItemId.Food, 1);
            yield return Wait(0.4f);
            Check("Поел — и снова сыт", S.Use(ItemId.Food, out _) && H.Hunger == 0);
        }

        /// <summary>
        /// Ключ -kotdHome -kotdLegion: древний дракон против армии. Десять каменных башен, на каждой лучник, пять баллист и герой с
        /// арбалетом. Здоровье ему никто не снимает: только настоящие стрелы. Дракон обязан держаться долго и всё же упасть.
        /// </summary>
        IEnumerator LegionStory(Vec2 camp)
        {
            Clear(camp, 24f);
            Supply();
            Put(BuildingType.Hut, camp, 10f, 200f);
            Check("Сердце крепости", Promote(S.Heart, 3) && S.Heart.Level == 3);
            var towers = new List<Building>();
            for (int i = 0; i < 10; i++) { Supply(); var t = Put(BuildingType.Tower, camp, i < 5 ? 9f : 16f, 10f + i * 72f + (i < 5 ? 0f : 36f)); if (t != null && Promote(t, 3)) towers.Add(t); }
            int guns = 0;
            for (int i = 0; i < 5; i++) { Supply(); var b = Put(BuildingType.Ballista, camp, 6f, 40f + i * 72f); if (b != null && Promote(b, 3)) guns++; }
            int archers = 0;
            foreach (var v in S.Folk.People.ToArray()) if (archers < 10 && towers.Count > 0) { Hire(v.Def.Id, Job.Archer, S.Anchor(towers[archers % towers.Count]).Entry); archers++; }
            archers = S.Folk.People.Count(v => v.Settled && v.Job == Job.Archer);
            Check("Армия собрана", towers.Count == 10 && guns == 5 && archers == 10, $"башен {towers.Count}, баллист {guns}, лучников {archers}");
            Stand(camp + new Vec2(3f, -3f));
            S.Bag.Add(ItemId.Crossbow, 1); S.Bag.Add(ItemId.Bolt, 60);
            var guard = _always = () => { S.Heart.Health = S.Heart.MaxHealth; H.Health = Mathf.Max(H.Health, 60f); };
            S.Sky.SummonGreat();
            S.Cycle.SkipTo(30f);
            yield return Until(() => S.Folk.People.Count(v => v.Perch != null) >= 9 && S.Cycle.Phase == DayPhase.Night, 60f);
            foreach (var v in S.Folk.People) if (v.Job == Job.Archer) Note($"  {v.Name}: {v.Stage}, {v.Brain.Errand?.GetType().Name ?? "без дела"}, «{v.Brain.Status}», башня {(v.Perch != null ? "да" : "нет")}, до ближайшего входа {towers.Min(t => Vec2.Distance(S.Anchor(t).Entry, v.Position)):0.0} м");
            Note("  входы свободны: " + string.Join(" ", towers.Select(t => S.Anchor(t).Valid ? "да" : "нет")));
            Note($"  на башнях {S.Folk.People.Count(v => v.Perch != null)} из {archers}, огневая сила {S.Sky.Firepower():0.0}");
            yield return Until(() => S.Sky.Dragons.Exists(x => x.Great), 120f);
            var d = S.Sky.Dragons.FirstOrDefault(x => x.Great);
            Check("Против армии прилетел крепкий", d != null && d.Most > 15000f, d == null ? "нет" : $"жизни {d.Most:0}");
            if (d == null) yield break;
            yield return null;
            var a = Game.Play.Flock.Find(d);
            int mine = 0, hits = 0, burns = 0, rages = 0; float held = 0f; bool burnt = false;
            S.Sky.Enraged += _ => rages++;
            S.Sky.Wounded += (_, _, from) => { hits++; if (Vec2.Distance(from, H.Position) < 1f) mine++; };
            _always = () => { guard(); if (!d.Alive) return; if (d.State != DragonState.Leave) held += Frame; if (d.Burns && !burnt) burns++; burnt = d.Burns; };
            if (S.Hero.Tool != ItemId.Crossbow) Game.Play.Use(ItemId.Crossbow, out _);
            var look = Game.World.Camera;
            void Track() { look.Yaw = (d.Position - H.Position).Yaw; look.Pitch = -Mathf.Atan2(d.Elevation - H.Elevation - 1.4f, Vec2.Distance(d.Position, H.Position)) * Mathf.Rad2Deg; }
            int shown = 0;
            for (float t = 0f; t < 400f && d.Alive && d.State != DragonState.Leave; )
            {
                C.Attack = C.AttackHeld = true; Track(); yield return null; C.Attack = false;
                for (float k = 0f; k < 1.4f && d.Alive; k += Frame) { t += Frame; C.AttackHeld = true; Track(); yield return null; }
                if (shown == 0 && held > 12f || shown == 1 && d.Health < d.Most * 0.5f) { shown++; yield return Shot("army_aim_" + shown); if (d.Alive) yield return Watching(a, 65f, 17f, 3f, "army_dragon_" + shown); }
                Track(); C.AttackHeld = false; C.AttackReleased = true; yield return null; C.AttackReleased = false;
                for (float k = 0f; k < 1.3f && d.Alive; k += Frame) { t += Frame; Track(); yield return null; }
                if (S.Bag.Count(ItemId.Bolt) < 5) S.Bag.Add(ItemId.Bolt, 20);
            }
            C.AttackHeld = C.Attack = false;
            Check("Держится долго и против армии", held >= 100f, $"держался {held:0} с, попаданий {hits}, из них моих {mine}, заходов с огнём {burns}, яростей {rages}, осталось {d.Health:0} из {d.Most:0}");
            Check("Армия его всё же сбила", !d.Alive && S.Sky.GreatSlain, d.State.ToString());
            yield return Until(() => d.State == DragonState.Down, 10f);
            if (d.State == DragonState.Down) yield return Watching(a, 60f, 13f, 4.5f, "army_down", 1.2f);
            _always = null;
        }

        IEnumerator GreatStory(Vec2 camp)
        {
            Clear(camp, 16f);
            Supply();
            Put(BuildingType.Hut, camp, 10f, 200f);
            Check("Сердце крепости", Promote(S.Heart, 3) && S.Heart.Level == 3);
            for (int i = 0; i < 3; i++) { Supply(); Put(BuildingType.Ballista, camp, 6f, 40f + i * 120f); }
            for (int i = 0; i < 4; i++) { Supply(); Put(BuildingType.Tower, camp, 9f, 20f + i * 90f); }
            for (int i = 0; i < 4; i++) Hire(i + 1, Job.Archer, camp + Vec2.FromYaw(20f + i * 90f) * 6f);
            string was = $"\"day\":{{\"n\":{S.Cycle.Day}", body = SaveCodec.Encode(S);
            Check("В сохранении есть день", body.Contains(was));
            Game.SaveNow();
            new SaveStore(Application.persistentDataPath).Write(body.Replace(was, $"\"day\":{{\"n\":{Skies.GreatDay - 1}"));
            Game.Continue();
            yield return Until(() => Game.InGame, 90f);
            Game.Play.Notice += text => Note("  на экране: " + text);
            yield return Wait(0.5f);
            Check("Канун", S.Cycle.Day == Skies.GreatDay - 1 && !S.Sky.GreatSlain, $"день {S.Cycle.Day}, дракон в ночь {S.Sky.GreatDue}");
            Check("Подсказка говорит, чего не хватает", S.Sky.Advice != null && S.Objective == S.Sky.Advice, S.Objective);
            Stand(camp + new Vec2(3f, -3f));
            yield return Shot("great_advice");
            S.Cycle.SkipTo(S.Config.DayLength * 0.53f);
            yield return Until(() => S.Sky.Dragons.Count > 0, 40f);
            var omen = S.Sky.Dragons.FirstOrDefault();
            Check("Тень над поселением", omen != null && omen.Omen);
            if (omen != null)
            {
                yield return Until(() => Vec2.Distance(omen.Position, H.Position) < 42f, 40f);
                var eye = Game.World.Camera;
                for (float t = 0f; t < 0.8f; t += Frame) { eye.Yaw = (omen.Position - H.Position).Yaw; eye.Pitch = -Mathf.Atan2(omen.Elevation - H.Elevation - 1.4f, Vec2.Distance(omen.Position, H.Position)) * Mathf.Rad2Deg; yield return null; }
                yield return Shot("great_omen");
                yield return Until(() => S.Sky.Dragons.Count == 0, 90f);
                Check("Тень ушла и никого не тронула", S.Sky.Dragons.Count == 0 && H.Health > 99f && S.Heart.Health >= S.Heart.MaxHealth - 0.1f);
            }

            var guard = _always = () => { S.Heart.Health = S.Heart.MaxHealth; H.Health = Mathf.Max(H.Health, 40f); };
            S.Cycle.Restore(DayPhase.Day, Skies.GreatDay, S.Config.DayLength - S.Config.DuskWarning * 0.4f);
            yield return Wait(0.6f);
            Check("В сумерках ждут дракона", S.Objective.StartsWith("Этой ночью дракон"), S.Objective);
            yield return Until(() => S.Sky.Dragons.Count > 0, 120f);
            var d = S.Sky.Dragons.FirstOrDefault();
            Check("Прилетел древний", d != null && d.Great && d.Health > 7000f, d == null ? "нет" : $"здоровье {d.Health:0}, лучников {S.Folk.People.Count(v => v.Job == Job.Archer)}");
            if (d == null) yield break;
            Check("В эту ночь мертвецов нет", !S.Wave.Active);
            yield return null;
            var a = Game.Play.Flock.Find(d);
            yield return Until(() => Vec2.Distance(d.Position, camp) < 34f, 30f);
            yield return Watching(a, 62f, 15f, 2f, "great_fly");
            yield return Watching(a, 20f, 13f, -1f, "great_face", 0.3f);
            var look = Game.World.Camera;
            for (float t = 0f; t < 1f; t += Frame) { look.Yaw = (d.Position - H.Position).Yaw; look.Pitch = -Mathf.Atan2(d.Elevation - H.Elevation - 1.4f, Vec2.Distance(d.Position, H.Position)) * Mathf.Rad2Deg; yield return null; }
            yield return Shot("great_from_ground");
            yield return Until(() => d.Burns && d.StateTime > 1.2f, 60f);
            Check("Жжёт", d.Burns);
            yield return Watching(a, 74f, 18f, -2f, "great_fire");
            // Встать в его огонь: настоящий урон, а потом горящая земля.
            yield return Until(() => d.Burns, 60f);
            H.Health = 100f; _always = () => S.Heart.Health = S.Heart.MaxHealth;
            Stand(d.Hearth);
            float before = H.Health, low = before;
            for (float t = 0f; t < 0.8f && H.Alive; t += Frame) { low = Mathf.Min(low, H.Health); yield return null; }
            Check("Урон настоящий", before - Mathf.Min(low, H.Health) >= 15f, $"за 0,8 с отнял {before - Mathf.Min(low, H.Health):0}");
            yield return Shot("great_in_fire");
            Check("Земля горит", S.Sky.Burning > 0, $"очагов {S.Sky.Burning}");
            _always = guard;
            if (!H.Alive) yield return Until(() => H.Alive, 40f);
            Stand(camp + new Vec2(3f, -3f));
            float hp = d.Health;
            yield return Wait(12f);
            Check("Баллисты и лучники его бьют", d.Health < hp, $"за 12 с сняли {hp - d.Health:0}");
            yield return Shot("great_battle");
            // Ранен на треть: звереет, ревёт огнём, уходит вверх и возвращается, а жжёт потом заход за заходом.
            int rages = 0, burns = 0; bool burnt = false;
            S.Sky.Enraged += _ => rages++;
            yield return Until(() => d.State == DragonState.Circle && Vec2.Distance(d.Position, camp) < 38f, 60f);
            if (d.Anger == 0) S.Sky.Strike(d, (d.Health - d.Most * 0.66f) / d.Hide, H.Position);
            Check("Звереет от ран", rages == 1 && d.Anger == 1 && d.State == DragonState.Fury, $"злость {d.Anger}, состояние {d.State}, здоровье {d.Health:0} из {d.Most:0}");
            yield return Wait(0.35f);
            yield return Watching(a, 55f, 14f, 0f, "great_rage", 0.2f);
            for (float t = 0f; t < 45f && burns < 2; t += Frame) { if (d.Burns && !burnt) burns++; burnt = d.Burns; yield return null; }
            Check("После ярости жжёт дважды подряд", burns >= 2 && d.Alive, $"заходов {burns}, здоровье {d.Health:0}");
            yield return Shot("great_after_rage");
            yield return Until(() => d.State == DragonState.Circle && Vec2.Distance(d.Position, camp) < 40f, 60f);
            S.Sky.Strike(d, 99999f, H.Position);
            yield return Until(() => d.State == DragonState.Down, 10f);
            yield return Watching(a, 60f, 13f, 4.5f, "great_down", 1.8f);
            Check("Сбит навсегда, три сердца", S.Sky.GreatSlain && S.Piles.Sum(p => p.Items.Where(i => i.Item == ItemId.DragonHeart).Sum(i => i.Count)) == 3);
            yield return Until(() => S.Cycle.Phase == DayPhase.Day, 60f);
            Check("Рассвело, игра идёт", S.Cycle.Day == Skies.GreatDay + 1 && S.Status == SessionStatus.Playing, $"день {S.Cycle.Day}");
            _always = null;
        }
    }
}
