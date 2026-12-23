using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Состав десяти ночей. По просьбе владельца игры мертвецов впятеро больше, чем было в ТЗ: в первую ночь приходят пятеро.</summary>
    public static class WaveTable
    {
        // Обычный, бегун, латник, мутант, рыцарь, король
        static readonly int[][] Nights =
        {
            new[] { 5, 0, 0, 0, 0, 0 },
            new[] { 15, 0, 0, 0, 0, 0 },
            new[] { 20, 5, 0, 0, 0, 0 },
            new[] { 25, 10, 0, 0, 0, 0 },
            new[] { 25, 10, 5, 0, 0, 0 },
            new[] { 30, 15, 10, 0, 0, 0 },
            new[] { 30, 15, 10, 5, 0, 0 },
            new[] { 35, 20, 15, 5, 5, 0 },
            new[] { 40, 20, 15, 10, 10, 0 },
            new[] { 40, 25, 20, 10, 10, 5 }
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
                    order.Add((t == 5 ? 10f + i : rng.NextFloat() + t * 0.18f, (ZombieType)(t + 1)));
            order.Sort((a, b) => a.key.CompareTo(b.key));
            var list = new List<ZombieType>(order.Count);
            foreach (var o in order) list.Add(o.type);
            return list;
        }

        public static float SpawnInterval(int night) => Num.Clamp(2.6f - night * 0.17f, 0.8f, 2.6f);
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
        public int MaxAlive = 30;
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
            if (_timer > 0f || Alive >= MaxAlive) return false;
            type = _queue[Spawned++];
            _timer = WaveTable.SpawnInterval(Night);
            return true;
        }

        /// <summary>Место не нашлось: вернуть зомби в очередь, а не потерять его.</summary>
        public void Postpone() { Spawned--; _timer = 0.5f; }
        public void OnKilled() { if (Killed < Spawned) Killed++; }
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
                position = center + Vec2.FromYaw(rng.Range(0f, 360f)) * radius;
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
