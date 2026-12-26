using System;

namespace Kotd.Core
{
    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum DayPhase { Day = 0, Night = 1, Aftermath = 2, Dawn = 3 }

    public sealed class GameConfig
    {
        /// <summary>День 12 минут: немного больше времени для дальних маршрутов и строительства. Старые сохранения масштабируют время дня.</summary>
        public const float DefaultDayLength = 720f;
        public float DayLength = DefaultDayLength;
        public const float FormerDayLength = 1200f;
        public float DuskWarning = 120f, AftermathLength = 5f, DawnLength = 20f;
        /// <summary>Тихая ночь без нападения длится столько, с.</summary>
        public float CalmNight = 75f;
        public float RespawnDelay = 8f, RespawnHealth = 0.5f, SlowerReturn = 4f;
        /// <summary>Хижина лечит героя внутри и у порога, на таком расстоянии от стен.</summary>
        public float HutHealPerSecond = 4f, HutDistance = 2f;
        public int FarmFood = 3, BagSlots = 25;
        public float AutosaveInterval = 60f;
        /// <summary>Бесконечные припасы: всё бесплатно, расходное в сумке пополняется само, люди приходят сами.</summary>
        public bool Endless;
        /// <summary>Во сколько раз короче вечерние сроки: за сколько до ночи темнеет и люди бросают работу.</summary>
        public float Haste = 1f;

        /// <summary>Приходят ли в поселение люди сами. Выключают только проверки, где считают работу одного человека.</summary>
        public bool Refugees = true;
        /// <summary>Живут ли на острове звери.</summary>
        public bool Wildlife = true;

        /// <summary>Быстрая проба: посмотреть, как идёт игра. Ночь через минуту, припасы бесконечны.</summary>
        public static GameConfig Trial() => new GameConfig { DayLength = 60f, DawnLength = 8f, AftermathLength = 3f, Haste = 0.2f, Endless = true };
    }

    /// <summary>День → ночь (пока жив последний зомби, а тихая — чуть больше минуты) → короткая пауза → плавный рассвет → следующий день.</summary>
    public sealed class DayCycle
    {
        readonly GameConfig _config;
        public DayPhase Phase { get; private set; } = DayPhase.Day;
        public int Day { get; private set; } = 1;
        public float PhaseTime { get; private set; }
        public event Action<DayPhase> PhaseChanged;

        public DayCycle(GameConfig config) { _config = config; }

        public float TimeToNight => Phase == DayPhase.Day ? MathF.Max(0f, _config.DayLength - PhaseTime) : 0f;
        public bool IsDusk => Phase == DayPhase.Day && TimeToNight <= _config.DuskWarning * _config.Haste;
        /// <summary>Идёт день, и до ночи меньше стольких секунд.</summary>
        public bool Evening(float seconds) => Phase == DayPhase.Day && TimeToNight < seconds * _config.Haste;
        public bool IsNight => Phase == DayPhase.Night || Phase == DayPhase.Aftermath;

        /// <summary>0 — глубокая ночь, 1 — день. На закате и рассвете меняется плавно.</summary>
        public float Daylight
        {
            get
            {
                switch (Phase)
                {
                    case DayPhase.Day: return Num.SmoothStep(0f, 75f * _config.Haste, TimeToNight);
                    case DayPhase.Dawn: return Num.SmoothStep(0f, _config.DawnLength, PhaseTime);
                    default: return 0f;
                }
            }
        }

        /// <summary>Положение солнца: 0 — восход, 1 — закат.</summary>
        public float SunProgress => Phase == DayPhase.Day ? Num.Clamp01(PhaseTime / _config.DayLength) : Phase == DayPhase.Dawn ? 0f : 1f;

        public void Tick(float dt, bool waveCleared)
        {
            PhaseTime += dt;
            switch (Phase)
            {
                case DayPhase.Day: if (PhaseTime >= _config.DayLength) Enter(DayPhase.Night); break;
                case DayPhase.Night: if (waveCleared) Enter(DayPhase.Aftermath); break;
                case DayPhase.Aftermath: if (PhaseTime >= _config.AftermathLength) Enter(DayPhase.Dawn); break;
                case DayPhase.Dawn: if (PhaseTime >= _config.DawnLength) { Day++; Enter(DayPhase.Day); } break;
            }
        }

        /// <summary>Копия чужого мира: время идёт само, а фазу меняет хозяин.</summary>
        public void Glide(float dt) => PhaseTime = Phase == DayPhase.Day ? MathF.Min(_config.DayLength, PhaseTime + dt) : PhaseTime + dt;

        /// <summary>Только для проверок и автопрогона: приближает закат. В обычной игре время не ускоряется.</summary>
        public void SkipTo(float timeToNight) { if (Phase == DayPhase.Day && TimeToNight > timeToNight) PhaseTime = _config.DayLength - timeToNight; }

        void Enter(DayPhase phase) { Phase = phase; PhaseTime = 0f; PhaseChanged?.Invoke(phase); }
        public void Restore(DayPhase phase, int day, float time) { Phase = phase; Day = Math.Max(1, day); PhaseTime = MathF.Max(0f, time); }
    }
}
