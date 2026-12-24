using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Ночи подряд с первой на настоящей сборке, ключ -kotdNights: доходят ли все виды зомби, не застревают ли и не проходят ли
    /// сквозь стены, наступает ли рассвет, открывается ли победа. Проверяются ночи, а не добыча, поэтому материалы выдаются,
    /// день пропускается, а время идёт равными шагами так быстро, как успевает машина.
    /// </summary>
    public sealed partial class AutoPilot
    {
        /// <summary>Наблюдение за одним зомби: сколько он стоял без дела, не прыгал ли и не оказывался ли там, где нельзя.</summary>
        sealed class Watch
        {
            public Vec2 Last, Mark;
            public float Idle, Longest, Jump, Life, Seen;
            public string Where = "", Broke = "", Leap = "";
            public bool Struck;
        }

        readonly Dictionary<int, Watch> _watched = new Dictionary<int, Watch>();

        /// <summary>Очередь построек вокруг сердца: башни и замкнутый частокол 18 × 18 м с воротами. Стороны растут по порядку.</summary>
        static List<(BuildingType type, Vec2 at, float yaw)> Fortress()
        {
            var list = new List<(BuildingType, Vec2, float)>();
            for (int side = 0; side < 4; side++)
            {
                float yaw = side * 90f;
                Vec2 outward = Vec2.FromYaw(yaw), along = Vec2.FromYaw(yaw + 90f);
                list.Add((BuildingType.Tower, (outward + along) * 5f, 0f));
                for (int i = 0; i < 6; i++) list.Add((side == 1 && i == 2 ? BuildingType.Gate : BuildingType.Palisade, outward * 9f + along * (i * 3f - 7.5f), yaw));
            }
            return list;
        }

        /// <summary>Расчистка под стены: иначе дерево оставило бы в частоколе дыру. Игрок рубит сам, и это проверяет основной сценарий.</summary>
        void Clear(Vec2 center, float half)
        {
            var trees = new List<VhmpRecord>();
            var rocks = new List<VhmpRecord>();
            Map.Nearby(center, half * 1.5f, trees, rocks);
            int n = 0;
            foreach (var t in trees)
            {
                if (Mathf.Abs(t.Position.X - center.X) > half || Mathf.Abs(t.Position.Z - center.Z) > half) continue;
                while (S.Harvest.StateOf(t.Id) != HarvestState.Removed) S.Harvest.HitTree(t.Id, 1f, 1e6f);
                Game.World.Stream.OnHarvest(t.Id, HarvestState.Removed);
                n++;
            }
            foreach (var r in rocks)
            {
                if (Mathf.Abs(r.Position.X - center.X) > half || Mathf.Abs(r.Position.Z - center.Z) > half) continue;
                while (S.Harvest.StateOf(r.Id) != HarvestState.Removed) S.Harvest.HitRock(r.Id, 1f, 1e6f);
                Game.World.Stream.OnHarvest(r.Id, HarvestState.Removed);
                n++;
            }
            Game.World.Near.Dirty = true;
            Game.Play.Nav.MarkDirty();
            Note($"Площадка расчищена: деревьев и камней {n}");
        }

        /// <summary>До ночи столько секунд, и этой ночью нападут: какой день, такое и нападение по счёту.</summary>
        void Dusk(float left) { S.Raids.Summon(S.Cycle.Day); S.Cycle.SkipTo(left); }

        IEnumerator TenNights()
        {
            yield return Until(() => Game.InMenu, 180f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 60f);
            S.Config.Refugees = false;
            Note("Материалы выданы, дни пропущены: проверяются только ночи");

            var camp = Map.Camps[0].Position;
            Stand(camp + new Vec2(4f, 0f));
            Supply();
            yield return Wait(1f);
            Clear(camp, 10.5f);
            Check("Сердце поставлено", Raise(BuildingType.Heart, camp, 0f) != null);
            if (S.Heart == null) yield break;
            if (Has("-kotdFaces")) { yield return FaceStory(camp); yield break; }

            var plan = Fortress();
            int next = 0;
            for (int night = 1; night <= WaveTable.Goal; night++)
            {
                Supply();
                Stand(camp + new Vec2(3.2f, 0f));
                int built = 0;
                // Выбитое ночью чинится днём, как у любого игрока: иначе с седьмой ночи в стене осталась бы дыра.
                for (int i = 0; i < next; i++)
                    if (!Standing(plan[i].type, camp + plan[i].at) && Raise(plan[i].type, camp + plan[i].at, plan[i].yaw) != null) built++;
                for (int i = 0; i < 5 && next < plan.Count; i++, next++)
                    if (Raise(plan[next].type, camp + plan[next].at, plan[next].yaw) != null) built++;
                foreach (var b in S.Buildings) while (b.Health < b.MaxHealth && S.Repair(b, out _)) { }
                H.Heal(HeroState.MaxHealth);
                yield return NightOf(night, built);
                if (S.Status == SessionStatus.Defeat) { Check($"Ночь {night} пережита", false, "сердце разрушено"); yield break; }
            }
            yield return WaitUntil(() => Game.Top is ResultScreen, 10f);
            Check("Победа после последней ночи", S.Status == SessionStatus.Victory && Game.Top is ResultScreen, S.Status.ToString());
            yield return Shot("victory");
        }

        /// <summary>Ключ -kotdNights -kotdFaces: последнее нападение, каждый вид мертвецов крупно. Снятых сразу убирает, чтобы дошла очередь до великанов.</summary>
        IEnumerator FaceStory(Vec2 camp)
        {
            S.Cycle.Restore(DayPhase.Day, 11, S.Config.DayLength - 2f);
            S.Raids.Summon(12, RaidKind.Kings);
            Stand(camp + new Vec2(3.2f, 0f));
            yield return WaitUntil(() => S.Cycle.Phase == DayPhase.Night, 8f);
            float start = _clock;
            while (S.Cycle.Phase == DayPhase.Night && S.Status == SessionStatus.Playing && _faces.Count < 8 && _clock - start < 400f)
            {
                H.Heal(HeroState.MaxHealth);
                Enemy next = null;
                foreach (var e in S.Enemies.ToArray())
                {
                    if (!e.Alive) continue;
                    if (_faces.Contains(e.Def.Type)) S.StrikeEnemy(e, 99999f, H.Position);
                    // Ждём, пока выйдет из-за деревьев.
                    else if (next == null && Vec2.Distance(e.Position, camp) < 16f) next = e;
                }
                if (next != null)
                {
                    _faces.Add(next.Def.Type);
                    var foe = next; float tall = foe.Def.Height;
                    Game.World.Camera.Watch = () => { var from = foe.Position + Vec2.FromYaw(foe.Yaw + 25f) * (tall * 1.35f); return (At(from, tall * 0.8f), At(foe.Position, tall * 0.55f)); };
                    for (int i = 0; i < 4; i++) yield return null;
                    yield return Shot("face_" + foe.Def.Type);
                    Game.World.Camera.Watch = null;
                }
                yield return null;
            }
            Check("Сняты все виды мертвецов", _faces.Count == 8, string.Join(", ", _faces));
        }

        bool Standing(BuildingType type, Vec2 at)
        {
            foreach (var b in S.Buildings) if (b.IsAlive && b.Def.Type == type && Vec2.Distance(b.Position, at) < 0.5f) return true;
            return false;
        }

        readonly System.Collections.Generic.HashSet<ZombieType> _faces = new System.Collections.Generic.HashSet<ZombieType>();

        IEnumerator NightOf(int night, int built)
        {
            _watched.Clear();
            int kills = S.Kills, deaths = 0, most = 0, walls = 0;
            bool alive = true, reloaded = false;
            string problems = "";
            float heart = S.Heart.Health, start = _clock;
            foreach (var b in S.Buildings) if (b.Def.IsWall) walls++;
            Dusk(1f);
            yield return WaitUntil(() => S.Cycle.Phase == DayPhase.Night, 5f);
            int total = S.Wave.Total;
            float limit = 900f;
            while (S.Cycle.Phase == DayPhase.Night && S.Status == SessionStatus.Playing && _clock - start < limit)
            {
                Fight();
                int here = 0;
                foreach (var e in S.Enemies) if (e.Alive) { here++; Follow(e, ref problems); }
                if (here > most) { most = here; if (most == Mathf.Min(total, 8)) yield return Shot($"night_{night:00}"); }
                // Крупный кадр каждого вида зомби, когда он рядом с героем.
                foreach (var e in S.Enemies)
                {
                    if (!e.Alive || _faces.Contains(e.Def.Type) || Vec2.Distance(e.Position, H.Position) > 7f || !H.Alive) continue;
                    _faces.Add(e.Def.Type);
                    var foe = e; float tall = e.Def.Height;
                    Game.World.Camera.Watch = () => { var from = foe.Position + Vec2.FromYaw(foe.Yaw + 25f) * (tall * 1.35f); return (At(from, tall * 0.8f), At(foe.Position, tall * 0.55f)); };
                    yield return null; Fight(); yield return null; Fight();
                    yield return Shot("face_" + e.Def.Type);
                    Game.World.Camera.Watch = null;
                    break;
                }
                if (alive && !H.Alive) deaths++;
                alive = H.Alive;
                // Сохранение посреди волны: враги обязаны вернуться те же и столько же.
                if (!reloaded && night % 3 == 0 && here >= 3)
                {
                    reloaded = true;
                    string Crowd() { var t = $"{S.Wave.Spawned}/{S.Wave.Killed}"; foreach (var e in S.Enemies) if (e.Alive) t += $" {e.Id}:{e.Def.Type}:{e.Health:0}"; return t; }
                    string before = Crowd();
                    Game.SaveNow();
                    Game.Continue();
                    yield return WaitUntil(() => Game.InGame, 60f);
                    Check($"Ночь {night}: загрузка посреди волны вернула тех же врагов", Crowd() == before, Crowd() == before ? $"живых {here}" : $"было {before}; стало {Crowd()}");
                    _watched.Clear();
                }
                yield return null;
            }
            C.Clear();
            bool over = S.Cycle.Phase != DayPhase.Night;
            float longest = 0f, jump = 0f, life = 0f;
            string where = "";
            foreach (var w in _watched.Values)
            {
                if (w.Longest > longest) { longest = w.Longest; where = w.Where; }
                jump = Mathf.Max(jump, w.Jump);
                life = Mathf.Max(life, w.Life);
            }
            int left = 0;
            foreach (var b in S.Buildings) if (b.Def.IsWall) left++;
            Check($"Ночь {night}: пали все", over && S.Kills - kills == total, $"врагов {total}, разом до {most}, {_clock - start:0} с, построено {built}, стен {walls}→{left}, сердце {heart:0}→{S.Heart?.Health ?? 0f:0}, герой падал {deaths}");
            Check($"Ночь {night}: никто не застрял", longest < 30f, $"дольше всего без дела {longest:0} с {where}");
            Check($"Ночь {night}: без телепортов и прохода сквозь стены", jump < 0.6f && problems.Length == 0, $"лишний скачок {jump:0.00} м{problems}");
            if (!over && S.Status == SessionStatus.Playing)
                foreach (var e in S.Enemies.ToArray()) if (e.Alive) { Note($"  остался {e.Def.Name} {e.Position}, до сердца {Vec2.Distance(e.Position, S.Heart.Position):0} м, {e.Brain.State}, цель {e.Brain.Target}"); S.StrikeEnemy(e, 1e6f, H.Position); }
            yield return WaitUntil(() => S.Cycle.Phase == DayPhase.Day || S.Status != SessionStatus.Playing, 60f);
            if (night < WaveTable.Goal) Check($"Рассвет, день {night + 1}", S.Cycle.Day == night + 1 && S.Cycle.Phase == DayPhase.Day);
        }

        void Follow(Enemy e, ref string problems)
        {
            if (!_watched.TryGetValue(e.Id, out var w)) { _watched[e.Id] = w = new Watch { Last = e.Position, Mark = e.Position }; return; }
            w.Life += Frame;
            w.Jump = Mathf.Max(w.Jump, Vec2.Distance(e.Position, w.Last) - e.Def.RunPace * 1.6f * Frame);
            w.Last = e.Position;
            bool busy = e.Brain.State != ZombieState.Approach || Vec2.Distance(e.Position, w.Mark) > 0.5f;
            if (busy) { w.Mark = e.Position; w.Idle = 0f; }
            else if ((w.Idle += Frame) > w.Longest)
            {
                w.Longest = w.Idle;
                w.Where = $"({e.Def.Name} {e.Position}, до сердца {(S.Heart != null ? Vec2.Distance(e.Position, S.Heart.Position) : 0f):0.0} м, до героя {Vec2.Distance(e.Position, H.Position):0.0} м, цель {e.Brain.Target})";
            }
            if (w.Broke.Length > 0) return;
            foreach (var b in S.Buildings) if (b.BlocksPath && b.Footprint.Grow(-0.2f).Contains(e.Position)) w.Broke = $"; {e.Def.Name} внутри «{b.Def.Name}» {e.Position}";
            if (Map.WaterDepth(e.Position) > MapData.WadeDepth + 0.15f) w.Broke = $"; {e.Def.Name} на глубине {Map.WaterDepth(e.Position):0.0} м {e.Position}";
            problems += w.Broke;
        }

        /// <summary>Бьётся у сердца, как средний игрок: подходит к ближайшему, закрывается щитом от замаха, бережёт силы.</summary>
        void Fight()
        {
            C.AttackHeld = false;
            C.Block = false;
            Halt();
            if (!H.Alive || S.Heart == null) return;
            // Повязки и еда к последней ночи есть у каждого: их дают дома, ферма и верстак.
            if (H.Health < 45f && S.BestHeal() != ItemId.None) C.Heal = true;
            Enemy near = null;
            float best = float.MaxValue, guard = 15f;
            bool danger = false;
            foreach (var e in S.Enemies)
            {
                if (!e.Alive) continue;
                float d = Vec2.Distance(e.Position, H.Position);
                if (d < best && Vec2.Distance(e.Position, S.Heart.Position) < guard) { best = d; near = e; }
                if (e.Brain.State != ZombieState.Attack || e.Brain.Target != TargetKind.Hero || d > 4f) continue;
                float left = e.Def.Attacks[e.Brain.AttackIndex].Contact - e.Brain.StateTime;
                danger |= left > 0f && left < 0.4f;
            }
            var post = S.Heart.Position + new Vec2(3.2f, 0f);
            if (near == null) { if (Vec2.Distance(H.Position, post) > 1.5f) Steer((post - H.Position).Yaw, 1f, false); return; }
            var to = near.Position - H.Position;
            Game.World.Camera.Yaw = to.Yaw;
            if (danger && H.Stamina > 20f) { C.Block = true; return; }
            if (to.Length > near.Def.Radius + 1.3f) { Steer(to.Yaw, 1f, false); return; }
            C.AttackHeld = H.Stamina > 12f;
        }

        void Supply()
        {
            // Проверяются постройки, а не поиск чертежей: все девять уже изучены.
            S.RestoreResearch(ResearchDef.AllMask);
            foreach (var (item, count) in new[] { (ItemId.Wood, 200), (ItemId.Stone, 80), (ItemId.Iron, 20), (ItemId.Cloth, 8), (ItemId.Food, 6), (ItemId.Bandage, 4), (ItemId.Water, 6) })
                if (S.Bag.Count(item) < count) S.Bag.Add(item, count - S.Bag.Count(item));
        }

        void Stand(Vec2 at) { H.Position = at; H.Elevation = Map.Elevation(at); Game.Play.Hero.Place(); }

        /// <summary>Ждёт условия по игровому времени: в этом режиме оно идёт не так, как настоящее.</summary>
        static IEnumerator WaitUntil(System.Func<bool> done, float limit) { for (float t = 0f; t < limit && !done(); t += Step) yield return null; }
    }
}
