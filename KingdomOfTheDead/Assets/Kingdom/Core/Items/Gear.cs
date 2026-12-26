using System;

namespace Kotd.Core
{
    /// <summary>
    /// Снаряжение: меч, щит и доспех действуют, пока лежат в сумке. Отдельного окна «надеть» нет — герой носит лучшее,
    /// поэтому надеть худшее по ошибке нельзя.
    /// </summary>
    public static class Gear
    {
        static readonly (ItemId Item, float Value)[] Blades = { (ItemId.FireSword, 2.1f), (ItemId.KnightSword, 1.65f), (ItemId.SteelSword, 1.3f) };
        static readonly (ItemId Item, float Value)[] Armors = { (ItemId.DragonArmor, 0.5f), (ItemId.Plate, 0.38f), (ItemId.Mail, 0.25f), (ItemId.Gambeson, 0.12f) };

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
        /// <summary>Каждый удар этим мечом поджигает.</summary>
        public static bool Burns(ItemId blade) => blade == ItemId.FireSword;
        /// <summary>Чешуя почти не пускает драконий огонь: столько его доходит до тела.</summary>
        public static float Flame(Inventory bag) => bag.Count(ItemId.DragonArmor) > 0 ? 0.2f : 1f;
    }

    /// <summary>Еда и зелья: что даёт глоток или кусок.</summary>
    public sealed class Provision
    {
        public readonly ItemId Item;
        public readonly float Health;
        public readonly bool Stamina, Drink;
        /// <summary>Сколько секунд действует зелье.</summary>
        public readonly float Vigor, Wrath, Stone;
        /// <summary>Зелья из сердца дракона: сила, защита и заживление, с.</summary>
        public readonly float Might, Guard, Mend;
        Provision(ItemId item, float health, bool stamina, bool drink, float vigor = 0f, float wrath = 0f, float stone = 0f, float might = 0f, float guard = 0f, float mend = 0f)
        { Might = might; Guard = guard; Mend = mend; Item = item; Health = health; Stamina = stamina; Drink = drink; Vigor = vigor; Wrath = wrath; Stone = stone; }

        static readonly Provision[] All =
        {
            new Provision(ItemId.Stew, 55f, true, false),
            new Provision(ItemId.Ration, 35f, true, false),
            new Provision(ItemId.HealPotion, 85f, false, true),
            new Provision(ItemId.VigorPotion, 0f, true, true, vigor: 90f),
            new Provision(ItemId.WrathPotion, 0f, false, true, wrath: 45f),
            new Provision(ItemId.StonePotion, 0f, false, true, stone: 45f),
            new Provision(ItemId.DragonPotion, 0f, true, true, might: 120f),
            new Provision(ItemId.GuardElixir, 0f, false, true, guard: 120f),
            new Provision(ItemId.LifePotion, HeroState.MaxHealth, true, true, vigor: 60f, mend: 60f)
        };

        public static Provision Of(ItemId id) { foreach (var p in All) if (p.Item == id) return p; return null; }
        /// <summary>Лечит ли: такие вещи кнопка лечения берёт сама.</summary>
        public bool Heals => Health > 0f;
    }

    public sealed partial class GameSession
    {
        /// <summary>Во столько раз удар героя сильнее обычного: меч и зелье — ярости или дракона, что крепче.</summary>
        public float Might { get { Gear.Blade(Bag, out float might); return might * Hero.Weakness * (Hero.Dragon > 0f ? 2.2f : Hero.Wrath > 0f ? 1.5f : 1f); } }
        /// <summary>Доля урона, которую не пускают доспех и зелье — каменной кожи или эликсир защиты.</summary>
        public float Ward { get { Gear.Armor(Bag, out float share); return Hero.Guard > 0f ? 1f - (1f - share) * 0.35f : Hero.Stone > 0f ? 1f - (1f - share) * 0.6f : share; } }

        /// <summary>Удар героя этого телефона своим оружием.</summary>
        public HitReport HeroStrike(Enemy enemy, float damage, Vec2 from) => StrikeEnemy(enemy, damage * Might, from, Hero, Gear.Burns(Gear.Blade(Bag, out _)));

        bool Consume(Provision p, out string problem)
        {
            problem = null;
            bool sick = Hero.Health < HeroState.MaxHealth, tired = p.Stamina && Hero.Stamina < HeroState.MaxStamina;
            bool lasts = p.Vigor + p.Wrath + p.Stone + p.Might + p.Guard > 0f;
            bool meal = Hero.Hunger > 0 && Array.IndexOf(Meals, p.Item) >= 0;
            if (!lasts && !(p.Heals && sick) && !tired && !meal) { problem = "Сейчас не нужно"; return false; }
            Bag.Remove(p.Item, 1);
            if (meal) Hero.Hunger = 0;
            if (p.Heals) Hero.Heal(p.Health);
            if (p.Stamina) Hero.Stamina = HeroState.MaxStamina;
            Hero.Vigor = MathF.Max(Hero.Vigor, p.Vigor);
            Hero.Wrath = MathF.Max(Hero.Wrath, p.Wrath);
            Hero.Stone = MathF.Max(Hero.Stone, p.Stone);
            Hero.Dragon = MathF.Max(Hero.Dragon, p.Might);
            Hero.Guard = MathF.Max(Hero.Guard, p.Guard);
            Hero.Mend = MathF.Max(Hero.Mend, p.Mend);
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
