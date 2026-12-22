using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kotd.Core;
using Kotd.Game;
using UnityEngine;
using UnityEngine.AI;

namespace Kotd.DryRun
{
    /// <summary>Герой заходит в каждый дом деревни и выходит из него: прямо по середине проёма и у обоих косяков.</summary>
    static class Doors
    {
        static GameSession S => Program.Game.Play.Session;

        public static bool Run(string floor)
        {
            if (!Program.StartGame()) return false;
            int bad = 0;
            foreach (var h in Program.Game.World.Map.Village)
            {
                if (!Interactor.HasDoor(h.Model)) continue;
                var into = (h.Position - h.Door).Normalized;
                // Внутрь ведёт нормаль стены, а не направление на середину дома.
                into = new[] { 0f, 90f, 180f, 270f }.Select(a => Vec2.FromYaw(h.Footprint.Yaw + a)).OrderByDescending(d => Vec2.Dot(d, into)).First();
                var side = new Vec2(into.Z, -into.X);
                S.Opened.Add(h.Id);
                Put(h.Door - into * 1.6f);
                for (int i = 0; i < 50; i++) Program.Frame();
                string line = "";
                foreach (float shift in new[] { 0f, -0.3f, 0.3f })
                {
                    Vec2 outside = h.Door - into * 1.6f + side * shift, inside = h.Door + into * 1.3f + side * shift;
                    Put(outside);
                    bool came = Walk(inside), left = came && Walk(outside);
                    line += $" {shift:+0.0;-0.0; 0.0}: {(came ? left ? "вошёл, вышел" : "НЕ ВЫШЕЛ" : "НЕ ВОШЁЛ")}{(left ? "" : $" ({Last})")};";
                    // Сбоку проём может заслонять распахнутая створка: важно, чтобы середина была свободна и никто не застревал насовсем.
                    if (!left && (shift == 0f || came && !Walk(h.Door + into * 1.3f) | !Walk(h.Door - into * 1.6f))) bad++;
                }
                // Тот же проём для зомби: сетка по правилам Recast с настройками самой игры.
                var nav = Program.Game.Play.Nav;
                string zombies = "";
                foreach (var (name, settings) in Layers(nav))
                {
                    var middle = h.Door.ToWorld(Program.Game.World.Map.Elevation(h.Door));
                    var cast = new Recast(settings, Sources(h.Door), middle, 4f);
                    var a = h.Door - into * 1.8f; var b = h.Door + into * 1.4f;
                    bool pass = cast.Connected(a.ToWorld(Program.Game.World.Map.Elevation(a)), b.ToWorld(Program.Game.World.Map.Elevation(b) + 0.3f), out string map);
                    zombies += $" {name}: {(pass ? "проходят" : "НЕ ПРОХОДЯТ")}";
                    if (!pass && name == "обычные") bad++;
                    if (name == "обычные" && floor == h.Id)
                    {
                        if (!pass) Console.WriteLine(map);
                        for (int k = -14; k <= 10; k++) Console.WriteLine($"    {k * 0.1f,5:0.0}: {cast.Column((h.Door + into * (k * 0.1f)).ToWorld(middle.y))}");
                    }
                }
                Program.Say($"{h.Id} {h.Model,-24}{line} зомби{zombies}; проём {Gap(h.Door, into, side)}");
                if (floor == h.Id || floor == "all") Floor(h, into, side);
            }
            bad += Siege();
            bad += Own();
            Program.Say(bad == 0 ? "Во все дома можно войти и выйти" : $"Не прошло: {bad}");
            return bad == 0;
        }

