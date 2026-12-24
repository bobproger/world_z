using System.Collections;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>На что уходит кадр, ключ -kotdHome -kotdPerf: большое поселение днём и ночь, когда на острове тридцать мертвецов.</summary>
    public sealed partial class AutoPilot
    {
        IEnumerator PerfStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; if (S.Heart != null) S.Heart.Health = S.Heart.MaxHealth; foreach (var v in S.Folk.People) if (v.Settled) v.Health = v.MaxHealth; };
            S.Config.Endless = true;
            Clear(camp, 11f);
            foreach (var (type, at, yaw) in Fortress()) Raise(type, camp + at, yaw);
            foreach (var (type, yaw) in new[] { (BuildingType.Hut, 20f), (BuildingType.Hut, 80f), (BuildingType.Hut, 140f), (BuildingType.Storage, 200f), (BuildingType.Farm, 260f), (BuildingType.Workbench, 320f) }) Put(type, camp, 6f, yaw);
            var jobs = new[] { Job.Guard, Job.Woodcutter, Job.Guard, Job.Farmer, Job.Builder, Job.Guard, Job.Woodcutter, Job.Guard };
            for (int i = 1; i <= 14; i++) if (S.Folk.Get(i) != null) Hire(i, jobs[i % jobs.Length], camp + Vec2.FromYaw(i * 26f) * 4f);
            Stand(camp + new Vec2(2.8f, 0f));
            yield return Wait(4f);
            foreach (string part in new[] { "день", "ночь" })
            {
                if (part == "ночь")
                {
                    S.Cycle.Restore(DayPhase.Day, 9, S.Config.DayLength - 2f);
                    S.Raids.Summon(14, RaidKind.Horde);
                    yield return Until(() => S.Cycle.Phase == DayPhase.Night, 20f);
                    yield return Until(() => S.Wave.Alive >= 26 || S.Cycle.Phase != DayPhase.Night, 200f);
                }
                Meter.Begin();
                _frames.Clear();
                string late = "";
                for (float t = 0f; t < 12f; t += Time.unscaledDeltaTime) { if (Time.unscaledDeltaTime > .1f) late += $" {t:0.0} с: {Time.unscaledDeltaTime * 1000f:0} мс;"; Game.World.Camera.Yaw += 25f * Time.deltaTime; yield return null; }
                Note($"{part}: людей {S.Folk.Count}, мертвецов {S.Enemies.Count}, построек {S.Buildings.Count}. {Meter.End()}. Долгие кадры:{late}");
                Speed(part);
                yield return Shot("perf_" + part);
            }
            Check("Замер сделан", true);
        }
    }
}
