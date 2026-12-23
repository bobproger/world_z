using System;

namespace Kotd.Core
{
    /// <summary>
    /// Рабочий удар: рубка и добыча камня. Где лезвие в миг контакта, измерено по клипу — те же числа печатает Tools/assets/build_hero_moves.py.
    /// По ним герой встаёт так, чтобы лезвие остановилось в зарубке, а не прошло сквозь ствол.
    /// </summary>
    public sealed class WorkStroke
    {
        public readonly string Clip;
        /// <summary>Куда приходит лезвие: вперёд от ступней и над землёй, м.</summary>
        public readonly float Forward, Height;
        WorkStroke(string clip, float forward, float height) { Clip = clip; Forward = forward; Height = height; }

        /// <summary>Длина клипа, миг контакта, до какого времени лезвие сидит в цели, с какого можно начать следующий удар.</summary>
        public const float Length = 1f, Contact = 14f / 30f, Stuck = 17f / 30f, Chain = 0.84f;
        /// <summary>
        /// Быстрее клипа: удар раз в 0,7 секунды. По камню бьют одним и тем же движением, оно доигрывает до конца, поэтому темп чуть выше.
        /// </summary>
        public const float Pace = 1.2f, RockPace = 1.32f;
        public const float Stamina = 3.5f;
        /// <summary>Поясница: вокруг неё корпус наклоняется, если рез выше или ниже обычного.</summary>
        public const float WaistForward = 0.045f, WaistHeight = 0.875f, MaxLean = 17f;

        public static readonly WorkStroke[] All =
        {
            new WorkStroke("Axe_Down", 1.100f, 0.480f), new WorkStroke("Axe_Flat", 1.069f, 0.535f),
            new WorkStroke("Cut_Down", 1.076f, 0.510f), new WorkStroke("Cut_Flat", 1.073f, 0.525f),
            new WorkStroke("Pick_Low", 0.980f, 0.300f), new WorkStroke("Pick_High", 1.050f, 0.780f),
            new WorkStroke("Cut_Rock", 0.980f, 0.455f)
        };
        const int Axe = 0, Cut = 2, PickLow = 4, PickHigh = 5, CutRock = 6;

        /// <summary>Какой удар взять. turn чередует удар сверху и плоский: первый открывает зарубку, второй выбирает её дно.</summary>
        public static int Choose(Tool tool, bool rock, float height, int turn)
        {
            if (!rock) return (tool == Tool.Sword ? Cut : Axe) + (turn & 1);
            if (tool == Tool.Sword) return CutRock;
            // Топором по камню бьют так же, как киркой: из-за головы.
            return height > (All[PickLow].Height + All[PickHigh].Height) * 0.5f ? PickHigh : PickLow;
        }

        /// <summary>Наклон корпуса, при котором лезвие приходит на высоту height, и вылет лезвия вперёд при этом наклоне.</summary>
        public float Reach(float height, out float lean)
        {
            float x = Forward - WaistForward, y = WaistHeight - Height, arm = MathF.Sqrt(x * x + y * y), rest = MathF.Atan2(y, x) * Angles.Rad2Deg;
            float need = MathF.Asin(Num.Clamp((WaistHeight - height) / arm, -1f, 1f)) * Angles.Rad2Deg;
            lean = Num.Clamp(need - rest, -MaxLean, MaxLean);
            return WaistForward + arm * MathF.Cos((rest + lean) * Angles.Deg2Rad);
        }

        /// <summary>На сколько метров лезвие не попадёт на высоту height даже при полном наклоне: на крутом склоне герой подходит с другой стороны.</summary>
        public float Miss(float height)
        {
            float x = Forward - WaistForward, y = WaistHeight - Height, arm = MathF.Sqrt(x * x + y * y), rest = MathF.Atan2(y, x);
            float low = WaistHeight - arm * MathF.Sin(rest + MaxLean * Angles.Deg2Rad), high = WaistHeight - arm * MathF.Sin(rest - MaxLean * Angles.Deg2Rad);
            return MathF.Max(0f, MathF.Max(low - height, height - high));
        }

        /// <summary>
        /// Где встать. Цель остаётся слева от лезвия на side метров: у ствола это расстояние от оси до дна зарубки, у камня ноль.
        /// from — откуда герой подходит: он встаёт с этой же стороны.
        /// </summary>
        public static void Approach(Vec2 from, Vec2 target, float forward, float side, out Vec2 place, out float yaw)
        {
            var to = target - from;
            var d = to.SqrLength > 1e-6f ? to.Normalized : new Vec2(0f, 1f);
            place = target - d * MathF.Sqrt(forward * forward + side * side);
            yaw = d.Yaw + MathF.Atan2(side, forward) * Angles.Rad2Deg;
        }

        /// <summary>То же для уже начатой зарубки: лезвие должно войти ровно в неё. notch — куда она обращена.</summary>
        public static void Stance(Vec2 target, Vec2 notch, float forward, float side, out Vec2 place, out float yaw)
        {
            // Зарубка справа от героя, значит он смотрит на четверть круга левее неё.
            yaw = notch.Yaw - 90f;
            place = target + notch * side - Vec2.FromYaw(yaw) * forward;
        }
    }
}
