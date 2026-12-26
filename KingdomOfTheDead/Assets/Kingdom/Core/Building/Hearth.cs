using System;

namespace Kotd.Core
{
    /// <summary>Что сейчас сделает кнопка у костра.</summary>
    public enum HearthStep { None, Take, Put, Light, Feed }

    /// <summary>Костёр: сырое мясо и дрова внутрь, готовая еда наружу. Всё лежит в его собственных ячейках, поэтому сохраняется и видно другу.</summary>
    public static class Hearth
    {
        /// <summary>Сколько жарится один кусок и сколько горит одно полено, с.</summary>
        public const float CookTime = 14f, LogTime = 50f;
        public const int RawMax = 16, WoodMax = 5, Yield = 2;

        public static bool Is(Building b) => b != null && b.Def.Type == BuildingType.Campfire;
        public static bool Lit(Building b) => b.Burn > 0f;
        public static int Raw(Building b) => b.Storage.Count(ItemId.RawMeat);
        public static int Ready(Building b) => b.Storage.Count(ItemId.Food);
        /// <summary>На сколько секунд хватит дров, считая горящее полено.</summary>
        public static float Fuel(Building b) => MathF.Max(0f, b.Burn) + b.Storage.Count(ItemId.Wood) * LogTime;
        public static bool Cooking(Building b) => Lit(b) && Raw(b) > 0;

        /// <summary>Строка над кнопкой: что в костре и на сколько хватит дров.</summary>
        public static string State(Building b)
        {
            int raw = Raw(b), ready = Ready(b);
            string text = raw == 0 ? "" : Lit(b) ? $"жарится {raw} ({(int)(Num.Clamp01(b.WorkProgress) * 100f)}%)" : $"сырого {raw}";
            if (ready > 0) text += (text.Length > 0 ? ", " : "") + $"готово {ready}";
            if (text.Length > 0) text += ", ";
            if (!Lit(b)) return text + "огонь не горит";
            int s = (int)MathF.Ceiling(Fuel(b) / 5f) * 5;
            return text + $"огонь {s / 60}:{s % 60:00}";
        }

        public static string Verb(HearthStep step)
        {
            switch (step)
            {
                case HearthStep.Take: return "Забрать еду";
                case HearthStep.Put: return "Положить мясо";
                case HearthStep.Light: return "Разжечь";
                case HearthStep.Feed: return "Подбросить дров";
                default: return "Осмотреть";
            }
        }
    }

    public sealed partial class GameSession
    {
        /// <summary>Следующий разумный шаг у костра: сперва забрать готовое, потом положить сырое, потом огонь.</summary>
        public HearthStep HearthNext(Building b)
        {
            if (!Hearth.Is(b) || !b.IsAlive) return HearthStep.None;
            if (Hearth.Ready(b) > 0 && Bag.SpaceFor(ItemId.Food) > 0) return HearthStep.Take;
            if (Bag.Count(ItemId.RawMeat) > 0 && Hearth.Raw(b) < Hearth.RawMax) return HearthStep.Put;
            if (!Hearth.Lit(b)) return HearthStep.Light;
            return b.Storage.Count(ItemId.Wood) < Hearth.WoodMax ? HearthStep.Feed : HearthStep.None;
        }

        public bool Tend(Building b, out string problem)
        {
            problem = null;
            if (!Hero.Alive) return false;
            switch (HearthNext(b))
            {
                case HearthStep.Take:
                {
                    int n = Math.Min(Hearth.Ready(b), Bag.SpaceFor(ItemId.Food));
                    b.Storage.Remove(ItemId.Food, n);
                    Bag.Add(ItemId.Food, n);
                    ItemGained?.Invoke(new ItemStack(ItemId.Food, n));
                    return true;
                }
                case HearthStep.Put:
                {
                    int n = Math.Min(Bag.Count(ItemId.RawMeat), Hearth.RawMax - Hearth.Raw(b));
                    n -= b.Storage.Add(ItemId.RawMeat, n);
                    if (n <= 0) { problem = "В костре нет места"; return false; }
                    Bag.Remove(ItemId.RawMeat, n);
                    if (!Hearth.Lit(b)) Say(Hearth.Fuel(b) > 0f || Resources().Count(ItemId.Wood) > 0 ? "Мясо на вертеле. Теперь разожги огонь" : "Мясо на вертеле. Нужны дрова");
                    return true;
                }
                case HearthStep.Light:
                    // Дров сразу столько, чтобы дожарилось всё, что на вертеле.
                    if (b.Storage.Count(ItemId.Wood) == 0 && !Stoke(b, Math.Max(2, (int)MathF.Ceiling(Hearth.Raw(b) * Hearth.CookTime / Hearth.LogTime)))) { problem = "Нужны дрова"; return false; }
                    if (Owner != null) { Owner.Kindle(b); b.Burn = Hearth.LogTime; }
                    else Kindle(b);
                    return true;
                case HearthStep.Feed:
                    if (Stoke(b, 1)) return true;
                    problem = "Нет дров";
                    return false;
                default: Say("Костёр: " + Hearth.State(b)); return true;
            }
        }

