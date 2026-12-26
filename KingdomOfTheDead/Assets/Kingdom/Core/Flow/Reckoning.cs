using System;

namespace Kotd.Core
{
    /// <summary>
    /// Расплата: у «не сделал» есть последствия. Без сердца мёртвые каждую ночь охотятся на самого героя, а у костра греться негде;
    /// голодный герой слабеет; павший оставляет половину припасов там, где упал.
    /// </summary>
    public sealed partial class GameSession
    {
        // ---------------------------------------------------------------- ночь без сердца

        /// <summary>Сколько ночей герой уже пережил без сердца: каждая следующая охота сильнее.</summary>
        public int HomelessNights { get; internal set; }
        /// <summary>Дальше этого от всех героев охотник теряет след и находит его снова ближе.</summary>
        public const float HuntReach = 78f;
        const float HuntLost = 4f;

        /// <summary>Охота: сердца нет, поэтому мёртвые идут прямо на героя. Нападением на поселение не считается.</summary>
        public static Raid HuntOf(int nights) => new Raid(Math.Min(nights + 1, WaveTable.Goal), RaidKind.Hunt, MathF.Min(26f, 4f + 3f * nights));

        /// <summary>Что придёт этой ночью, или null — ночь тихая. Днём это знает только игра.</summary>
        public Raid? Coming => Heart == null ? HuntOf(HomelessNights) : Raids.Tonight ? Raids.Next : (Raid?)null;

        float _astray;
        /// <summary>От охоты не ускакать: кто отстал, тот выходит из леса снова, уже рядом.</summary>
        void HuntTick(float dt)
        {
            if (!Wave.Active || Wave.Raid.Kind != RaidKind.Hunt || Heart != null || Cycle.Phase != DayPhase.Night) { _astray = 0f; return; }
            if ((_astray += dt) < HuntLost) return;
            _astray = 0f;
            for (int i = Enemies.Count - 1; i >= 0; i--)
            {
                var e = Enemies[i];
                if (!e.Alive || e.Lair != null || !NearestHero(e.Position, out var hero, out _) || Vec2.Distance(hero, e.Position) < HuntReach) continue;
                Wave.Recall(e.Def.Type);
                Unearth(e);
            }
        }

        /// <summary>Холодно ли герою этого телефона: ночь, сердца нет, рядом ни костра, ни крыши.</summary>
        public bool Freezing { get; private set; }
        /// <summary>Холод сам не убивает, но с таким здоровьем первый же удар последний.</summary>
        public const float ColdFloor = 30f, ColdPerSecond = 0.4f, WarmDistance = 7f;
        /// <summary>Столько секунд вдали от тепла ещё не страшно: дойти от костра до леса и обратно.</summary>
        public const float ColdAfter = 8f;
        bool _shivered;
        float _cooling;

        void ColdTick(float dt)
        {
            bool night = Heart == null && Cycle.Phase == DayPhase.Night && Hero.Alive && !Config.Endless;
            if (!night) { Freezing = false; _shivered = false; _cooling = 0f; return; }
            _cooling = Warm(Hero.Position) ? 0f : _cooling + dt;
            Freezing = _cooling > ColdAfter;
            if (!Freezing) return;
            if (!_shivered) { _shivered = true; Say("Холодно: разожги костёр или войди в дом"); }
            Hero.Chill(ColdPerSecond * dt, ColdFloor);
        }

        bool Warm(Vec2 p)
        {
            foreach (var b in Buildings) if (Hearth.Is(b) && b.IsAlive && Hearth.Lit(b) && b.Footprint.Distance(p) < WarmDistance) return true;
            return Sky.Covered(p);
        }

        // ---------------------------------------------------------------- еда героя

        /// <summary>За какой день герой уже поел.</summary>
        internal int MealDay = 1;

        /// <summary>Утром герой съедает порцию, как и все. Нечего есть — слабеет, но от голода не умирает.</summary>
        void MealTick()
        {
            if (Cycle.Phase != DayPhase.Day || Cycle.Day <= MealDay) return;
            bool missed = Cycle.Day > MealDay + 1;
            MealDay = Cycle.Day;
            if (!Hero.Alive || missed && Hero.Hunger == 0 && Owner != null) return;
            if (Config.Endless || Breakfast()) { Hero.Hunger = 0; return; }
            Hero.Hunger = Math.Min(HeroState.Starving, Hero.Hunger + 1);
            Say(Hero.Hunger == 1 ? "Ты голоден: силы меньше. Поешь" : "Ты ослаб от голода: и рука уже не та");
        }

        static readonly ItemId[] Meals = { ItemId.Food, ItemId.Stew, ItemId.Ration };
        bool Breakfast()
        {
            foreach (var item in Meals) if (Bag.Remove(item, 1)) return true;
            // Запасы поселения у гостя — копия: из них ест только хозяин мира.
            return Owner == null && Folk.Consume(ItemId.Food);
        }

        // ---------------------------------------------------------------- отдых

        float _resting;
        /// <summary>Столько надо побыть в доме, чтобы отдохнуть, с.</summary>
        public const float RestTime = 10f;
        /// <summary>Сколько держится отдых: чем уютнее дом, тем дольше, с.</summary>
        public static float RestLasts(int comfort) => 120f + 60f * comfort;

        void Rest(int comfort, float dt)
        {
            _resting += dt;
            if (_resting < RestTime) return;
            if (Hero.Rested <= 0f) Say("Отдохнул: силы вернутся быстрее");
            Hero.Rested = MathF.Max(Hero.Rested, RestLasts(comfort));
        }

        // ---------------------------------------------------------------- гибель

        static readonly ItemId[] Lost = { ItemId.Wood, ItemId.Stone, ItemId.Iron, ItemId.Cloth, ItemId.Food, ItemId.RawMeat, ItemId.Crystal, ItemId.Gold };
        int _falls;
        /// <summary>Каждая новая гибель той же ночью возвращает дольше на Config.SlowerReturn, но не дольше этого, с.</summary>
        public const float LongestReturn = 24f;

        /// <summary>Половина припасов остаётся там, где герой пал: их можно подобрать. Оружие и доспехи при нём.</summary>
        void Spill()
        {
            Hero.RespawnTimer = MathF.Min(LongestReturn, Config.RespawnDelay + Config.SlowerReturn * _falls++);
            if (Config.Endless || Heart == null && AliveFriend == null) return;
            bool any = false;
            foreach (var item in Lost)
            {
                int n = Bag.Count(item) / 2;
                if (n == 0 || !Bag.Remove(item, n)) continue;
                Drop(new ItemStack(item, n), Hero.Position, Hero.Elevation);
                any = true;
            }
            if (any) Say("Половина припасов осталась там, где ты пал");
        }
    }
}
