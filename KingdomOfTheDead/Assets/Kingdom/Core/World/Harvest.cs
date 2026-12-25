using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    public enum Tool { Sword = 0, Axe = 1, Pickaxe = 2 }

    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum HarvestState { Intact = 0, Felled = 1, Removed = 2, Growing = 3 }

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
        sealed class Entry { public HarvestState State; public float Damage, Age, Yaw, Size = 1f, Retry; public Vec2? At; }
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
        /// <summary>Лес отрастает: через четыре минуты после пня на том же месте росток, ещё через два игровых дня — взрослое дерево.</summary>
        public const float SproutAfter = 240f, GrowTime = 1560f;
        /// <summary>Тоньше этой доли дерево — росток: его не рубят, об него не спотыкаются, на его месте можно строить.</summary>
        public const float Firm = 0.3f;
        const float Seedling = 0.09f;
        const int Steps = 24;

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

        /// <summary>Для правил растущее дерево — это либо пустое место (росток), либо обычное дерево, только меньше.</summary>
        public HarvestState StateOf(EntityId id) => !_entries.TryGetValue(id.Key, out var e) ? HarvestState.Intact : e.State != HarvestState.Growing ? e.State : e.Size < Firm ? HarvestState.Removed : HarvestState.Intact;
        /// <summary>Какой величины дерево сейчас: 1 — взрослое. Пень помнит, каким срубили.</summary>
        public float SizeOf(EntityId id) => _entries.TryGetValue(id.Key, out var e) ? e.Size : 1f;
        public bool Growing(EntityId id) => _entries.TryGetValue(id.Key, out var e) && e.State == HarvestState.Growing;
        /// <summary>Есть ли изменённые деревья вообще: без них размеры не спрашивают.</summary>
        public bool AnySmall { get; private set; }
        /// <summary>Где стояло срубленное: по этому месту потом видно, не построили ли тут что-нибудь.</summary>
        public void Root(EntityId id, Vec2 at) { if (_entries.TryGetValue(id.Key, out var e)) e.At = at; }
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
            if (e.State == HarvestState.Removed || e.State == HarvestState.Growing && e.Size < Firm) return default;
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
            if (next == HarvestState.Removed) e.Size = 1f;
            return new HarvestResult(true, next, new ItemStack(item, total - Given(before)), before, 1f, 0);
        }

        /// <summary>
        /// Пни стареют, на их месте поднимается новое дерево. gone получает те, что истлели за этот шаг, grown — подросшие.
        /// taken отвечает, занято ли место постройкой, crowded — стоит ли там кто-нибудь: ствол не вырастет в человеке.
        /// </summary>
        public void Tick(float dt, List<EntityId> gone, List<EntityId> grown = null, Func<Vec2, bool> taken = null, Func<Vec2, bool> crowded = null)
        {
            _searches = 4;
            foreach (var kv in _entries)
            {
                var e = kv.Value;
                if (grown != null && (byte)(kv.Key >> 32) == EntityId.TreePrefix && (e.State == HarvestState.Removed || e.State == HarvestState.Growing)) { Grow(kv.Key, e, dt, grown, taken, crowded); continue; }
                if (e.State != HarvestState.Felled) continue;
                e.Age += dt;
                if (e.Age < StumpLife) continue;
                e.State = HarvestState.Removed;
                e.Damage = 0f;
                e.Age = 0f;
                e.Size = 1f;
                gone.Add(IdOf(kv.Key));
            }
        }

        /// <summary>Где на карте стоит дерево; null — его кусок карты сейчас не загружен.</summary>
        public Func<EntityId, Vec2?> Where;
        int _searches;

        void Grow(ulong key, Entry e, float dt, List<EntityId> grown, Func<Vec2, bool> taken, Func<Vec2, bool> crowded)
        {
            // Подрубленное дерево не растёт: иначе зарубка заживала бы под топором.
            if (e.Damage > 0f) return;
            e.Age += dt;
            if (e.Age < SproutAfter || e.Age < e.Retry) return;
            var id = IdOf(key);
            float size = SizeAt(e.Age);
            bool sprout = e.State == HarvestState.Removed, firm = size >= Firm && (sprout || e.Size < Firm);
            if (sprout || size < Firm || firm)
            {
                if (e.At == null && _searches-- > 0) e.At = Where?.Invoke(id);
                if (e.At == null) { e.Retry = e.Age + 12f; return; }
                e.Retry = 0f;
                // На месте дома, стены или двора новое дерево не поднимется, пока их не снесут.
                if (taken != null && taken(e.At.Value)) { e.State = HarvestState.Removed; e.Size = 1f; e.Age = SproutAfter - 60f; if (!sprout) grown.Add(id); return; }
                if (firm && crowded != null && crowded(e.At.Value)) { e.Age -= dt; return; }
            }
            if (!sprout && size <= e.Size) return;
            e.State = HarvestState.Growing;
            e.Size = size;
            AnySmall = true;
            if (size >= 1f) { e.State = HarvestState.Intact; e.Size = 1f; e.Age = 0f; }
            grown.Add(id);
        }

        static float SizeAt(float age)
        {
            int step = (int)MathF.Floor(Num.Clamp01((age - SproutAfter) / GrowTime) * Steps);
            return Seedling + (1f - Seedling) * step / Steps;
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

        public void Restore(EntityId id, HarvestState state, float damage, float age, float yaw, float size = 1f, Vec2? at = null)
        {
            _entries[id.Key] = new Entry { State = state, Damage = damage, Age = age, Yaw = yaw, Size = size, At = at };
            if (size < 1f) AnySmall = true;
        }
        /// <summary>Настоящая запись, без упрощения для правил: сохранению и другу по сети.</summary>
        public (HarvestState state, float size, Vec2? at) Raw(EntityId id) => _entries.TryGetValue(id.Key, out var e) ? (e.State, e.Size, e.At) : (HarvestState.Intact, 1f, null);
        public void Clear() { _entries.Clear(); AnySmall = false; }
        public int ChangedCount => _entries.Count;
    }
}
