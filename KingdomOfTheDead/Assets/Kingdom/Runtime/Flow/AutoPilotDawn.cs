using System.Collections;
using System.Linq;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Небо на настоящей сборке, ключ -kotdHome -kotdDawn: рассвет, день, закат и ночь с луной, и во что они обходятся кадрам.</summary>
    public sealed partial class AutoPilot
    {
        IEnumerator DawnStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            S.Config.Refugees = false;
            Stand(camp + new Vec2(3f, 3f));
            var eye = Game.World.Camera;
            float day = S.Config.DayLength;
            // Смотрим туда, где светило: восток утром, юг днём, запад вечером.
            foreach (var (name, phase, time, yaw, pitch) in new[]
            {
                ("sky_dawn_early", DayPhase.Dawn, 7f, 90f, -8f), ("sky_dawn", DayPhase.Dawn, 13f, 90f, -8f), ("sky_sunrise", DayPhase.Day, 8f, 92f, -8f),
                ("sky_morning", DayPhase.Day, 60f, 105f, -14f), ("sky_noon", DayPhase.Day, day * 0.5f, 180f, -20f), ("sky_golden", DayPhase.Day, day - 80f, 255f, -8f),
                ("sky_sunset", DayPhase.Day, day - 45f, 262f, -8f), ("sky_dusk", DayPhase.Day, day - 22f, 268f, -8f), ("sky_night", DayPhase.Night, 60f, 118f, -14f)
            })
            {
                S.Cycle.Restore(phase, 1, time);
                { eye.Yaw = yaw; eye.Pitch = pitch; }
                yield return Wait(name == "sky_night" ? 3f : 0.6f);
                yield return Shot(name);
                eye.Pitch = 13f;
                yield return Wait(0.3f);
                yield return Shot(name + "_play");
            }
            Check("Все снимки неба сделаны", true);
        }
    }
}