        /// <summary>Первая ночь без сердца, герой заперся в доме: мертвец обязан дойти, выбить дверь, войти и ударить.</summary>
        static int Siege()
        {
            var h = Program.Game.World.Map.Village.Find(v => v.Id == "VH-B-003");
            S.Opened.Remove(h.Id);
            Put(h.Position);
            S.Cycle.SkipTo(1f);
            float start = Engine.Scaled, seen = 0f, broken = 0f, entered = 0f, hurt = 0f;
            float Since() => Engine.Scaled - start;
            for (int i = 0; i < 7000 && hurt == 0f; i++)
            {
                Program.Frame();
                S.Hero.Stamina = 0f;
                if (S.Enemies.Count == 0) continue;
                var e = S.Enemies[0];
                if (seen == 0f) seen = Since();
                if (broken == 0f && S.Opened.Contains(h.Id)) broken = Since();
                if (entered == 0f && h.Footprint.Contains(e.Position)) { entered = Since(); if (broken == 0f) { Program.Say($"мертвец в доме при закрытой двери: {e.Position}"); return 1; } }
                if (S.Hero.Health < HeroState.MaxHealth) hurt = Since();
            }
            var z = S.Enemies.Count > 0 ? S.Enemies[0] : null;
            Program.Say($"Осада дома: вышел на {seen:0} с, выбил дверь на {broken:0} с, вошёл на {entered:0} с, ударил на {hurt:0} с" + (hurt == 0f ? $"; стоит в {Vec2.Distance(z?.Position ?? default, h.Door):0.0} м от двери, цель {z?.Brain.Target}, состояние {z?.Brain.State}" : ""));
            foreach (var e in S.Enemies.ToArray()) S.StrikeEnemy(e, 1e6f, S.Hero.Position);
            S.Hero.Heal(100f);
            for (int i = 0; i < 1200 && S.Cycle.Phase != DayPhase.Day; i++) Program.Frame();
            Program.Say($"Рассвет: день {S.Cycle.Day}, {S.Cycle.Phase}");
            return hurt > 0f && broken > 0f && S.Cycle.Phase == DayPhase.Day ? 0 : 1;
        }

