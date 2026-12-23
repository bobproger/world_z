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
        public readonly ItemStack Yield;
        public readonly float HealthLeft01;
        public HarvestResult(bool hit, bool finished, HarvestState state, ItemStack yield, float left)
        { Hit = hit; Finished = finished; State = state; Yield = yield; HealthLeft01 = left; }
    }

    /// <summary>
    /// Рубка деревьев, корчёвка пней и добыча камня по стабильным ID.
    /// Дерево: целое → срублено (пень) → убрано. Камень: целый → убран.
    /// </summary>
    public sealed class HarvestLedger
    {
        sealed class Entry { public HarvestState State; public float Damage; }
        readonly Dictionary<ulong, Entry> _entries = new Dictionary<ulong, Entry>();

        public static float TreeHealth(string species, float scale)
        {
            float hp;
            switch (species)
            {
                case "ElderOak": hp = 160; break;
                case "HighlandFir": hp = 130; break;
                case "StreamAlder": hp = 110; break;
                default: hp = 60; break;
            }
            return hp * scale;
        }

        public static int TreeWood(string species, float scale)
        {
            int n = species == "ElderOak" ? 14 : species == "HighlandFir" ? 11 : species == "StreamAlder" ? 9 : 5;
            return Math.Max(3, (int)MathF.Round(n * scale));
        }

        public const float StumpHealth = 45f;
        public static float RockHealth(float scale) => 40f + 45f * scale;
        public static int RockStone(float scale) => Math.Max(2, (int)MathF.Round(5f * scale));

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

        /// <summary>Меч рубит втрое медленнее топора (ТЗ: «медленнее, чем топором»), камень быстро берёт только кирка.</summary>
        public static float DamageTo(bool rock, Tool tool)
        {
            if (rock) return tool == Tool.Pickaxe ? 28f : tool == Tool.Axe ? 7f : 9f;
            return tool == Tool.Axe ? 28f : tool == Tool.Pickaxe ? 8f : 9.5f;
        }

        public HarvestState StateOf(EntityId id) => _entries.TryGetValue(id.Key, out var e) ? e.State : HarvestState.Intact;
        public bool HasChanges(EntityId id) => _entries.ContainsKey(id.Key);

        public HarvestResult HitTree(EntityId id, string species, float scale, Tool tool) => HitTree(id, species, scale, DamageTo(false, tool));

        public HarvestResult HitTree(EntityId id, string species, float scale, float damage)
        {
            var e = Get(id);
            if (e.State == HarvestState.Removed) return default;
            bool stump = e.State == HarvestState.Felled;
            float max = stump ? StumpHealth : TreeHealth(species, scale);
            e.Damage += damage;
            if (e.Damage < max) return new HarvestResult(true, false, e.State, default, 1f - e.Damage / max);
            e.Damage = 0;
            e.State = stump ? HarvestState.Removed : HarvestState.Felled;
            return new HarvestResult(true, true, e.State, new ItemStack(ItemId.Wood, stump ? 2 : TreeWood(species, scale)), 0f);
        }

        public HarvestResult HitRock(EntityId id, float scale, Tool tool)
        {
            var e = Get(id);
            if (e.State == HarvestState.Removed) return default;
            float max = RockHealth(scale);
            e.Damage += DamageTo(true, tool);
            if (e.Damage < max) return new HarvestResult(true, false, e.State, default, 1f - e.Damage / max);
            e.Damage = 0;
            e.State = HarvestState.Removed;
            return new HarvestResult(true, true, e.State, new ItemStack(ItemId.Stone, RockStone(scale)), 0f);
        }

        Entry Get(EntityId id)
        {
            if (!_entries.TryGetValue(id.Key, out var e)) _entries[id.Key] = e = new Entry();
            return e;
        }

        public IEnumerable<(EntityId id, HarvestState state, float damage)> Entries()
        {
            foreach (var kv in _entries)
                yield return (new EntityId((byte)(kv.Key >> 32), (uint)kv.Key), kv.Value.State, kv.Value.Damage);
        }

        public void Restore(EntityId id, HarvestState state, float damage) => _entries[id.Key] = new Entry { State = state, Damage = damage };
        public void Clear() => _entries.Clear();
        public int ChangedCount => _entries.Count;
    }
}
