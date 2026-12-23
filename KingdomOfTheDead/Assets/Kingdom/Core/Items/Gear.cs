using System;

namespace Kotd.Core
{
    /// <summary>
    /// Снаряжение: меч, щит и доспех действуют, пока лежат в сумке. Отдельного окна «надеть» нет — герой носит лучшее,
    /// поэтому надеть худшее по ошибке нельзя.
    /// </summary>
    public static class Gear
    {
        static readonly (ItemId Item, float Value)[] Blades = { (ItemId.KnightSword, 1.65f), (ItemId.SteelSword, 1.3f) };
        static readonly (ItemId Item, float Value)[] Armors = { (ItemId.Plate, 0.38f), (ItemId.Mail, 0.25f), (ItemId.Gambeson, 0.12f) };

        /// <summary>Лучшая вещь из сумки; None — своя обычная.</summary>
        static ItemId Best((ItemId Item, float Value)[] kinds, Inventory bag, out float value, float bare)
        {
            foreach (var k in kinds) if (bag.Count(k.Item) > 0) { value = k.Value; return k.Item; }
            value = bare;
            return ItemId.None;
        }

        public static ItemId Blade(Inventory bag, out float might) => Best(Blades, bag, out might, 1f);
        public static ItemId Armor(Inventory bag, out float share) => Best(Armors, bag, out share, 0f);
        public static bool IsArmor(ItemId id) { foreach (var a in Armors) if (a.Item == id) return true; return false; }
        public static bool IsBlade(ItemId id) { foreach (var b in Blades) if (b.Item == id) return true; return false; }
        /// <summary>Окованный щит держит удар легче: сил уходит вполовину меньше, а пробивает его четверть того, что обычный.</summary>
        public static bool Shield(Inventory bag) => bag.Count(ItemId.IronShield) > 0;
    }

    /// <summary>Еда и зелья: что даёт глоток или кусок.</summary>
    public sealed class Provision
    {
        public readonly ItemId Item;
        public readonly float Health;
        public readonly bool Stamina, Drink;
        /// <summary>Сколько секунд действует зелье.</summary>
        public readonly float Vigor, Wrath, Stone;
        Provision(ItemId item, float health, bool stamina, bool drink, float vigor = 0f, float wrath = 0f, float stone = 0f)
        { Item = item; Health = health; Stamina = stamina; Drink = drink; Vigor = vigor; Wrath = wrath; Stone = stone; }

        static readonly Provision[] All =
        {
            new Provision(ItemId.Stew, 55f, true, false),
            new Provision(ItemId.Ration, 35f, true, false),
            new Provision(ItemId.HealPotion, 85f, false, true),
            new Provision(ItemId.VigorPotion, 0f, true, true, vigor: 90f),
            new Provision(ItemId.WrathPotion, 0f, false, true, wrath: 45f),
            new Provision(ItemId.StonePotion, 0f, false, true, stone: 45f)
        };

        public static Provision Of(ItemId id) { foreach (var p in All) if (p.Item == id) return p; return null; }
        /// <summary>Лечит ли: такие вещи кнопка лечения берёт сама.</summary>
        public bool Heals => Health > 0f;
    }

    public sealed partial class GameSession
    {
        /// <summary>Во столько раз удар героя сильнее обычного: меч и зелье ярости.</summary>
        public float Might { get { Gear.Blade(Bag, out float might); return might * (Hero.Wrath > 0f ? 1.5f : 1f); } }
        /// <summary>Доля урона, которую не пускают доспех и зелье каменной кожи.</summary>
        public float Ward { get { Gear.Armor(Bag, out float share); return Hero.Stone > 0f ? 1f - (1f - share) * 0.6f : share; } }

        /// <summary>Удар героя этого телефона своим оружием.</summary>
        public HitReport HeroStrike(Enemy enemy, float damage, Vec2 from) => StrikeEnemy(enemy, damage * Might, from, Hero);

        bool Consume(Provision p, out string problem)
        {
            problem = null;
            bool sick = Hero.Health < HeroState.MaxHealth, tired = p.Stamina && Hero.Stamina < HeroState.MaxStamina;
            bool lasts = p.Vigor + p.Wrath + p.Stone > 0f;
            if (!lasts && !(p.Heals && sick) && !tired) { problem = "Сейчас не нужно"; return false; }
            Bag.Remove(p.Item, 1);
            if (p.Heals) Hero.Heal(p.Health);
            if (p.Stamina) Hero.Stamina = HeroState.MaxStamina;
            Hero.Vigor = MathF.Max(Hero.Vigor, p.Vigor);
            Hero.Wrath = MathF.Max(Hero.Wrath, p.Wrath);
            Hero.Stone = MathF.Max(Hero.Stone, p.Stone);
            return true;
        }

        /// <summary>Ремонтный набор: сразу половина прочности ближайшей повреждённой постройки, без материалов.</summary>
        bool Patch(out string problem)
        {
            problem = null;
            Building worst = null;
            float share = 0.98f;
            foreach (var b in Buildings)
                if (b.IsAlive && b.Footprint.Distance(Hero.Position) < 4f && b.Health / b.MaxHealth < share) { share = b.Health / b.MaxHealth; worst = b; }
            if (worst == null) { problem = "Рядом нечего чинить"; return false; }
            Bag.Remove(ItemId.RepairKit, 1);
            float add = MathF.Min(worst.MaxHealth * 0.5f, worst.MaxHealth - worst.Health);
            worst.Health += add;
            Owner?.Repaired(worst, add);
            BuildingHurt?.Invoke(worst);
            return true;
        }
    }
}