        /// <summary>Дрова из сумки и хранилищ поселения.</summary>
        bool Stoke(Building b, int want)
        {
            var pool = Resources();
            for (; want > 0; want--)
            {
                var cost = Cost.Of(ItemId.Wood, want);
                if (!pool.Has(cost) || b.Storage.SpaceFor(ItemId.Wood) < want) continue;
                pool.Spend(cost);
                b.Storage.Add(ItemId.Wood, want);
                return true;
            }
            return false;
        }

        internal bool Kindle(Building b)
        {
            if (!Hearth.Is(b) || !b.IsAlive || Hearth.Lit(b) || !b.Storage.Remove(ItemId.Wood, 1)) return false;
            b.Burn = Hearth.LogTime;
            return true;
        }

        /// <summary>Потух — готовка ждёт, а мясо и еда остаются на месте.</summary>
        void HearthTick(float dt)
        {
            foreach (var b in Buildings)
            {
                if (b.Def.Type != BuildingType.Campfire || !b.IsAlive || b.Burn <= 0f) continue;
                int raw = Hearth.Raw(b);
                b.Burn -= dt;
                if (b.Burn <= 0f)
                {
                    // Пустой костёр днём не жжёт запас: догорает и гаснет.
                    if ((raw > 0 || Cycle.Phase != DayPhase.Day || Cycle.IsDusk) && b.Storage.Remove(ItemId.Wood, 1)) b.Burn += Hearth.LogTime;
                    else { b.Burn = 0f; if (raw > 0 || Heart == null && Cycle.Phase == DayPhase.Night) Tell("Костёр потух: подбрось дров"); continue; }
                }
                if (raw == 0) { b.WorkProgress = 0f; continue; }
                if (b.Storage.SpaceFor(ItemId.Food) < Hearth.Yield) continue;
                b.WorkProgress += dt / Hearth.CookTime;
                if (b.WorkProgress < 1f) continue;
                b.WorkProgress = 0f;
                b.WorkCycles++;
                b.Storage.Remove(ItemId.RawMeat, 1);
                b.Storage.Add(ItemId.Food, Hearth.Yield);
                if (raw == 1) Tell("Мясо готово");
            }
        }

        // ---------------------------------------------------------------- рыба

        /// <summary>Верша ставится у самой воды: ручей, река или море в пяти шагах.</summary>
        public bool AtShore(Vec2 p)
        {
            var map = Folk.Map;
            if (map == null) return false;
            for (int i = 0; i < 16; i++)
                for (float r = 1.5f; r <= 5f; r += 0.7f)
                    if (map.WaterDepth(p + Vec2.FromYaw(i * 22.5f) * r) > 0.12f) return true;
            return false;
        }

        /// <summary>Улов: столько еды даёт одна верша, пока не опустошат.</summary>
        public const int CatchMax = 8;
        public const float CatchTime = 40f;

        /// <summary>Забрать улов в сумку.</summary>
        public int TakeCatch(Building b)
        {
            int n = b?.Storage == null || !Hero.Alive ? 0 : Math.Min(b.Storage.Count(ItemId.Food), Bag.SpaceFor(ItemId.Food));
            if (n <= 0) return 0;
            b.Storage.Remove(ItemId.Food, n);
            Bag.Add(ItemId.Food, n);
            ItemGained?.Invoke(new ItemStack(ItemId.Food, n));
            return n;
        }

        // ---------------------------------------------------------------- звери

        /// <summary>Зверь достал до героя этого телефона.</summary>
        public event Action<Beast, HitReport> Gored;
        /// <summary>Зверь кинулся на героя друга: достал ли, решит его телефон.</summary>
        public event Action<Beast, Companion> GoreAtFriend;

        internal void Gore(Beast b, Companion who)
        {
            if (who != null) { GoreAtFriend?.Invoke(b, who); return; }
            TakeGore(b, 0.2f);
        }

        internal void TakeGore(Beast b, float slack)
        {
            if (b == null || !b.Alive || !b.Def.Fights) return;
            var r = Suffer(b.Position, b.Yaw, b.Def.Damage, b.Def.Reach + slack);
            if (r.Landed) Gored?.Invoke(b, r);
        }

        /// <summary>Удар героя по зверю в момент контакта.</summary>
        public HitReport HeroStrike(Beast b, float damage, Vec2 from) => Wild.Strike(b, damage * Might, from);
    }
}
