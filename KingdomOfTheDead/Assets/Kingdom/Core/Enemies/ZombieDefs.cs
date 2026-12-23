namespace Kotd.Core
{
    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum ZombieType { Ordinary = 1, Fast = 2, Armored = 3, Mutant = 4, Knight = 5, King = 6, Troll = 7, Ogre = 8 }

    public readonly struct ZombieAttack
    {
        public readonly string Clip;
        /// <summary>Длина клипа, момент контакта и вылет удара — из манифестов V2 и замеров по модели.</summary>
        public readonly float Length, Contact, Reach, Damage;
        public ZombieAttack(string clip, float length, float contact, float reach, float damage) { Clip = clip; Length = length; Contact = contact; Reach = reach; Damage = damage; }
    }

    public sealed class ZombieDef
    {
        public ZombieType Type;
        public string Name;
        public float Health, Radius, Height, Aggro;
        /// <summary>Скорость, при которой стопы в клипе не скользят; Pace ускоряет и ход, и анимацию одинаково.</summary>
        public float WalkSpeed, RunSpeed, Pace;
        /// <summary>Доля поглощаемого урона спереди (доспех).</summary>
        public float Armor;
        /// <summary>Урон за одно попадание, ниже которого враг не сбивается с удара.</summary>
        public float Poise;
        public float BuildingDamage = 1f, HitLength, DeathLength, Cooldown = 0.55f;
        /// <summary>Тролль: раны затягиваются сами, столько здоровья в секунду. Огонь это останавливает.</summary>
        public float Mending;
        /// <summary>Огр: удар сотрясает землю, и достаётся всем ближе этого к месту удара, м.</summary>
        public float Quake;
        /// <summary>Осадный: идёт к постройкам и не бросает их ради далёкой приманки.</summary>
        public bool Siege;
        public ZombieAttack[] Attacks;

        /// <summary>Встаёт с земли столько же, сколько падал.</summary>
        public float RiseLength => DeathLength;
        public float WalkPace => WalkSpeed * Pace;
        public float RunPace => RunSpeed * Pace;

        public static readonly ZombieDef[] All =
        {
            new ZombieDef { Type = ZombieType.Ordinary, Name = "Мертвец", Health = 62, Radius = 0.34f, Height = 1.79f, Aggro = 12, WalkSpeed = 0.629f, RunSpeed = 1.46f, Pace = 1.15f, Poise = 0, HitLength = 0.333f, DeathLength = 2.367f,
                Attacks = new[] { new ZombieAttack("Attack_01", 1.8f, 0.60f, 0.75f, 12), new ZombieAttack("Attack_02", 0.433f, 0.267f, 1.25f, 8) } },
            new ZombieDef { Type = ZombieType.Fast, Name = "Бегун", Health = 46, Radius = 0.32f, Height = 1.82f, Aggro = 18, WalkSpeed = 0.749f, RunSpeed = 1.768f, Pace = 1.7f, Poise = 0, HitLength = 0.433f, DeathLength = 2.367f, Cooldown = 0.35f,
                Attacks = new[] { new ZombieAttack("Attack_01", 1.44f, 0.48f, 1.13f, 10), new ZombieAttack("Attack_02", 0.387f, 0.238f, 1.63f, 7) } },
            new ZombieDef { Type = ZombieType.Armored, Name = "Латник", Health = 130, Radius = 0.38f, Height = 1.94f, Aggro = 11, WalkSpeed = 0.756f, RunSpeed = 1.44f, Pace = 1.0f, Armor = 0.4f, Poise = 22, BuildingDamage = 1.3f, HitLength = 0.417f, DeathLength = 2.601f, Cooldown = 0.8f,
                Attacks = new[] { new ZombieAttack("Attack_01", 2.0f, 0.667f, 1.19f, 17), new ZombieAttack("Attack_02", 1.152f, 0.20f, 0.92f, 11) } },
            new ZombieDef { Type = ZombieType.Mutant, Siege = true, Name = "Мутант", Health = 320, Radius = 0.62f, Height = 2.5f, Aggro = 13, WalkSpeed = 0.70f, RunSpeed = 1.49f, Pace = 1.1f, Armor = 0.1f, Poise = 34, BuildingDamage = 2.1f, HitLength = 0.407f, DeathLength = 2.958f, Cooldown = 1.0f,
                Attacks = new[] { new ZombieAttack("Attack_01", 0.556f, 0.299f, 2.47f, 20), new ZombieAttack("Attack_02", 2.279f, 0.717f, 1.67f, 32) } },
            new ZombieDef { Type = ZombieType.Knight, Name = "Проклятый рыцарь", Health = 210, Radius = 0.4f, Height = 2.02f, Aggro = 14, WalkSpeed = 0.835f, RunSpeed = 1.698f, Pace = 1.2f, Armor = 0.35f, Poise = 28, BuildingDamage = 1.6f, HitLength = 0.456f, DeathLength = 2.367f, Cooldown = 0.5f,
                Attacks = new[] { new ZombieAttack("Attack_01", 0.777f, 0.125f, 0.73f, 13), new ZombieAttack("Attack_02", 1.667f, 0.567f, 1.26f, 24) } },
            new ZombieDef { Type = ZombieType.King, Siege = true, Name = "Король мёртвых", Health = 680, Radius = 0.6f, Height = 2.55f, Aggro = 18, WalkSpeed = 1.023f, RunSpeed = 2.923f, Pace = 0.85f, Armor = 0.25f, Poise = 40, BuildingDamage = 1.8f, HitLength = 0.355f, DeathLength = 2.659f, Cooldown = 0.7f,
                Attacks = new[] { new ZombieAttack("Attack_01", 1.026f, 0.183f, 1.42f, 22), new ZombieAttack("Attack_02", 2.0f, 0.63f, 1.48f, 36) } },
            // Живые великаны поздних ночей. Замеры ударов — из Tools/assets/build_giants.py.
            new ZombieDef { Type = ZombieType.Troll, Name = "Тролль", Health = 430, Radius = 0.6f, Height = 3.0f, Aggro = 19, WalkSpeed = 0.642f, RunSpeed = 1.351f, Pace = 1.35f, Armor = 0.05f, Poise = 40, BuildingDamage = 1.6f, Mending = 7f, HitLength = 0.6f, DeathLength = 3.233f, Cooldown = 0.9f,
                Attacks = new[] { new ZombieAttack("Attack_01", 1.167f, 0.63f, 2.9f, 24), new ZombieAttack("Attack_02", 2.267f, 0.72f, 2.05f, 34) } },
            new ZombieDef { Type = ZombieType.Ogre, Name = "Огр", Health = 600, Radius = 0.68f, Height = 2.7f, Aggro = 13, WalkSpeed = 0.831f, RunSpeed = 2.21f, Pace = 0.85f, Armor = 0.15f, Poise = 55, BuildingDamage = 3.2f, Quake = 2.3f, Siege = true, HitLength = 0.533f, DeathLength = 2.767f, Cooldown = 1.3f,
                Attacks = new[] { new ZombieAttack("Attack_01", 2.2f, 0.73f, 2.0f, 34), new ZombieAttack("Attack_02", 2.1f, 0.66f, 1.8f, 28) } }
        };

        public static ZombieDef Get(ZombieType type) => All[(int)type - 1];
    }
}
