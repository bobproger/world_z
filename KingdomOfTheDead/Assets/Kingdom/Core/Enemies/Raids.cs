using System;

namespace Kotd.Core
{
    /// <summary>Какое нападение. Числа в сохранениях и сообщениях: не менять.</summary>
    public enum RaidKind { Raid = 0, Horde = 1, Hardened = 2, Runners = 3, Knights = 4, Giants = 5, Kings = 6, Hunt = 7 }

    /// <summary>Одно нападение: которое по счёту, какое и насколько сильное. Из этого и зерна партии получается точный состав.</summary>
    public readonly struct Raid
    {
        /// <summary>Которое по счёту, с единицы: столько нападений уже отбито, и ещё одно.</summary>
        public readonly int Level;
        public readonly RaidKind Kind;
        /// <summary>Сила войска: единица — один обычный мертвец.</summary>
        public readonly float Strength;
        public Raid(int level, RaidKind kind, float strength) { Level = Math.Max(1, level); Kind = kind; Strength = MathF.Round(strength * 10f) * 0.1f; }

        /// <summary>Обычное нападение такого номера: войско растёт ровно посередине, остальное до обещанных 10–20 % добавляет закалка.</summary>
        public static Raid Usual(int level) => new Raid(level, RaidKind.Raid, WaveTable.First * MathF.Pow(1.14f, Math.Max(0, level - 1)));

        /// <summary>Во сколько раз больше их здоровье.</summary>
        public float Toughness => WaveTable.Toughness(Level) * (Kind == RaidKind.Hardened ? 1.4f : 1f);
        /// <summary>Во сколько раз сильнее удары по людям и стенам.</summary>
        public float Fury => WaveTable.Fury(Level) * (Kind == RaidKind.Hardened ? 1.15f : 1f);

        public string Title
        {
            get
            {
                switch (Kind)
                {
                    case RaidKind.Horde: return "Большая орда";
                    case RaidKind.Hardened: return "Закалённые мертвецы";
                    case RaidKind.Runners: return "Ночь бегунов";
                    case RaidKind.Knights: return "Мёртвая дружина";
                    case RaidKind.Giants: return "Великаны";
                    case RaidKind.Kings: return "Короли мёртвых";
                    case RaidKind.Hunt: return "Охота мёртвых";
                    default: return "Нападение";
                }
            }
        }
    }

    /// <summary>
    /// Когда нападут. Каждая ночь опасна только по виду: бывает две ночи подряд, через ночь, а бывает до пяти тихих ночей.
    /// После отбитого нападения следующее сильнее на 10–20 %: чем крепче оборона, тем ближе к двадцати.
    /// </summary>
    public sealed class RaidCalendar
    {
        /// <summary>Больше тихих ночей подряд не бывает.</summary>
        public const int LongestCalm = 5;
        const int LongestStreak = 2;
        public const float GrowthFrom = 1.10f, GrowthTo = 1.20f;

        readonly GameSession _s;
        /// <summary>Сколько нападений отбито.</summary>
        public int Repelled { get; private set; }
        /// <summary>В ночь какого дня придут.</summary>
        public int NextDay { get; private set; }
        /// <summary>Сколько ночей подряд уже нападали.</summary>
        public int Streak { get; private set; }
        public Raid Next { get; private set; }
        /// <summary>«Тяжело»: во сколько раз больше мертвецов. Первое нападение чуть сильнее обычного, с четвёртого — вдвое.</summary>
        internal static float HardFrom = 1.3f, HardMight = 2f;
        public float Might(int level) => !Hard ? 1f : HardFrom + (HardMight - HardFrom) * Num.Clamp01((level - 1) / 3f);
        /// <summary>Партию начали на «Тяжело». Посреди игры не меняется.</summary>
        public bool Hard { get; private set; }

        public RaidCalendar(GameSession s)
        {
            _s = s;
            Next = new Raid(1, RaidKind.Raid, WaveTable.First);
            // Первая ночь всегда тихая: дать осмотреться и поставить стены.
            NextDay = 2 + (Rng.For(s.Seed, "raid-first").Chance(0.5f) ? 1 : 0);
        }

        /// <summary>Нападут ли этой ночью. Днём это знает только игра: игрок слышит вой в сумерках.</summary>
        public bool Tonight => _s.Cycle.Day >= NextDay && !_s.Sky.GreatTonight;
        /// <summary>Знает ли о нападении игрок: вой в сумерках, а с сигнальным постом — с утра.</summary>
        public bool Warned => Tonight && (_s.Cycle.Phase == DayPhase.Night ? _s.Wave.Active : _s.Cycle.IsDusk || _s.Cycle.Phase == DayPhase.Day && _s.HasBuilding(BuildingType.SignalPost));

        /// <summary>Насколько крепка оборона, 0–1: стены, бойцы, башни с баллистами и сердце.</summary>
        public float Defence
        {
            get
            {
                float walls = 0f, posts = 0f;
                foreach (var b in _s.Buildings)
                {
                    if (!b.IsAlive) continue;
                    if (b.Def.IsWall) walls += b.MaxHealth;
                    else if (b.Def.Type == BuildingType.Tower || b.Def.Type == BuildingType.Ballista) posts++;
                }
                return Num.Clamp01(0.3f * Num.Clamp01(walls / 24000f) + 0.35f * Num.Clamp01(_s.Folk.Soldiers / 18f) + 0.2f * Num.Clamp01(posts / 10f) + 0.15f * Num.Clamp01(((_s.Heart?.Level ?? 1) - 1) / 4f));
            }
        }

