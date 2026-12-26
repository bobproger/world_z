using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>
    /// Целые партии до двенадцатого отбитого нападения тремя игроками разной силы: новичок, обычный, умелый. Отсюда берутся числа волн:
    /// где слишком легко, до какого нападения доходят. dotnet test --filter Hundred -- NUnit.ExplicitMode=Relaxed
    /// </summary>
    public class CampaignTests
    {
        const float Dt = 1f / 24f;

        [OneTimeSetUp] public void Sync()
        {
            Trail.Background = false;
            // Подбор: KOTD_TUNE="крепость;ярость;первое нападение;сколько прибавляет каждая гибель;есть ли древний дракон;во сколько раз сильнее последнее нападение" меняет числа только на время прогона.
            var tune = Environment.GetEnvironmentVariable("KOTD_TUNE")?.Split(';');
            if (tune == null) return;
            WaveTable.ToughStep = float.Parse(tune[0], System.Globalization.CultureInfo.InvariantCulture);
            WaveTable.FuryStep = float.Parse(tune[1], System.Globalization.CultureInfo.InvariantCulture);
            if (tune.Length > 2) WaveTable.First = float.Parse(tune[2], System.Globalization.CultureInfo.InvariantCulture);
            if (tune.Length > 5) RaidCalendar.Kings = float.Parse(tune[5], System.Globalization.CultureInfo.InvariantCulture);
            if (tune.Length > 4) _dragon = tune[4] == "1";
            if (tune.Length > 3) _slower = float.Parse(tune[3], System.Globalization.CultureInfo.InvariantCulture);
        }

        static float _slower = 4f;
        static bool _dragon = true;

        /// <summary>Что успевает игрок за день и как он дерётся.</summary>
        sealed class Style
        {
            public string Name;
            public float Shield;
            /// <summary>Добыча за день: дерево, камень, железо, ткань.</summary>
            public int Wood, Stone, Iron, Cloth;
            /// <summary>С какого дня есть баллисты, лагерь, стальной меч, доспех, улучшения стен.</summary>
            public int Ballista, Camp, Blade, Armor, Walls, Ballistas;
            /// <summary>Сколько людей приходит в день и сколько их всего.</summary>
            public float People; public int Crowd;
        }

        static readonly Style Novice = new Style { Name = "новичок", Shield = .15f, Wood = 150, Stone = 30, Iron = 4, Cloth = 3, Ballista = 5, Ballistas = 1, Camp = 6, Blade = 5, Armor = 7, Walls = 8, People = .5f, Crowd = 4 };
        static readonly Style Average = new Style { Name = "обычный", Shield = .5f, Wood = 240, Stone = 70, Iron = 11, Cloth = 6, Ballista = 3, Ballistas = 3, Camp = 3, Blade = 3, Armor = 5, Walls = 5, People = 1.2f, Crowd = 12 };
        static readonly Style Skilled = new Style { Name = "умелый", Shield = .85f, Wood = 380, Stone = 140, Iron = 24, Cloth = 10, Ballista = 2, Ballistas = 5, Camp = 2, Blade = 2, Armor = 3, Walls = 3, People = 2.4f, Crowd = 24 };

        sealed class Game
        {
            readonly HeadlessGame _g;
            readonly Style _p;
            readonly Dictionary<ItemId, float> _purse = new Dictionary<ItemId, float>();
            readonly List<Villager> _free = new List<Villager>();
            Building _camp;
            float _people;
            bool _spoils;
            int _next = 200, _towers, _ballistas;
            const float Radius = 9.6f;
            public readonly List<string> Log = new List<string>();
            public int Deaths;
            public readonly List<float> Heart = new List<float>(), Lengths = new List<float>();

            public Game(Style p, int seed)
            {
                _p = p;
                _g = new HeadlessGame(TestMap.Fresh(), seed, new GameConfig { DayLength = 30, DuskWarning = 5, Refugees = false, SlowerReturn = _slower });
                _g.S.Folk.Enter(_g.Map);
                if (!_dragon) _g.S.Sky.RestoreGreat(12, true, 0, false, 0);
                _g.Bot.BlockSkill = p.Shield;
                _g.Heart(_g.Map.Camps[0].Position);
                _g.S.Hero.Position = _g.S.Heart.Position + new Vec2(3, 0);
                _g.S.HeroDied += () => Deaths++;
            }

            GameSession S => _g.S;
            bool Pay(Cost cost)
            {
                foreach (var c in cost.Parts) if (!_purse.TryGetValue(c.Item, out float have) || have < c.Count) return false;
                foreach (var c in cost.Parts) _purse[c.Item] -= c.Count;
                return true;
            }

            /// <summary>Ставит постройку, если хватает припасов и есть место на одном из углов.</summary>
            Building Put(BuildingType type, float radius, float from, float step, bool outward)
            {
                var def = BuildingDef.Get(type);
                foreach (var c in def.Cost.Parts) if (!_purse.TryGetValue(c.Item, out float have) || have < c.Count) return null;
                for (float a = 0; a < 360; a += step)
                {
                    float yaw = from + a;
                    foreach (var c in def.Cost.Parts) S.Bag.Add(c.Item, c.Count);
                    var b = S.Build(def, S.Heart.Position + Vec2.FromYaw(yaw) * radius, outward ? yaw + 180f : yaw, _g.Map, out _);
                    if (b != null) { Pay(def.Cost); return b; }
                    foreach (var c in def.Cost.Parts) S.Bag.Remove(c.Item, c.Count);
                }
                return null;
            }

            void Ring()
            {
                int n = (int)MathF.Ceiling(MathF.PI / MathF.Asin(1.5f / Radius) - 0.02f);
                for (int i = 0; i < n; i++)
                {
                    float a = 360f * i / n;
                    var def = BuildingDef.Get(i == 0 ? BuildingType.Gate : BuildingType.Palisade);
                    foreach (var c in def.Cost.Parts) S.Bag.Add(c.Item, c.Count);
                    var b = _purse[ItemId.Wood] >= 14 ? S.Build(def, S.Heart.Position + Vec2.FromYaw(a) * (1.5f / MathF.Tan(MathF.PI / n)), a, _g.Map, out _) : null;
                    if (b != null) Pay(def.Cost); else foreach (var c in def.Cost.Parts) S.Bag.Remove(c.Item, c.Count);
                }
            }

            void Raise(BuildingType type, int level)
            {
                if (type != BuildingType.Heart) level = Math.Min(level, Levels.Cap(S.Heart));
                foreach (var b in S.Buildings.ToArray())
                    while (b.Def.Type == type && b.IsAlive && b.Level < level && b.NextTier != null && Pay(b.NextTier.Cost)) b.SetLevel(b.Level + 1, true);
            }

            void Morning(int day)
            {
                float grown = 1f + .07f * (day - 1);
                void Get(ItemId id, float n) { _purse.TryGetValue(id, out float have); _purse[id] = MathF.Min(have + n * grown, n * 4f); }
                Get(ItemId.Wood, _p.Wood); Get(ItemId.Stone, _p.Stone); Get(ItemId.Iron, _p.Iron); Get(ItemId.Cloth, _p.Cloth); Get(ItemId.Gold, 1.2f * _p.Shield); Get(ItemId.Crystal, .6f * _p.Shield); Get(ItemId.Water, 6); Get(ItemId.Food, 8);
                int food = 5 - S.Bag.Count(ItemId.Food); if (food > 0) S.Bag.Add(ItemId.Food, food);
                Ring();
                foreach (var b in S.Buildings.ToArray()) if (b.Health < b.MaxHealth * .98f && Pay(b.RepairCost)) b.Health = b.MaxHealth;
                Ring();

                void Make(ItemId item, int from) { if (day < from || S.Bag.Count(item) > 0) return; var r = Array.Find(Recipe.All, x => x.Result.Item == item); if (Pay(r.Cost)) { S.Bag.Add(item, 1); _purse[item] = 1; } }
                // Сбил дракона — забрал добычу и сделал из неё лучшее.
                if (S.Sky.GreatSlain && !_spoils && _dragon)
                {
                    _spoils = true;
                    void Take(ItemId id, float n) { _purse.TryGetValue(id, out float have); _purse[id] = have + n; }
                    Take(ItemId.DragonHeart, 3); Take(ItemId.Gold, 60); Take(ItemId.Crystal, 6);
                }
                Make(ItemId.SteelSword, _p.Blade); Make(ItemId.KnightSword, _p.Blade + 4);
                Make(ItemId.Gambeson, _p.Armor); Make(ItemId.Mail, _p.Armor + 2); Make(ItemId.Plate, _p.Armor + 5); Make(ItemId.IronShield, _p.Armor + 1);
                Make(ItemId.FireSword, 12); Make(ItemId.DragonArmor, 12);

                _people += _p.People;
                while (_people >= 1f && _free.Count + S.Folk.Soldiers < _p.Crowd)
                {
                    _people--;
                    var v = S.Folk.Admit(_next++);
                    v.Stage = VillagerStage.Settled;
                    v.Position = S.Heart.Position + Vec2.FromYaw(_next * 60f) * 4f; v.Elevation = _g.Map.Elevation(v.Position);
                    _free.Add(v);
                }
                if (day >= _p.Camp && (_camp == null || !_camp.IsAlive)) _camp = Put(BuildingType.Camp, 17f, 0f, 20f, false);
                for (int i = 0; day >= _p.Ballista && i < 2 && _ballistas < Math.Min(_p.Ballistas, 1 + (day - _p.Ballista) / 2); i++) if (Put(BuildingType.Ballista, 6.2f, 45f + _ballistas * 90f, 15f, true) != null) _ballistas++;
                if (_camp != null && _camp.IsAlive)
                {
                    while (_camp.Level < 5 && S.Folk.Enlisted(_camp) >= CampRules.Capacity(_camp.Level) - 1 && _camp.NextTier != null && Pay(_camp.NextTier.Cost)) _camp.SetLevel(_camp.Level + 1, true);
                    // Каждый третий — мечник, остальным строят башни.
                    for (int i = _free.Count - 1; i >= 0; i--)
                    {
                        if (!_free[i].IsAlive()) { _free.RemoveAt(i); continue; }
                        var trade = (_next + i) % 3 == 0 ? Job.Swordsman : Job.Archer;
                        if (S.Folk.Enlisted(_camp) >= CampRules.Capacity(_camp.Level) || !Pay(CampRules.Price(trade))) break;
                        foreach (var c in CampRules.Price(trade).Parts) S.Bag.Add(c.Item, c.Count);
                        if (!S.Folk.Train(_camp, _free[i], trade, out _)) break;
                        S.Folk.Graduate(_free[i]);
                        _free.RemoveAt(i);
                    }
                }
                int archers = S.Folk.People.Count(v => v.Job == Job.Archer);
                _towers = S.Buildings.Count(b => b.Def.Type == BuildingType.Tower && b.IsAlive);
                while (_towers < Math.Min(archers, 8) && Put(BuildingType.Tower, 5.4f, 15f + _towers * 47f, 12f, false) != null) _towers++;
                if (day >= _p.Walls) { Raise(BuildingType.Heart, 1 + (day - _p.Walls) / 2); Raise(BuildingType.Palisade, 2 + (day - _p.Walls) / 3); Raise(BuildingType.Gate, 2 + (day - _p.Walls) / 3); Raise(BuildingType.Tower, 1 + (day - _p.Walls) / 3); }
            }

            /// <summary>Нападение, на котором пало сердце, или 0.</summary>
            public int Play()
            {
                for (int day = 1; day <= 80 && S.Status == SessionStatus.Playing; day++)
                {
                    while (S.Cycle.Phase != DayPhase.Day) _g.Step(Dt);
                    Morning(day);
                    while (S.Cycle.Phase == DayPhase.Day) _g.Step(Dt);
                    double night = S.PlayTime;
                    int level = S.Raids.Tonight ? S.Raids.Next.Level : 0;
                    var raid = S.Raids.Next;
                    int dead = Deaths, soldiers = S.Folk.Soldiers;
                    while (S.Cycle.Day == day && S.Cycle.Phase == DayPhase.Night && S.Status == SessionStatus.Playing && S.PlayTime - night < 1500) _g.Step(Dt);
                    if (level == 0 && S.Status == SessionStatus.Playing && S.PlayTime - night < 1500) continue;
                    float share = S.Heart != null ? S.Heart.Health / S.Heart.MaxHealth : 0f;
                    Heart.Add(share); Lengths.Add((float)(S.PlayTime - night));
                    Log.Add($"  день {day,2}, нападение {level,2} «{raid.Title}», сила {raid.Strength,5:0.0}: врагов {S.Wave.Total,3}, {S.PlayTime - night,4:0} с, сердце {share * 100f,3:0}%, пал {Deaths - dead}, бойцов {soldiers}, ранено {S.Folk.People.Count(v => v.Wounded)}, башен {_towers}, баллист {_ballistas}, построек {S.Buildings.Count}");
                    if (S.PlayTime - night >= 1500) { Log.Add("  ночь не кончилась"); return -Math.Max(1, level); }
                }
                return S.Status == SessionStatus.Defeat ? S.Raids.Next.Level : S.Status == SessionStatus.Victory ? 0 : -1;
            }
        }

        static string Report(Style p, int games, int from, int threads, out int[] lost)
        {
            var end = new int[games]; var played = new Game[games];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i => { played[i] = new Game(p, from + i); end[i] = played[i].Play(); });
            lost = end;
            var text = $"{p.Name}: игр {games}, побед {end.Count(x => x == 0)}, падали в нападение: {string.Join(" ", Enumerable.Range(1, WaveTable.Goal).Select(n => $"{n}:{end.Count(x => Math.Abs(x) == n)}"))}  ({watch.Elapsed.TotalSeconds:0} с)\n";
            text += "  сердце к утру: " + string.Join(" ", Enumerable.Range(0, WaveTable.Goal).Select(n => { var h = played.Where(g => g.Heart.Count > n).Select(g => g.Heart[n]).ToArray(); return $"{n + 1}:{(h.Length == 0 ? 0 : h.Average() * 100f):0}%"; })) + "\n";
            text += "  длина ночи, с: " + string.Join(" ", Enumerable.Range(0, WaveTable.Goal).Select(n => { var h = played.Where(g => g.Lengths.Count > n).Select(g => g.Lengths[n]).ToArray(); return $"{n + 1}:{(h.Length == 0 ? 0 : h.Average()):0}"; })) + "\n";
            return text + "  пример:\n" + string.Join("\n", played[0].Log);
        }

        static int Number(string name, int other) => int.TryParse(Environment.GetEnvironmentVariable(name), out int n) ? n : other;

        /// <summary>Сто партий: 30 новичков, 40 обычных, 30 умелых. Каждый вид — отдельная проверка, чтобы считались рядом.</summary>
        [Test, Explicit("долгий подбор баланса")] public void HundredNovice() => TestContext.WriteLine(Report(Novice, Number("KOTD_GAMES", 30), 1, Number("KOTD_THREADS", 1), out _));
        [Test, Explicit("долгий подбор баланса")] public void HundredAverage() => TestContext.WriteLine(Report(Average, Number("KOTD_GAMES", 40), 1, Number("KOTD_THREADS", 1), out _));
        [Test, Explicit("долгий подбор баланса")] public void HundredSkilled() => TestContext.WriteLine(Report(Skilled, Number("KOTD_GAMES", 30), 1, Number("KOTD_THREADS", 1), out _));
    }

    static class VillagerLife { public static bool IsAlive(this Villager v) => v.Stage != VillagerStage.Hidden && v.Health > 0f; }
}
