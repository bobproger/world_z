using System;

namespace Kotd.Core
{
    /// <summary>Окно, в котором клинок реально проходит через цель. Времена и вылет измерены по клипам в масштабе 1,8 м.</summary>
    public readonly struct StrikeWindow
    {
        public readonly float Start, End, Reach, Damage;
        public StrikeWindow(float start, float end, float reach, float damage) { Start = start; End = end; Reach = reach; Damage = damage; }
    }

    public sealed class HeroAttack
    {
        public string Clip;
        public float Duration, Stamina;
        /// <summary>С этого момента можно начать следующий удар или уйти в движение: клип дальше — возврат в стойку.</summary>
        public float ChainFrom;
        public StrikeWindow[] Windows;
        /// <summary>Шаг вперёд, вырезанный из клипа: его повторяет контроллер с коллизиями.</summary>
        public float LungeDistance, LungeStart, LungeEnd;

        public const float HalfArc = 72f;

        public static readonly HeroAttack[] All =
        {
            new HeroAttack { Clip = "Attack_01", Duration = 1.5f, ChainFrom = 0.55f, Stamina = 9, Windows = new[] { new StrikeWindow(0.217f, 0.300f, 1.32f, 24) } },
            new HeroAttack { Clip = "Attack_02", Duration = 1.967f, ChainFrom = 0.85f, Stamina = 10, Windows = new[] { new StrikeWindow(0.525f, 0.592f, 1.53f, 28) } },
            new HeroAttack { Clip = "Attack_03", Duration = 2.5f, ChainFrom = 1.35f, Stamina = 14, Windows = new[] { new StrikeWindow(0.375f, 0.433f, 1.46f, 16), new StrikeWindow(0.942f, 1.000f, 1.54f, 34) } },
            // Удар с шагом: выполняется с разбега.
            new HeroAttack { Clip = "Attack_04", Duration = 2.133f, ChainFrom = 1.45f, Stamina = 18, Windows = new[] { new StrikeWindow(0.658f, 0.800f, 1.87f, 38), new StrikeWindow(1.100f, 1.200f, 1.84f, 20) },
                LungeDistance = 0.57f, LungeStart = 0.30f, LungeEnd = 0.90f }
        };

        public const int LungeAttack = 3;
        /// <summary>Цепочка 1 → 2 → 3 → 1. С разбега всегда четвёртый удар.</summary>
        public static int Next(int previous, bool sprinting) => sprinting ? LungeAttack : previous < 0 || previous >= 2 ? 0 : previous + 1;
    }

    /// <summary>
    /// Ход одного удара героя. Урон выдаётся только при прохождении окна контакта, один раз на окно и цель —
    /// даже если кадр длиннее самого окна.
    /// </summary>
    public sealed class HeroAttackRun
    {
        public HeroAttack Attack { get; private set; }
        public int Index { get; private set; } = -1;
        public float Time { get; private set; }
        public bool Active => Attack != null;
        public bool CanChain => Attack == null || Time >= Attack.ChainFrom;

        public void Start(int index) { Index = index; Attack = HeroAttack.All[index]; Time = 0f; }
        public void Cancel() { Attack = null; }
        public void ResetCombo() { if (Attack == null) Index = -1; }

        /// <summary>Продвигает удар. window — номер окна, начавшегося за этот шаг, или -1. step — шаг вперёд в метрах.</summary>
        public void Tick(float dt, out int window, out float step)
        {
            window = -1; step = 0f;
            if (Attack == null) return;
            float before = Time;
            Time += dt;
            for (int i = 0; i < Attack.Windows.Length; i++)
            {
                // Момент контакта — середина окна: клинок уже у цели.
                float contact = (Attack.Windows[i].Start + Attack.Windows[i].End) * 0.5f;
                if (before < contact && Time >= contact) { window = i; break; }
            }
            if (Attack.LungeDistance > 0f)
                step = Attack.LungeDistance * (Num.SmoothStep(Attack.LungeStart, Attack.LungeEnd, Time) - Num.SmoothStep(Attack.LungeStart, Attack.LungeEnd, before));
            if (Time >= Attack.Duration) Attack = null;
        }
    }

    public enum ShieldSide { Front, Left, Right, Back }

    public static class Shield
    {
        /// <summary>Сторона удара относительно взгляда героя: по ней выбирается одна из четырёх реакций щитом.</summary>
        public static ShieldSide SideOf(float heroYaw, Vec2 hero, Vec2 attacker)
        {
            float a = Angles.Delta(heroYaw, (attacker - hero).Yaw);
            return a > -50f && a < 50f ? ShieldSide.Front : a >= 50f && a < 130f ? ShieldSide.Right : a > -130f && a <= -50f ? ShieldSide.Left : ShieldSide.Back;
        }

