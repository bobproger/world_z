using System.Collections;
using System.Linq;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Мертвецы новых мест на настоящей сборке, ключ -kotdHome -kotdLair: лежат ли, как встают, доходят ли до героя,
    /// отстают ли от далёкого и что остаётся на очищенном месте.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator LairStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            foreach (string id in new[] { "KD-E-GR", "KD-E-BU" }) yield return Lairside(S.Lairs.Get(id), camp);
            Game.SaveNow();
            Game.Continue();
            yield return Until(() => Game.InGame, 90f);
            yield return Wait(0.5f);
            Check("После загрузки места остались очищены", S.Lairs.Get("KD-E-GR").Cleared && S.Lairs.Get("KD-E-BU").Cleared && !S.Lairs.Get("KD-E-AL").Cleared);
            Game.OpenMapNow();
            yield return Wait(0.5f);
            yield return Shot("lair_map");
            _always = null;
        }

        IEnumerator Lairside(Lair lair, Vec2 camp)
        {
            var site = lair.Site.Position;
            string name = lair.Site.Id == "KD-E-GR" ? "grave" : "burned";
            Note("--- " + lair.Site.Name);
            Stand(site + Vec2.FromYaw(20f) * 34f);
            H.Yaw = 200f;
            yield return Wait(3.5f);
            int all = S.Enemies.Count(e => e.Alive);
            Check("Мертвецы лежат", all >= 2 + lair.Danger && S.Enemies.All(e => !e.Alive || e.Brain.State == ZombieState.Asleep), $"всего {all}");
            float deep = 0f, high = 0f;
            foreach (var e in S.Enemies)
            {
                var a = Game.Play.Crowd.Find(e);
                float gap = a.Transform.position.y - Map.Elevation(e.Position);
                deep = Mathf.Min(deep, gap); high = Mathf.Max(high, gap);
            }
            Check("Лежат на земле, не в воздухе и не под ней", deep > -0.25f && high < 0.25f, $"от {deep:0.00} до {high:0.00} м");

            var eye = Game.World.Camera;
            var first = S.Enemies.OrderBy(e => Vec2.Distance(e.Position, site)).First();
            var body = first.Position.ToWorld(Map.Elevation(first.Position));
            var side = Vec2.FromYaw(first.Yaw + 70f);
            eye.Watch = () => ((first.Position + side * 4.2f).ToWorld(body.y + 1.9f), body + Vector3.up * 0.4f);
            yield return Wait(0.5f);
            yield return Shot(name + "_asleep");
            eye.Watch = () => ((site + Vec2.FromYaw(20f) * 17f).ToWorld(Map.Elevation(site) + 7f), site.ToWorld(Map.Elevation(site)));
            yield return Wait(0.5f);
            yield return Shot(name + "_place");

            // Подходит вплотную.
            eye.Watch = () => ((first.Position + side * 5.5f).ToWorld(body.y + 1.9f), body + Vector3.up * 0.8f);
            Stand(first.Position - side * 3f);
            H.Yaw = side.Yaw;
            yield return Until(() => first.Brain.State == ZombieState.Rise, 3f);
            Check("Услышал шаги и встаёт", first.Brain.State == ZombieState.Rise, first.Brain.State.ToString());
            Check("Другие ещё лежат", S.Enemies.Any(e => e.Alive && e.Brain.State == ZombieState.Asleep));
            yield return Until(() => first.Brain.State != ZombieState.Rise || first.Brain.StateTime > first.Def.RiseLength * 0.42f, 3f);
            yield return Shot(name + "_rising");
            yield return Until(() => first.Brain.State != ZombieState.Rise, 3f);
            Check("На ногах", first.Brain.State == ZombieState.Approach || first.Brain.State == ZombieState.Attack, first.Brain.State.ToString());
            eye.Watch = null;

            // Все идут к герою и бьют его.
            int blows = 0;
            void Struck(ZombieActor a, HitReport r) => blows++;
            Game.Play.Crowd.HeroStruck += Struck;
            Stand(site + Vec2.FromYaw(20f) * 15f);
            H.Yaw = 200f;
            _frames.Clear();
            float walked = 0f;
            int Near() => S.Enemies.Count(e => e.Alive && Vec2.Distance(e.Position, H.Position) < 6f);
            for (float t = 0f; t < 40f && (blows < 3 || Near() < all); t += Frame)
            {
                eye.Yaw = 200f;
                if (t > 9f && walked == 0f) { walked = 1f; yield return Shot(name + "_attack"); }
                yield return null;
            }
            Speed("бой у места");
            Game.Play.Crowd.HeroStruck -= Struck;
            Check("Поднялись все и дошли до героя", blows >= 3 && S.Enemies.All(e => !e.Alive || e.Brain.State != ZombieState.Asleep), $"ударов {blows}, на экране: {S.Objective}");
            Check("Подошли все: никто не застрял", Near() == all, $"{Near()} из {all}");
            Check("Подсказка говорит о месте", S.Objective.Contains(lair.Site.Name), S.Objective);

            // Уходит далеко: отстают.
            Stand(site + Vec2.FromYaw(20f) * 60f);
            yield return Wait(4f);
            Check("За дальним не гонятся", S.Enemies.All(e => !e.Alive || e.Brain.Target == TargetKind.None && Vec2.Distance(e.Position, site) < Lairs.Leash));
            yield return Until(() => S.Enemies.All(e => !e.Alive || e.Brain.State == ZombieState.Asleep), 65f);
            Check("Вернулись и легли", S.Enemies.All(e => !e.Alive || e.Brain.State == ZombieState.Asleep), string.Join(", ", S.Enemies.Where(e => e.Alive).Select(e => $"{e.Brain.State} {Vec2.Distance(e.Position, e.Bed):0.0} м")));

            // Последнего убивает лежащим, остальных — просто добивает.
            foreach (var e in S.Enemies.ToArray()) if (e.Alive && e != first) S.StrikeEnemy(e, 999f, H.Position);
            Check("Пока один цел, место не очищено", !lair.Cleared);
            Stand(first.Position + Vec2.FromYaw(first.Yaw + 70f) * 1.2f);
            H.Yaw = first.Yaw + 250f;
            eye.Yaw = H.Yaw;
            int piles = S.Piles.Count;
            for (float t = 0f; t < 25f && first.Alive; t += Frame) { Steer((first.Position - H.Position).Yaw, Vec2.Distance(first.Position, H.Position) > 1.4f ? 0.6f : 0f, false); C.AttackHeld = true; yield return null; }
            C.AttackHeld = false;
            Halt();
            Check("Добит мечом", !first.Alive);
            Check("Место очищено, добыча лежит", lair.Cleared && S.Piles.Count == piles + 1, $"куч {S.Piles.Count - piles}: {(S.Piles.Count > 0 ? string.Join(", ", S.Piles[S.Piles.Count - 1].Items) : "")}");
            yield return Wait(2.6f);
            yield return Shot(name + "_trove");
            yield return Wait(6f);
            Check("Больше никто не встаёт", !S.Enemies.Any(e => e.Alive));
        }
    }
}
