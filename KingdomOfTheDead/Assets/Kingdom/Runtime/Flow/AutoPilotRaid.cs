using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Ночной набег на настоящей сборке, ключ -kotdHome -kotdRaid: с каких сторон идут мертвецы, мстят ли стрелку и башне,
    /// ломают ли стену вместо длинного обхода, загораются ли от костра, что делают стражники и мирные.
    /// Материалы выданы, сердце и герой не гибнут: проверяется поведение, а не сложность.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator RaidStory(Vec2 camp)
        {
            Clear(camp, 11f);
            foreach (var (type, at, yaw) in Fortress())
            {
                // Башня одна, а вместо ворот — открытый проход с востока.
                if (type == BuildingType.Gate || type == BuildingType.Tower && S.Buildings.Exists(b => b.Def.Type == BuildingType.Tower)) continue;
                Raise(type, camp + at, yaw);
            }
            var tower = S.Buildings.Find(b => b.Def.Type == BuildingType.Tower);
            var hut = Put(BuildingType.Hut, camp, 5.5f, 230f);
            Stand(camp + new Vec2(2.8f, 0f));
            Supply();
            // Костёр стоит у самого прохода: мимо него не пройти.
            Building fire = null;
            for (int i = 0; i < 12 && fire == null; i++) fire = Raise(BuildingType.Campfire, camp + new Vec2(9f + i % 4 * 0.5f, -1.5f + (i / 4 - 1) * 1.2f), 0f);
            Check("Кольцо стен с проходом, башня и костёр стоят", tower != null && fire != null && S.Buildings.FindAll(b => b.Def.IsWall).Count >= 20, $"стен {S.Buildings.FindAll(b => b.Def.IsWall).Count}, хижина {hut != null}");
            if (tower == null || fire == null) yield break;
            for (int i = 0; i < 6 && !Hearth.Lit(fire); i++) { Stand(fire.Position + new Vec2(-1.6f, 0f)); S.Tend(fire, out _); yield return Wait(0.2f); }
            Hire(1, Job.Guard, camp + new Vec2(-3f, 2f));
            Hire(2, Job.Guard, camp + new Vec2(3f, 3f));
            var calm = Hire(3, Job.Woodcutter, camp + new Vec2(-3f, -3f));

            _always = () => { H.Health = 100f; H.Stamina = 100f; if (S.Heart != null) S.Heart.Health = S.Heart.MaxHealth; foreach (var v in S.Folk.People) if (v.Settled) v.Health = v.MaxHealth; if (Hearth.Is(fire) && fire.IsAlive && S.Cycle.IsNight) fire.Burn = Mathf.Max(fire.Burn, 30f); };
            int flared = 0;
            S.Ignited += e => flared++;
            yield return FirstNight(camp, tower, calm);

            // Вторая ночь только пропускается.
            yield return Until(() => S.Cycle.Phase == DayPhase.Day, 60f);
            S.Cycle.SkipTo(1f);
            yield return Until(() => S.Cycle.Phase == DayPhase.Night, 10f);
            for (float t = 0f; t < 240f && S.Cycle.Phase == DayPhase.Night; t += Frame) { foreach (var e in S.Enemies.ToArray()) if (e.Alive) S.StrikeEnemy(e, 99999f, e.Position); yield return null; }
            yield return Until(() => S.Cycle.Phase == DayPhase.Day, 60f);
            yield return ThirdNight(camp);
            Check("Костёр у прохода поджигает мертвецов", flared > 0, $"вспыхнуло {flared}");
            _always = null;
        }

        static int Sides(List<float> yaws)
        {
            var far = new List<float>();
            foreach (float y in yaws) if (far.TrueForAll(s => Mathf.Abs(Angles.Delta(s, y)) > 55f)) far.Add(y);
            return far.Count;
        }

        IEnumerator FirstNight(Vec2 camp, Building tower, Villager calm)
        {
            var yaws = new List<float>();
            System.Action<Enemy> seen = e => yaws.Add((e.Position - camp).Yaw);
            S.EnemySpawned += seen;
            Stand(camp + new Vec2(2.8f, 0f));
            S.Cycle.SkipTo(8f);
            yield return Until(() => S.Cycle.Phase == DayPhase.Night && S.Enemies.Exists(e => e.Alive), 40f);
            Check("Мирный укрылся до прихода мертвецов", calm.Inside != null || Vec2.Distance(calm.Position, camp) < 5f, calm.Status);

            // Ранить издалека: мертвец должен пойти именно к герою, хотя тот дальше обычного.
            var mark = S.Enemies.Find(e => e.Alive);
            Stand(mark.Position + (mark.Position - camp).Normalized * 19f);
            yield return Wait(1.2f);
            bool blind = mark.Brain.Desired == TargetKind.Heart;
            S.HeroStrike(mark, 3f, H.Position);
            yield return Wait(3f);
            float was = Vec2.Distance(mark.Position, H.Position);
            Check("Раненый издалека идёт к герою", blind && mark.Brain.Desired == TargetKind.Hero, $"до раны шёл к сердцу: {blind}, теперь {mark.Brain.Desired}, до героя {was:0} м");
            Stand(camp + new Vec2(-2.8f, 0f));

            // Башня стреляет сама; кто-то сворачивает к ней.
            bool angry = false, struck = false, shown = false;
            float whole = tower.Health;
            for (float t = 0f; t < 140f && S.Cycle.Phase == DayPhase.Night; t += Frame)
            {
                foreach (var e in S.Enemies) if (e.Alive && e.Brain.Nest == tower)
                {
                    angry = true;
                    if (!shown && e.Brain.State == ZombieState.Attack && e.Brain.TargetBuilding == tower) { shown = true; yield return Beholding(e, "raid_tower"); break; }
                }
                struck |= tower.Health < whole;
                if (struck && shown || t > 110f) break;
                yield return null;
            }
            Check("Подстреленный с башни сворачивает к ней", angry, $"дошёл и бьёт: {struck}, прочность {tower.Health:0} из {whole:0}");
            for (float t = 0f; t < 90f && S.Cycle.Phase == DayPhase.Night; t += Frame) { if (yaws.Count >= S.Wave.Total) foreach (var e in S.Enemies.ToArray()) if (e.Alive) S.StrikeEnemy(e, 99999f, e.Position); yield return null; }
            S.EnemySpawned -= seen;
            Check("Первая ночь: идут с трёх сторон", Sides(yaws) >= 3, $"сторон {Sides(yaws)}, мертвецов {yaws.Count}");
        }

        IEnumerator ThirdNight(Vec2 camp)
        {
            foreach (var b in S.Buildings) while (b.Health < b.MaxHealth && S.Repair(b, out _)) Supply();
            var yaws = new List<float>();
            System.Action<Enemy> seen = e => yaws.Add((e.Position - camp).Yaw);
            S.EnemySpawned += seen;
            _watched.Clear();
            Stand(camp + new Vec2(-2.8f, 0f));
            S.Cycle.SkipTo(1f);
            yield return Until(() => S.Cycle.Phase == DayPhase.Night, 10f);
            var wish = new Dictionary<int, (TargetKind kind, Villager who, Building nest)>();
            var turns = new Dictionary<int, int>();
            var breakers = new HashSet<int>();
            var passed = new HashSet<int>();
            var burnt = false;
            int fights = 0, most = 0;
            string problems = "";
            bool wall = false, fight = false, crowd = false;
            for (float t = 0f; t < 170f && S.Cycle.Phase == DayPhase.Night; t += Frame)
            {
                int here = 0;
                foreach (var e in S.Enemies.ToArray())
                {
                    if (!e.Alive) continue;
                    here++;
                    Follow(e, ref problems);
                    var now = (e.Brain.Desired, e.Brain.Prey, e.Brain.Nest);
                    if (!wish.TryGetValue(e.Id, out var before)) wish[e.Id] = now;
                    else if (before != now) { wish[e.Id] = now; turns.TryGetValue(e.Id, out int n); turns[e.Id] = n + 1; }
                    if (e.Brain.TargetBuilding != null && e.Brain.TargetBuilding.Def.IsWall)
                    {
                        breakers.Add(e.Id);
                        if (!wall && e.Brain.State == ZombieState.Attack) { wall = true; yield return Beholding(e, "raid_wall"); _watched.Clear(); }
                    }
                    if (Vec2.Distance(e.Position, camp + new Vec2(9f, -1.5f)) < 2.6f) passed.Add(e.Id);
                    if (!burnt && e.Burning > 2.5f && e.Alive) { burnt = true; yield return Beholding(e, "raid_burning"); _watched.Clear(); }
                }
                foreach (var v in S.Folk.People) if (v.Job == Job.Guard && v.Brain.Errand is Fight)
                {
                    fights++;
                    if (!fight && Game.Play.People.Find(v)?.Act == VillagerAct.Strike) { fight = true; yield return Film(v, "raid_guard", 0.45f); Stand(camp + new Vec2(-2.8f, 0f)); _watched.Clear(); }
                }
                most = Mathf.Max(most, here);
                if (!crowd && here >= 6 && S.Enemies.FindAll(e => e.Alive && Vec2.Distance(e.Position, camp) < 14f).Count >= 4)
                {
                    crowd = true;
                    var eye = Game.World.Camera; var was = eye.Watch;
                    var high = camp.ToWorld(Map.Elevation(camp));
                    eye.Watch = () => (high + new Vector3(-9f, 24f, -9f), high);
                    yield return Wait(0.3f);
                    yield return Shot("raid_above");
                    eye.Watch = was;
                    // Пока шёл снимок, за мертвецами никто не следил.
                    _watched.Clear();
                }
                if (t > 120f || yaws.Count >= S.Wave.Total && t > 70f) foreach (var e in S.Enemies.ToArray()) if (e.Alive && t % 1f < Frame) S.StrikeEnemy(e, 60f, e.Position);
                yield return null;
            }
            S.EnemySpawned -= seen;
            int jitter = 0;
            foreach (int n in turns.Values) jitter = Mathf.Max(jitter, n);
            float longest = 0f, jump = 0f; string where = "";
            foreach (var w in _watched.Values) { if (w.Longest > longest) { longest = w.Longest; where = w.Where; } jump = Mathf.Max(jump, w.Jump); }
            Check("Третья ночь: идут с трёх сторон", Sides(yaws) >= 3, $"сторон {Sides(yaws)}, мертвецов {yaws.Count}, разом {most}");
            Check("Одни ломают стену, другие идут в проход", breakers.Count > 0 && passed.Count > 0, $"ломали {breakers.Count}, прошли {passed.Count}");
            Check("Стражники бьются", fights > 0);
            Check("Мертвецы не мечутся между целями", jitter <= 14, $"больше всего смен цели за ночь у одного: {jitter}");
            Check("Никто не застрял и не прошёл сквозь стену", longest < 30f && jump < 0.6f && problems.Length == 0, $"без дела {longest:0} с {where}, скачок {jump:0.00} м{problems}");
        }

        /// <summary>Снимок мертвеца сбоку.</summary>
        IEnumerator Beholding(Enemy e, string name)
        {
            var actor = Game.Play.Crowd.Find(e);
            if (actor == null) yield break;
            var eye = Game.World.Camera;
            var was = eye.Watch;
            eye.Watch = () => (actor.Transform.position + Quaternion.Euler(0f, e.Yaw + 118f, 0f) * new Vector3(0f, 2.1f, 4.4f), actor.Transform.position + Vector3.up * 1.05f);
            yield return Wait(0.25f);
            yield return Shot(name);
            eye.Watch = was;
        }
    }
}
