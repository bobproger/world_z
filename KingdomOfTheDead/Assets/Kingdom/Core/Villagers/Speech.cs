using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Пять голосов, которые выбрал владелец: рыцарь, ветеран, Астрид, Бьярни и испуганный парень.</summary>
    public enum Voice { Knight, Veteran, Astrid, Bjarni, Lad }

    /// <summary>О чём говорят. По имени находится запись: «Голос_Повод_01».</summary>
    public enum Cue
    {
        Intro, Heart, Dusk, Night, LastNight, Dawn, Low, HeartHurt, HeroDown, Victory, Defeat, DragonSoon, DragonCame, DragonDown, Hungry, Cold, Horse,
        Order, Greet, Eve, Morning, Arrive, Leave, Built, Breach, Hurt
    }

    /// <summary>
    /// Кто каким голосом говорит и как часто. Правило одно: коротко, по делу и редко, ночью — только предупреждения.
    /// Звучит только на этом телефоне, по сети не ходит и на игру не влияет.
    /// </summary>
    public sealed class Speech
    {
        /// <summary>Между обычными репликами жителей проходит столько секунд; у одного и того же человека — вчетверо больше.</summary>
        public const float Pause = 24f, SamePerson = 95f, Urgent = 7f, Hearing = 14f;

        /// <summary>У человека один голос на всю партию, у беженца — тот же, что у его двойника из деревни.</summary>
        public static Voice Of(VillagerDef v)
        {
            if (v.Woman) return Voice.Astrid;
            switch (v.Body)
            {
                case 2: case 10: return Voice.Bjarni;
                case 6: case 9: return Voice.Lad;
                default: return Voice.Veteran;
            }
        }

        /// <summary>Чуть выше или ниже: пять женщин говорят одной записью, но не одинаково.</summary>
        public static float Pitch(VillagerDef v) => 1f + ((v.Id * 37 % 9) - 4) * 0.011f;

        /// <summary>Важное говорят сразу: пролом, рана, просьба о помощи.</summary>
        public static bool Pressing(Cue cue) => cue == Cue.Breach || cue == Cue.Hurt || cue == Cue.Order || cue == Cue.Arrive || cue == Cue.Leave;

        readonly Dictionary<int, float> _said = new Dictionary<int, float>();
        float _last = -1000f;

        /// <summary>Можно ли сейчас сказать; если да — время отмечено. who — номер жителя, 0 — герой.</summary>
        public bool Allow(int who, Cue cue, float now)
        {
            bool pressing = who == 0 || Pressing(cue);
            if (now - _last < (pressing ? Urgent : Pause) && cue != Cue.Order) return false;
            if (!pressing && _said.TryGetValue(who, out float when) && now - when < SamePerson) return false;
            _last = now; _said[who] = now;
            return true;
        }

        /// <summary>Что сказать герою, который подошёл: голодный о еде, вечером о ночи, утром о прошедшей, днём о своём.</summary>
        public static Cue Passing(bool hungry, DayPhase phase, bool raidTonight, bool dusk, bool morningAfter)
            => phase == DayPhase.Night ? Cue.Night : hungry ? Cue.Hungry : morningAfter ? Cue.Morning : dusk && raidTonight ? Cue.Eve : Cue.Greet;
    }
}