        /// <summary>То же для построек игрока: хижина на самых неудобных склонах, ворота в стене открытыми и закрытыми, фундамент.</summary>
        static int Own()
        {
            var map = Program.Game.World.Map;
            var camp = map.Camps[0].Position;
            int bad = 0;
            foreach (var item in new[] { ItemId.Wood, ItemId.Stone, ItemId.Iron, ItemId.Cloth }) S.Bag.Add(item, 200);
            Put(camp + new Vec2(4f, 0f));
            if (S.Build(BuildingDef.Get(BuildingType.Heart), camp, 0f, map, out _) == null) { Program.Say("Сердце не встало"); return 1; }

            var hut = BuildingDef.Get(BuildingType.Hut);
            var spots = new List<(float Rise, Vec2 At, float Yaw)>();
            map.HasGround = false; // перебор мест — по сетке высот, он в сотни раз быстрее лучей
            for (int i = 0; i < 3000; i++)
            {
                var p = camp + Vec2.FromYaw(i * 137.5f) * (8f + i % 50); float yaw = i * 41f % 360f;
                var result = PlacementRules.Check(hut, p, yaw, map, S.Buildings, new List<Obstacle>());
                if (result.Ok) spots.Add((result.Elevation + 0.15f - map.Elevation(p + Vec2.FromYaw(yaw) * (hut.DoorOffset + 1f)), p, yaw));
            }
            map.HasGround = true;
            spots.Sort((a, b) => a.Rise.CompareTo(b.Rise));
            Program.Say($"Мест для хижины нашлось {spots.Count}, порог над землёй от {spots[0].Rise:0.00} до {spots[^1].Rise:0.00} м");
            foreach (int k in new[] { 0, spots.Count / 2, spots.Count - 1 })
            {
                var (rise, at, yaw) = spots[k];
                S.Bag.Add(ItemId.Wood, 60); S.Bag.Add(ItemId.Stone, 60); S.Bag.Add(ItemId.Cloth, 20);
                var b = S.Build(hut, at, yaw, map, out var result);
                if (b == null) { Program.Say($"хижина {k}: {result.Message}"); continue; }
                S.ToggleDoor(b);
                var into = Vec2.FromYaw(yaw) * -1f; var side = new Vec2(into.Z, -into.X);
                Vec2 outside = b.Door - into * 2.6f, inside = b.Door + into * 1.3f;
                Put(outside);
                for (int i = 0; i < 40; i++) Program.Frame();
                Put(outside);
                bool came = Walk(inside), left = came && Walk(outside);
                Program.Say($"хижина на склоне, порог {rise:0.00} м: {(came ? left ? "вошёл, вышел" : "НЕ ВЫШЕЛ" : "НЕ ВОШЁЛ")}{(left ? "" : $" ({Last})")}; проём {Gap(b.Door, into, side)}");
                if (!left) bad++;
                S.DamageBuilding(b, 1e6f);
                for (int i = 0; i < 70; i++) Program.Frame();
            }

            // Пять секций в ряд с воротами посередине: закрытые не пропускают, открытые пропускают и обычных, и крупных.
            Building gate = null;
            var line = Flat(camp);
            for (int i = -2; i <= 2; i++)
            {
                S.Bag.Add(ItemId.Wood, 30); S.Bag.Add(ItemId.Iron, 4);
                var built = S.Build(BuildingDef.Get(i == 0 ? BuildingType.Gate : BuildingType.Palisade), line + new Vec2(i * 3f, 0f), 0f, map, out var result);
                if (built == null) { Program.Say($"стена {i}: {result.Message}"); bad++; }
                if (i == 0) gate = built;
            }
            if (gate == null) return bad + 1;
            foreach (bool open in new[] { false, true })
            {
                if (gate.DoorOpen != open) S.ToggleDoor(gate);
                Put(line + new Vec2(0f, 3f));
                for (int i = 0; i < 40; i++) Program.Frame();
                bool hero = Walk(line + new Vec2(0f, -3f));
                string text = $"герой {(hero ? "прошёл" : "не прошёл")}";
                if (hero != open) bad++;
                foreach (var (name, settings) in Layers(Program.Game.Play.Nav))
                {
                    var middle = line.ToWorld(gate.Elevation);
                    bool pass = new Recast(settings, Sources(line), middle, 4f).Connected((line + new Vec2(0f, 2.4f)).ToWorld(gate.Elevation), (line + new Vec2(0f, -2.4f)).ToWorld(gate.Elevation), out string map1);
                    text += $", {name} {(pass ? "проходят" : "не проходят")}";
                    if (pass != open) { bad++; Console.WriteLine(map1); }
                }
                Program.Say($"ворота {(open ? "открыты" : "закрыты")}: {text}");
            }

            var ground = camp + new Vec2(0f, -9f);
            S.Bag.Add(ItemId.Wood, 30); S.Bag.Add(ItemId.Stone, 30);
            var pad = S.Build(BuildingDef.Get(BuildingType.Foundation), ground, 0f, map, out var how);
            if (pad == null) { Program.Say("фундамент: " + how.Message); return bad + 1; }
            {
                string text = "";
                foreach (var (name, settings) in Layers(Program.Game.Play.Nav))
                {
                    float top = pad.Elevation + pad.Def.Height;
                    bool pass = new Recast(settings, Sources(ground), ground.ToWorld(pad.Elevation), 6f).Connected((ground + new Vec2(0f, 5f)).ToWorld(map.Elevation(ground + new Vec2(0f, 5f))), ground.ToWorld(top), out string map1);
                    text += $", {name} {(pass ? "всходят" : "НЕ ВСХОДЯТ")}";
                    if (!pass) { bad++; Console.WriteLine(map1); }
                }
                Program.Say("фундамент" + text);
            }
            return bad;
        }

        /// <summary>Ровное место для стены из пяти секций рядом с лагерем.</summary>
        static Vec2 Flat(Vec2 camp)
        {
            for (int i = 0; i < 400; i++)
            {
                var p = camp + Vec2.FromYaw(i * 137.5f) * (9f + i % 40);
                bool ok = true;
                for (int k = -2; k <= 2 && ok; k++) ok = PlacementRules.Check(BuildingDef.Get(k == 0 ? BuildingType.Gate : BuildingType.Palisade), p + new Vec2(k * 3f, 0f), 0f, Program.Game.World.Map, S.Buildings, new List<Obstacle>()).Ok;
                if (ok) return p;
            }
            return camp + new Vec2(0f, 10f);
        }

        /// <summary>Источники сетки собирает сама игра: рельеф, дома, стволы, камни, предметы, постройки.</summary>
        static List<NavMeshBuildSource> Sources(Vec2 center)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic;
            var nav = Program.Game.Play.Nav;
            var middle = typeof(NavWorld).GetField("_center", all);
            object before = middle.GetValue(nav);
            middle.SetValue(nav, center);
            typeof(NavWorld).GetMethod("Collect", all).Invoke(nav, null);
            middle.SetValue(nav, before);
            return new List<NavMeshBuildSource>((List<NavMeshBuildSource>)typeof(NavWorld).GetField("_sources", all).GetValue(nav));
        }

