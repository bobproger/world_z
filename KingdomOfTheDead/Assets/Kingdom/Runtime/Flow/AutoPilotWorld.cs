using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Новый мир на настоящей сборке, ключ -kotdWorld: времена года, погода, постройки высоких уровней, вещи дракона.</summary>
    public sealed partial class AutoPilot
    {
        /// <summary>Ставит время, когда в этой партии такая погода в такое время года. Погода от этого не подделывается: она та, что выпала бы сама.</summary>
        bool Await(Season season, Weather weather)
        {
            for (int day = 1; day <= 200; day++)
                for (int k = 0; k < Climate.Spells; k++)
                {
                    float at = (k + 0.6f) / Climate.Spells;
                    S.Cycle.Restore(DayPhase.Day, day, at * S.Config.DayLength);
                    var air = S.Climate;
                    if (air.Season != season || air.Weather != weather || S.Cycle.IsDusk) continue;
                    // Середина сезона: ни прошлого, ни будущего.
                    if ((day - 1) % Climate.DaysPerSeason > 1) continue;
                    return true;
                }
            return false;
        }

        /// <summary>Обход новых земель, ключ -kotdEast: перешеек, дороги, броды, озёра, горы, города и новые места.</summary>
        IEnumerator EastTour()
        {
            Await(Season.Summer, Weather.Clear);
            var eye = Game.World.Camera;
            var spots = new List<(string, Vec2, float, float)>
            {
                ("isthmus", new Vec2(1090, 6), 95f, 6f), ("neck_shore", new Vec2(1230, -58), 60f, 6f), ("west_coast", new Vec2(1450, -60), 80f, 4f), ("crossroads", new Vec2(2040, 8), 60f, 4f),
                ("ford_east3", new Vec2(1808, 14), 90f, 10f), ("lake", new Vec2(2596, 20), 270f, 6f), ("foothills", new Vec2(2420, 400), 340f, 0f), ("ridge", new Vec2(2470, 545), 200f, 14f),
                ("north_gate", new Vec2(2330, 170), 0f, 4f), ("plain", new Vec2(2780, -300), 130f, 4f), ("gold_gate", new Vec2(2860, -428), 90f, 4f), ("cape", new Vec2(3500, 120), 40f, 4f), ("river_mouth", new Vec2(2380, -700), 190f, 6f)
            };
            foreach (var site in Map.ExplorationSites) if (site.Position.X > 1280f) spots.Add((site.Id.Substring(5), site.Position + new Vec2(0f, -17f), 0f, 5f));
            foreach (var (name, at, yaw, pitch) in spots)
            {
                Stand(at);
                eye.Yaw = yaw; eye.Pitch = pitch; H.Yaw = yaw;
                yield return Wait(2.2f);
                Check("Стоит на земле: " + name, Mathf.Abs(H.Elevation - Map.Grid.Elevation(H.Position)) < 0.6f, $"{H.Elevation:0.0} против {Map.Grid.Elevation(H.Position):0.0}");
                yield return Shot("east_" + name);
            }
            Game.Hud.MapPressed?.Invoke();
            yield return Wait(1.2f);
            yield return Shot("east_map");
            foreach (var p in new[] { Map.Kingdoms[0].Position, Map.Kingdoms[1].Position, Map.ExplorationSites[9].Position, Map.ExplorationSites[13].Position }) S.Explored.Reveal(p, 700f);
            yield return Wait(1.2f);
            yield return Shot("east_map_open");
        }

        IEnumerator WorldStory()
        {
            yield return Until(() => Game.InMenu, 240f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 120f);
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            S.Config.Refugees = false;
            // Рядом с Стальгардом каравану ехать недалеко.
            var camp = Has("-kotdRealm") ? new Vec2(2250f, 60f) : Map.Camps[0].Position;
            void Fill() { foreach (var (item, count) in new[] { (ItemId.Wood, 90), (ItemId.Stone, 90), (ItemId.Iron, 40), (ItemId.Cloth, 20), (ItemId.Crystal, 6), (ItemId.Gold, 20) }) S.Bag.Add(item, Mathf.Max(0, count - S.Bag.Count(item))); }
            Fill();
            Stand(camp + new Vec2(3f, 0f));
            S.Build(BuildingDef.Get(BuildingType.Heart), camp, 0f, Map, out var placed);
            Check("Сердце стоит", S.Heart != null, placed.Message ?? "");
            var eye = Game.World.Camera;
            if (Has("-kotdRealm")) yield return RealmStory();
            else if (Has("-kotdEast")) yield return EastTour();
            else if (!Has("-kotdLooks"))
            {
                foreach (var (season, weather, name) in new[]
                {
                    (Season.Spring, Weather.Clear, "spring_clear"), (Season.Spring, Weather.Rain, "spring_rain"), (Season.Summer, Weather.Clear, "summer_clear"), (Season.Summer, Weather.Cloudy, "summer_cloudy"),
                    (Season.Autumn, Weather.Clear, "autumn_clear"), (Season.Autumn, Weather.Fog, "autumn_fog"), (Season.Autumn, Weather.Wind, "autumn_wind"), (Season.Winter, Weather.Clear, "winter_clear"), (Season.Winter, Weather.Snow, "winter_snow")
                })
                {
                    Check($"{Climate.Name(season)}, {weather}", Await(season, weather), $"день {S.Cycle.Day}");
                    Stand(camp + new Vec2(3f, 0f));
                    eye.Yaw = 40f; eye.Pitch = 9f;
                    yield return Wait(weather == Weather.Rain ? 5f : 1.6f);
                    yield return Shot("season_" + name);
                    if (weather != Weather.Clear) continue;
                    Stand(Map.Start.Position);
                    eye.Yaw = 200f; eye.Pitch = 5f;
                    yield return Wait(1.6f);
                    yield return Shot("season_" + name + "_wood");
                }
                Note($"Дождь растит огород в {S.Climate.Growth:0.00} раза");
            }
            else
            {
                Await(Season.Summer, Weather.Clear);
                if (S.Heart != null) Promote(S.Heart, 5);
                S.RestoreResearch(ResearchDef.AllMask);
                foreach (var type in new[] { BuildingType.Palisade, BuildingType.StoneWall, BuildingType.Tower, BuildingType.Hut, BuildingType.Gate, BuildingType.Farm, BuildingType.Storage })
                {
                    var def = BuildingDef.Get(type);
                    var row = new List<Building>();
                    foreach (int level in new[] { 1, 3, 4, 7, 10, 13 })
                    {
                        var at = camp + new Vec2((row.Count - 2.5f) * (def.Width + 1.2f), 12f);
                        Building b = null;
                        for (int i = 0; i < 160 && b == null; i++) { Fill(); b = S.Build(def, at + Vec2.FromYaw(i * 137.5f) * (i * 0.16f), 0f, Map, out placed); }
                        if (b == null) { Check($"{def.Name} {level}", false, placed.Message); continue; }
                        Promote(b, level);
                        row.Add(b);
                    }
                    if (row.Count == 0) continue;
                    foreach (var b in row)
                    {
                        Stand(b.Position + new Vec2(0f, -def.Depth * 0.5f - 5f));
                        eye.Yaw = 0f; eye.Pitch = 12f;
                        yield return Wait(0.8f);
                        yield return Shot($"level_{type}_{b.Level:00}");
                    }
                    foreach (var b in row) S.Demolish(b, out _);
                    yield return Wait(0.4f);
                }
                // Вещи дракона видны на герое.
                foreach (var item in new[] { ItemId.FireSword, ItemId.DragonArmor, ItemId.DragonPotion, ItemId.GuardElixir, ItemId.LifePotion, ItemId.DragonHeart }) S.Bag.Add(item, 1);
                Stand(camp + new Vec2(3f, 0f));
                H.Yaw = 200f; eye.Yaw = 30f; eye.Pitch = 8f;
                S.Hero.Health = 40f;
                foreach (var item in new[] { ItemId.DragonPotion, ItemId.GuardElixir, ItemId.LifePotion }) Check("Выпито: " + Kotd.Core.Items.Name(item), S.Use(item, out string why), why ?? "");
                yield return Wait(1.2f);
                yield return Shot("dragon_gear");
                Check("Меч горит", Game.Play.Hero.Fire.HasValue);
                Game.Hud.BagPressed?.Invoke();
                yield return Wait(1f);
                yield return Shot("dragon_bag");
            }
            Check("Мир осмотрен", true);
        }
    }
}
