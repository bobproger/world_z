using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum Job { None = 0, Woodcutter = 1, Builder = 2, Farmer = 3, WaterCarrier = 4, Guard = 5, Miner = 6 }

    /// <summary>Где житель в своей истории: прячется в доме, идёт в поселение, живёт в нём. Числа в сохранениях: не менять.</summary>
    public enum VillagerStage { Hidden = 0, Travelling = 1, Settled = 2 }

    public static class Jobs
    {
        /// <summary>Порядок кнопок на экране.</summary>
        public static readonly Job[] All = { Job.Woodcutter, Job.Builder, Job.Farmer, Job.WaterCarrier, Job.Guard, Job.Miner };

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
                default: return "Помощник";
            }
        }

        public static string Hint(Job job)
        {
            switch (job)
            {
                case Job.Woodcutter: return "Рубит деревья рядом и носит дрова на склад";
                case Job.Builder: return "Чинит постройки и ставит то, что ты наметил";
                case Job.Farmer: return "Растит еду на ферме, с водой вдвое больше";
                case Job.WaterCarrier: return "Носит воду с ручья: чем он дальше, тем её меньше";
                case Job.Guard: return "Ночью бьётся с мертвецами у сердца";
                case Job.Miner: return "Работает на руднике; ускоряет добычу железа и камня";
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
        VillagerDef(int id, string name, bool woman, int look, string house) { Id = id; Name = name; Woman = woman; Look = look; House = house; }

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
        public static VillagerDef Get(int id) => ById.TryGetValue(id, out var v) ? v : null;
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
