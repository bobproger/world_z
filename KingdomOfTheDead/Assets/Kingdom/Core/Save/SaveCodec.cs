using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    using Map = Dictionary<string, object>;

    /// <summary>
    /// Партия ⇄ текст. Пишется всё состояние по стабильным ID, поэтому загрузка не возвращает срубленные деревья и забранный лут.
    /// Версия схемы растёт при несовместимых изменениях; старые версии переводятся в Upgrade.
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
                    ["hp"] = b.Health, ["door"] = b.DoorOpen, ["items"] = b.Storage != null ? Slots(b.Storage) : null
                });
            var enemies = new List<object>();
            foreach (var e in s.Enemies)
                if (e.Alive) enemies.Add(new Map { ["id"] = e.Id, ["type"] = (int)e.Def.Type, ["x"] = e.Position.X, ["z"] = e.Position.Z, ["y"] = e.Elevation, ["yaw"] = e.Yaw, ["hp"] = e.Health });
            var harvest = new List<object>();
            foreach (var (id, state, damage) in s.Harvest.Entries()) harvest.Add(new Map { ["id"] = id.ToString(), ["s"] = (int)state, ["d"] = damage });
            var loot = new List<object>();
            foreach (var kv in s.Loot.Entries) loot.Add(new Map { ["id"] = kv.Key, ["left"] = Stacks(kv.Value) });
            var piles = new List<object>();
            foreach (var p in s.Piles) piles.Add(new Map { ["id"] = p.Id, ["x"] = p.Position.X, ["z"] = p.Position.Z, ["y"] = p.Elevation, ["items"] = Stacks(p.Items) });
            var h = s.Hero;
            return Json.Write(new Map
            {
                ["version"] = Version, ["seed"] = s.Seed, ["status"] = (int)s.Status, ["time"] = s.PlayTime, ["kills"] = s.Kills,
                ["nextBuilding"] = s.NextBuilding, ["nextEnemy"] = s.NextEnemy, ["nextPile"] = s.NextPile,
                ["day"] = new Map { ["n"] = s.Cycle.Day, ["phase"] = (int)s.Cycle.Phase, ["t"] = s.Cycle.PhaseTime },
                ["wave"] = new Map { ["active"] = s.Wave.Active, ["night"] = s.Wave.Night, ["spawned"] = s.Wave.Spawned, ["killed"] = s.Wave.Killed },
                ["hero"] = new Map
                {
                    ["x"] = h.Position.X, ["z"] = h.Position.Z, ["y"] = h.Elevation, ["yaw"] = h.Yaw, ["hp"] = h.Health, ["st"] = h.Stamina,
                    ["tool"] = (int)h.Tool, ["respawn"] = h.RespawnTimer, ["bag"] = Slots(s.Bag)
                },
                ["buildings"] = buildings, ["enemies"] = enemies, ["harvest"] = harvest, ["loot"] = loot, ["piles"] = piles,
                ["opened"] = new List<string>(s.Opened), ["map"] = s.Explored.Encode()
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
                var b = new Building(n["id"].Int, BuildingDef.Get(type), new Vec2(n["x"].Float, n["z"].Float), n["y"].Float, n["yaw"].Float) { DoorOpen = n["door"].Bool };
                b.Health = Num.Clamp(n["hp"].Float, 0.01f, b.Def.MaxHealth);
                if (b.Storage != null && n["items"].Exists) b.Storage.Restore(ReadStacks(n["items"]));
                s.RestoreBuilding(b);
            }
            foreach (var n in root["harvest"].Items)
            {
                if (!EntityId.TryParse(n["id"].Str, out var id)) throw new FormatException("Неизвестный объект карты " + n["id"].Str);
                s.Harvest.Restore(id, (HarvestState)Num.Clamp(n["s"].Int, 0, 2), n["d"].Float);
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

            var hero = root["hero"];
            s.Hero.Position = new Vec2(hero["x"].Float, hero["z"].Float);
            s.Hero.Elevation = hero["y"].Float;
            s.Hero.Yaw = hero["yaw"].Float;
            s.Hero.Health = Num.Clamp(hero["hp"].Float, 0f, HeroState.MaxHealth);
            s.Hero.Stamina = Num.Clamp(hero["st"].Float, 0f, HeroState.MaxStamina);
            s.Hero.Tool = (ItemId)hero["tool"].Int;
            s.Hero.RespawnTimer = hero["respawn"].Float;
            s.Bag.Restore(ReadStacks(hero["bag"]));
            if (s.Hero.Tool != ItemId.None && s.Bag.Count(s.Hero.Tool) == 0) s.Hero.Tool = ItemId.None;

            var day = root["day"];
            s.Cycle.Restore((DayPhase)Num.Clamp(day["phase"].Int, 0, 3), day["n"].Int, day["t"].Float);
            var wave = root["wave"];
            if (wave["active"].Bool) s.Wave.Restore(wave["night"].Int, s.Seed, wave["spawned"].Int, wave["killed"].Int);
            int alive = 0;
            foreach (var n in root["enemies"].Items)
            {
                var type = (ZombieType)Num.Clamp(n["type"].Int, 1, 6);
                s.RestoreEnemy(type, new Vec2(n["x"].Float, n["z"].Float), n["y"].Float, n["yaw"].Float, Num.Clamp(n["hp"].Float, 0.1f, ZombieDef.Get(type).Health), n["id"].Int);
                alive++;
            }
            if (s.Wave.Active && s.Wave.Alive != alive) throw new FormatException($"Сохранение повреждено: живых врагов {alive}, по счётчику {s.Wave.Alive}");
            s.RestoreCore((SessionStatus)Num.Clamp(root["status"].Int, 0, 2), root["kills"].Int, root["time"].Double, root["nextBuilding"].Int, root["nextEnemy"].Int, root["nextPile"].Int);
            return s;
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
