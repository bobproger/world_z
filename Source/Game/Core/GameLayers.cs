namespace Shashki
{
    /// <summary>Слои физики и рендера. Порядок совпадает с настройками проекта, их пишет ProjectSetup.</summary>
    public static class GameLayers
    {
        /// <summary>Окружение без физики.</summary>
        public const int Default = 0;
        /// <summary>Полотно дороги: по нему ездят колёса.</summary>
        public const int Road = 1;
        /// <summary>Ограждения и другие неподвижные препятствия.</summary>
        public const int Barrier = 2;
        /// <summary>Кузов игрока.</summary>
        public const int Player = 3;
        /// <summary>Колёса игрока: только подвеска, без столкновений с кузовами.</summary>
        public const int Wheels = 4;
        /// <summary>Попутные автомобили.</summary>
        public const int Traffic = 5;
        /// <summary>Оторвавшиеся детали и обломки.</summary>
        public const int Debris = 6;
        /// <summary>Салон и кузов игрока, скрываемые или показываемые по виду камеры.</summary>
        public const int Interior = 7;

        /// <summary>Имена слоёв для настроек проекта.</summary>
        public static readonly string[] Names = { "Default", "Road", "Barrier", "Player", "Wheels", "Traffic", "Debris", "Interior" };

        /// <summary>Матрица столкновений: для каждого слоя - битовая маска слоёв, с которыми он взаимодействует.</summary>
        public static uint[] CollisionMatrix()
        {
            var m = new uint[32];
            void Pair(int a, int b)
            {
                m[a] |= 1u << b;
                m[b] |= 1u << a;
            }
            Pair(Road, Player);
            Pair(Road, Wheels);
            Pair(Road, Traffic);
            Pair(Road, Debris);
            Pair(Barrier, Player);
            Pair(Barrier, Traffic);
            Pair(Barrier, Debris);
            Pair(Player, Traffic);
            Pair(Traffic, Traffic);
            return m;
        }
    }
}
