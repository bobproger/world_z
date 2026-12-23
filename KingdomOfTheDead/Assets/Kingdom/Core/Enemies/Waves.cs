using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Состав десяти ночей. По просьбе владельца игры мертвецов впятеро больше, чем было в ТЗ: в первую ночь приходят пятеро.</summary>
    public static class WaveTable
    {
        // Обычный, бегун, латник, мутант, рыцарь, король, тролль, огр
        static readonly int[][] Nights =
        {
            new[] { 5, 0, 0, 0, 0, 0 },
            new[] { 15, 0, 0, 0, 0, 0 },
            new[] { 20, 5, 0, 0, 0, 0 },
            new[] { 25, 10, 0, 0, 0, 0 },
            new[] { 25, 10, 5, 0, 0, 0 },
            new[] { 30, 15, 10, 0, 0, 0 },
            new[] { 30, 15, 10, 5, 0, 0 },
            new[] { 35, 20, 15, 4, 5, 0, 1, 0 },
            new[] { 40, 20, 15, 7, 10, 0, 2, 1 },
            new[] { 40, 25, 20, 5, 10, 5, 3, 2 }
        };

        public const int Goal = 10;

        /// <summary>Очередь выхода: слабые раньше, сильные ближе к концу, король последним. Порядок зависит только от seed.</summary>
        public static List<ZombieType> Compose(int night, int seed)
        {
            var counts = Nights[Num.Clamp(night, 1, Goal) - 1];
            int extra = Math.Max(0, night - Goal);
            var rng = Rng.For(seed, "wave", night);
            var order = new List<(float key, ZombieType type)>();
            for (int t = 0; t < counts.Length; t++)
                for (int i = 0; i < counts[t] + (extra > 0 && counts[t] > 0 ? extra : 0); i++)
                    order.Add((t == 5 ? 10f + i : rng.NextFloat() + (t < 6 ? t * 0.18f : 0.75f), (ZombieType)(t + 1)));
            order.Sort((a, b) => a.key.CompareTo(b.key));
            var list = new List<ZombieType>(order.Count);
            foreach (var o in order) list.Add(o.type);
            return list;
        }

        public static float SpawnInterval(int night) => Num.Clamp(2.6f - night * 0.17f, 0.8f, 2.6f);

        /// <summary>Первые ночи спокойнее. С третьей — группы, между которыми короткая передышка.</summary>
        public static int PulseSize(int night) => night < 3 ? 1 : night < 6 ? 3 : night < 9 ? 4 : 5;

        /// <summary>Следующая задержка после spawned-го зомби (счёт с единицы).
        /// Очередь видов и её seed не меняются, поэтому старые сохранения продолжают ту же волну.</summary>
        public static float PulseInterval(int night, int spawned)
        {
            if (night < 3) return SpawnInterval(night);
            int group = PulseSize(night);
            if (spawned % group != 0) return night < 6 ? 1.05f : 0.75f;
            return night < 6 ? 5.2f : night < 9 ? 4.6f : 4.0f;
        }

        /// <summary>Улучшенная башня знает, что осадные типы опаснее рядовых.
        /// Дальность проверяется отдельно; значение ниже — более выгодная цель.</summary>
        public static float TowerPriority(float distanceSquared, ZombieType type, int level)
        {
            if (level <= 1) return distanceSquared;
            float weight = type == ZombieType.King ? 2.0f : type == ZombieType.Ogre ? 1.95f : type == ZombieType.Troll ? 1.85f : type == ZombieType.Mutant ? 1.75f
                : type == ZombieType.Knight ? 1.45f : type == ZombieType.Armored ? 1.15f : 1f;
            return distanceSquared / (weight * weight);
        }

        /// <summary>Улучшенная башня выпускает стрелы немного чаще.</summary>
        public static float TowerInterval(float baseInterval, int level) => baseInterval / (1f + 0.22f * (Num.Clamp(level, 1, 3) - 1));

        /// <summary>С трёх сторон с первой же ночи, с седьмой — с четырёх.</summary>
        public static int Fronts(int night) => night < 7 ? 3 : 4;

        /// <summary>Зерно меняет направления; группа идёт одним фронтом, следующая — другим. Порядок видов остаётся прежним.</summary>
        public static float FrontYaw(int seed, int night, int index)
        {
            int fronts = Fronts(night);
            var rng = Rng.For(seed, "wave-front", night);
            int group = Math.Max(0, index - 1) / PulseSize(night);
            return rng.Range(0f, 360f) + (group % fronts) * (360f / fronts);
        }
    }

    /// <summary>Выпускает волну порциями и точно знает, когда упал последний зомби.</summary>
    public sealed class WaveDirector
    {
        readonly List<ZombieType> _queue = new List<ZombieType>();
        float _timer;
        public int Night { get; private set; }
        public int Total { get; private set; }
        public int Spawned { get; private set; }
        public int Killed { get; private set; }
        /// <summary>Столько мертвецов на острове сразу: остальные выходят, когда падают первые. Больше не тянут слабые телефоны.</summary>
        public const int ActiveLimit = 30;
        public int MaxAlive = ActiveLimit;
        public int Alive => Spawned - Killed;
        public int Remaining => Total - Killed;
        public bool Active { get; private set; }
        public bool Cleared => Active && Killed >= Total;

        public void Begin(int night, int seed)
        {
            _queue.Clear();
            _queue.AddRange(WaveTable.Compose(night, seed));
            Night = night; Total = _queue.Count; Spawned = Killed = 0; Active = true;
            _timer = 3f;
        }

        public bool TryNext(float dt, out ZombieType type)
        {
            type = default;
            if (!Active || Spawned >= Total) return false;
            _timer -= dt;
            if (_timer > 0f || Alive >= Num.Clamp(MaxAlive, 1, ActiveLimit)) return false;
            // Финал — последовательные поединки с королями. Все пять остаются в очереди,
            // но очередной босс не выходит, пока не уничтожена предыдущая группа.
            if (_queue[Spawned] == ZombieType.King && Alive > 0) return false;
            type = _queue[Spawned++];
            _timer = WaveTable.PulseInterval(Night, Spawned);
            return true;
        }

        /// <summary>Место не нашлось: вернуть зомби в очередь, а не потерять его.</summary>
        public void Postpone() { Spawned--; _timer = 0.5f; }
        public void OnKilled()
        {
            if (Killed >= Spawned) return;
            Killed++;
            if (Alive == 0 && Spawned < Total && _queue[Spawned] == ZombieType.King)
                _timer = MathF.Max(_timer, 5f);
        }
        public void End() { Active = false; }

        public void Restore(int night, int seed, int spawned, int killed)
        {
            Begin(night, seed);
            Spawned = Num.Clamp(spawned, 0, Total);
            Killed = Num.Clamp(killed, 0, Spawned);
        }
    }

    public static class SpawnPlanner
    {
        public const float MinRadius = 40f, MaxRadius = 56f, HeroClearance = 24f;
        const int Attempts = 96;

        /// <summary>
        /// Точка появления вокруг центра обороны: суша с пешим маршрутом, не на глазах у героя и не внутри построек.
        /// retry — сколько раз подряд место не нашлось: каждая попытка берёт новые точки и кольцо шире, поэтому ночь не зависает.
        /// </summary>
        public static bool TryPick(int seed, int night, int index, int retry, Vec2 center, Vec2 hero, PlanningGrid grid, IReadOnlyList<Building> buildings, out Vec2 position, IReadOnlyList<Companion> friends = null)
        {
            var rng = Rng.For(seed, "spawn", night * 100000 + index * 100 + retry % 100);
            float widen = Math.Min(retry, 12) * 6f;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                float radius = rng.Range(MinRadius - Math.Min(widen * 0.5f, 12f), MaxRadius + widen);
                // Первые попытки — из направления группы; дальше полный круг.
                // Море, высокие склоны и здания никогда не запирают волну в одном секторе.
                float yaw = attempt < 36
                    ? WaveTable.FrontYaw(seed, night, index) + rng.Range(-38f, 38f)
                    : rng.Range(0f, 360f);
                position = center + Vec2.FromYaw(yaw) * radius;
                if (!PlanningGrid.InBounds(position) || !grid.IsRoute(position) || grid.NearWater(position) || grid.SlopeDegrees(position) > 32f) continue;
                if (Vec2.Distance(position, hero) < HeroClearance) continue;
                bool blocked = false;
                if (friends != null) foreach (var f in friends) if (f.Alive && Vec2.Distance(position, f.Position) < HeroClearance) { blocked = true; break; }
                foreach (var b in buildings) if (b.IsAlive && b.Footprint.Distance(position) < 3f) { blocked = true; break; }
                if (!blocked) return true;
            }
            position = default;
            return false;
        }
    }
}
