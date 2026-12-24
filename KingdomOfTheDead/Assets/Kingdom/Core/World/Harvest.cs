using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    public enum Tool { Sword = 0, Axe = 1, Pickaxe = 2 }

    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum HarvestState { Intact = 0, Felled = 1, Removed = 2 }

    public readonly struct HarvestResult
    {
        public readonly bool Hit, Finished;
        public readonly HarvestState State;
        /// <summary>Что дал именно этот удар: щепа и осколки идут с каждого, остальное — с последним.</summary>
        public readonly ItemStack Yield;
        /// <summary>Доля сделанной работы до удара и после него, 0–1.</summary>
        public readonly float Before, After;
        /// <summary>Сколько ещё таких ударов нужно.</summary>
        public readonly int HitsLeft;
        public HarvestResult(bool finished, HarvestState state, ItemStack yield, float before, float after, int left)
        { Hit = true; Finished = finished; State = state; Yield = yield; Before = before; After = after; HitsLeft = left; }
    }

    /// <summary>
    /// Рубка деревьев, корчёвка пней и добыча камня по стабильным ID. Дерево: целое → срублено (пень) → убрано. Камень: целый → убран.
    /// Всё считается от настоящего радиуса: тонкое падает с трёх-четырёх ударов меча, толстое держится втрое-вчетверо дольше, но и дров в нём впятеро больше.
    /// </summary>
    public sealed class HarvestLedger
    {
        sealed class Entry { public HarvestState State; public float Damage, Age, Yaw; }
        readonly Dictionary<ulong, Entry> _entries = new Dictionary<ulong, Entry>();

        /// <summary>radius — радиус ствола у реза, м: от 0,19 у молодой ели до 0,85 у старого дуба.</summary>
        public static float TreeHealth(float radius) => 2f + 145f * radius;
        /// <summary>Молодая ель даёт десяток, старый дуб — больше шести десятков.</summary>
        public static int TreeWood(float radius) => (int)MathF.Round(5f + 75f * MathF.Pow(radius, 1.7f));
        /// <summary>Столько добавляет лесной двор за каждое срубленное рядом дерево.</summary>
        public const int CampBonus = 5;
        public static float StumpHealth(float radius) => 14f + 45f * radius;
        public static int StumpWood(float radius) => (int)MathF.Round(2f + 6f * radius);
        /// <summary>size — радиус камня, м: от булыжника 0,2 до валуна 3,5.</summary>
        public static float RockHealth(float size) => 18f + 40f * size + 12f * size * size;
        public static int RockStone(float size) => (int)MathF.Round(1f + 5f * size + 2f * size * size);
        /// <summary>Эта часть дров набирается щепой ещё до валки, остальное даёт упавший ствол.</summary>
        public const float Chips = 0.6f;
        /// <summary>Сколько секунд стоит пень, если его не выкорчевать.</summary>
        public const float StumpLife = 180f;

        /// <summary>Доля камней с железной жилой. Без них железо на острове кончилось бы: в вещах его около двадцати штук на партию.</summary>
        public const float OreChance = 0.35f;
        /// <summary>
        /// Сколько железа в этом камне. Достаёт его только кирка. Зависит от зерна партии и ID, поэтому перезагрузкой другой исход не получить.
        /// </summary>
        public static int RockIron(int seed, EntityId id, Tool tool)
        {
            if (tool != Tool.Pickaxe) return 0;
            var rng = Rng.For(seed, id.ToString(), 0x0F3);
            return rng.Chance(OreChance) ? rng.RangeInclusive(1, 2) : 0;
        }

        /// <summary>Урон за удар. Меч рубит и дерево, и камень, но медленнее всего (ТЗ: «медленнее, чем топором»).</summary>
        public static float DamageTo(bool rock, ItemId tool)
        {
            switch (tool)
            {
                case ItemId.Axe: return rock ? 9f : 30f;
                case ItemId.StoneAxe: return rock ? 8f : 18f;
                case ItemId.Pickaxe: return rock ? 30f : 9f;
                case ItemId.StonePickaxe: return rock ? 19f : 8f;
                default: return 10f;
            }
        }

        public HarvestState StateOf(EntityId id) => _entries.TryGetValue(id.Key, out var e) ? e.State : HarvestState.Intact;
        public float DamageOf(EntityId id) => _entries.TryGetValue(id.Key, out var e) ? e.Damage : 0f;
        public bool HasChanges(EntityId id) => _entries.ContainsKey(id.Key);
        /// <summary>Доля уже сделанной работы: с неё продолжается начатая зарубка.</summary>
        public float WorkDone(EntityId id, bool rock, float radius)
        {
            if (!_entries.TryGetValue(id.Key, out var e) || e.State == HarvestState.Removed) return 0f;
            return Num.Clamp01(e.Damage / (rock ? RockHealth(radius) : e.State == HarvestState.Felled ? StumpHealth(radius) : TreeHealth(radius)));
        }

        /// <summary>Куда обращена начатая зарубка, градусы: после загрузки она на том же месте.</summary>
        public void Mark(EntityId id, float yaw) { if (_entries.TryGetValue(id.Key, out var e)) e.Yaw = yaw; }
        public float NotchYaw(EntityId id) => _entries.TryGetValue(id.Key, out var e) ? e.Yaw : 0f;

        public HarvestResult HitTree(EntityId id, float radius, float damage)
        {
            var e = Get(id);
            if (e.State == HarvestState.Removed) return default;
            bool stump = e.State == HarvestState.Felled;
            return Hit(e, damage, stump ? StumpHealth(radius) : TreeHealth(radius), ItemId.Wood, stump ? StumpWood(radius) : TreeWood(radius), stump ? 1f : Chips, stump ? HarvestState.Removed : HarvestState.Felled);
        }

        public HarvestResult HitRock(EntityId id, float size, float damage)
        {
            var e = Get(id);
            return e.State == HarvestState.Removed ? default : Hit(e, damage, RockHealth(size), ItemId.Stone, RockStone(size), 1f, HarvestState.Removed);
        }

        /// <summary>share — какая часть добычи идёт с каждого удара; остаток выдаёт последний. Сумма от способа не зависит.</summary>
        static HarvestResult Hit(Entry e, float damage, float health, ItemId item, int total, float share, HarvestState next)
        {
            int Given(float done) => (int)MathF.Floor(total * share * done + 1e-3f);
            float before = Num.Clamp01(e.Damage / health);
            e.Damage += damage;
            if (e.Damage < health - 1e-3f)
            {
                float after = e.Damage / health;
                return new HarvestResult(false, e.State, new ItemStack(item, Given(after) - Given(before)), before, after, (int)MathF.Ceiling((health - e.Damage) / damage - 1e-3f));
            }
            e.Damage = 0f;
            e.Age = 0f;
            e.State = next;
            return new HarvestResult(true, next, new ItemStack(item, total - Given(before)), before, 1f, 0);
        }

        /// <summary>Пни стареют. gone получает те, что истлели за этот шаг.</summary>
        public void Tick(float dt, List<EntityId> gone)
        {
            foreach (var kv in _entries)
            {
                var e = kv.Value;
                if (e.State != HarvestState.Felled) continue;
                e.Age += dt;
                if (e.Age < StumpLife) continue;
                e.State = HarvestState.Removed;
                e.Damage = 0f;
                gone.Add(IdOf(kv.Key));
            }
        }

        Entry Get(EntityId id)
        {
            if (!_entries.TryGetValue(id.Key, out var e)) _entries[id.Key] = e = new Entry();
            return e;
        }

        static EntityId IdOf(ulong key) => new EntityId((byte)(key >> 32), (uint)key);

        public IEnumerable<(EntityId id, HarvestState state, float damage, float age, float yaw)> Entries()
        {
            foreach (var kv in _entries) yield return (IdOf(kv.Key), kv.Value.State, kv.Value.Damage, kv.Value.Age, kv.Value.Yaw);
        }

        public void Restore(EntityId id, HarvestState state, float damage, float age, float yaw) => _entries[id.Key] = new Entry { State = state, Damage = damage, Age = age, Yaw = yaw };
        public void Clear() => _entries.Clear();
        public int ChangedCount => _entries.Count;
    }
}
