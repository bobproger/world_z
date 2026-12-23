namespace Kotd.Core
{
    /// <summary>Что житель делает руками прямо сейчас: по этому слой Unity выбирает клип и предмет в руке.</summary>
    public enum VillagerAct { None, Chop, Hammer, Dig, Draw, Take, Put, Strike, Down, Sit, Warm, Talk, Sleep }

    /// <summary>Что тело сообщает мозгу. Дорогу ищет навигация движка, решения принимает мозг.</summary>
    public struct VillagerSenses
    {
        /// <summary>До места из прошлого намерения не дойти.</summary>
        public bool Blocked;
        /// <summary>Дорога кончилась: ближе к месту уже не подойти.</summary>
        public bool Arrived;
    }

    public struct VillagerIntent
    {
        public bool Move, Run;
        /// <summary>Идти по прямой: сквозь дверь дома, где общей навигации нет.</summary>
        public bool Straight;
        public Vec2 Destination;
        /// <summary>Остановиться на этом расстоянии, м. Если ближе не подпускают, годится и всё, что не дальше Slack.</summary>
        public float Near, Slack;
        public bool Turn;
        public float FaceYaw;
        public VillagerAct Act;
        /// <summary>Доля текущего движения, 0…1. Контакт всегда на середине, поэтому клип и правила не расходятся.</summary>
        public float Beat;
        /// <summary>Длина всего движения, с.</summary>
        public float BeatTime;
        /// <summary>Топор, молот или меч дошёл до цели именно в этом шаге.</summary>
        public bool Contact;
    }

    /// <summary>Житель: состояние, которое сохраняется, и мозг, который его ведёт.</summary>
    public sealed class Villager
    {
        public const float Radius = 0.3f, WalkPace = 1.5f, RunPace = 3.1f;
        public readonly VillagerDef Def;
        public readonly Hideout Hideout;
        public readonly VillagerBrain Brain;
        public VillagerStage Stage;
        public Job Job;
        public Vec2 Position;
        public float Elevation, Yaw, Health;
        /// <summary>Что несёт в руках.</summary>
        public ItemStack Carried;
        /// <summary>Утром не хватило еды или воды: работает вдвое медленнее, пока не накормят.</summary>
        public bool Hungry;
        /// <summary>Хижина, в которой он ночует: внутри его не достать.</summary>
        public Building Inside;
        /// <summary>Кровать, в которой он спит, и место в комнате, куда он идёт.</summary>
        public Building Bunk;
        public Vec2 Rest;
        /// <summary>Как выспался: уют дома прошлой ночью, 0…5. Выспавшийся работает быстрее.</summary>
        public int Rested;
        /// <summary>Лезет через стену и спрыгнет здесь. Сохраняется это место, а не то, где он висит.</summary>
        public Vec2? Landing;
        public Vec2 Foothold => Landing ?? Position;
        /// <summary>Поза на экране: у хозяина мира её пишет тело, у гостя она приходит от хозяина.</summary>
        public Snap Shown;

        public Villager(VillagerDef def)
        {
            Def = def;
            Hideout = Hideout.For(def.Id);
            Brain = new VillagerBrain(this);
            Position = Hideout.Position;
            Elevation = Hideout.Elevation;
            Yaw = Hideout.Yaw;
            Health = MaxHealth;
        }

        public string Name => Def.Name;
        public float MaxHealth => Job == Job.Guard ? 130f : 70f;
        public bool Wounded => Health <= 0f;
        public bool Settled => Stage == VillagerStage.Settled;
        /// <summary>Может ли его достать мертвец.</summary>
        public bool Exposed => Stage != VillagerStage.Hidden && !Wounded && Inside == null;
        /// <summary>Одной строкой: чем занят. Показывается в списке жителей.</summary>
        public string Status => Brain.Status;
        /// <summary>Свободен: ничем полезным не занят и не идёт.</summary>
        public bool Free => Settled && Exposed && Brain.Errand != null && Brain.Errand.Idle;
    }

    /// <summary>План постройки: место занято, но самой постройки ещё нет. Материалы тратятся, когда строитель берётся за работу.</summary>
    public sealed class Plan
    {
        /// <summary>Будущая постройка со своим номером, местом и высотой.</summary>
        public readonly Building Site;
        public bool Paid;
        /// <summary>0…1.</summary>
        public float Progress;
        public Plan(Building site) { Site = site; }

        /// <summary>Время работы одного строителя, с: частокол около 10, хижина около 40.</summary>
        public float Labour
        {
            get
            {
                int units = 0;
                foreach (var p in Site.Def.Cost.Parts) units += p.Count;
                return 4f + units * 0.8f;
            }
        }
    }
}