        /// <summary>Настройки сеток берутся у самой игры, а не переписываются сюда.</summary>
        static IEnumerable<(string, NavMeshBuildSettings)> Layers(NavWorld nav)
        {
            foreach (var (field, name) in new[] { ("_small", "обычные"), ("_large", "крупные") })
            {
                var layer = typeof(NavWorld).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(nav);
                yield return (name, (NavMeshBuildSettings)layer.GetType().GetField("Settings").GetValue(layer));
            }
        }

        static string Last = "";

        static void Put(Vec2 p) { S.Hero.Position = p; S.Hero.Elevation = Program.Game.World.Map.Elevation(p); Program.Game.Play.Hero.Place(); for (int i = 0; i < 6; i++) Program.Frame(); }

        static bool Walk(Vec2 to)
        {
            var c = Program.Game.Controls;
            for (int i = 0; i < 150; i++)
            {
                var d = to - S.Hero.Position;
                if (d.Length < 0.25f) { c.Move = Vector2.zero; Program.Frame(); return true; }
                float a = (d.Yaw - Program.Game.World.Camera.Yaw) * Mathf.Deg2Rad;
                c.Move = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 0.6f;
                Program.Frame();
            }
            c.Move = Vector2.zero;
            Last = $"{(to - S.Hero.Position).Length:0.0} м до цели, высота {S.Hero.Elevation:0.00}, мешает{Program.Game.Play.Hero.Transform.GetComponent<CharacterController>().Blocker}";
            return false;
        }

        /// <summary>Самое узкое место проёма: просвет по высоте и по ширине в свету.</summary>
        static string Gap(Vec2 door, Vec2 into, Vec2 side)
        {
            float level = Program.Game.World.Map.Elevation(door) + 1.4f, high = 9f, wide = 9f;
            for (int k = -4; k <= 4; k++)
            {
                var p = door + into * (k * 0.05f);
                if (!Physics.Raycast(p.ToWorld(level), Vector3.down, out var floor, 3f, Kotd.Game.Layers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                for (int s = -4; s <= 4; s++)
                    if (Physics.Raycast((p + side * (s * 0.1f)).ToWorld(floor.point.y + 0.3f), Vector3.up, out var top, 6f, Kotd.Game.Layers.SolidMask, QueryTriggerInteraction.Ignore)) high = Mathf.Min(high, top.point.y - floor.point.y);
                foreach (float y in new[] { 0.2f, 0.9f, 1.6f })
                {
                    float w = 0f;
                    foreach (float d in new[] { 1f, -1f }) w += Physics.Raycast(p.ToWorld(floor.point.y + y), (side * d).ToWorld(0f), out var wall, 3f, Kotd.Game.Layers.SolidMask, QueryTriggerInteraction.Ignore) ? wall.distance : 3f;
                    wide = Mathf.Min(wide, w);
                }
            }
            return $"{wide:0.00} × {high:0.00} м";
        }

        /// <summary>Высоты пола вдоль прохода относительно двери: строки — поперёк проёма, столбцы — снаружи внутрь.</summary>
        static void Floor(SettlementBuilding h, Vec2 into, Vec2 side)
        {
            float level = Program.Game.World.Map.Elevation(h.Door) + 1.4f;
            Console.WriteLine("        " + string.Join(" ", Enumerable.Range(-8, 21).Select(k => $"{k * 0.1f,5:0.0}")));
            for (int s = -8; s <= 8; s++)
            {
                string row = $"  {s * 0.1f,5:0.0} ";
                for (int k = -8; k <= 12; k++)
                {
                    var p = h.Door + into * (k * 0.1f) + side * (s * 0.1f);
                    row += Physics.Raycast(p.ToWorld(level), Vector3.down, out var hit, 4f, Kotd.Game.Layers.SolidMask, QueryTriggerInteraction.Ignore) ? $"{hit.point.y - level + 1.4f,5:0.00} " : "   —  ";
                }
                Console.WriteLine(row);
            }
        }
    }
}
