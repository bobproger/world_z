using System;
using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Приёмка картинки на настоящей сборке, ключ -kotdHome -kotdAir: берег ручья в лесу и двор поселения с одних и тех же точек
    /// на каждом качестве: день, утро, дождь, закат, ночь у костра. С ключом -kotdAirFilm — ролик: герой, конь, трава, вода, погода.
    /// </summary>
    public sealed partial class AutoPilot
    {
        /// <summary>День с такой погодой в этой доле дня; тени и облака при этом настоящие.</summary>
        bool Hour(Season season, Weather weather, float share)
        {
            for (int day = 1; day <= 240; day++)
            {
                if ((day - 1) % Climate.DaysPerSeason > 1) continue;
                S.Cycle.Restore(DayPhase.Day, day, share * S.Config.DayLength);
                if (S.Climate.Season == season && S.Climate.Weather == weather) return true;
            }
            return false;
        }

        /// <summary>Лесной берег ручья неподалёку: вода мелкая, вокруг деревья, рядом есть луг. bank — сухое место у самой воды.</summary>
        Vec2 Brook(Vec2 camp, out Vec2 bank)
        {
            var trees = new List<VhmpRecord>();
            Vec2 best = camp; bank = camp;
            float top = float.MinValue;
            for (int k = 0; k < 5200; k++)
            {
                var p = camp + Vec2.FromYaw(k * 137.5f) * (22f + k * 0.075f);
                if (!PlanningGrid.InBounds(p) || Map.InVillage(p) || !Map.IsFreshWater(p)) continue;
                float depth = Map.WaterDepth(p);
                if (depth < 0.18f || depth > 0.7f) continue;
                trees.Clear(); Map.Nearby(p, 17f, trees, null);
                float score = Mathf.Min(16, trees.Count) - Vec2.Distance(p, camp) / 45f;
                if (score <= top) continue;
                for (int a = 0; a < 360; a += 20)
                {
                    var q = p + Vec2.FromYaw(a) * 5.5f;
                    if (Map.WaterDepth(q) > 0f || Map.Grid.SlopeDegrees(q) > 14f || !Open(q, 1.4f, trees)) continue;
                    top = score; best = p; bank = q;
                    break;
                }
            }
            return best;
        }

        static bool Open(Vec2 at, float gap, List<VhmpRecord> trees) { foreach (var t in trees) if (Vec2.Distance(t.Position, at) < gap) return false; return true; }

        IEnumerator Every(string name, Func<(Vector3, Vector3)> view, float settle)
        {
            Game.World.Camera.Watch = view;
            for (int q = 0; q < LodProfile.All.Length; q++)
            {
                Game.Settings.Quality = q;
                Game.Settings.Apply(Game.Content, Game.World);
                yield return Wait(q == 0 ? settle : 1.2f);
                yield return Shot($"{name}_{q}");
            }
        }

        IEnumerator AirStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; H.Hunger = 0; if (S.Heart != null) S.Heart.Health = S.Heart.MaxHealth; };
            var brook = Brook(camp, out var bank);
            Note($"Ручей: {brook.X:0.0}, {brook.Z:0.0}; берег {bank.X:0.0}, {bank.Z:0.0}; глубина {Map.WaterDepth(brook):0.00} м");
            Check("Лесной берег найден", Vec2.Distance(brook, camp) > 1f);
            // Двор: дом, склад, огород, частокол со стягом и костёр.
            S.Config.Endless = true;
            var middle = camp;
            var fire = Put(BuildingType.Campfire, middle, 5f, 130f);
            Put(BuildingType.Hut, middle, 9f, 200f); Put(BuildingType.Storage, middle, 9f, 290f); Put(BuildingType.Farm, middle, 11f, 60f);
            for (int i = -2; i <= 2; i++) { var b = Raise(BuildingType.Palisade, middle + new Vec2(i * 3f, 13f), 0f); if (b != null) Promote(b, 3); }
            Check("Костёр сложен", fire != null);
            if (Has("-kotdAirFilm")) { yield return AirFilm(camp, brook, bank, fire); _always = null; yield break; }

            Func<(Vector3, Vector3)> stream = () =>
            {
                var away = (bank - brook).Normalized;
                var from = bank + away * 3.6f + Vec2.FromYaw(away.Yaw + 90f) * 1.8f;
                return (from.ToWorld(Map.Elevation(from) + 1.9f), (brook - away * 3f).ToWorld(Map.Elevation(brook) + 0.75f));
            };
            // Навстречу солнцу: лучи сквозь кроны, пыльца, блеск воды.
            Func<(Vector3, Vector3)> sunward = () =>
            {
                var way = Game.World.Light.SunWay; way.y = 0f; way.Normalize();
                var from = (bank - way.ToMap() * 4.2f).ToWorld(0f); from.y = Map.Elevation(from.ToMap()) + 1.7f;
                return (from, from + way * 10f + Vector3.up * 1.5f);
            };
            Vec2 yardFrom = Lookout(middle + new Vec2(0f, 2f), 13f, 3.1f, 225f), dusk = Lookout(middle, 10f, 2.2f, 100f);
            Func<(Vector3, Vector3)> yard = () => (yardFrom.ToWorld(Map.Elevation(yardFrom) + 3.1f), (middle + new Vec2(0f, 2f)).ToWorld(Map.Elevation(middle) + 0.9f));

            Stand(bank); H.Yaw = (brook - bank).Yaw;
            Check("Летний день", Hour(Season.Summer, Weather.Clear, 0.42f));
            yield return Every("wood_day", stream, 5f);
            Check("Раннее утро", Hour(Season.Summer, Weather.Clear, 0.045f));
            yield return Every("wood_morning", stream, 6f);
            Check("Утро навстречу солнцу", Hour(Season.Summer, Weather.Clear, 0.13f));
            yield return Every("wood_sun", sunward, 4f);
            Check("Дождь", Hour(Season.Summer, Weather.Rain, 0.52f) || Hour(Season.Spring, Weather.Rain, 0.52f) || Hour(Season.Autumn, Weather.Rain, 0.7f));
            yield return Every("wood_rain", stream, 42f);
            Stand(middle + new Vec2(-3.5f, -2.5f)); H.Yaw = 40f;
            yield return Every("yard_rain", yard, 3f);
            Check("Полдень во дворе", Hour(Season.Summer, Weather.Clear, 0.42f));
            yield return Every("yard_day", yard, 3f);
            Check("Закат", Hour(Season.Summer, Weather.Clear, 0.945f));
            yield return Every("yard_sunset", () => (dusk.ToWorld(Map.Elevation(dusk) + 2.2f), middle.ToWorld(Map.Elevation(middle) + 2.5f)), 2f);
            S.Cycle.Restore(DayPhase.Night, S.Cycle.Day, 25f);
            if (fire != null)
            {
                fire.Burn = 400f;
                var by = Lookout(fire.Position, 5.6f, 1.9f, 225f);
                BesideFire(fire, by);
                yield return Every("night_fire", () => (by.ToWorld(Map.Elevation(by) + 1.9f), fire.Position.ToWorld(fire.Elevation + 0.8f)), 5f);
            }
            _always = null;
        }

        /// <summary>Герой греется сбоку, между камерой и огнём никого нет.</summary>
        void BesideFire(Building fire, Vec2 from)
        {
            var side = Vec2.FromYaw((from - fire.Position).Yaw + 105f);
            Stand(fire.Position + side * 1.9f); H.Yaw = side.Yaw + 180f;
        }

        /// <summary>Откуда место видно целиком: не из стены, не из-за дома и не из кроны.</summary>
        Vec2 Lookout(Vec2 to, float far, float up, float from)
        {
            var trees = new List<VhmpRecord>();
            var aim = to.ToWorld(Map.Elevation(to) + 1.3f);
            Vec2 best = to + Vec2.FromYaw(from) * far; float top = float.MinValue;
            for (int k = 0; k < 24; k++)
            {
                float yaw = from + (k % 2 == 0 ? 1f : -1f) * (k + 1) / 2 * 15f;
                var p = to + Vec2.FromYaw(yaw) * far;
                if (Map.WaterDepth(p) > 0f) continue;
                var eye = p.ToWorld(Map.Elevation(p) + up);
                float score = -k * 0.1f;
                if (Physics.CheckSphere(eye, 0.9f, Layers.CameraBlockMask)) score -= 20f;
                foreach (float side in new[] { -2.2f, 0f, 2.2f })
                {
                    var goal = aim + Quaternion.Euler(0f, yaw + 90f, 0f) * Vector3.forward * side;
                    if (Physics.Linecast(eye, Vector3.Lerp(eye, goal, 0.86f), Layers.CameraBlockMask)) score -= 6f;
                }
                trees.Clear(); Map.Nearby(p, 4f, trees, null);
                score -= trees.Count * 3f;
                if (score > top) { top = score; best = p; }
            }
            return best;
        }

        /// <summary>Ролик: каждый кадр игры попадает в файл, поэтому время в нём настоящее, даже если машина рисует медленно.</summary>
        IEnumerator AirFilm(Vec2 camp, Vec2 brook, Vec2 bank, Building fire)
        {
            int q = Has("-kotdLow") ? 0 : LodProfile.All.Length - 1;
            Game.Settings.Quality = q; Game.Settings.Apply(Game.Content, Game.World);
            var eye = Game.World.Camera;
            var away = (bank - brook).Normalized;
            var along = Vec2.FromYaw(away.Yaw + 90f);
            (Vector3, Vector3) Pan(Vec2 from, float up, Vec2 to, float aim) => (from.ToWorld(Map.Elevation(from) + up), to.ToWorld(Map.Elevation(to) + aim));

            if (!Has("-kotdPart2"))
            {
                // Утро у ручья: камера плывёт низко над травой.
                Hour(Season.Summer, Weather.Clear, 0.05f);
                Stand(bank); H.Yaw = (brook - bank).Yaw;
                yield return Wait(7f);
                float t = 0f;
                yield return Film("a", 100, 1, () => Pan(bank + away * 3.4f + along * (2.6f - t * 0.75f), 1.15f, brook - away * 3f + along * (0.4f - t * 0.3f), 0.7f), () => t += Frame);
                // Бегом по лугу: трава ложится и встаёт.
                Hour(Season.Summer, Weather.Clear, 0.40f);
                eye.Watch = null;
                Stand(bank + away * 9f);
                yield return Wait(1.5f);
                float run = away.Yaw + 180f;
                yield return Film("b", 110, 1, null, () => Steer(run, 1f, true));
                Halt();
                // Через ручей вброд: брызги и круги.
                Stand(bank + away * 1.5f);
                float side = 0f;
                yield return Wait(0.5f);
                yield return Film("c", 90, 1, () => Pan(bank + along * 4.2f, 1.25f, H.Position, 0.7f), () => { side += Frame; Steer(run, 1f, false); });
                Halt();
                // Навстречу солнцу: лучи в кронах.
                Hour(Season.Summer, Weather.Clear, 0.13f);
                Stand(bank); eye.Watch = null;
                yield return Wait(0.3f);
                var way = Game.World.Light.SunWay.ToMap().Normalized;
                H.Yaw = way.Yaw;
                float g = 0f;
                (Vector3, Vector3) Sunward() { var from = bank - way * (4.6f - g * 0.5f); var at = from.ToWorld(Mathf.Max(Map.Elevation(from), Map.Elevation(bank)) + 1.7f); return (at, at + (way * 10f).ToWorld(1.4f)); }
                eye.Watch = Sunward;
                yield return Wait(4f);
                yield return Film("g", 90, 1, Sunward, () => g += Frame);
                // Верхом по лугу.
                eye.Watch = null;
                Hour(Season.Summer, Weather.Clear, 0.62f);
                Stand(Approach(S.Steed.Position, S.Steed.Yaw, 4.5f));
                yield return Wait(1f);
                yield return Mounting("air");
                if (!Game.Play.Hero.Riding) yield break;
                float gallop = -1f;
                for (int i = 0; i < 24 && gallop < 0f; i++) { var spot = camp + Vec2.FromYaw(i * 30f) * (i < 12 ? 16f : 34f); if (Map.WaterDepth(spot) > 0f) continue; Carry(spot, 0f); yield return Wait(.4f); gallop = OpenWay(S.Steed.Position, 46f); }
                eye.Snap(gallop);
                yield return Wait(0.6f);
                yield return Film("h", 120, 1, null, () => Steer(gallop, 1f, true));
                Halt();
                yield break;
            }
            // Дождь у ручья: круги на воде, лужи, блеск.
            Hour(Season.Summer, Weather.Rain, 0.52f);
            Stand(bank); H.Yaw = (brook - bank).Yaw;
            yield return Wait(40f);
            float r = 0f;
            yield return Film("d", 90, 1, () => Pan(bank + away * 3.2f + along * (1.8f - r * 0.4f), 1.5f, brook - away * 1.5f, 0.3f), () => r += Frame);
            // Закат во дворе: облака, стяги, дым.
            Hour(Season.Summer, Weather.Clear, 0.94f);
            Stand(camp + new Vec2(-3.5f, -2.5f)); H.Yaw = 270f;
            yield return Wait(1.5f);
            float s = 0f;
            var dusk = Lookout(camp, 10f, 2.2f, 100f);
            yield return Film("e", 80, 1, () => { var at = dusk + (camp - dusk).Normalized * (s * 0.35f); return (at.ToWorld(Map.Elevation(dusk) + 2.2f), camp.ToWorld(Map.Elevation(camp) + 2.7f)); }, () => s += Frame);
            if (fire == null) yield break;
            // Ночь у костра: пламя, угли, пепел, светлячки.
            S.Cycle.Restore(DayPhase.Night, S.Cycle.Day, 25f);
            fire.Burn = 400f;
            var by = Lookout(fire.Position, 4.6f, 1.5f, 225f);
            BesideFire(fire, by);
            yield return Wait(4f);
            float n = 0f;
            yield return Film("f", 90, 1, () => { var at = by + (fire.Position - by) * (n * 0.05f); return (at.ToWorld(Map.Elevation(by) + 1.5f), fire.Position.ToWorld(fire.Elevation + 0.75f)); }, () => n += Frame);
        }
    }
}
