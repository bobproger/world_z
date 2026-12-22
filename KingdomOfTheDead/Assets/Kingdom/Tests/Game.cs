using Kotd.Core;
using NUnit.Framework;

[assembly: LevelOfParallelism(3)]

namespace Kotd.Tests
{
    /// <summary>Быстрая подготовка партии к нужному моменту.</summary>
    static class Game
    {
        public static GameSession New(int seed = 7, GameConfig config = null)
        {
            var map = TestMap.Shared;
            var s = new GameSession(config ?? new GameConfig(), seed, map.Grid) { StartPosition = map.Start.Position };
            s.Hero.Position = map.Start.Position;
            s.Hero.Elevation = map.Start.Elevation;
            return s;
        }

        public static void ToNight(GameSession s)
        {
            s.Cycle.SkipTo(0.01f);
            for (int i = 0; i < 10 && s.Cycle.Phase != DayPhase.Night; i++) s.Tick(0.02f);
        }

        /// <summary>Ждёт выхода первого врага волны и при необходимости подменяет вид (для проверки отдельных врагов).</summary>
        public static Enemy SpawnFirst(GameSession s, ZombieType type = ZombieType.Ordinary)
        {
            for (int i = 0; i < 2000 && s.Enemies.Count == 0; i++) s.Tick(0.05f);
            var e = s.Enemies[0];
            if (type == ZombieType.Ordinary) return e;
            var def = ZombieDef.Get(type);
            s.Enemies[0] = new Enemy { Id = e.Id, Def = def, Health = def.Health, Position = e.Position, Elevation = e.Elevation, Yaw = e.Yaw, Brain = new ZombieBrain(def, 1) };
            return s.Enemies[0];
        }

        public static Building Heart(GameSession s, MapData map, int camp = 0)
        {
            s.Bag.Add(ItemId.Wood, 12); s.Bag.Add(ItemId.Stone, 6);
            return s.Build(BuildingDef.Get(BuildingType.Heart), map.Camps[camp].Position, 0, map, out _);
        }
    }
}
