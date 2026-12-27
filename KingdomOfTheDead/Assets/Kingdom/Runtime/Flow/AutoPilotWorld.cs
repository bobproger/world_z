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
            yield return Crossings();
            Game.Hud.MapPressed?.Invoke();
            yield return Wait(1.2f);
            yield return Shot("east_map");
            foreach (var p in new[] { Map.Kingdoms[0].Position, Map.Kingdoms[1].Position, Map.ExplorationSites[9].Position, Map.ExplorationSites[13].Position }) S.Explored.Reveal(p, 700f);
            yield return Wait(1.2f);
            yield return Shot("east_map_open");
        }

        /// <summary>По каждому мосту пройти ногами с берега на берег; три скалы — посмотреть снизу.</summary>
        IEnumerator Crossings()
        {
            int n = 0;
            foreach (var b in Map.Bridges)
            {
                n++;
                var along = Vec2.FromYaw(b.Yaw);
                Stand(b.Center - along * (b.Half + 5f));
                Game.World.Camera.Yaw = b.Yaw; H.Yaw = b.Yaw;
                yield return Wait(1.6f);
                var side = Vec2.FromYaw(b.Yaw + 62f);
                yield return Look("bridge_" + n, At(b.Center - side * (b.Half + 6f), 3.2f), At(b.Center, 1.2f), 0.4f);
                float low = 99f, high = -99f, wet = 0f; Vec2 peak = default;
                _always = () =>
                {
                    H.Health = 100f; H.Stamina = 100f;
                    if (!b.At(H.Position, out float top)) return;
                    low = Mathf.Min(low, H.Elevation - top); if (H.Elevation - top > high) { high = H.Elevation - top; var d = H.Position - b.Center; peak = new Vec2(Vec2.Dot(d, along), Vec2.Dot(d, Vec2.FromYaw(b.Yaw + 90f))); }
                    wet = Mathf.Max(wet, Map.WaterDepth(H.Position));
                };
                yield return Go(b.Center + along * (b.Half + 4f), 1.2f, 14f);
                Halt();
                float left = Vec2.Distance(H.Position, b.Center + along * (b.Half + 4f));
                Check($"Мост {n} перейдён", left < 2.5f && low > -0.12f && high < 0.4f && wet < 0.01f, $"до цели {left:0.0} м, над настилом {low:0.00}…{high:0.00} (вдоль {peak.X:0.0}, вбок {peak.Z:0.0}), вода {wet:0.00}");
            }
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            for (int i = 0; i < 3 && i * 13 < Map.Cliffs.Count; i++)
            {
                var c = Map.Cliffs[i * 13];
                var foot = c.Position + Vec2.FromYaw(c.Yaw) * 24f;
                Stand(foot);
                Game.World.Camera.Yaw = c.Yaw + 180f; Game.World.Camera.Pitch = -6f;
                yield return Wait(1.6f);
                yield return Shot("cliff_" + i);
            }
        }

        /// <summary>Дикие лошади, ключ -kotdWild: найти, подойти шагом, угостить, приручить, поехать; остальных — посмотреть.</summary>
        /// <summary>Медведь: ходит, бросается, бьёт; с убитого остаются мясо и ткань.</summary>
        IEnumerator BearStory()
        {
            Await(Season.Summer, Weather.Clear);
            Beast bear = null; int count = 0;
            foreach (var b in S.Wild.Beasts) if (b.Def.Kind == BeastKind.Bear) { count++; bear ??= b; }
            Check("Медведи на карте", bear != null, count.ToString());
            if (bear == null) yield break;
            (Vector3, Vector3) Eye(float turn, float away) => (At(bear.Position + Vec2.FromYaw(bear.Yaw + turn) * away, 1.8f), At(bear.Position, 0.8f));
            float side = Side(bear.Position, bear.Elevation + 1.2f, bear.Yaw, 5f);
            Stand(bear.Position + Vec2.FromYaw(bear.Yaw + side) * 15f);
            yield return Until(() => bear.Speed > 0.3f, 40f);
            Check("Медведь идёт сам", bear.Speed > 0.3f, $"{bear.Speed:0.0} м/с, {bear.State}");
            yield return Film("bear_walk", 12, 4, () => Eye(80f, 5.5f));
            Stand(bear.Position + Vec2.FromYaw(bear.Yaw) * 3f); // Стоящего тихо зверь замечает только вблизи.
            // Здоровье герою прогон возвращает сам, поэтому считаем удары, а не раны.
            int blows = 0; float near = 9f;
            void Hit(Beast b, HitReport r) { if (b == bear && r.Landed) blows++; }
            S.Gored += Hit;
            yield return Until(() => bear.State == BeastState.Charge, 8f);
            Check("Бросился", bear.State == BeastState.Charge, bear.State.ToString());
            yield return Film("bear_charge", 12, 2, () => Eye(80f, 6f));
            yield return Until(() => { near = Mathf.Min(near, Vec2.Distance(bear.Position, H.Position)); return blows > 1; }, 8f);
            Check("Достал лапой", blows > 0, $"ударов {blows}");
            Check("Не зашёл внутрь героя", near > 0.95f, $"ближе всего {near:0.00} м");
            yield return Until(() => bear.State == BeastState.Attack, 4f);
            yield return Film("bear_attack", 8, 2, () => Eye(80f, 5f));
            S.Gored -= Hit;
            S.Hero.Health = HeroState.MaxHealth;
            for (int i = 0; i < 30 && bear.Alive; i++) { S.HeroStrike(bear, 24f, H.Position); yield return null; }
            yield return Film("bear_death", 10, 4, () => Eye(80f, 5f));
            Game.World.Camera.Watch = null;
            Pile meat = null;
            foreach (var p in S.Piles) if (Vec2.Distance(p.Position, bear.Position) < 4f) meat = p;
            Check("Осталась добыча", !bear.Alive && meat != null, bear.State.ToString());
        }

        /// <summary>Мелкая жизнь: стая, вороны на поляне, бабочки, светлячки.</summary>
        IEnumerator LifeStory()
        {
            Await(Season.Summer, Weather.Clear);
            var small = Game.World.Small; var eye = Game.World.Camera;
            var cover = new GroundCover(Game.Content.GroundCover, Game.Content.GroundRoads);
            // Ближайшая к сердцу большая поляна.
            var place = H.Position; bool found = false;
            for (float away = 20f; away < 400f && !found; away += 10f)
                for (float turn = 0f; turn < 360f && !found; turn += 15f)
                {
                    var p = S.Heart.Position + Vec2.FromYaw(turn) * away; float sum = 0f;
                    for (int i = 0; i < 12; i++) { cover.At(p + Vec2.FromYaw(i * 30f) * (i % 2 == 0 ? 8f : 17f), out float m, out _); sum += m; }
                    if (sum > 10.5f) { place = p; found = true; }
                }
            Stand(place); eye.Pitch = 4f;
            yield return Wait(5f);
            Check("Стая в небе", small.BirdsShown >= 4, small.BirdsShown.ToString());
            Check("Бабочки над лугом", small.FliesShown >= 4, small.FliesShown.ToString());
            yield return Look("life_flock", At(place, 1.7f), At(place + new Vec2(20f, 60f), 30f), 0.5f);
            yield return Film("life_butterfly", 4, 2, () => { var b = small.Butterfly ?? At(place, 1f); return (b + new Vector3(0.9f, 0.35f, -0.9f), b); });
            float until = _clock + 40f;
            while (small.Sitting == null && _clock < until) yield return null;
            Check("Вороны сели на поляну", small.Sitting != null, $"{_clock - until + 40f:0} с");
            if (small.Sitting is Vector3 near)
            {
                yield return Look("life_crows", near + new Vector3(2.1f, 0.9f, -1.7f), near, 0.4f);
                bool flew = false; small.Flushed += _ => flew = true;
                float start = _clock;
                while (!flew && _clock - start < 20f) { var gap = near.ToMap() - H.Position; Steer(gap.Yaw, 1f, true); eye.Yaw = gap.Yaw; yield return null; }
                Halt();
                Check("Вспорхнули от героя", flew, $"до них {Vec2.Distance(H.Position, near.ToMap()):0.0} м");
                yield return Film("life_flush", 6, 3, () => (near + new Vector3(7f, 2.4f, -7f), near + Vector3.up * 2.2f));
            }
            S.Cycle.SkipTo(0f);
            until = _clock + 60f;
            while (small.SparksShown < 5 && _clock < until) yield return null;
            Stand(place); yield return Wait(6f);
            Check("Светлячки ночью", small.SparksShown >= 5, small.SparksShown.ToString());
            eye.Yaw = 40f; eye.Pitch = 8f; yield return Wait(0.5f);
            yield return Shot("life_fireflies");
        }

        IEnumerator WildStory()
        {
            Await(Season.Summer, Weather.Clear);
            var herd = S.Stud.All.FindAll(h => h.Wild);
            Check("Диких лошадей на карте", herd.Count >= 5 && herd.Count <= 7, herd.Count.ToString());
            foreach (var h in herd) Note($"{h.Name}, масть {h.Coat}: {h.Position.X:0}; {h.Position.Z:0}");
            S.Bag.Add(ItemId.Food, 30);
            Steed tamed = null;
            foreach (var h in herd)
            {
                var from = h.Position;
                float side = 0f;
                for (; side < 360f; side += 30f) if (Map.WaterDepth(h.Position + Vec2.FromYaw(side) * 19f) <= 0f && Map.Grid.SlopeDegrees(h.Position + Vec2.FromYaw(side) * 19f) < 25f) break;
                Stand(h.Position + Vec2.FromYaw(side) * 19f);
                Game.World.Camera.Yaw = (h.Position - H.Position).Yaw; Game.World.Camera.Pitch = 4f;
                yield return Wait(2.5f);
                yield return Look("wild_" + h.Index, At(h.Position + Vec2.FromYaw(h.Yaw + 75f) * 6.5f, 1.9f), At(h.Position, 1.1f), 0.3f);
                if (tamed != null) continue;
                // Бегом её не догнать: только шагом, и с каждым угощением она подпускает охотнее.
                float start = _clock; int fed = 0;
                bool sniffed = false;
                while (h.Wild && _clock - start < 70f)
                {
                    var gap = h.Position - H.Position;
                    if (Game.Play.Current.Kind == InteractionKind.Steed && Game.Play.Current.Horse == h) { Halt(); C.Interact = true; fed++; yield return Wait(0.5f); if (!sniffed) { sniffed = true; float clear = Side(h.Position, h.Elevation + 1.2f, h.Yaw, 5f); yield return Film("tame", 8, 6, () => (At(h.Position + Vec2.FromYaw(h.Yaw + clear) * 5f, 1.8f), At(h.Position + Vec2.FromYaw(h.Yaw) * 0.8f, 1.2f))); Game.World.Camera.Watch = null; } }
                    else if (gap.Length > 1.7f) Steer(Mathf.Atan2(gap.X, gap.Z) * Mathf.Rad2Deg, h.Busy || gap.Length > 12f ? 0.45f : 0.3f, false);
                    else Halt();
                    yield return null;
                }
                Halt();
                Check("Приручена: " + h.Name, !h.Wild, $"за {_clock - start:0} с, угощений {fed}, доверие {h.Trust:0.00}, ушла на {Vec2.Distance(from, h.Position):0} м");
                if (!h.Wild) tamed = h;
            }
            if (tamed == null) yield break;
            S.Stud.Choose(tamed);
            Stand(tamed.Position + Vec2.FromYaw(tamed.Yaw + 90f) * 2.2f);
            yield return Wait(0.6f);
            yield return Mounting("wild_mount");
            float course = Widest(tamed.Position, tamed.Yaw), top = 0f;
            var was = tamed.Position;
            for (float t = 0f; t < 8f; t += Frame)
            {
                Steer(course, 1f, t > 2f);
                yield return null;
                top = Mathf.Max(top, Horse.Speed);
                if (t > 1.4f && t < 1.4f + Frame) yield return Film("wild_trot", 8, 2, () => (Horse.Transform.position + new Vector3(0f, 1.5f, 0f) + (Vec2.FromYaw(tamed.Yaw + 95f) * 5.6f).ToWorld(0f), Horse.Transform.position + Vector3.up * 1.1f));
                if (t > 5f && t < 5f + Frame) yield return Film("wild_gallop", 8, 2, () => (Horse.Transform.position + new Vector3(0f, 1.5f, 0f) + (Vec2.FromYaw(tamed.Yaw + 95f) * 5.6f).ToWorld(0f), Horse.Transform.position + Vector3.up * 1.1f));
            }
            Game.World.Camera.Watch = null;
            Halt();
            Check("Поехал на приручённой", Vec2.Distance(was, tamed.Position) > 20f && top > 6f, $"{Vec2.Distance(was, tamed.Position):0} м, до {top:0.0} м/с");
        }

        IEnumerator WorldStory()
        {
            yield return Until(() => Game.InMenu, 240f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 120f);
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            S.Config.Refugees = false;
            // Ближняя к Стальгарду поляна: каравану ехать недалеко.
            var camp = Map.Camps[0].Position;
            if (Has("-kotdRealm")) foreach (var c in Map.Camps) if (Vec2.Distance(c.Position, Map.Towns[0].Center) < Vec2.Distance(camp, Map.Towns[0].Center)) camp = c.Position;
            void Fill() { foreach (var item in new[] { ItemId.Wood, ItemId.Stone, ItemId.Iron, ItemId.Cloth }) S.Bag.Remove(item, S.Bag.Count(item)); foreach (var (item, count) in new[] { (ItemId.Wood, 90), (ItemId.Stone, 90), (ItemId.Iron, 40), (ItemId.Cloth, 20), (ItemId.Water, 6), (ItemId.Food, 6), (ItemId.Crystal, 6), (ItemId.Gold, 20) }) S.Bag.Add(item, Mathf.Max(0, count - S.Bag.Count(item))); }
            Fill();
            Stand(camp + new Vec2(3f, 0f));
            S.Build(BuildingDef.Get(BuildingType.Heart), camp, 0f, Map, out var placed);
            Check("Сердце стоит", S.Heart != null, placed.Message ?? "");
            var eye = Game.World.Camera;
            if (Has("-kotdLooks")) S.RestoreResearch(ResearchDef.AllMask);
            if (Has("-kotdRealm")) yield return RealmStory();
            else if (Has("-kotdBear")) yield return BearStory();
            else if (Has("-kotdEast")) yield return EastTour();
            else if (Has("-kotdWild")) yield return WildStory();
            else if (Has("-kotdLife")) yield return LifeStory();
            else if (!Has("-kotdLooks"))
            {
                foreach (var (season, weather, name) in new[]
                {
                    (Season.Spring, Weather.Clear, "spring_clear"), (Season.Spring, Weather.Rain, "spring_rain"), (Season.Summer, Weather.Clear, "summer_clear"), (Season.Summer, Weather.Cloudy, "summer_cloudy"),
                    (Season.Autumn, Weather.Clear, "autumn_clear"), (Season.Autumn, Weather.Fog, "autumn_fog"), (Season.Autumn, Weather.Wind, "autumn_wind"), (Season.Winter, Weather.Clear, "winter_clear"), (Season.Winter, Weather.Snow, "winter_snow")
                })
                {
                    if (Has("-kotdWinter") && season != Season.Winter) continue;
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
                    Stand(new Vec2(2570f, 20f));
                    eye.Yaw = 270f; eye.Pitch = 9f; H.Yaw = 270f;
                    yield return Wait(2.6f);
                    yield return Shot("season_" + name + "_lake");
                }
                if (Has("-kotdWinter"))
                {
                    // Зимняя ночь: снег не должен сливаться в синие пятна.
                    Check("Зимняя ночь", Await(Season.Winter, Weather.Clear));
                    S.Cycle.Restore(DayPhase.Night, S.Cycle.Day, 20f);
                    foreach (var (at, yaw, pitch, name) in new[] { (camp + new Vec2(3f, 0f), 40f, 5f, "camp"), (Map.Start.Position, 200f, 3f, "wood"), (Map.Start.Position, 20f, -12f, "crowns") })
                    {
                        Stand(at); eye.Yaw = yaw; eye.Pitch = pitch;
                        yield return Wait(1.6f);
                        yield return Shot("winter_night_" + name);
                    }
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
                        for (int i = 0; i < 160 && b == null; i++) { Fill(); b = S.Build(def, at + Vec2.FromYaw(i * 137.5f) * (i * 0.28f), 0f, Map, out placed); }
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
                // Вещи дракона видны на герое. После сноса рядов сумка полна брёвен.
                foreach (var item in new[] { ItemId.Wood, ItemId.Stone, ItemId.Iron, ItemId.Cloth }) S.Bag.Remove(item, S.Bag.Count(item));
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
