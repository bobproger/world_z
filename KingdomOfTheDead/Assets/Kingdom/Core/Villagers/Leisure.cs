namespace Kotd.Core
{
    /// <summary>Посидеть у сердца или погреть у него руки. Дел нет, но и столбом никто не стоит.</summary>
    public sealed class Rest : Errand
    {
        readonly Vec2 _spot;
        readonly bool _sit;
        readonly int _beats;
        int _beat;
        public Rest(GameSession s, Villager v, Vec2 spot, bool sit, int beats) : base(s, v) { _spot = spot; _sit = sit; _beats = beats; }

        public override bool Idle => true;
        public override Vec2 Spot => _spot;
        public override float Close => 0.3f;
        public override float Near => 0.9f;
        /// <summary>Мертвец на виду: встаёт и не спускает с него глаз.</summary>
        Enemy Seen => Folk.Closest(V.Position, 14f);
        public override Vec2 Face => Seen is Enemy e ? e.Position : S.Heart != null ? S.Heart.Position : _spot + Vec2.FromYaw(V.Yaw);
        public override VillagerAct Act => Seen != null ? VillagerAct.None : _sit ? VillagerAct.Sit : VillagerAct.Warm;
        public override float Beat => 3f;
        public override bool Strike() => ++_beat >= _beats;
        public override string Going => "Идёт к сердцу";
        public override string Doing => !_sit ? "Греется у сердца" : S.Cycle.Phase == DayPhase.Day && !S.Cycle.Evening(Settlement.HideBefore) ? "Отдыхает у сердца" : "Прячется у сердца";
    }

    /// <summary>
    /// Поговорить с тем, кто тоже свободен. Первый подходит, второй ждёт его на месте; говорят по очереди и расходятся вместе.
    /// </summary>
    public sealed class Chat : Errand
    {
        public const float Apart = 1.15f;
        const int Phrases = 6;
        readonly Villager _with;
        readonly Vec2 _spot;
        readonly bool _first;
        int _said;
        /// <summary>first — кто подходит и начинает разговор.</summary>
        public Chat(GameSession s, Villager v, Villager with, bool first) : base(s, v)
        {
            _with = with;
            _first = first;
            var away = v.Position - with.Position;
            _spot = first ? with.Position + (away.SqrLength > 0.01f ? away.Normalized : Vec2.FromYaw(with.Yaw)) * Apart : v.Position;
        }

        public override bool Idle => true;
        /// <summary>Собеседника позвали по делу — разговор окончен.</summary>
        public override bool Valid => _with.Exposed && _with.Brain.Errand is Chat c && c._with == V;
        bool Together => Vec2.Distance(V.Position, _with.Position) < Apart + 0.7f;
        public override Vec2 Spot => _spot;
        public override float Close => 0.2f;
        public override float Near => 0.8f;
        public override Vec2 Face => _with.Position;
        public override VillagerAct Act => Together && _said % 2 == (_first ? 0 : 1) ? VillagerAct.Talk : VillagerAct.None;
        public override float Beat => 3.2f;
        public override bool Strike() => Together && ++_said >= Phrases;
        public override string Going => "Идёт поговорить";
        public override string Doing => "Беседует";
    }

    /// <summary>Мертвец рядом, а укрыться негде: бежит туда, где до мертвецов дальше.</summary>
    public sealed class Flee : Errand
    {
        readonly Vec2 _spot;
        public Flee(GameSession s, Villager v, Vec2 spot) : base(s, v) { _spot = spot; }

        public override Vec2 Spot => _spot;
        public override float Close => 0.5f;
        public override float Near => 1.2f;
        public override float Beat => 0.5f;
        public override bool Run => true;
        public override bool Strike() => true;
        public override string Going => "Убегает от мертвеца";
        public override string Doing => "Прячется от мертвеца";
    }
}
