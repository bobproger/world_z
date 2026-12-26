using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Состав нападений. Сила войска измеряется в обычных мертвецах и делится между видами: чем дальше, тем больше сильных.
    /// Номер нападения — не номер ночи: ночи бывают тихими, см. RaidCalendar. Числа подобраны по ста партиям CampaignTests.
    /// </summary>
    public static class WaveTable
    {
        /// <summary>Столько нападений отбить до победы.</summary>
        public const int Goal = 12;
        /// <summary>Сила первого нападения.</summary>
        internal static float First = 10f;
        /// <summary>С пятого нападения мертвецы крепнут: во столько раз больше их здоровье.</summary>
        public static float Toughness(int level) => 1f + ToughStep * Late(level);
        /// <summary>И бьют сильнее: по людям и по стенам.</summary>
        public static float Fury(int level) => 1f + FuryStep * Late(level);
        static float Late(int level) => MathF.Pow(Math.Max(0, Math.Min(level, Goal + 8) - 4), 1.2f);
        internal static float ToughStep = 0.15f, FuryStep = 0.045f;

        // Обычный, бегун, латник, мутант, рыцарь, король, тролль, огр
        /// <summary>Скольких обычных стоит один такой.</summary>
        static readonly float[] Worth = { 1f, 1.05f, 1.9f, 4.2f, 3.2f, 11f, 6.5f, 8.5f };
        /// <summary>С какого нападения выходят и какую долю войска занимают.</summary>
        static readonly (int From, float Share)[] Ranks = { (1, 1f), (2, 0.42f), (3, 0.5f), (5, 0.34f), (6, 0.6f), (10, 0.35f), (7, 0.3f), (9, 0.34f) };
        public static float WorthOf(ZombieType type) => Worth[(int)type - 1];

        /// <summary>Во сколько раз больше обычного такого вида в особом нападении.</summary>
        static float Favour(RaidKind kind, int type)
        {
            switch (kind)
            {
                case RaidKind.Horde: return type <= 1 ? 2.2f : 0.6f;
                case RaidKind.Runners: return type == 1 ? 9f : 0.5f;
                case RaidKind.Knights: return type == 4 ? 5f : type == 2 ? 2f : 0.4f;
                case RaidKind.Giants: return type == 6 || type == 7 ? 4f : type == 3 ? 2f : 0.5f;
                case RaidKind.Kings: return type == 5 ? 2.4f : 1f;
                default: return 1f;
            }
        }

        /// <summary>Очередь выхода: слабые раньше, сильные ближе к концу, король последним. Порядок зависит только от зерна и нападения.</summary>
        public static List<ZombieType> Compose(in Raid raid, int seed)
        {
            var rng = Rng.For(seed, "wave", raid.Level);
            // Закалённых меньше: они стоят дороже. Общее же закаливание с пятого нападения идёт сверх числа.
            float budget = raid.Strength / (raid.Kind == RaidKind.Hardened ? 1.5f : 1f), sum = 0f;
            var share = new float[Worth.Length];
            for (int t = 0; t < share.Length; t++)
            {
                float vary = rng.Range(0.75f, 1.25f);
                bool open = raid.Level >= Ranks[t].From || raid.Kind == RaidKind.Runners && t == 1 || raid.Kind == RaidKind.Knights && t == 4 || raid.Kind == RaidKind.Kings && t == 5;
                if (!open) continue;
                // Новый вид сначала редок и входит в силу за четыре нападения.
                float settled = t == 0 ? MathF.Max(0.55f, 1f - 0.04f * raid.Level) : Num.Clamp01(0.4f + 0.15f * (raid.Level - Ranks[t].From));
                sum += share[t] = Ranks[t].Share * settled * vary * Favour(raid.Kind, t);
            }
            var counts = new int[Worth.Length];
            float left = budget;
            for (int t = share.Length - 1; t > 0; t--)
            {
                // Дробную часть решает зерно: в слабом войске великан появляется не каждый раз, но появляется.
                int n = (int)(budget * share[t] / sum / Worth[t] + (t == 5 && raid.Kind == RaidKind.Kings ? 0.99f : rng.NextFloat()));
                counts[t] = Math.Min(n, Math.Max(t == 5 && raid.Kind == RaidKind.Kings ? 1 : 0, (int)(left / Worth[t] + 0.3f)));
                left -= counts[t] * Worth[t];
            }
            counts[0] = Math.Max(raid.Level < 3 ? 1 : 0, (int)MathF.Round(left));
            var order = new List<(float key, ZombieType type)>();
            for (int t = 0; t < counts.Length; t++)
                for (int i = 0; i < counts[t]; i++)
                    order.Add((t == 5 ? 10f + i : rng.NextFloat() + (t < 6 ? t * 0.18f : 0.75f), (ZombieType)(t + 1)));
            order.Sort((a, b) => a.key.CompareTo(b.key));
            var list = new List<ZombieType>(order.Count);
            foreach (var o in order) list.Add(o.type);
            return list;
        }

        /// <summary>Обычное нападение такого номера.</summary>
        public static List<ZombieType> Compose(int level, int seed) => Compose(Raid.Usual(level), seed);

        public static float SpawnInterval(int night) => Num.Clamp(2.6f - night * 0.17f, 0.8f, 2.6f);

        /// <summary>Первые нападения спокойнее. С третьего — группы, между которыми короткая передышка.</summary>
        public static int PulseSize(int night) => night < 3 ? 1 : night < 6 ? 3 : night < 9 ? 4 : night < 11 ? 5 : 6;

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
        public static float TowerInterval(float baseInterval, int level) => baseInterval / (1f + 0.22f * (Levels.Rank(level) - 1f));

        /// <summary>С трёх сторон с первого же нападения, с седьмого — с четырёх.</summary>
        public static int Fronts(int night) => night < 7 ? 3 : 4;

        /// <summary>Зерно меняет направления; группа идёт одним фронтом, следующая — другим. Порядок видов остаётся прежним.</summary>
        public static float FrontYaw(int seed, int night, int index)
        {
            int fronts = Fronts(night);
            var rng = Rng.For(seed, "wave-front", night);
            int group = Math.Max(0, index - 1) / PulseSize(night);
            return rng.Range(0f, 360f) + (group % fronts) * (360f / fronts);
        }

        /// <summary>С какой стороны от сердца придут: side от нуля до Fronts.</summary>
        public static float SideYaw(int seed, int night, int side) => FrontYaw(seed, night, 1 + side * PulseSize(night));
    }

    /// <summary>Выпускает волну порциями и точно знает, когда упал последний зомби.</summary>
    public sealed class WaveDirector
    {
        readonly List<ZombieType> _queue = new List<ZombieType>();
        float _timer;
        public Raid Raid { get; private set; } = Raid.Usual(1);
        /// <summary>Которое это нападение по счёту.</summary>
        public int Level => Raid.Level;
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

        public void Begin(in Raid raid, int seed)
        {
            _queue.Clear();
            _queue.AddRange(WaveTable.Compose(raid, seed));
            Raid = raid; Total = _queue.Count; Spawned = Killed = 0; Active = true;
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
            _timer = WaveTable.PulseInterval(Level, Spawned);
            return true;
        }

        /// <summary>Место не нашлось: вернуть зомби в очередь, а не потерять его.</summary>
        /// <summary>Этот мертвец отстал и ушёл с острова: выйдет снова в другом месте. Состав волны не меняется.</summary>
        internal void Recall(ZombieType type)
        {
            if (Alive <= 0) return;
            _queue[--Spawned] = type;
            _timer = MathF.Min(MathF.Max(_timer, 0.5f), 2f);
        }
        public void Postpone() { Spawned--; _timer = 0.5f; }
        public void OnKilled()
        {
            if (Killed >= Spawned) return;
            Killed++;
            if (Alive == 0 && Spawned < Total && _queue[Spawned] == ZombieType.King)
                _timer = MathF.Max(_timer, 5f);
        }
        public void End() { Active = false; }

        public void Begin(int level, int seed) => Begin(Raid.Usual(level), seed);

        /// <summary>total — сколько их было всего. В сохранениях прежних версий состав другой: кто уже вышел, тех больше не меняют, остальных добирают.</summary>
        public void Restore(in Raid raid, int seed, int spawned, int killed, int total = 0)
        {
            Begin(raid, seed);
            while (_queue.Count < Math.Min(total, 400)) _queue.Insert(0, ZombieType.Ordinary);
            Total = _queue.Count;
            Spawned = Num.Clamp(spawned, 0, Total);
            Killed = Num.Clamp(killed, 0, Spawned);
        }
        public void Restore(int level, int seed, int spawned, int killed) => Restore(Raid.Usual(level), seed, spawned, killed);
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
