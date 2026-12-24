using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum Job { None = 0, Woodcutter = 1, Builder = 2, Farmer = 3, WaterCarrier = 4, Guard = 5, Miner = 6, Archer = 7, Swordsman = 8 }

    /// <summary>Где житель в своей истории: прячется в доме, идёт в поселение, живёт в нём, едет в повозке, переселился в другое королевство. Числа в сохранениях: не менять.</summary>
    public enum VillagerStage { Hidden = 0, Travelling = 1, Settled = 2, Riding = 3, Gone = 4 }

    public static class Jobs
    {
        /// <summary>Мирные работы в порядке кнопок на экране. Бойцов учат только в военном лагере, стражники остались от прежних партий.</summary>
        public static readonly Job[] All = { Job.Woodcutter, Job.Builder, Job.Farmer, Job.WaterCarrier, Job.Miner };
        public const int Last = (int)Job.Swordsman;

        public static string Name(Job job)
        {
            switch (job)
            {
                case Job.Woodcutter: return "Лесоруб";
                case Job.Builder: return "Строитель";
                case Job.Farmer: return "Фермер";
                case Job.WaterCarrier: return "Водонос";
                case Job.Guard: return "Стражник";
                case Job.Miner: return "Шахтёр";
                case Job.Archer: return "Лучник";
                case Job.Swordsman: return "Мечник";
                default: return "Помощник";
            }
        }

        public static string Hint(Job job)
        {
            switch (job)
            {
                case Job.Woodcutter: return "Рубит ближние деревья, потом дальние, и носит дрова на склад";
                case Job.Builder: return "Чинит постройки и ставит то, что ты наметил";
                case Job.Farmer: return "Растит еду на ферме, с водой вдвое больше";
                case Job.WaterCarrier: return "Носит воду с ручья: чем он дальше, тем её меньше";
                case Job.Guard: return "Ночью бьётся с мертвецами у сердца";
                case Job.Miner: return "Работает на руднике, а без него бьёт валуны: железо и камень";
                case Job.Archer: return "Ночью стреляет с башни, а если мест там нет — с земли";
                case Job.Swordsman: return "Бьётся вблизи и слушает приказ своего лагеря";
                default: return "Сам видит, чего не хватает: строит, чинит, носит воду, еду и дрова";
            }
        }
    }

    /// <summary>
    /// Выживший Старого Брода. Дома выбраны по ролям самой карты: refuge home, inn shelter, concealed survivor, lost family,
    /// rear house, worker home, кузница. В домах с ролью empty никого нет.
    /// </summary>
    public sealed class VillagerDef
    {
        public readonly int Id;
        public readonly string Name, House;
        public readonly bool Woman;
        /// <summary>Номер наряда: цвет волос, кожи и одежды.</summary>
        public readonly int Look;
        /// <summary>Чьё тело у него на экране: у беженца — одно из двенадцати тел деревни.</summary>
        public readonly int Body;
        VillagerDef(int id, string name, bool woman, int look, string house, int body = 0) { Id = id; Name = name; Woman = woman; Look = look; House = house; Body = body > 0 ? body : id; }

        /// <summary>Номера хранятся в сохранениях: не менять и не переиспользовать.</summary>
        public static readonly VillagerDef[] All =
        {
            new VillagerDef(1, "Астрид", true, 0, "VH-B-003"),
            new VillagerDef(2, "Бьярни", false, 1, "VH-B-003"),
            new VillagerDef(3, "Сигрун", true, 2, "VH-B-004"),
            new VillagerDef(4, "Торкель", false, 3, "VH-B-004"),
            new VillagerDef(5, "Гудрун", true, 4, "VH-B-005"),
            new VillagerDef(6, "Одд", false, 5, "VH-B-005"),
            new VillagerDef(7, "Кнуд", false, 6, "VH-B-010"),
            new VillagerDef(8, "Ингрид", true, 7, "VH-B-011"),
            new VillagerDef(9, "Лейф", false, 0, "VH-B-011"),
            new VillagerDef(10, "Халльдор", false, 2, "VH-B-012"),
            new VillagerDef(11, "Ранвейг", true, 5, "VH-B-016"),
            new VillagerDef(12, "Стейн", false, 4, "VH-B-018")
        };

        static readonly Dictionary<int, VillagerDef> ById = Index();
        static Dictionary<int, VillagerDef> Index() { var d = new Dictionary<int, VillagerDef>(); foreach (var v in All) d[v.Id] = v; return d; }
        /// <summary>С этого номера идут беженцы: имя и вид у каждого получаются из номера, поэтому хранить их не нужно.</summary>
        public const int FirstStranger = 100, LastStranger = 9999;
        public bool Stranger => Id >= FirstStranger;
        static readonly string[] Men = { "Эйрик", "Ульф", "Рагнар", "Хакон", "Свен", "Олаф", "Ивар", "Арне", "Сигурд", "Гуннар", "Бранд", "Эгиль", "Кетиль", "Магнус", "Орм", "Рольф", "Снорри", "Трюггви", "Вальд", "Хельги" };
        static readonly string[] Women = { "Фрейя", "Хельга", "Тора", "Ингеборг", "Сольвейг", "Рагна", "Ауд", "Гунхильд", "Ида", "Дагни", "Бергльот", "Асгерд", "Турид", "Сванхильд", "Хильда", "Эдда", "Йорунн", "Альфхильд", "Гейрид", "Стейнунн" };
        static readonly string[] Origins = { "", " с Холма", " из Бухты", " с Севера", " с Реки", " из Рощи" };

        public static VillagerDef Get(int id)
        {
            if (ById.TryGetValue(id, out var v)) return v;
            if (id < FirstStranger || id > LastStranger) return null;
            int n = id - FirstStranger;
            var body = All[n * 5 % All.Length];
            var names = body.Woman ? Women : Men;
            // Который он среди мужчин или женщин: так «имя и откуда» долго не повторяются.
            int turn = 0;
            for (int i = 0; i < All.Length; i++) if (All[i * 5 % All.Length].Woman == body.Woman) turn += (n + All.Length - 1 - i) / All.Length;
            return new VillagerDef(id, names[turn % names.Length] + Origins[turn / names.Length % Origins.Length], body.Woman, body.Look, null, body.Id);
        }
    }

    /// <summary>
    /// Укрытие выжившего: место в доме и путь от него через дверь наружу. Таблица рассчитана по настоящим моделям домов и мебели
    /// проверкой DryRun -- hideouts и лежит в HideoutTable.cs.
    /// </summary>
    public sealed partial class Hideout
    {
        public readonly int Villager;
        public readonly Vec2 Position;
        public readonly float Elevation, Yaw;
        /// <summary>От места до точки снаружи перед дверью.</summary>
        public readonly Vec2[] Path;

        Hideout(int villager, float east, float north, float elevation, float yaw, params float[] path)
        {
            Villager = villager; Position = new Vec2(east, north); Elevation = elevation; Yaw = yaw;
            Path = new Vec2[path.Length / 2];
            for (int i = 0; i < Path.Length; i++) Path[i] = new Vec2(path[i * 2], path[i * 2 + 1]);
        }

        public static Hideout For(int villager)
        {
            foreach (var h in All) if (h.Villager == villager) return h;
            return null;
        }
    }
}
