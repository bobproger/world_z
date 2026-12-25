using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    public enum SteedGait { Stand, Walk, Gallop, Trot }

    /// <summary>
    /// Ход коня под седлом. До половины джойстика он идёт шагом, чуть дальше рысью, потом лёгким галопом, дальше — лёгким галопом,
    /// а на спринте — во весь опор. Конь тяжёлый: разгоняется и поворачивает плавно и только вперёд, на месте разворачивается шагом.
    /// </summary>
    public static class SteedMotion
    {
        public const float Walk = 1.4f, Trot = 3f, Canter = 5.4f, Gallop = 10f, Acceleration = 5.5f, Braking = 9f;
        /// <summary>Половина ширины груди и вынос морды и крупа от середины, м.</summary>
        public const float HalfWidth = 0.38f * Size, Nose = 1.16f * Size, Rump = 0.86f * Size;
        /// <summary>Во сколько раз конь крупнее своей модели.</summary>
        public const float Size = 1.1f;
        /// <summary>Замеры по модели: путь за один цикл шага и галопа без скольжения копыт, м.</summary>
        public const float WalkStride = 1.614f * Size, TrotStride = 1.714f * Size, CanterStride = 3.067f * Size, GallopStride = 3.995f * Size;
        /// <summary>Границы ходов: вверх и вниз разные, иначе ход мигал бы.</summary>
        const float ToTrot = 1.95f, FromTrot = 1.65f;
        /// <summary>Быстрее этого рысь сменяется галопом, медленнее второго числа — обратно. Между ними ход прежний, иначе он бы дёргался.</summary>
        const float ToGallop = 3.7f, ToWalk = 3.1f;
        /// <summary>Скорость разворота, когда просят повернуть почти назад.</summary>
        const float Wheel = 1.2f;

        public static float SpeedFor(float tilt, bool sprint) => tilt < 0.12f ? 0f : sprint ? Gallop : tilt < 0.5f ? Walk : tilt < 0.7f ? Trot : Num.Lerp(Canter * 0.8f, Canter, (tilt - 0.7f) / 0.2f);

        /// <summary>Поворот, °/с: на галопе дуга шире, чем на шагу.</summary>
        public static float TurnAt(float speed) => speed < Canter ? Num.Lerp(150f, 98f, speed / Canter) : Num.Lerp(98f, 72f, (speed - Canter) / (Gallop - Canter));

        /// <summary>С телегой круче не повернуть, °/с: ей нужно место.</summary>
        public static float TurnTowing(float speed) => Num.Clamp(30f + speed * 16f, 30f, 88f);

        /// <summary>Один шаг езды: джойстик задаёт скорость и курс, конь к ним стремится. tows — он тянет телегу.</summary>
        public static void Ride(ref float speed, ref float yaw, float tilt, bool sprint, float course, float dt, bool tows = false)
        {
            float want = SpeedFor(tilt, sprint);
            if (want > 0f)
            {
                float off = MathF.Abs(Angles.Delta(yaw, course));
                if (off > 50f) want = MathF.Min(want, Num.Lerp(want, Wheel, (off - 50f) / 45f));
                yaw = Angles.MoveTowards(yaw, course, (tows ? TurnTowing(speed) : TurnAt(speed)) * dt);
            }
            speed = Toward(speed, want, dt);
        }

        public static float Toward(float speed, float want, float dt)
        {
            float step = (want > speed ? Acceleration : Braking) * dt;
            return MathF.Abs(want - speed) <= step ? want : speed + MathF.Sign(want - speed) * step;
        }

        public static SteedGait GaitFor(float speed, SteedGait now)
        {
            if (speed < 0.12f) return SteedGait.Stand;
            if (speed > (now == SteedGait.Gallop ? ToWalk : ToGallop)) return SteedGait.Gallop;
            return speed > (now == SteedGait.Trot || now == SteedGait.Gallop ? FromTrot : ToTrot) ? SteedGait.Trot : SteedGait.Walk;
        }

        /// <summary>Сколько в скачке карьера: 0 — лёгкий галоп, 1 — во весь опор. По этому числу смешиваются оба движения.</summary>
        public static float Flat(float speed)
        {
            float t = Num.Clamp((speed - Canter) / (Gallop * 0.92f - Canter), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Циклов в секунду: копыто в опоре едет назад ровно со скоростью земли. Только на самом медленном галопе и рыси ноги не ходят
        /// реже, чем может живой конь.
        /// </summary>
        public static float Cycles(SteedGait gait, float speed)
        {
            if (gait == SteedGait.Stand) return 0f;
            if (gait == SteedGait.Walk) return MathF.Min(speed / WalkStride, 1.6f);
            if (gait == SteedGait.Trot) return Num.Clamp(speed / TrotStride, 1.15f, 1.9f);
            return MathF.Max(1.3f, speed / Num.Lerp(CanterStride, GallopStride, Flat(speed)));
        }

        /// <summary>
        /// Поправка курса, °: конь сам огибает ствол или камень, в который его направили на скорости. Сильнее 34° не уводит, поэтому
        /// направление всегда выбирает всадник. Шагом он обходит иначе: Around.
        /// </summary>
        public static float Avoid(Vec2 at, float yaw, float speed, IReadOnlyList<Obstacle> near)
        {
            if (speed < Stroll) return 0f;
            var forward = Vec2.FromYaw(yaw);
            var right = Vec2.FromYaw(yaw + 90f);
            float nearest = MathF.Max(3f, speed * 0.85f), turn = 0f;
            foreach (var o in near)
            {
                var d = o.Position - at;
                float along = Vec2.Dot(d, forward), side = Vec2.Dot(d, right), need = o.Radius + HalfWidth + 0.3f;
                if (along < 0.3f || along > nearest || MathF.Abs(side) >= need) continue;
                nearest = along;
                turn = (side >= 0f ? -1f : 1f) * MathF.Atan2(need - MathF.Abs(side), along) * Angles.Rad2Deg;
            }
            return Num.Clamp(turn * 1.5f, -34f, 34f);
        }

        /// <summary>Медленнее этого конь идёт шагом: препятствие обходит вплотную, а не загодя.</summary>
        public const float Stroll = 2f;

        /// <summary>
        /// Курс шагом: если на пути в двух шагах бочка, камень или ствол, конь идёт по касательной к ним с той стороны, куда уже смотрит.
        /// Путь свободен — курс всадника не меняется.
        /// </summary>
        public static float Around(Vec2 at, float yaw, float course, IReadOnlyList<Obstacle> near)
        {
            const float look = 1.3f;
            // Обойдя первое, можно упереться во второе: проверяется ещё раз.
            for (int pass = 0; pass < 2; pass++)
            {
                float closest = float.MaxValue, bearing = 0f, half = 0f;
                foreach (var o in near)
                {
                    var d = o.Position - at;
                    float far = d.Length, need = o.Radius + HalfWidth + 0.1f;
                    if (far - need >= MathF.Min(look, closest)) continue;
                    float wide = far <= need ? 90f : MathF.Asin(need / far) * Angles.Rad2Deg;
                    if (MathF.Abs(Angles.Delta(course, d.Yaw)) >= wide) continue;
                    closest = far - need;
                    bearing = d.Yaw;
                    half = wide;
                }
                if (half == 0f) break;
                float left = bearing - half - 1f, right = bearing + half + 1f;
                course = MathF.Abs(Angles.Delta(yaw, left)) <= MathF.Abs(Angles.Delta(yaw, right)) ? left : right;
            }
            return course;
        }

        // ---------------------------------------------------------------- прыжок

        /// <summary>
        /// Клип прыжка сам поднимает копыта, поэтому контроллер добавляет лишь невысокую дугу: вместе они проходят над оградой 0,95 м.
        /// Клип начинается не с нуля: первые 0,2 с в нём — ещё обычный скок.
        /// </summary>
        public const float JumpFrom = 0.20f, JumpLaunch = 0.50f, JumpSpeed = 3.1f, JumpLength = 1.458f, JumpMinSpeed = 3.6f;
        /// <summary>Скорость в полёте не ниже этой: медленнее копыта не успели бы пройти над оградой.</summary>
        public const float JumpCarry = 4.8f;
        /// <summary>От толчка до верхней точки, с.</summary>
        public const float JumpRise = JumpSpeed / HeroMotion.Gravity;

        /// <summary>
        /// Когда толкаться, если до середины ограды far метров. Меньше нуля — рано, ждать. Иначе это момент клипа, с которого его начать,
        /// чтобы верхняя точка пришлась точно на ограду. Больше JumpLaunch — поздно, конь осадит.
        /// </summary>
        public static float JumpStart(float far, float speed)
        {
            float start = JumpLaunch + JumpRise - far / MathF.Max(speed, JumpCarry);
            return start < JumpFrom - 0.02f ? -1f : MathF.Max(JumpFrom, start);
        }

        /// <summary>На сколько клип поднимает нижнее копыто над корнем модели в момент t, м. По замерам клипа Gallop_Jump.</summary>
        public static float HoofLift(float t)
        {
            float best = 0f;
            for (int i = 1; i < Hoof.Length; i++)
                if (t >= Hoof[i - 1].X && t <= Hoof[i].X) best = Num.Lerp(Hoof[i - 1].Z, Hoof[i].Z, (t - Hoof[i - 1].X) / (Hoof[i].X - Hoof[i - 1].X));
            return best;
        }
        static readonly Vec2[] Hoof = { new Vec2(0.50f, 0f), new Vec2(0.55f, 0.12f), new Vec2(0.73f, 0.59f), new Vec2(0.91f, 0.52f), new Vec2(1.09f, 0.13f), new Vec2(1.14f, 0f) };
    }
}