        /// <summary>Доля урона, которую гасит поднятый щит.</summary>
        public static float Absorb(ShieldSide side) => side == ShieldSide.Front ? 0.88f : side == ShieldSide.Left ? 0.7f : side == ShieldSide.Right ? 0.45f : 0f;
    }

    /// <summary>Здоровье и выносливость героя.</summary>
    public sealed class HeroState
    {
        public const float MaxHealth = 100f, MaxStamina = 100f, Radius = 0.32f;
        public const float SprintPerSecond = 13f, JumpCost = 8f;

        public Vec2 Position;
        public float Elevation, Yaw;
        public float Health = MaxHealth, Stamina = MaxStamina;
        public bool Blocking;
        public ItemId Tool = ItemId.None;
        public float InvulnerableTime, RespawnTimer;
        /// <summary>Сколько секунд ещё действуют зелья: бодрость, ярость, каменная кожа.</summary>
        public float Vigor, Wrath, Stone;
        /// <summary>То же для зелий из сердца дракона: сила, защита, заживление.</summary>
        public float Dragon, Guard, Mend;
        float _sinceDamage = 100f, _sinceEffort = 100f;

        public bool Alive => Health > 0f;
        /// <summary>После ранения отдых не лечит мгновенно в бою.</summary>
        public bool CanRest => Alive && _sinceDamage >= 6f;
        public Tool ActiveTool => Items.ToolOf(Tool);

        /// <summary>Сколько утр подряд нечего было есть: 0 — сыт, 1 — голоден, 2 — ослаб.</summary>
        public int Hunger;
        public const int Starving = 2;
        /// <summary>Сколько сил у него сейчас бывает самое большее.</summary>
        public float StaminaRoom => Hunger == 0 ? MaxStamina : Hunger == 1 ? 65f : 45f;
        /// <summary>Во сколько раз слабее удар ослабевшего.</summary>
        public float Weakness => Hunger < Starving ? 1f : 0.8f;

        /// <summary>Отдохнул в доме: сколько ещё секунд силы возвращаются быстрее, а раны затягиваются раньше.</summary>
        public float Rested;

        public bool TrySpend(float stamina)
        {
            if (Vigor > 0f) stamina *= 0.35f;
            if (Stamina < stamina) return false;
            Stamina -= stamina;
            _sinceEffort = 0f;
            return true;
        }

        /// <summary>Непрерывный расход (спринт). false, когда силы кончились.</summary>
        public bool Drain(float perSecond, float dt)
        {
            Stamina = MathF.Max(0f, Stamina - perSecond * dt * (Vigor > 0f ? 0.35f : 1f));
            _sinceEffort = 0f;
            return Stamina > 0f;
        }

        public void Tick(float dt)
        {
            if (!Alive) return;
            InvulnerableTime = MathF.Max(0f, InvulnerableTime - dt);
            _sinceDamage += dt;
            _sinceEffort += dt;
            Vigor = MathF.Max(0f, Vigor - dt);
            Wrath = MathF.Max(0f, Wrath - dt);
            Stone = MathF.Max(0f, Stone - dt);
            Dragon = MathF.Max(0f, Dragon - dt);
            Guard = MathF.Max(0f, Guard - dt);
            Rested = MathF.Max(0f, Rested - dt);
            if (Mend > 0f) { Mend = MathF.Max(0f, Mend - dt); Health = MathF.Min(MaxHealth, Health + 3f * dt); }
            if (_sinceEffort > 0.7f) Stamina += (Blocking ? 9f : 24f) * (Rested > 0f ? 1.4f : 1f) * dt;
            Stamina = MathF.Min(StaminaRoom, Stamina);
            // Медленное естественное восстановление только после спокойной паузы.
            // Еда, бинты и безопасный отдых ценнее простого бега от врагов.
            if (_sinceDamage > (Rested > 0f ? 9f : 18f) && Hunger == 0) Health = MathF.Min(MaxHealth, Health + 0.6f * dt);
        }

        /// <summary>Холод: отнимает понемногу и не ниже порога. Пока мёрзнешь, раны сами не затягиваются.</summary>
        internal void Chill(float amount, float floor) { if (!Alive) return; _sinceDamage = 0f; if (Health > floor) Health = MathF.Max(floor, Health - amount); }

        public float Hurt(float amount)
        {
            if (!Alive || InvulnerableTime > 0f) return 0f;
            float dealt = MathF.Min(Health, amount);
            Health -= dealt;
            _sinceDamage = 0f;
            return dealt;
        }

        public void Heal(float amount) { if (Alive) Health = MathF.Min(MaxHealth, Health + amount); }
        public void Revive(float share) { Health = MaxHealth * share; Stamina = MaxStamina; InvulnerableTime = 2f; _sinceDamage = 0f; Vigor = Wrath = Stone = Dragon = Guard = Mend = Rested = 0f; }
    }
}
