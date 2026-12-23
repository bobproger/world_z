using System;

namespace Kotd.Core
{
    /// <summary>Что делают мечники лагеря. Числа в сохранениях и сообщениях: не менять.</summary>
    public enum CampOrder { Guard = 0, Stay = 1, Follow = 2 }

    /// <summary>
    /// Военный лагерь: сколько людей в нём помещается, чему и где учат. Вместимость и второй лагерь задал владелец,
    /// цены и время обучения — настраиваемый баланс. Места площадки те же, что в модели KD_MilitaryCamp.
    /// </summary>
    public static class CampRules
    {
        public const int MaxCamps = 2, SecondCampHeart = 5;
        /// <summary>Полное обучение одного бойца у снаряда, с.</summary>
        public const float DrillSeconds = 60f;
        static readonly int[] Places = { 5, 10, 20, 30, 50 };
        public static int Capacity(int level) => Places[Num.Clamp(level, 1, Places.Length) - 1];
        /// <summary>Сколько человек занимаются сразу, остальные ждут очереди.</summary>
        public static int Posts(int level) => 1 + Num.Clamp(level, 1, Places.Length);

        static readonly Cost ArcherPrice = Cost.Of(ItemId.Wood, 6, ItemId.Cloth, 2), SwordPrice = Cost.Of(ItemId.Iron, 4, ItemId.Cloth, 1);
        public static bool Teaches(Job trade) => trade == Job.Archer || trade == Job.Swordsman;
        public static Cost Price(Job trade) => trade == Job.Archer ? ArcherPrice : SwordPrice;

        /// <summary>Чучела для меча и щиты-мишени: x — вправо, z — к фасаду.</summary>
        public static readonly Vec2[] Dummies = { new Vec2(-3.4f, 1.6f), new Vec2(-1.7f, 1.6f), new Vec2(0f, 1.6f) };
        public static readonly Vec2[] Butts = { new Vec2(2.4f, -2.9f), new Vec2(3.7f, -2.9f) };
        /// <summary>Палатка: середина, ширина и глубина.</summary>
        public static readonly Vec2 TentAt = new Vec2(-1.3f, -1.95f), TentSize = new Vec2(5.2f, 2.9f);
        const float Lunge = 1.02f;

        public static Vec2 Place(Building camp, Vec2 local) => camp.Position + camp.Footprint.Right * local.X + camp.Footprint.Forward * local.Z;

        /// <summary>Место ученика и то, на что он смотрит.</summary>
        public static void Post(Building camp, Job trade, int index, out Vec2 at, out Vec2 face)
        {
            if (trade == Job.Archer)
            {
                var butt = Butts[index % Butts.Length];
                float x = butt.X + (index % 4 < 2 ? -0.25f : 0.45f);
                at = Place(camp, new Vec2(x, index < 4 ? 2.7f : 3.5f));
                face = Place(camp, butt);
                return;
            }
            var dummy = Dummies[index % Dummies.Length];
            at = Place(camp, dummy + new Vec2(0f, index % 6 < 3 ? Lunge : -Lunge));
            face = Place(camp, dummy);
        }

        /// <summary>Место в строю перед лагерем: ряды по восемь.</summary>
        public static Vec2 Muster(Building camp, int index) => Place(camp, new Vec2(-3.85f + index % 8 * 1.1f, camp.Def.Depth * 0.5f + 1.5f + index / 8 * 1.15f));

        // ---------------------------------------------------------------- места лучников на башне

        /// <summary>Середина площадки — для игрока, углы — для лучников.</summary>
        public static int Seats(Building tower) => 1 + Num.Clamp(tower.Level, 1, 3);
        const float Corner = 0.86f;
        public static Vec2 Seat(Building tower, int seat)
        {
            float x = seat % 2 == 0 ? -Corner : Corner, z = seat < 2 ? -Corner : Corner;
            return tower.Position + tower.Footprint.Right * x + tower.Footprint.Forward * z;
        }
    }
}
