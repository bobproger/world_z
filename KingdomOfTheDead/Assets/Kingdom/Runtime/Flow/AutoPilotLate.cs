using System.Collections;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Поздние ночи на настоящей сборке: -kotdNights -kotdLate — с пятой по восьмую, -kotdNights -kotdLast — с девятой до победы.
    /// Стоит готовое поселение с людьми, а сердце, герой и люди чинятся сами: здесь проверяют не сложность, а то, что все
    /// войска доходят, никто не застревает, загрузка посреди ночи ничего не меняет и победа открывается.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator LateNights(int from, int to)
        {
            yield return Until(() => Game.InMenu, 180f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 60f);
            S.Config.Refugees = false;
            S.Config.Endless = true;
            Note($"Ночи {from}–{to}: поселение готовое, сердце, герой и люди не гибнут. Сложность этим не проверяется.");
            _always = () =>
            {
                H.Health = HeroState.MaxHealth; H.Stamina = 100f;
                if (S.Heart != null) S.Heart.Health = S.Heart.MaxHealth;
                foreach (var v in S.Folk.People) if (v.Settled) v.Health = v.MaxHealth;
            };
            var camp = Map.Camps[0].Position;
            Stand(camp + new Vec2(4f, 0f));
            Supply();
            yield return Wait(1f);
            Clear(camp, 11f);
            Check("Сердце поставлено", Raise(BuildingType.Heart, camp, 0f) != null && Promote(S.Heart, 3), S.Heart != null ? "уровень " + S.Heart.Level : "");
            if (S.Heart == null) yield break;
            var jobs = new[] { Job.Guard, Job.Guard, Job.Guard, Job.Builder };
            int hired = 0;
            for (int i = 1; i <= 12; i++) if (S.Folk.Get(i) != null) { Hire(i, jobs[i % jobs.Length], camp + Vec2.FromYaw(i * 30f) * 4f); hired++; }
            S.Bag.Add(ItemId.KnightSword, 1);
            if (S.Hero.Tool != ItemId.KnightSword) Game.Play.Use(ItemId.KnightSword, out _);

            var plan = Fortress();
            foreach (var (type, at, yaw) in plan) { Supply(); Raise(type, camp + at, yaw); }
            foreach (var (type, yaw) in new[] { (BuildingType.Hut, 40f), (BuildingType.Hut, 130f), (BuildingType.Hut, 220f) }) Put(type, camp, 5.4f, yaw);
            for (int night = from; night <= to; night++)
            {
                // Бесконечные запасы снимают чертежи, но такая игра не сохраняется, поэтому к ночи они выключены.
                S.Config.Endless = true;
                S.Config.Refugees = false;
                int built = 0;
                foreach (var (type, at, yaw) in plan)
                {
                    Supply();
                    if (!Standing(type, camp + at) && Raise(type, camp + at, yaw) != null) built++;
                }
                foreach (var b in S.Buildings) while (b.Health < b.MaxHealth && S.Repair(b, out _)) { }
                S.Config.Endless = false;
                Stand(camp + new Vec2(3.2f, 0f));
                S.Cycle.Restore(DayPhase.Day, night, S.Config.DayLength - 20f);
                S.Raids.Summon(night, night == WaveTable.Goal ? RaidKind.Kings : RaidKind.Raid);
                yield return Wait(1f);
                if (night == from) Note($"Поселение: построек {S.Buildings.Count}, людей {hired}, сила героя ×{S.Might:0.00}");
                yield return NightOf(night, built);
                if (S.Status == SessionStatus.Defeat) { Check($"Ночь {night} пережита", false, "сердце разрушено"); yield break; }
            }
            if (to < WaveTable.Goal) yield break;
            yield return WaitUntil(() => Game.Top is ResultScreen, 10f);
            Check("Победа после последней ночи", S.Status == SessionStatus.Victory && Game.Top is ResultScreen, S.Status.ToString());
            yield return Shot("victory");
        }
    }
}
