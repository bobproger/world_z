namespace Kotd.Core
{
    /// <summary>Что житель делает руками прямо сейчас: по этому слой Unity выбирает клип и предмет в руке.</summary>
    public enum VillagerAct { None, Chop, Hammer, Dig, Draw, Take, Put, Strike, Down, Sit, Warm, Talk, Sleep, Shoot, ClimbUp, ClimbDown }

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
        /// <summary>Насколько выше или ниже себя стреляет, градусы: с башни бьют вниз.</summary>
        public float Pitch;
        /// <summary>Идёт сам, но место ему считают правила: площадка башни и подход к её лестнице.</summary>
        public bool Paced;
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
        /// <summary>Где он прятался. null — беженец: он пришёл сам.</summary>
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
        /// <summary>Сколько утр подряд ему не дали поесть и попить. Терпит не вечно: см. Settlement.Patience.</summary>
        public int Starved;
        /// <summary>Собрался и уходит. Накормили по дороге — остаётся.</summary>
        public bool Leaving;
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
            if (Hideout != null) { Position = Hideout.Position; Elevation = Hideout.Elevation; Yaw = Hideout.Yaw; }
            Health = MaxHealth;
        }

        /// <summary>Военный лагерь, к которому он приписан: учится там или уже служит.</summary>
        public Building Camp;
        /// <summary>Чему учится, и доля пройденного, 0…1. Job.None — не учится.</summary>
        public Job Trade;
        public float Drill;
        /// <summary>Башня, на которой стоит или на которую лезет, и его место на площадке.</summary>
        public Building Perch;
        public int Seat;
        /// <summary>Повозка, в которой он едет. Место на скамье — Seat.</summary>
        public Cart Cart;
        /// <summary>Правила переставили его сами: тело обязано встать на новое место.</summary>
        public bool Moved;

        public string Name => Def.Name;
        public bool Soldier => CampRules.Teaches(Job);
        public bool Training => Trade != Job.None;
        /// <summary>Не бежит от мертвецов и не прячется на ночь.</summary>
        public bool Fighter => Soldier || Job == Job.Guard;
        public float MaxHealth => Job == Job.Swordsman ? 180f : Job == Job.Guard ? 130f : Job == Job.Archer ? 95f : 70f;
        /// <summary>Какая доля удара доходит через доспех и щит.</summary>
        public float Taken => Job == Job.Swordsman ? 0.45f : Job == Job.Guard ? 0.55f : Job == Job.Archer ? 0.85f : 1f;
        public bool Wounded => Health <= 0f;
        public bool Settled => Stage == VillagerStage.Settled;
        /// <summary>С героем: идёт к нему, живёт у него или едет в его повозке.</summary>
        public bool Ours => Stage != VillagerStage.Hidden && Stage != VillagerStage.Gone;
        public bool Riding => Stage == VillagerStage.Riding;
        /// <summary>Может ли его достать мертвец.</summary>
        public bool Exposed => (Stage == VillagerStage.Travelling || Settled) && !Wounded && Inside == null && Perch == null;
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
