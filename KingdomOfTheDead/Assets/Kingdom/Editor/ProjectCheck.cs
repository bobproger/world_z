using System;
using System.Collections.Generic;
using Kotd.Core;
using Kotd.Game;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Сверяет собранный проект с картой и правилами: оси, высоты, двери, клипы, рост, шейдеры.
    /// Именно здесь видно, если новая версия Unity импортировала файлы иначе, чем ожидает игра.
    /// </summary>
    static class ProjectCheck
    {
        public static void Run(GameContent content, Report report)
        {
            if (content == null) { report.Fail("Проект ещё не собран: выполни Kingdom → 1. Собрать проект"); return; }
            References(content, report);
            if (report.Failures.Count > 0) return;
            MapData map;
            try { map = new MapData(new ContentMapFiles(content)); }
            catch (Exception e) { report.Fail("Карта не читается: " + e.Message); return; }
            Placements(content, map, report);
            Terrain(content, map, report);
            Doors(content, map, report);
            Character(content.Hero, CharacterBuilder.HeroHeight, report);
            foreach (var a in HeroAttack.All) Clip(content.Hero, a.Clip, a.Duration, report);
            foreach (string clip in new[] { "Idle_relaxed", "Walk", "Jog", "Sprint", "Action_interact", "Action_pick_up_from_a_table", "Shield_Hit_Front", "Shield_Hit_Left", "Shield_Hit_Right", "Shield_Hit_Back" }) Clip(content.Hero, clip, 0f, report);
            Clip(content.Hero, "Jump_Up", HeroMotion.Hop.Length, report);
            foreach (string clip in new[] { "Leap_Left", "Leap_Right" }) Clip(content.Hero, clip, HeroMotion.Leap.Length, report);
            foreach (var w in WorkStroke.All) Clip(content.Hero, w.Clip, WorkStroke.Length, report);
            foreach (var def in ZombieDef.All)
            {
                var entry = content.Zombie(def.Type);
                Character(entry, def.Height, report);
                foreach (var a in def.Attacks) Clip(entry, a.Clip, a.Length, report);
                Clip(entry, "Hit_01", def.HitLength, report);
                Clip(entry, "Death", def.DeathLength, report);
                foreach (string clip in new[] { "Idle", "Walk", "Run" }) Clip(entry, clip, 0f, report);
            }
            Villagers(content.Villager, report);
            Glows(report);
            foreach (var royal in content.Royals ?? new CharacterEntry[0]) if (royal?.ApprovedArt != null) ApprovedActor(royal, report);
            Steed(content, report);
            Beasts(content, report);
            Wyrm(content, report);
            Shaders(content, report);
        }

        /// <summary>У каждого жителя из правил есть своё тело, а рабочие клипы есть все и длятся столько, сколько при них нарисовано.</summary>
        static void Villagers(CharacterEntry entry, Report report)
        {
            foreach (var def in VillagerDef.All) if (Array.IndexOf(entry.MeshNames, VillagerActor.BodyName(def)) < 0) report.Fail("Нет модели жителя " + def.Name);
            foreach (string mesh in VillagerActor.Uniforms) if (Array.IndexOf(entry.MeshNames, mesh) < 0) report.Fail("Нет формы бойца " + mesh);
            foreach (string mesh in entry.MeshNames) if ((mesh.StartsWith("Villager_") || mesh.StartsWith("Soldier_")) && !mesh.EndsWith(VillagerActor.Far) && Array.IndexOf(entry.MeshNames, mesh + VillagerActor.Far) < 0) report.Fail("Нет дальнего тела " + mesh);
            foreach (string mesh in VillagerActor.Gear) if (Array.IndexOf(entry.MeshNames, mesh) < 0) report.Fail("Нет предмета жителей " + mesh);
            foreach (var (clip, length) in new[] { ("Chop", 2f), ("Hammer", 1.2f), ("Dig", 2.25f), ("Draw", 2f), ("Take", 1.4f), ("Put", 1.4f), ("Carry", 2f), ("Fall", 1.2f), ("Sit", 3f), ("Climb", Kotd.Core.Climb.WallTime), ("Vault", Kotd.Core.Climb.FenceTime), ("Warm", 3f), ("Talk", 3.2f) }) Clip(entry, clip, length, report);
            foreach (string clip in new[] { "Idle_relaxed", "Walk", "Jog", "Sprint", "Attack_01", "Attack_02", "Shield_Hit_Front", "Bow_Charge", "Bow_Release", "Tower_Climb", "Tower_Descend" }) Clip(entry, clip, 0f, report);
            Character(entry, 0f, report);
        }

        /// <summary>
        /// Конь, его сбруя и клипы всадника сделаны друг под друга: гнездо обязано быть на той высоте, от которой нарисованы посадка и езда,
        /// а у каждой детали сбруи — своя кость.
        /// </summary>
        /// <summary>У каждого зверя все движения и ходы той длины, под которую ядро считает время.</summary>
        static void Beasts(GameContent c, Report report)
        {
            if (c.Beasts == null || c.Beasts.Length != BeastDef.All.Length) { report.Fail("Не все звери собраны"); return; }
            foreach (var d in BeastDef.All)
            {
                var e = c.Beasts[(int)d.Kind - 1];
                if (e?.Model == null) { report.Fail("Нет модели: " + d.Name); continue; }
                foreach (string clip in new[] { "Idle", "Walk", "Run", "Death" }) if (System.Array.Find(e.Clips, x => x != null && x.name == clip) == null) report.Fail($"{d.Name}: нет клипа {clip}");
                Clip(e, "Graze", Wildlife.GrazeTime(d.Kind), report);
                if (d.Fights) Clip(e, "Attack", d.AttackTime, report);
            }
        }

        /// <summary>У дракона огонь идёт по времени правил, поэтому клип обязан быть той же длины, а пасть — на месте.</summary>
        static void Wyrm(GameContent c, Report report)
        {
            if (c.Dragon?.Model == null) { report.Fail("Нет дракона"); return; }
            foreach (string clip in new[] { "Fly", "Glide", "Roar", "Hurt", "Fall" }) if (System.Array.Find(c.Dragon.Clips, x => x != null && x.name == clip) == null) report.Fail("У дракона нет клипа " + clip);
            Clip(c.Dragon, "Breath", Dragon.BreathLength, report);
            bool jaw = false;
            foreach (var t in c.Dragon.Model.GetComponentsInChildren<Transform>(true)) jaw |= t.name == "Jaw";
            if (!jaw) report.Fail("У дракона нет кости Jaw");
        }

        static void Steed(GameContent c, Report report)
        {
            Character(c.Horse, SteedActor.Height, report);
            for (int i = 0; i < c.HorseCoats.Length; i++) if (c.HorseCoats[i] == null || c.HorseManes[i] == null) report.Fail("Нет масти коня " + (i + 1));
            if (c.Horse.ApprovedArt != null)
                for (int coat = 1; coat <= 5; coat++) ApprovedActor(SteedActor.Coat(c, coat), report);
            foreach (var (clip, length) in new[] { ("Idle", 3.333f), ("Idle_2", 3.333f), ("Idle_Headlow", 3.333f), ("Eating", 6f), ("Walk", 2f), ("Trot", 2f), ("Canter", 2f), ("Gallop", 2f), ("Gallop_Jump", SteedMotion.JumpLength) }) Clip(c.Horse, clip, length, report);
            foreach (var (clip, length) in new[] { ("Ride", 3.3f), ("Ride_Walk", 1.167f), ("Ride_Gallop", 0.6f), ("Ride_Slash_Left", SaddleStrike.Length), ("Ride_Slash_Right", SaddleStrike.Length), ("Mount_Left", HeroActor.MountLength), ("Mount_Right", HeroActor.MountLength) }) Clip(c.Hero, clip, length, report);
            var bones = new Dictionary<string, Transform>();
            foreach (var t in c.Horse.Model.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
            var pieces = new HashSet<string>();
            foreach (var t in c.Tack.Model.GetComponentsInChildren<Transform>(true)) pieces.Add(t.name);
            foreach (var (piece, bone) in SteedActor.Straps)
            {
                if (!pieces.Contains(piece)) report.Fail("Нет детали сбруи " + piece);
                if (!bones.ContainsKey(bone)) report.Fail("У коня нет кости " + bone);
            }
            if (!bones.TryGetValue("RiderSocket", out var socket)) { report.Fail("У коня нет гнезда всадника RiderSocket"); return; }
            var at = Quaternion.Euler(0f, c.Horse.Yaw, 0f) * socket.position;
            report.Check(Mathf.Abs(at.y - HeroActor.MountDrop) < 0.02f && Mathf.Abs(at.x) < 0.01f && Mathf.Abs(at.z) < 0.12f, $"гнездо всадника на высоте {at.y:0.000} м, вбок {at.x:0.000}, вперёд {at.z:0.000}");
        }

        // ---------------------------------------------------------------- ссылки

        static void References(GameContent c, Report report)
        {
            int before = report.Failures.Count;
            void Need(Object o, string what) { if (o == null) report.Fail("Пустая ссылка: " + what); }
            void Entries(ModelEntry[] list, string what)
            {
                if (list == null || list.Length == 0) { report.Fail("Нет моделей: " + what); return; }
                foreach (var e in list)
                    foreach (var p in e.Parts)
                    {
                        Need(p.Material, $"материал {e.Name}/{p.Role}");
                        foreach (var m in p.Lods) { Need(m, $"сетка {e.Name}/{p.Role}"); if (m != null && !m.isReadable) report.Fail($"Сетка {m.name} недоступна для чтения: не будет коллайдеров и NavMesh"); }
                    }
            }
            Entries(c.Models, "природа и предметы");
            Entries(c.Houses, "дома");
            Entries(c.Buildings, "постройки");
            if (c.Ground == null || c.Ground.Length == 0) report.Fail("Нет рельефа");
            else foreach (var g in c.Ground) { Need(g.Mesh, g.Name); Need(g.Material, "материал " + g.Name); }
            // Лук, арбалет и стрелы смотрят в +Z: иначе их держат задом наперёд, а стрела летит перьями вперёд.
            foreach (var (model, back, front) in new[] { (c.WarArrow, 0f, 0.78f), (c.WarBolt, 0f, 0.34f), (c.WarCrossbow, -0.418f, 0.422f) })
            {
                if (model?.Part("Body") == null) { report.Fail("Нет модели лука, арбалета или стрелы"); continue; }
                var b = model.Part("Body").Lod(0).bounds;
                if (Mathf.Abs(b.min.z - back) > 0.02f || Mathf.Abs(b.max.z - front) > 0.02f) report.Fail($"{model.Name}: смотрит не вперёд, от {b.min.z:0.00} до {b.max.z:0.00} м");
            }
            // Дуги арбалета впереди, у стремени.
            if (c.WarCrossbow?.Part("Body") != null)
            {
                float reach = 0f, at = 0f;
                foreach (var v in c.WarCrossbow.Part("Body").Lod(0).vertices) if (Mathf.Abs(v.x) > reach) { reach = Mathf.Abs(v.x); at = v.z; }
                if (at < 0.1f) report.Fail($"Арбалет задом наперёд: дуги на {at:0.00} м");
            }
            foreach (var m in new[] { c.GhostGood, c.GhostBad, c.GhostPlan, c.Sky, c.Particle, c.Chip, c.Line, c.Glow, c.Mist, c.FreshWood, c.FreshRock }) Need(m, "общий материал");
            Need(c.UiAtlas, "атлас интерфейса");
            Need(c.UiSprites, "таблица атласа");
            Need(c.Font, "шрифт");
            Need(c.FontBold, "жирный шрифт");
            Need(c.FontLicense, "лицензия шрифта");
            Need(c.Hero?.Model, "герой");
            Need(c.Villager?.Model, "жители");
            Need(c.Horse?.Model, "конь");
            Need(c.Tack?.Model, "сбруя");
            foreach (var b in c.Beasts) Need(b.Model, b.Name);
            Need(c.Dragon?.Model, "дракон");
            if (c.MeatModel?.Parts == null || c.MeatModel.Parts.Length == 0) report.Fail("Нет модели мяса"); else Need(c.MeatModel.Parts[0].Lods[0], "мясо");
            foreach (var z in c.Zombies) Need(z.Model, z.Name);
            if (c.Pipelines == null || c.Pipelines.Length != LodProfile.All.Length) report.Fail("Нет четырёх ассетов URP");
            else foreach (var p in c.Pipelines) Need(p, "ассет URP");
            if (report.Failures.Count == before) report.Line("верно: пустых ссылок нет");
        }

        static void Placements(GameContent c, MapData map, Report report)
        {
            // В каталоге карты дома стоят в одном списке с деревьями и камнями.
            var known = new HashSet<string>();
            foreach (var list in new[] { c.Models, c.Houses }) foreach (var m in list) known.Add(m.Name);
            var missing = new SortedSet<string>();
            void Take(string name) { if (!known.Contains(name)) missing.Add(name); }
            foreach (string n in map.AssetNames) Take(n);
            foreach (var list in new[] { map.Props, map.Furniture, map.Stains }) foreach (var p in list) Take(p.Model);
            int trees = 0, nature = 0, shrubs = 0, fresh = 0;
            for (int n = 0; n < MapData.ChunksNorth; n++)
                for (int e = 0; e < MapData.ChunksEast; e++)
                {
                    var chunk = map.Chunk(e, n);
                    if (chunk == null) continue;
                    // Старый остров считается отдельно: в нём не должно пропасть ничего.
                    foreach (var r in chunk.Trees) if (r.Id.Number <= 20000) trees++; else fresh++;
                    foreach (var r in chunk.Rocks) if (r.Id.Number <= 2000) nature++; else fresh++;
                    foreach (var r in chunk.Plants) if (r.Id.Number <= 500000) nature++; else fresh++;
                    shrubs += chunk.Shrubs.Count;
                    foreach (var s in chunk.Shrubs) Take(s.Model);
                }
            foreach (var h in map.Village) if (!Array.Exists(c.Houses, m => m.Name == h.Model)) missing.Add(h.Model);
            report.Check(missing.Count == 0, "у всех размещений есть модели" + (missing.Count > 0 ? "; нет: " + string.Join(", ", missing) : ""));
            report.Check(trees == 18270 && nature == 125605 && shrubs > 3250 && fresh > 60000, $"деревьев {trees}, природы {nature}, кустов {shrubs} (в комплекте 18270, 125605, 3250), на новых землях {fresh}");
        }

        // ---------------------------------------------------------------- карта

        /// <summary>Импортированный рельеф обязан совпасть с планировочной сеткой: зеркало или поворот сдвинули бы его на метры.</summary>
        static void Terrain(GameContent c, MapData map, Report report)
        {
            double sum = 0;
            float worst = 0f;
            int count = 0;
            foreach (var g in c.Ground)
            {
                if (g.Kind != GroundKind.Land) continue;
                var v = g.Mesh.vertices;
                for (int i = 0; i < v.Length; i += 23)
                {
                    var p = new Vec2(v[i].x, v[i].z);
                    // Берега и море сетка не описывает так точно, как сушу.
                    if (v[i].y < 1f || !PlanningGrid.InBounds(p)) continue;
                    float d = Mathf.Abs(v[i].y - map.Grid.Elevation(p));
                    sum += d;
                    worst = Mathf.Max(worst, d);
                    count++;
                }
            }
            report.Check(count > 500 && sum / Math.Max(1, count) < 0.35, $"рельеф совпал с картой высот: точек {count}, в среднем {sum / Math.Max(1, count) * 100:0} см, худшая {worst:0.0} м");
        }

        /// <summary>Закрытая створка каждого дома должна стоять в проёме у точки входа, а распахнутая — внутри дома.</summary>
        static void Doors(GameContent c, MapData map, Report report)
        {
            int doors = 0;
            string wrong = "";
            foreach (var h in map.Village)
            {
                var entry = Array.Find(c.Houses, m => m.Name == h.Model);
                var door = entry?.Part("Door");
                if (door == null) continue;
                doors++;
                var house = Matrix4x4.TRS(h.Position.ToWorld(h.Elevation), Space3.FromMap(h.YawDeg), Vector3.one * h.Scale);
                var leaf = door.Lods[0].bounds.center;
                Vec2 At(float angle) => house.MultiplyPoint3x4(door.Pivot + Quaternion.Euler(0f, angle, 0f) * leaf).ToMap();
                float shut = Vec2.Distance(At(door.Shut), h.Door), open = Vec2.Distance(At(door.Open), h.Position), closed = Vec2.Distance(At(door.Shut), h.Position);
                if (shut > 0.6f || open > closed) wrong += $" {h.Id} ({shut:0.0} м)";
            }
            report.Check(doors > 0 && wrong.Length == 0, $"двери стоят в проёмах: {doors}{(wrong.Length > 0 ? "; мимо:" + wrong : "")}");
        }

        // ---------------------------------------------------------------- персонажи

        /// <summary>
        /// Рост и направление взгляда так, как их увидит игра. Рост меряется по исходной сетке, а не по костям:
        /// в файлах зомби скелет сохранён уже ссутуленным.
        /// </summary>
        static void Character(CharacterEntry entry, float height, Report report)
        {
            var root = new GameObject("Замер") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var body = new CharacterBody(entry, root.transform);
                bool faced = CharacterBuilder.TryFacing(body.Model, out float yaw) && yaw == 0f;
                float low = float.MaxValue, high = float.MinValue;
                foreach (var skin in body.Model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var b = skin.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                        float y = skin.transform.TransformPoint(corner).y;
                        low = Mathf.Min(low, y);
                        high = Mathf.Max(high, y);
                    }
                }
                report.Check(faced, $"{entry.Name}: лицом вперёд (доворот {entry.Yaw:0}°)");
                if (height <= 0f) { report.Check(high > 1.55f && high < 2.05f && low > -0.25f, $"{entry.Name}: рост самого высокого {high:0.00} м"); return; }
                report.Check(Mathf.Abs(high - low - height) < 0.12f && Mathf.Abs(low) < 0.08f, $"{entry.Name}: рост {high - low:0.00} м при ожидаемых {height:0.00}, подошвы на {low:0.00} м");
            }
            finally { Object.DestroyImmediate(root); }
        }

        /// <summary>Клип есть, длится столько, сколько считают правила, и каждая его дорожка находит свою кость.</summary>
        static void Clip(CharacterEntry entry, string name, float expected, Report report)
        {
            var clip = Array.Find(entry.Clips, c => c.name == name);
            if (clip == null) { report.Fail($"{entry.Name}: нет клипа {name}"); return; }
            if (expected > 0f && Mathf.Abs(clip.length - expected) > 0.06f) report.Fail($"{entry.Name}/{name}: длина {clip.length:0.000} с, правила ждут {expected:0.000}");
            var bones = new HashSet<string>();
            foreach (var t in entry.Model.GetComponentsInChildren<Transform>(true)) bones.Add(ClipPlayer.PathOf(entry.Model.transform, t));
            int lost = 0;
            string example = "";
            var bindings = AnimationUtility.GetCurveBindings(clip);
            foreach (var b in bindings) if (!bones.Contains(b.path)) { lost++; example = b.path; }
            if (bindings.Length == 0) report.Fail($"{entry.Name}/{name}: клип пустой");
            else if (lost > 0) report.Fail($"{entry.Name}/{name}: {lost} из {bindings.Length} дорожек не нашли кость, например {example}");
        }

        /// <summary>Светится всё, что должно: ключ свечения теряется молча.</summary>
        static void Glows(Report report)
        {
            foreach (string name in new[] { "HeartGlow", "FireGlow", "HeartFire", "Dragon", "GhostGood", "FreshWood" })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(Paths.Materials + name + ".mat");
                report.Check(m != null && (m.IsKeywordEnabled("_EMISSION") || m.shader.name == "Kingdom/Crystal" && m.shader.isSupported) && m.GetColor("_EmissionColor").maxColorComponent > 0.01f, "светится материал " + name);
            }
        }

        // Opt-in V4: проверка реального импортированного mesh/slots, не картинки или офлайн расчёта.
        static void ApprovedActor(CharacterEntry entry, Report report)
        {
            var root = new GameObject("V4 QA") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var body = new CharacterBody(entry, root.transform);
                var skin = body.Model.GetComponentInChildren<SkinnedMeshRenderer>(true);
                var animator = body.Animator;
                int count = 0;
                foreach (var (distance, index) in new[] { (0f, 0), (11f, 1), (50f, 2), (0f, 0) })
                {
                    body.ArtLod(true, distance, LodProfile.Low);
                    var lod = entry.ApprovedArt.Lods[index];
                    var src = lod.Source.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    var expected = lod.Looks[entry.ArtLook].Shared;
                    var actual = skin.sharedMaterials;
                    bool ok = skin.sharedMesh == src.sharedMesh && skin.enabled && body.Animator == animator
                        && body.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length == 1 && actual.Length == expected.Length;
                    for (int i = 0; i < actual.Length && i < expected.Length; i++) ok &= actual[i] == expected[i];
                    report.Check(ok, entry.Name + ": V4 LOD" + index + " и точные material slots");
                    count++;
                }
                report.Line(entry.Name + ": V4 проверено переходов " + count);
            }
            catch (Exception e) { report.Fail(entry.Name + ": V4 " + e.Message); }
            finally { Object.DestroyImmediate(root); }
        }

        // ---------------------------------------------------------------- шейдеры

        static void Shaders(GameContent c, Report report)
        {
            var shaders = new Dictionary<Shader, string>();
            void Take(Material m) { if (m != null && m.shader != null) shaders[m.shader] = m.name; }
            foreach (var g in c.Ground) Take(g.Material);
            foreach (var list in new[] { c.Models, c.Houses, c.Buildings }) foreach (var e in list) foreach (var p in e.Parts) Take(p.Material);
            foreach (var list in new[] { c.Hero, c.Villager, c.Horse, c.Tack, c.Dragon }) foreach (var m in list.MeshMaterials) Take(m);
            foreach (var royal in (c.Royals ?? new CharacterEntry[0]))
                if (royal?.ApprovedArt != null)
                    foreach (var lod in royal.ApprovedArt.Lods)
                        foreach (var look in lod.Looks) foreach (var material in look.Shared) Take(material);
            if (c.Horse?.ApprovedArt != null)
                foreach (var lod in c.Horse.ApprovedArt.Lods)
                    foreach (var look in lod.Looks) foreach (var material in look.Shared) Take(material);
            foreach (var z in c.Zombies) foreach (var m in z.MeshMaterials) Take(m);
            foreach (var b in c.Beasts) foreach (var m in b.MeshMaterials) Take(m);
            foreach (var m in new[] { c.GhostGood, c.GhostBad, c.GhostPlan, c.Sky, c.Particle, c.Chip, c.Line, c.Glow, c.Mist, c.FreshWood, c.FreshRock }) Take(m);
            int bad = 0;
            foreach (var s in shaders)
            {
                if (!ShaderUtil.ShaderHasError(s.Key) && s.Key.name != "Hidden/InternalErrorShader") continue;
                bad++;
                string text = "";
                foreach (var m in ShaderUtil.GetShaderMessages(s.Key)) text += $"\n      {m.file}:{m.line} {m.message}";
                report.Fail($"Шейдер {s.Key.name} (материал {s.Value}) не собрался{text}");
            }
            if (bad == 0) report.Line($"верно: шейдеры без ошибок, {shaders.Count}");
        }
    }
}
