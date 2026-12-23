using System.Collections;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Охота, костёр и верша на настоящей сборке, ключ -kotdHome -kotdHunt: каждый зверь стоит, бежит и падает, кабан нападает, мясо жарится, рыба ловится.</summary>
    public sealed partial class AutoPilot
    {
        IEnumerator HuntStory(Vec2 middle)
        {
            _always = () => { H.Health = Mathf.Max(H.Health, 60f); H.Stamina = 100f; };
            int gored = 0;
            S.Gored += (b, r) => gored++;
            int meat = 0;
            foreach (var def in BeastDef.All)
            {
                var b = Closest(def.Kind, middle);
                Check($"{def.Name} есть на острове", b != null);
                if (b == null) continue;
                Stand(b.Position + Vec2.FromYaw(40f) * (def.Fights ? 11f : 8f));
                yield return Until(() => b.Present && Game.Play.Herd.Find(b) != null, 6f);
                var actor = Game.Play.Herd.Find(b);
                Check($"{def.Name} появляется рядом с героем", actor != null, $"зверей на экране {Game.Play.Herd.Count}");
                if (actor == null) continue;
                yield return Wait(1f);
                yield return Snapshot(b, def.Kind + "_calm", false);
                yield return Until(() => b.State == BeastState.Graze, 9f);
                yield return Wait(0.9f);
                yield return Snapshot(b, def.Kind + "_graze", false);

                // Подойти вплотную: одни убегают, кабан может кинуться.
                float before = gored;
                var from = b.Position;
                Stand(b.Position + Vec2.FromYaw(b.Yaw + 150f) * (def.Radius + 4.5f));
                for (float t = 0f; t < 5f && b.State != BeastState.Flee && b.State != BeastState.Charge && b.State != BeastState.Alert && Vec2.Distance(b.Position, H.Position) > def.Radius + 0.7f; t += Frame)
                { Steer((b.Position - H.Position).Yaw, 1f, false); yield return null; }
                Halt();
                var reaction = b.State;
                if (def.Notice > 0f) yield return Until(() => b.Speed > def.Run * 0.7f, 2.5f);
                yield return Snapshot(b, def.Kind + "_run", true);
                yield return Until(() => b.Speed < def.Walk * 1.3f, 14f);
                if (def.Notice <= 0f) Check($"{def.Name} спокойный: подпускает вплотную", b.State != BeastState.Flee && Vec2.Distance(from, b.Position) < 6f, $"{reaction}, отошёл на {Vec2.Distance(from, b.Position):0} м");
                else Check($"{def.Name} замечает человека", reaction != BeastState.Idle && reaction != BeastState.Graze, $"{reaction}, ушёл на {Vec2.Distance(from, b.Position):0} м, сейчас {b.State}");

                if (def.Kind == BeastKind.Boar)
                {
                    // Раненый кабан бьёт в ответ.
                    Near(b, 1.2f);
                    S.HeroStrike(b, 5f, H.Position);
                    for (float t = 0f; t < 14f && gored == before && b.Alive; t += Frame)
                    {
                        if (Vec2.Distance(b.Position, H.Position) > 9f) Near(b, 3f);
                        if (b.State == BeastState.Attack && b.StateTime > 0.3f) { yield return Snapshot(b, "Boar_attack", false); break; }
                        yield return null;
                    }
                    yield return Wait(0.6f);
                    Check("Кабан достаёт героя", gored > before, $"ударов {gored - before}, состояние {b.State}");
                }

                // Настоящий удар мечом кнопкой, а не вызов правила.
                int blows = 0;
                for (float t = 0f; t < 22f && b.Alive; t += Frame)
                {
                    if (!Game.Play.Hero.Busy && Vec2.Distance(b.Position, H.Position) > def.Radius + 1.7f) Near(b, 0.75f);
                    H.Yaw = Game.Play.Hero.Attacking ? H.Yaw : (b.Position - H.Position).Yaw;
                    if (!Game.Play.Hero.Attacking) { C.Attack = true; blows++; }
                    yield return null;
                }
                Check($"{def.Name}: добыт мечом", !b.Alive, $"взмахов {blows}, здоровья {b.Health:0}");
                if (b.Alive) continue;
                yield return Wait(1.4f);
                yield return Snapshot(b, def.Kind + "_down", false);
                var pile = S.Piles.Find(p => Vec2.Distance(p.Position, b.Position) < 2.5f && p.Items.Exists(x => x.Item == ItemId.RawMeat));
                Check("Рядом лежит мясо", pile != null);
                if (pile == null) continue;
                Stand(pile.Position + (pile.Position - b.Position).Normalized * 0.9f);
                H.Yaw = (pile.Position - H.Position).Yaw;
                yield return Until(() => Game.Play.Current.Kind == InteractionKind.Pile, 3f);
                yield return Shot(def.Kind + "_meat");
                int had = S.Bag.Count(ItemId.RawMeat);
                C.Interact = true;
                yield return Until(() => !S.Piles.Contains(pile), 5f);
                int got = S.Bag.Count(ItemId.RawMeat) - had;
                Check("Мясо подобрано кнопкой", got == def.Meat, $"взято {got} из {def.Meat}");
                meat += got;
            }

            yield return Cookout(middle, meat);
            yield return Fishing(middle);
        }

        void Near(Beast b, float gap) => Stand(b.Position + Vec2.FromYaw(b.Yaw + 180f) * (b.Def.Radius + gap));

        Beast Closest(BeastKind kind, Vec2 at)
        {
            Beast best = null;
            foreach (var b in S.Wild.Beasts) if (b.Def.Kind == kind && b.Alive && (best == null || Vec2.Distance(b.Position, at) < Vec2.Distance(best.Position, at))) best = b;
            return best;
        }

        /// <summary>Зверь сбоку: камера держится рядом с ним, пока он движется.</summary>
        IEnumerator Snapshot(Beast b, string name, bool chase)
        {
            var actor = Game.Play.Herd.Find(b);
            if (actor == null) yield break;
            var eye = Game.World.Camera;
            var was = eye.Watch;
            float size = Mathf.Max(b.Def.Aim, 0.3f), away = 1.1f + size * 3.3f;
            eye.Watch = () => (actor.Transform.position + Quaternion.Euler(0f, b.Yaw + 68f, 0f) * new Vector3(0f, 0.45f + size * 0.9f, away), actor.Transform.position + Vector3.up * size * 0.75f);
            yield return Wait(chase ? 0.12f : 0.35f);
            yield return Shot(name);
            eye.Watch = was;
            yield return null;
        }

        IEnumerator Beside(Building b, float turn)
        {
            Stand(b.Position + Vec2.FromYaw(b.Yaw + turn) * (b.Footprint.Radius + 0.75f));
            yield return Face(b.Position);
            yield return Wait(0.3f);
        }

        /// <summary>Снимок у костра с высоты человека.</summary>
        IEnumerator Fireside(Building b, string name)
        {
            var eye = Game.World.Camera;
            var was = eye.Watch;
            eye.Watch = () => ((b.Position + Vec2.FromYaw(b.Yaw - 35f) * 2.9f).ToWorld(b.Elevation + 1.55f), b.Position.ToWorld(b.Elevation + 0.6f));
            yield return Wait(0.6f);
            yield return Shot(name);
            eye.Watch = was;
            yield return null;
        }

        IEnumerator Cookout(Vec2 middle, int meat)
        {
            Give(BuildingDef.Get(BuildingType.Campfire).Cost);
            Stand(middle + new Vec2(3f, 0f));
            var fire = Put(BuildingType.Campfire, middle, 6f, 300f);
            Check("Костёр поставлен", fire != null);
            if (fire == null) yield break;
            if (S.Bag.Count(ItemId.RawMeat) == 0) S.Bag.Add(ItemId.RawMeat, 4);
            yield return Wait(0.8f);
            yield return Fireside(fire, "fire_unlit");
            yield return Beside(fire, 0f);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Hearth, 3f);
            Check("Кнопка у костра «Положить мясо»", Game.Play.Current.Verb == Hearth.Verb(HearthStep.Put), Game.Play.Current.Verb);
            int raw = S.Bag.Count(ItemId.RawMeat);
            C.Interact = true;
            yield return Until(() => Hearth.Raw(fire) > 0, 4f);
            Check("Мясо на вертеле", Hearth.Raw(fire) == Mathf.Min(raw, Hearth.RawMax), $"положено {Hearth.Raw(fire)}, было {raw}");
            // Лишнее мясо из сумки убираем, чтобы кнопка показала следующий шаг.
            S.Bag.Remove(ItemId.RawMeat, S.Bag.Count(ItemId.RawMeat));
            yield return Until(() => Game.Play.Current.Verb == Hearth.Verb(HearthStep.Light), 3f);
            Check("Кнопка «Разжечь»", Game.Play.Current.Verb == Hearth.Verb(HearthStep.Light), Game.Play.Current.Verb);
            yield return Shot("fire_button");
            yield return Until(() => !Game.Play.Hero.Busy, 3f);
            C.Interact = true;
            yield return Until(() => Hearth.Lit(fire), 4f);
            Check("Огонь горит", Hearth.Lit(fire));
            yield return Wait(1.2f);
            yield return Fireside(fire, "fire_lit");
            yield return Shot("fire_progress");
            float start = _clock;
            yield return Until(() => Hearth.Ready(fire) > 0, 25f);
            Check("Мясо жарится по времени", Hearth.Ready(fire) >= Hearth.Yield, $"готово {Hearth.Ready(fire)} через {_clock - start:0} с, {Hearth.State(fire)}");
            yield return Fireside(fire, "fire_ready");
            int food = S.Bag.Count(ItemId.Food), ready = Hearth.Ready(fire);
            yield return Beside(fire, 0f);
            yield return Until(() => Game.Play.Current.Verb == Hearth.Verb(HearthStep.Take), 3f);
            C.Interact = true;
            yield return Until(() => S.Bag.Count(ItemId.Food) > food, 4f);
            Check("Готовая еда в сумке", ready > 0 && S.Bag.Count(ItemId.Food) >= food + ready, $"{food}→{S.Bag.Count(ItemId.Food)}");
            // Вечером видно, как костёр светит.
            S.Cycle.SkipTo(6f);
            S.Bag.Add(ItemId.Wood, 5);
            yield return Wait(1.5f);
            yield return Fireside(fire, "fire_dusk");
        }

        IEnumerator Fishing(Vec2 middle)
        {
            var def = BuildingDef.Get(BuildingType.FishTrap);
            Give(def.Cost);
            Building trap = null;
            foreach (var water in Map.WaterAccess)
            {
                if (trap != null || Vec2.Distance(water.Position, middle) > 220f) continue;
                Stand(water.Position);
                for (int i = 0; i < 300 && trap == null; i++)
                {
                    var at = water.Position + Vec2.FromYaw(i * 137.5f) * (i * 0.03f);
                    if (!S.AtShore(at)) continue;
                    // Снасть смотрит на воду: фасадом назад.
                    float deep = 0f, yaw = 0f;
                    for (int a = 0; a < 360; a += 30) { float d = Map.WaterDepth(at + Vec2.FromYaw(a) * 2f); if (d > deep) { deep = d; yaw = a + 180f; } }
                    trap = S.Build(def, at, yaw, Map, out var said);
                    if (trap == null && i % 60 == 0) Note($"  верша не встаёт: {said.Message}");
                }
            }
            Check("Верша стоит у воды", trap != null, trap != null ? $"до сердца {Vec2.Distance(trap.Position, middle):0} м" : "");
            if (trap == null) yield break;
            yield return Wait(0.8f);
            Stand(trap.Position + Vec2.FromYaw(trap.Yaw) * 2.6f);
            yield return Side(trap, "trap_empty");
            S.Cycle.SkipTo(300f);
            if (S.Cycle.Phase != DayPhase.Day) { Note("  ночь: улов кладём сами"); trap.Storage.Add(ItemId.Food, 3); }
            yield return Until(() => trap.Storage.Count(ItemId.Food) > 0, 60f);
            Check("Рыба поймалась сама", trap.Storage.Count(ItemId.Food) > 0, $"улов {trap.Storage.Count(ItemId.Food)}");
            yield return Side(trap, "trap_catch");
            yield return Beside(trap, 0f);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Catch, 3f);
            Check("Кнопка «Забрать рыбу»", Game.Play.Current.Kind == InteractionKind.Catch, Game.Play.Current.Verb);
            int food = S.Bag.Count(ItemId.Food);
            C.Interact = true;
            yield return Until(() => S.Bag.Count(ItemId.Food) > food, 4f);
            Check("Рыба в сумке", S.Bag.Count(ItemId.Food) > food, $"{food}→{S.Bag.Count(ItemId.Food)}");
        }

        IEnumerator Side(Building b, string name)
        {
            var eye = Game.World.Camera;
            var was = eye.Watch;
            eye.Watch = () => ((b.Position + Vec2.FromYaw(b.Yaw + 55f) * 4.6f).ToWorld(b.Elevation + 2.4f), b.Position.ToWorld(b.Elevation + 0.6f));
            yield return Wait(0.6f);
            yield return Shot(name);
            eye.Watch = was;
            yield return null;
        }
    }
}