        /// <summary>Сердце только что поставлено под вечер: мёртвые его ещё не нашли и придут следующей ночью.</summary>
        internal void Settle() { if (_s.Cycle.Phase != DayPhase.Day || _s.Cycle.Evening(240f)) NextDay = Math.Max(NextDay, _s.Cycle.Day + 1); }

        internal void Harden()
        {
            Hard = true;
            Next = new Raid(Next.Level, Next.Kind, Next.Strength * Might(Next.Level));
        }

        /// <summary>Нападение отбито: решает, когда и с чем придут снова.</summary>
        internal void Repel()
        {
            float strength = BaseOf(Next) / Might(Next.Level) * Might(Next.Level + 1) * (GrowthFrom + (GrowthTo - GrowthFrom) * Defence);
            bool special = Next.Kind != RaidKind.Raid;
            Repelled++;
            var rng = Rng.For(_s.Seed, "raid", Repelled);
            Next = new Raid(Repelled + 1, Pick(ref rng, Repelled + 1, special), 0f);
            Next = new Raid(Next.Level, Next.Kind, strength * Surge(Next.Kind));
            Streak = Math.Max(1, Streak + 1);
            int gap = Gap(ref rng, Repelled, Streak, special);
            if (gap > 1) Streak = 0;
            NextDay = _s.Cycle.Day + gap;
        }

        /// <summary>Большая орда и редкие нападения на время сильнее обычного; к следующему это не прибавляется.</summary>
        /// <summary>Во сколько раз последнее нападение сильнее обычного того же дня.</summary>
        internal static float Kings = 1.15f;
        static float Surge(RaidKind kind) => kind == RaidKind.Raid ? 1f : kind == RaidKind.Horde ? 1.2f : kind == RaidKind.Kings ? Kings : 1.12f;
        static float BaseOf(Raid r) => r.Strength / Surge(r.Kind);

        /// <summary>Через сколько ночей снова: 1 — следующей же, 2 — через ночь, до шести — после пяти тихих.</summary>
        static int Gap(ref Rng rng, int repelled, int streak, bool special)
        {
            float roll = rng.NextFloat();
            // Чем дальше, тем чаще: опытному поселению реже дают долгий отдых.
            float haste = Num.Clamp01(repelled / 14f);
            float twice = streak >= LongestStreak || special ? 0f : 0.18f + 0.12f * haste, other = twice + 0.32f + 0.08f * haste, few = other + 0.40f - 0.10f * haste;
            if (roll < twice) return 1;
            if (roll < other) return 2;
            if (roll < few) return rng.RangeInclusive(3, 4);
            return rng.RangeInclusive(5, LongestCalm + 1);
        }

        static RaidKind Pick(ref Rng rng, int level, bool after)
        {
            if (level == WaveTable.Goal) return RaidKind.Kings;
            float roll = rng.NextFloat();
            if (level < 3 || after || roll < 0.52f) return RaidKind.Raid;
            if (roll < 0.70f) return RaidKind.Horde;
            if (roll < 0.83f) return RaidKind.Hardened;
            int sort = rng.RangeInclusive(0, 3);
            return sort == 0 && level > 14 ? RaidKind.Kings : sort <= 1 && level >= 8 ? RaidKind.Giants : sort <= 2 && level >= 6 ? RaidKind.Knights : RaidKind.Runners;
        }

        internal void Restore(int repelled, int nextDay, int streak, RaidKind kind, float strength, bool hard = false)
        {
            Hard = hard;
            Repelled = Math.Max(0, repelled);
            NextDay = Math.Max(1, nextDay);
            Streak = Num.Clamp(streak, 0, LongestStreak + 1);
            Next = new Raid(Repelled + 1, (RaidKind)Num.Clamp((int)kind, 0, (int)RaidKind.Kings), Num.Clamp(strength, WaveTable.First, 5000f));
        }

        /// <summary>Нападение такого номера будет этой же ночью: для проверок и пробной игры.</summary>
        public void Summon(int level, RaidKind kind = RaidKind.Raid)
        {
            var usual = Raid.Usual(level);
            Restore(level - 1, _s.Cycle.Day, 0, kind, usual.Strength * Surge(kind) * Might(level), Hard);
        }

        /// <summary>Партия из прежней версии: там нападали каждую ночь, поэтому отбито столько, сколько ночей прошло.</summary>
        internal void Convert(int day)
        {
            var usual = Raid.Usual(day);
            Restore(day - 1, day, 0, usual.Kind, usual.Strength);
        }
    }

    public sealed partial class GameSession
    {
        /// <summary>Когда и с чем придут мертвецы.</summary>
        public readonly RaidCalendar Raids;
        bool _howled;

        /// <summary>Мертвецов этой ночью нет или они кончились.</summary>
        internal bool DeadGone => !Wave.Active || Wave.Cleared;
        /// <summary>Можно ли рассветать: нападение отбито, а тихая ночь прошла.</summary>
        bool NightOver => Sky.Quiet && (Wave.Active ? Wave.Cleared : Cycle.PhaseTime >= Config.CalmNight * Config.Haste);

        /// <summary>В сумерках слышен вой: этой ночью нападут.</summary>
        void HowlTick()
        {
            if (!Cycle.IsDusk) { _howled = false; return; }
            if (_howled) return;
            _howled = true;
            if (Raids.Tonight) { Howled?.Invoke(); Tell("Вдалеке вой: ночью нападут"); }
        }
        public event Action Howled;
    }
}
