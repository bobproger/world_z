using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    using Map = Dictionary<string, object>;

    /// <summary>
    /// Партия ⇄ текст. Пишется всё состояние по стабильным ID, поэтому загрузка не возвращает срубленные деревья и забранный лут.
    /// Версия схемы растёт только при несовместимых изменениях. Новое поле читается через …Or: сохранения прошлых версий открываются
    /// всегда, образцы лежат в Tests/Saves и проверяются тестом.
    /// </summary>
    public static class SaveCodec
    {
        public const int Version = 1;

        public static string Encode(GameSession s)
        {
            var buildings = new List<object>();
            foreach (var b in s.Buildings)
                buildings.Add(new Map
                {
                    ["id"] = b.Id, ["type"] = (int)b.Def.Type, ["x"] = b.Position.X, ["z"] = b.Position.Z, ["y"] = b.Elevation, ["yaw"] = b.Yaw,
                    ["hp"] = b.Health, ["level"] = b.Level, ["mineProgress"] = b.MineProgress, ["mineCycles"] = b.MineCycles, ["workProgress"]=b.WorkProgress,["workCycles"]=b.WorkCycles,["wardDay"]=b.WardDay, ["burn"] = b.Burn, ["door"] = b.DoorOpen, ["back"] = b.DoorBack, ["order"] = (int)b.Order, ["items"] = b.Storage != null ? Slots(b.Storage) : null
                });
            var enemies = new List<object>();
            foreach (var e in s.Enemies)
                if (e.Alive && e.Lair == null) enemies.Add(new Map { ["id"] = e.Id, ["type"] = (int)e.Def.Type, ["x"] = e.Position.X, ["z"] = e.Position.Z, ["y"] = e.Elevation, ["yaw"] = e.Yaw, ["hp"] = e.Health });
            var harvest = new List<object>();
            foreach (var (id, state, damage, age, yaw) in s.Harvest.Entries())
            {
                if (state == HarvestState.Intact && damage <= 0f) continue;
                var entry = new Map { ["id"] = id.ToString(), ["s"] = (int)state, ["d"] = damage };
                var (_, size, at) = s.Harvest.Raw(id);
                if (size < 1f) entry["size"] = size;
                if (at != null) { entry["x"] = at.Value.X; entry["z"] = at.Value.Z; }
                if (age > 0f) entry["age"] = age;
                if (damage > 0f) entry["yaw"] = yaw;
                harvest.Add(entry);
            }
            var loot = new List<object>();
            foreach (var kv in s.Loot.Entries) loot.Add(new Map { ["id"] = kv.Key, ["left"] = Stacks(kv.Value) });
            var piles = new List<object>();
            foreach (var p in s.Piles) piles.Add(new Map { ["id"] = p.Id, ["x"] = p.Position.X, ["z"] = p.Position.Z, ["y"] = p.Elevation, ["items"] = Stacks(p.Items) });
            var folk = new List<object>();
            foreach (var v in s.Folk.People)
                if (v.Stage != VillagerStage.Hidden)
                    folk.Add(new Map
                    {
                        ["id"] = v.Def.Id, ["stage"] = (int)v.Stage, ["job"] = (int)v.Job, ["x"] = v.Foothold.X, ["z"] = v.Foothold.Z, ["y"] = v.Landing != null ? s.Grid.Elevation(v.Foothold) : v.Elevation, ["yaw"] = v.Yaw,
                        ["hp"] = v.Health, ["item"] = (int)v.Carried.Item, ["count"] = v.Carried.Count, ["hungry"] = v.Hungry, ["starved"] = v.Starved, ["leaving"] = v.Leaving, ["rested"] = v.Rested, ["hut"] = v.Inside?.Id ?? 0,
                        ["camp"] = v.Camp?.Id ?? 0, ["trade"] = (int)v.Trade, ["drill"] = v.Drill, ["perch"] = v.Perch?.Id ?? 0, ["seat"] = v.Seat, ["cart"] = v.Cart?.Id ?? 0
                    });
            var plans = new List<object>();
            foreach (var p in s.Folk.Plans)
                plans.Add(new Map
                {
                    ["id"] = p.Site.Id, ["type"] = (int)p.Site.Def.Type, ["x"] = p.Site.Position.X, ["z"] = p.Site.Position.Z, ["y"] = p.Site.Elevation, ["yaw"] = p.Site.Yaw,
                    ["paid"] = p.Paid, ["done"] = p.Progress
                });
            var carts = new List<object>();
            foreach (var c in s.Carts.All)
                carts.Add(new Map
                {
                    ["id"] = c.Id, ["kind"] = (int)c.Def.Kind, ["x"] = c.Position.X, ["z"] = c.Position.Z, ["y"] = c.Elevation, ["yaw"] = c.Yaw, ["horse"] = c.Horse != null ? c.Horse.Index : -1, ["items"] = Slots(c.Cargo)
                });
            var guests = new Map();
            foreach (var kv in s.Guests) guests[kv.Key] = kv.Value;
            var quivers = new Dictionary<string, object>();
            foreach (var kv in s.GuestArmory) quivers[kv.Key] = new Dictionary<string, object> { ["arrows"] = kv.Value.Arrows, ["bolts"] = kv.Value.Bolts };
            var beasts = new List<object>();
            foreach (var (id, day, health) in s.Wild.Changes()) beasts.Add(new Map { ["id"] = id, ["day"] = day, ["hp"] = health });
            var lairs = new List<object>();
            foreach (var (id, cleared, times, rest) in s.Lairs.Entries())
            {
                var entry = new Map { ["id"] = id, ["day"] = cleared, ["times"] = times };
                if (rest != null) { var kinds = new List<object>(); foreach (var k in rest) kinds.Add((int)k); entry["rest"] = kinds; }
                lairs.Add(entry);
            }
            var h = s.Hero;
            var steed = s.Stud.All[0];
            var horses = new List<object>();
            foreach (var x in s.Stud.All)
                if (x.Index > 0)
                    horses.Add(new Map
                    {
                        ["i"] = x.Index, ["x"] = x.Position.X, ["z"] = x.Position.Z, ["y"] = x.Elevation, ["yaw"] = x.Yaw, ["owned"] = x.Owned, ["ridden"] = x.Ridden, ["errand"] = (int)x.Errand,
                        ["trust"] = x.Trust, ["hx"] = x.Meadow.X, ["hz"] = x.Meadow.Z, ["seen"] = x.Seen
                    });
            return Json.Write(new Map
            {
                ["version"] = Version, ["research"]=s.ResearchMask, ["seed"] = s.Seed, ["status"] = (int)s.Status, ["time"] = s.PlayTime, ["kills"] = s.Kills,
                ["nextBuilding"] = s.NextBuilding, ["nextEnemy"] = s.NextEnemy, ["nextPile"] = s.NextPile,
                ["day"] = new Map { ["n"] = s.Cycle.Day, ["phase"] = (int)s.Cycle.Phase, ["t"] = s.Cycle.PhaseTime, ["len"] = s.Config.DayLength },
                ["wave"] = new Map { ["active"] = s.Wave.Active, ["night"] = s.Wave.Level, ["kind"] = (int)s.Wave.Raid.Kind, ["force"] = s.Wave.Raid.Strength, ["spawned"] = s.Wave.Spawned, ["killed"] = s.Wave.Killed, ["total"] = s.Wave.Total },
                ["raids"] = new Map { ["n"] = s.Raids.Repelled, ["day"] = s.Raids.NextDay, ["streak"] = s.Raids.Streak, ["kind"] = (int)s.Raids.Next.Kind, ["force"] = s.Raids.Next.Strength, ["hard"] = s.Raids.Hard },
                ["hero"] = new Map
                {
                    ["x"] = h.Position.X, ["z"] = h.Position.Z, ["y"] = h.Elevation, ["yaw"] = h.Yaw, ["hp"] = h.Health, ["st"] = h.Stamina,
                    ["tool"] = (int)h.Tool, ["station"] = s.HeroStation?.Id ?? 0, ["respawn"] = h.RespawnTimer, ["hunger"] = h.Hunger, ["meal"] = s.MealDay, ["homeless"] = s.HomelessNights, ["fx"] = new List<object> { h.Vigor, h.Wrath, h.Stone, h.Dragon, h.Guard, h.Mend, h.Rested }, ["bag"] = Slots(s.Bag)
                },
                ["steed"] = new Map
                {
                    ["x"] = steed.Position.X, ["z"] = steed.Position.Z, ["y"] = steed.Elevation, ["yaw"] = steed.Yaw, ["owned"] = steed.Owned, ["ridden"] = steed.Ridden, ["errand"] = (int)steed.Errand
                },
                ["buildings"] = buildings, ["enemies"] = enemies, ["harvest"] = harvest, ["loot"] = loot, ["piles"] = piles, ["folk"] = folk, ["plans"] = plans,
                ["opened"] = new List<string>(s.Opened), ["map"] = s.Explored.Encode(), ["guestQuivers"] = quivers, ["guests"] = guests, ["beasts"] = beasts, ["sky"] = Sky(s), ["lairs"] = lairs, ["horses"] = horses, ["mine"] = s.Steed.Index, ["carts"] = carts, ["trade"] = Trade(s)
            });
        }

        public static GameSession Decode(string text, GameConfig config, PlanningGrid grid)
        {
            var root = new JsonNode(Json.Parse(text));
            int version = root["version"].Int;
            if (version > Version) throw new FormatException($"Сохранение из более новой версии игры ({version})");
            var s = new GameSession(config, root["seed"].Int, grid);

            // Сначала склад и постройки, затем волна и враги: порядок не создаёт повторных событий.
            foreach (var n in root["buildings"].Items)
            {
                var type = (BuildingType)n["type"].Int;
                if (!BuildingDef.Exists(type)) throw new FormatException("Неизвестная постройка " + (int)type);
                var b = new Building(n["id"].Int, BuildingDef.Get(type), new Vec2(n["x"].Float, n["z"].Float), n["y"].Float, n["yaw"].Float, n["level"].IntOr(1)) { MineProgress = n["mineProgress"].FloatOr(0f), MineCycles = n["mineCycles"].IntOr(0), WorkProgress=n["workProgress"].FloatOr(0f), WorkCycles=n["workCycles"].IntOr(0), WardDay=n["wardDay"].IntOr(0), Burn = MathF.Max(0f, n["burn"].FloatOr(0f)), DoorOpen = n["door"].Bool, DoorBack = n["back"].BoolOr(false), Order = (CampOrder)Num.Clamp(n["order"].IntOr(0), 0, 2) };
                b.Health = Num.Clamp(n["hp"].Float, 0.01f, b.MaxHealth);
                if (b.Storage != null && n["items"].Exists) b.Storage.Restore(ReadStacks(n["items"]));
                s.RestoreBuilding(b);
            }
            if (root["carts"].Exists) foreach (var n in root["carts"].Items)
            {
                if (!CartDef.Exists(n["kind"].Int)) continue;
                var c = new Cart(n["id"].Int, CartDef.Get((CartKind)n["kind"].Int), new Vec2(n["x"].Float, n["z"].Float), n["y"].Float, n["yaw"].Float);
                c.Cargo.Restore(ReadStacks(n["items"]));
                int horse = n["horse"].IntOr(-1);
                if (horse >= 0 && horse < s.Stud.All.Count) c.MirrorHorse(s.Stud.All[horse]);
                s.Carts.Admit(c);
            }
            // Жители появились позже первой версии: в старых сохранениях этих списков нет, и все выжившие ещё прячутся.
            if (root["folk"].Exists) foreach (var n in root["folk"].Items)
            {
                var v = s.Folk.Admit(n["id"].Int) ?? throw new FormatException("Неизвестный житель " + n["id"].Int);
                v.Stage = (VillagerStage)Num.Clamp(n["stage"].Int, 1, 4);
                v.Job = (Job)Num.Clamp(n["job"].Int, 0, Jobs.Last);
                v.Position = new Vec2(n["x"].Float, n["z"].Float);
                v.Elevation = n["y"].Float;
                v.Yaw = n["yaw"].Float;
                v.Health = Num.Clamp(n["hp"].Float, 0f, v.MaxHealth);
                var item = (ItemId)n["item"].Int;
                if (n["count"].Int > 0 && Items.IsKnown(item)) v.Carried = new ItemStack(item, n["count"].Int);
                v.Hungry = n["hungry"].Bool;
                v.Starved = Num.Clamp(n["starved"].IntOr(0), 0, 99);
                v.Leaving = n["leaving"].Exists && n["leaving"].Bool;
                int hut = n["hut"].Int;
                foreach (var b in s.Buildings) if (hut > 0 && b.Id == hut) v.Inside = b;
                if (v.Stage == VillagerStage.Travelling && v.Hideout != null) v.Brain.Resume(v.Hideout);
                if (v.Riding)
                {
                    v.Cart = s.Carts.Get(n["cart"].IntOr(0));
                    if (v.Cart == null || v.Cart.Def.Seats == 0) { v.Cart = null; v.Stage = VillagerStage.Travelling; }
                    else v.Seat = Num.Clamp(n["seat"].IntOr(0), 0, v.Cart.Def.Seats - 1);
                }
                int camp = n["camp"].IntOr(0), perch = n["perch"].IntOr(0);
                var trade = (Job)Num.Clamp(n["trade"].IntOr(0), 0, Jobs.Last);
                foreach (var b in s.Buildings)
                {
                    if (camp > 0 && b.Id == camp && b.Def.Type == BuildingType.Camp) v.Camp = b;
                    if (perch > 0 && b.Id == perch && b.Def.Type == BuildingType.Tower && v.Job == Job.Archer) { v.Perch = b; v.Seat = Num.Clamp(n["seat"].IntOr(0), 0, CampRules.Seats(b) - 1); }
                }
                if (v.Camp != null && !v.Soldier && CampRules.Teaches(trade)) { v.Trade = trade; v.Drill = Num.Clamp01(n["drill"].FloatOr(0f)); }
            }
            if (root["plans"].Exists) foreach (var n in root["plans"].Items)
            {
                var type = (BuildingType)n["type"].Int;
                if (!BuildingDef.Exists(type)) throw new FormatException("Неизвестная постройка в плане " + (int)type);
                s.RestorePlan(new Plan(new Building(n["id"].Int, BuildingDef.Get(type), new Vec2(n["x"].Float, n["z"].Float), n["y"].Float, n["yaw"].Float))
                    { Paid = n["paid"].Bool, Progress = Num.Clamp01(n["done"].Float) });
            }
            foreach (var n in root["harvest"].Items)
            {
                if (!EntityId.TryParse(n["id"].Str, out var id)) throw new FormatException("Неизвестный объект карты " + n["id"].Str);
                s.Harvest.Restore(id, (HarvestState)Num.Clamp(n["s"].Int, 0, 3), n["d"].Float, MathF.Max(0f, n["age"].FloatOr(0f)), n["yaw"].FloatOr(0f),
                    Num.Clamp(n["size"].FloatOr(1f), 0.05f, 1f), n["x"].Exists ? new Vec2(n["x"].Float, n["z"].Float) : (Vec2?)null);
            }
            foreach (var n in root["loot"].Items) s.Loot.Restore(n["id"].Str, ReadStacks(n["left"]));
            foreach (var n in root["piles"].Items)
            {
                var pile = new Pile(n["id"].Int, new Vec2(n["x"].Float, n["z"].Float), n["y"].Float);
                foreach (var stack in ReadStacks(n["items"])) if (!stack.IsEmpty) pile.Add(stack);
                if (pile.Items.Count > 0) s.Piles.Add(pile);
            }
            foreach (var n in root["opened"].Items) s.Opened.Add(n.Str);
            s.Explored.Decode(root["map"].Str);
            if (root["guestQuivers"].Exists) foreach (var kv in root["guestQuivers"].Pairs)
            {
                var q = new ArmoryState();
                q.Grant(ItemId.Arrow, Num.Clamp(kv.Value["arrows"].Int, 0, ArmoryRules.GuestCapacity));
                q.Grant(ItemId.Bolt, Num.Clamp(kv.Value["bolts"].Int, 0, ArmoryRules.GuestCapacity));
                s.GuestArmory[kv.Key] = q;
            }
            if (root["guests"].Exists) foreach (var kv in root["guests"].Pairs) s.Guests[kv.Key] = kv.Value.Str;

            var hero = root["hero"];
            s.Hero.Position = new Vec2(hero["x"].Float, hero["z"].Float);
            s.Hero.Elevation = hero["y"].Float;
            s.Hero.Yaw = hero["yaw"].Float;
            s.Hero.Health = Num.Clamp(hero["hp"].Float, 0f, HeroState.MaxHealth);
            s.Hero.Stamina = Num.Clamp(hero["st"].Float, 0f, HeroState.MaxStamina);
            s.Hero.Tool = (ItemId)hero["tool"].Int;
            s.RestoreStation(hero["station"].IntOr(0));
            s.Hero.RespawnTimer = hero["respawn"].Float;
            s.Hero.Hunger = Num.Clamp(hero["hunger"].IntOr(0), 0, HeroState.Starving);
            // В прежних версиях герой не ел: первый завтрак — следующим утром.
            s.MealDay = hero["meal"].IntOr(root["day"]["n"].IntOr(1));
            s.HomelessNights = Math.Max(0, hero["homeless"].IntOr(0));
            int fx = 0;
            if (hero["fx"].Exists) foreach (var e in hero["fx"].Items)
            {
                float left = Num.Clamp(e.Float, 0f, 300f);
                switch (fx++) { case 0: s.Hero.Vigor = left; break; case 1: s.Hero.Wrath = left; break; case 2: s.Hero.Stone = left; break; case 3: s.Hero.Dragon = left; break; case 4: s.Hero.Guard = left; break; case 5: s.Hero.Mend = left; break; case 6: s.Hero.Rested = Num.Clamp(e.Float, 0f, GameSession.RestLasts(5)); break; }
            }
            s.Bag.Restore(ReadStacks(hero["bag"]));
            if (s.Hero.Tool != ItemId.None && s.Bag.Count(s.Hero.Tool) == 0) s.Hero.Tool = ItemId.None;

            // Конь появился в версии 0.3: в старых сохранениях он ещё ждёт в деревне.
            var steed = root["steed"];
            if (steed.Exists)
                s.Stud.All[0].Restore(new Vec2(steed["x"].Float, steed["z"].Float), steed["y"].Float, steed["yaw"].Float, steed["owned"].Bool, steed["ridden"].Bool && s.Hero.Alive, (SteedErrand)Num.Clamp(steed["errand"].Int, 0, 3));

            // Дикие лошади появились в 0.13: в старых сохранениях они заведутся сами.
            if (root["horses"].Exists)
            {
                foreach (var n in root["horses"].Items)
                {
                    int i = n["i"].Int;
                    if (i < 1 || i >= s.Stud.All.Count) continue;
                    var h = s.Stud.All[i];
                    h.Restore(new Vec2(n["x"].Float, n["z"].Float), n["y"].Float, n["yaw"].Float, n["owned"].Bool, n["ridden"].Bool && s.Hero.Alive && !s.Steed.Ridden, (SteedErrand)Num.Clamp(n["errand"].Int, 0, 3));
                    h.RestoreWild(n["trust"].FloatOr(0f), new Vec2(n["hx"].Float, n["hz"].Float), n["seen"].Bool);
                    if (h.Ridden) s.Stud.Choose(h);
                }
                s.Stud.Choose(s.Stud.All[Num.Clamp(root["mine"].IntOr(0), 0, s.Stud.All.Count - 1)]);
            }

            if (root["beasts"].Exists) foreach (var n in root["beasts"].Items) s.Wild.Restore(n["id"].Int, n["day"].IntOr(1), n["hp"].FloatOr(0f));

            var day = root["day"];
            var phase = (DayPhase)Num.Clamp(day["phase"].Int, 0, 3);
            // День мог стать короче или длиннее: партия продолжается в той же его части.
            float scale = phase == DayPhase.Day ? config.DayLength / MathF.Max(1f, day["len"].FloatOr(GameConfig.FormerDayLength)) : 1f;
            s.Cycle.Restore(phase, day["n"].Int, day["t"].Float * scale);
            var wave = root["wave"];
            // До версии 0.13 нападали каждую ночь: там отбито столько нападений, сколько прошло ночей.
            var raids = root["raids"];
            if (raids.Exists) s.Raids.Restore(raids["n"].Int, raids["day"].Int, raids["streak"].IntOr(0), (RaidKind)raids["kind"].IntOr(0), raids["force"].FloatOr(WaveTable.First), raids["hard"].Exists && raids["hard"].Bool);
            else s.Raids.Convert(s.Cycle.Day);
            if (wave["active"].Bool)
            {
                var raid = wave["force"].Exists ? new Raid(wave["night"].Int, (RaidKind)Num.Clamp(wave["kind"].IntOr(0), 0, 7), wave["force"].Float) : s.Raids.Next;
                s.Wave.Restore(raid, s.Seed, wave["spawned"].Int, wave["killed"].Int, Math.Max(wave["spawned"].Int, wave["total"].IntOr(0)));
            }
            int alive = 0;
            foreach (var n in root["enemies"].Items)
            {
                var type = (ZombieType)Num.Clamp(n["type"].Int, 1, ZombieDef.All.Length);
                s.RestoreEnemy(type, new Vec2(n["x"].Float, n["z"].Float), n["y"].Float, n["yaw"].Float, Num.Clamp(n["hp"].Float, 0.1f, ZombieDef.Get(type).Health * s.Wave.Raid.Toughness), n["id"].Int);
                alive++;
            }
            if (root["lairs"].Exists) foreach (var n in root["lairs"].Items)
            {
                List<ZombieType> rest = null;
                if (n["rest"].Exists) { rest = new List<ZombieType>(); foreach (var k in n["rest"].Items) if (rest.Count < 12) rest.Add((ZombieType)Num.Clamp(k.Int, 1, ZombieDef.All.Length)); }
                s.Lairs.Restore(n["id"].Str, n["day"].IntOr(0), n["times"].IntOr(0), rest);
            }
            var sky = root["sky"];
            if (sky.Exists)
            {
                s.Sky.Restore(sky["due"].IntOr(0), sky["next"].FloatOr(0f), sky["id"].IntOr(1), sky["last"].IntOr(0));
                var great = sky["great"];
                if (great.Exists) s.Sky.RestoreGreat(great["due"].Int, great["slain"].Bool, great["visits"].IntOr(0), great["coming"].Bool, great["omen"].IntOr(0));
                foreach (var n in sky["dragons"].Items) s.Sky.Restore(n["id"].Int, new Vec2(n["x"].Float, n["z"].Float), n["y"].Float, n["yaw"].Float, n["hp"].Float, n["most"].FloatOr(0f));
            }
            if (!sky.Exists || !sky["great"].Exists) s.Sky.ConvertGreat(s.Cycle.Day);
            if (s.Wave.Active && s.Wave.Alive != alive) throw new FormatException($"Сохранение повреждено: живых врагов {alive}, по счётчику {s.Wave.Alive}");
            s.RestoreCore((SessionStatus)Num.Clamp(root["status"].Int, 0, 2), root["kills"].Int, root["time"].Double, root["nextBuilding"].Int, root["nextEnemy"].Int, root["nextPile"].Int);
            s.RestoreResearch(root["research"].IntOr(0));
            if (root["trade"].Exists) ReadTrade(s, root["trade"]);
            return s;
        }

        // Торговля появилась в 0.13: в старых сохранениях королевства начинают с обычного запаса.
        static object Trade(GameSession s)
        {
            // Прочитанная партия ещё не вошла в карту, и города не построены: записи возвращаются как были.
            if (s.Realms.Packed.Count > 0) return s.Realms.Sealed;
            var realms = new List<object>();
            foreach (var r in s.Realms.All)
            {
                var stock = new List<object>();
                foreach (var kv in r.Stock) stock.Add(new List<object> { (int)kv.Key, kv.Value });
                realms.Add(new Map { ["i"] = r.Index, ["coins"] = r.Coins, ["standing"] = r.Standing, ["settlers"] = r.Settlers, ["stock"] = stock });
            }
            var caravans = new List<object>();
            foreach (var c in s.Realms.Caravans)
            {
                var goods = new List<object>();
                foreach (var kv in c.Goods) goods.Add(new[] { (int)kv.Key, kv.Value });
                caravans.Add(new Map
                {
                    ["id"] = c.Id, ["from"] = c.From.Index, ["to"] = c.To?.Index ?? -1, ["stage"] = (int)c.Stage, ["x"] = c.Position.X, ["z"] = c.Position.Z, ["yaw"] = c.Yaw, ["coins"] = c.Coins, ["wait"] = c.Wait, ["gift"] = c.Gift,
                    ["earned"] = c.Earned, ["goods"] = goods
                });
            }
            var book = new List<object>();
            foreach (var e in s.Book.Entries) book.Add(new Map { ["day"] = e.Day, ["n"] = e.Amount, ["why"] = e.Reason });
            var gifts = new List<object>();
            foreach (int g in s.Realms.LastGift) gifts.Add(g);
            return new Map
            {
                ["realms"] = realms, ["caravans"] = caravans, ["book"] = book, ["news"] = new List<string>(s.Realms.News), ["visit"] = s.Realms.LastVisit, ["barter"] = s.Realms.LastBarter, ["gifts"] = gifts, ["next"] = s.Realms.NextId
            };
        }

        static void ReadTrade(GameSession s, JsonNode n)
        {
            foreach (var e in n["book"].Items) s.Book.Entries.Add(new Ledger.Entry(e["day"].Int, e["n"].Int, e["why"].Str));
            foreach (var e in n["news"].Items) s.Realms.News.Add(e.Str);
            s.Realms.LastVisit = n["visit"].IntOr(0);
            s.Realms.LastBarter = n["barter"].IntOr(0);
            int g = 0;
            foreach (var e in n["gifts"].Items) if (g < s.Realms.LastGift.Length) s.Realms.LastGift[g++] = e.Int;
            s.Realms.RestoreNext(n["next"].IntOr(1));
            // Города известны только вместе с картой: запасы встанут на место, когда партия войдёт в неё.
            s.Realms.Sealed = n.Raw;
            s.Realms.Packed.Add(() =>
            {
                foreach (var e in n["realms"].Items)
                {
                    var r = s.Realms.Get(e["i"].Int);
                    if (r == null) continue;
                    r.Coins = MathF.Max(0f, e["coins"].Float);
                    r.Standing = Num.Clamp(e["standing"].Float, 0f, 100f);
                    r.Settlers = Num.Clamp(e["settlers"].Float, 0f, 9f);
                    foreach (var pair in e["stock"].Items)
                    {
                        var two = new List<float>(2);
                        foreach (var v in pair.Items) two.Add(v.Float);
                        if (two.Count == 2 && Items.IsKnown((ItemId)(int)two[0])) r.Restore((ItemId)(int)two[0], two[1]);
                    }
                }
                foreach (var e in n["caravans"].Items)
                {
                    var from = s.Realms.Get(e["from"].Int);
                    if (from == null) continue;
                    var c = new Caravan(e["id"].Int, from, s.Realms.Get(e["to"].Int)) { Stage = (CaravanStage)Num.Clamp(e["stage"].Int, 0, 2), Coins = Math.Max(0, e["coins"].Int), Wait = e["wait"].Float, Gift = e["gift"].Bool, Earned = e["earned"].IntOr(0) };
                    foreach (var stack in ReadStacks(e["goods"])) if (!stack.IsEmpty) c.Put(stack.Item, stack.Count);
                    c.Settle(new Vec2(e["x"].Float, e["z"].Float), e["yaw"].Float);
                    c.Elevation = s.Grid.Elevation(c.Position);
                    s.Realms.Restore(c);
                }
            });
        }

        static Map Sky(GameSession s)
        {
            var dragons = new List<object>();
            // Сбитый уже засчитан, улетающий больше не вернётся.
            foreach (var d in s.Sky.Dragons)
                if (d.Alive && !d.Omen && d.State != DragonState.Leave) dragons.Add(new Map { ["id"] = d.Id, ["x"] = d.Position.X, ["z"] = d.Position.Z, ["y"] = d.Elevation, ["yaw"] = d.Yaw, ["hp"] = d.Health, ["most"] = d.Most });
            s.Sky.Save(out int due, out float next, out int id, out int last);
            var g = s.Sky.Great;
            return new Map { ["great"] = new Map { ["due"] = g.due, ["slain"] = g.slain, ["visits"] = g.visits, ["coming"] = g.coming, ["omen"] = g.omened }, ["last"] = last, ["due"] = due, ["next"] = next, ["id"] = id, ["dragons"] = dragons };
        }

        static List<object> Slots(Inventory inventory) => Stacks(inventory.Snapshot());
        static List<object> Stacks(IEnumerable<ItemStack> stacks)
        {
            var list = new List<object>();
            foreach (var s in stacks) list.Add(new[] { (int)s.Item, s.Count });
            return list;
        }

        static List<ItemStack> ReadStacks(JsonNode node)
        {
            var list = new List<ItemStack>();
            foreach (var n in node.Items)
            {
                var pair = new List<int>(2);
                foreach (var v in n.Items) pair.Add(v.Int);
                if (pair.Count != 2) throw new FormatException("Сохранение: неверная стопка предметов");
                var item = (ItemId)pair[0];
                list.Add(pair[1] > 0 && Items.IsKnown(item) ? new ItemStack(item, pair[1]) : default);
            }
            return list;
        }
    }
}
