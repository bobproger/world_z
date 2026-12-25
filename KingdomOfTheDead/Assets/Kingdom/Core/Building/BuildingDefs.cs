using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum BuildingType { Heart = 1, Foundation = 2, Hut = 3, Palisade = 4, Gate = 5, Fence = 6, Chest = 7, Tower = 8, Farm = 9, Storage = 10, Workbench = 11, Stable = 12, Mine = 13, Well = 14, SignalPost = 15, LumberCamp = 16, HealingTent = 17, FishRack = 18, ForgeWorkshop = 19, WardStone = 20, Ballista = 21, Bed = 22, Table = 23, Shelf = 24, Rug = 25, Camp = 26, Campfire = 27, FishTrap = 28, StoneWall = 29, Market = 30, Treasury = 31, CartYard = 32 }

    public sealed class BuildingTier
    {
        public readonly string Name, Gain;
        public readonly float Health;
        public readonly Cost Cost;
        public readonly int Slots;
        public BuildingTier(string name, string gain, float health, Cost cost, int slots = 0)
        { Name = name; Gain = gain; Health = health; Cost = cost; Slots = slots; }
    }

    public sealed class BuildingDef
    {
        public BuildingType Type;
        public string Name, Hint;
        /// <summary>Пятно застройки, м. Ширина — вдоль фасада.</summary>
        public float Width, Depth, Height;
        public float MaxHealth;
        public Cost Cost;
        /// <summary>Допустимый перепад рельефа под пятном, м.</summary>
        public float MaxDrop;
        public int StorageSlots;
        public bool HasDoor;
        /// <summary>Расстояние от центра до двери вдоль фасада.</summary>
        public float DoorOffset;
        /// <summary>Не даёт пройти: зомби обязаны обойти или сломать.</summary>
        public bool Blocks = true;
        /// <summary>Стена ставится вплотную к соседней: короткие края могут касаться.</summary>
        public bool IsWall;
        /// <summary>Ставится на самом берегу: близость воды ему не мешает, а нужна.</summary>
        public bool Shore;
        /// <summary>Мебель: ставится только внутри хижины.</summary>
        public bool Furniture;
        /// <summary>Вещь, которой место и на улице, и в хижине: сундук, верстак.</summary>
        public bool FitsIndoors => Furniture || Type == BuildingType.Chest || Type == BuildingType.Workbench;
        /// <summary>Причина, по которой постройка пока закрыта; null — доступна.</summary>
        public string Locked;
        public BuildingTier[] Upgrades = Array.Empty<BuildingTier>();
        public int MaxLevel => Upgrades.Length + 1;
        public BuildingTier Next(int level) => level >= 1 && level <= Upgrades.Length ? Upgrades[level - 1] : null;

        public static readonly BuildingDef[] All =
        {
            new BuildingDef { Type = BuildingType.Heart, Name = "Сердце поселения", Hint = "Защищай его: разрушено — поражение", Width = 3.0f, Depth = 3.0f, Height = 2.5f, MaxHealth = 1200,
                Cost = Cost.Of(ItemId.Wood, 12, ItemId.Stone, 6), MaxDrop = 1.1f, Upgrades = new[] { new BuildingTier("Сердце деревни", "Постройки — до уровня 6", 2000f, Cost.Of(ItemId.Wood, 40, ItemId.Stone, 30, ItemId.Cloth, 4)), new BuildingTier("Сердце крепости", "Постройки — до уровня 9", 3200f, Cost.Of(ItemId.Wood, 70, ItemId.Stone, 90, ItemId.Iron, 20)), new BuildingTier("Сердце города", "Постройки — до уровня 12", 4200f, new Cost(new ItemStack(ItemId.Wood,100),new ItemStack(ItemId.Stone,130),new ItemStack(ItemId.Iron,35),new ItemStack(ItemId.Crystal,3))), new BuildingTier("Сердце королевства", "Постройки — до уровня 15", 5400f, new Cost(new ItemStack(ItemId.Wood,140),new ItemStack(ItemId.Stone,180),new ItemStack(ItemId.Iron,55),new ItemStack(ItemId.Crystal,6))) } },
            new BuildingDef { Type = BuildingType.Palisade, Name = "Частокол", Hint = "Держит зомби снаружи", Width = 3.0f, Depth = 0.5f, Height = 2.4f, MaxHealth = 260,
                Cost = Cost.Of(ItemId.Wood, 8), MaxDrop = 1.6f, IsWall = true, Upgrades = new[] { new BuildingTier("Усиленный частокол", "Двойные деревянные связи", 420f, Cost.Of(ItemId.Wood, 10)), new BuildingTier("Частокол на цоколе", "Каменная опора под брёвнами", 720f, Cost.Of(ItemId.Wood, 6, ItemId.Stone, 10)), new BuildingTier("Каменная стена", "Сплошная каменная кладка", 1100f, Cost.Of(ItemId.Stone, 24)), new BuildingTier("Крепостная стена", "Массивная кладка и зубцы", 1800f, Cost.Of(ItemId.Stone, 36)) } },
            new BuildingDef { Type = BuildingType.StoneWall, Name = "Каменная стена", Hint = "Сразу камень: мертвецам её не перелезть", Width = 3.0f, Depth = 0.5f, Height = 2.6f, MaxHealth = 1100,
                Cost = Cost.Of(ItemId.Stone, 25, ItemId.Wood, 2), MaxDrop = 1.6f, IsWall = true, Upgrades = new[] { new BuildingTier("Крепостная стена", "Массивная кладка и зубцы", 1800f, Cost.Of(ItemId.Stone, 36)) } },
            new BuildingDef { Type = BuildingType.Gate, Name = "Ворота", Hint = "Открываются и закрываются", Width = 3.0f, Depth = 0.6f, Height = 2.7f, MaxHealth = 320,
                Cost = Cost.Of(ItemId.Wood, 14), MaxDrop = 0.8f, IsWall = true, HasDoor = true, Upgrades = new[] { new BuildingTier("Окованные ворота", "Усиленные столбы", 800f, Cost.Of(ItemId.Wood, 10, ItemId.Stone, 10, ItemId.Iron, 4)), new BuildingTier("Крепостные ворота", "Больше защиты", 1700f, Cost.Of(ItemId.Wood, 12, ItemId.Stone, 26, ItemId.Iron, 8)) } },
            new BuildingDef { Type = BuildingType.Fence, Name = "Ограда", Hint = "Дешёвая преграда", Width = 2.2f, Depth = 0.25f, Height = 0.95f, MaxHealth = 80,
                Cost = Cost.Of(ItemId.Wood, 3), MaxDrop = 0.8f, IsWall = true },
            new BuildingDef { Type = BuildingType.Tower, Name = "Сторожевая башня", Hint = "Стреляет, когда на ней лучник. Можно подняться и самому", Width = 3.0f, Depth = 3.0f, Height = 7.15f, MaxHealth = 450,
                Cost = Cost.Of(ItemId.Wood, 24, ItemId.Stone, 8, ItemId.Iron, 2), MaxDrop = 1.4f, Upgrades = new[] { new BuildingTier("Каменная башня", "Дальность и урон увеличены", 800f, Cost.Of(ItemId.Wood, 12, ItemId.Stone, 24, ItemId.Iron, 4)), new BuildingTier("Крепостная башня", "Ещё выше урон и дальность", 1400f, Cost.Of(ItemId.Stone, 38, ItemId.Iron, 9)) } },
            new BuildingDef { Type = BuildingType.Foundation, Name = "Фундамент", Hint = "Ровная площадка для построек", Width = 4.0f, Depth = 4.0f, Height = 0.36f, MaxHealth = 400,
                Cost = Cost.Of(ItemId.Wood, 8, ItemId.Stone, 8), MaxDrop = 1.3f, Blocks = false },
            new BuildingDef { Type = BuildingType.Chest, Name = "Сундук", Hint = "12 ячеек, участвует в стройке", Width = 1.05f, Depth = 0.7f, Height = 0.65f, MaxHealth = 120,
                Cost = Cost.Of(ItemId.Wood, 8), MaxDrop = 0.4f, StorageSlots = 12, Upgrades = new[] { new BuildingTier("Окованный сундук", "20 ячеек", 360f, Cost.Of(ItemId.Wood, 8, ItemId.Iron, 2), 20), new BuildingTier("Сундук казначея", "30 ячеек", 800f, Cost.Of(ItemId.Wood, 10, ItemId.Iron, 6), 30) } },
            new BuildingDef { Type = BuildingType.Workbench, Name = "Верстак", Hint = "Инструменты, мечи, доспехи и зелья", Width = 1.9f, Depth = 0.9f, Height = 0.95f, MaxHealth = 150,
                Cost = Cost.Of(ItemId.Wood, 10), MaxDrop = 0.5f },
            new BuildingDef { Type = BuildingType.Hut, Name = "Хижина", Hint = "Отдых: лечит у порога", Width = 6.6f, Depth = 6.2f, Height = 5.6f, MaxHealth = 600,
                Cost = Cost.Of(ItemId.Wood, 30, ItemId.Stone, 10, ItemId.Cloth, 4), MaxDrop = 1.4f, HasDoor = true, DoorOffset = 2.37f, Upgrades = new[] { new BuildingTier("Дом семьи", "+1 место жителя", 950f, Cost.Of(ItemId.Wood, 20, ItemId.Stone, 12, ItemId.Cloth, 4)), new BuildingTier("Каменный дом", "+2 места всего", 1550f, Cost.Of(ItemId.Wood, 20, ItemId.Stone, 26, ItemId.Iron, 3)) } },
            new BuildingDef { Type = BuildingType.Farm, Name = "Ферма", Hint = "Урожай зреет за день", Width = 4.8f, Depth = 3.8f, Height = 0.9f, MaxHealth = 150,
                Cost = Cost.Of(ItemId.Wood, 10, ItemId.Water, 2, ItemId.Food, 2), MaxDrop = 0.6f, Blocks = false, Upgrades = new[] { new BuildingTier("Большой огород", "Урожай x2", 300f, Cost.Of(ItemId.Wood, 18, ItemId.Water, 4, ItemId.Cloth, 1)), new BuildingTier("Укреплённый огород", "Урожай x3", 520f, Cost.Of(ItemId.Wood, 24, ItemId.Stone, 14, ItemId.Iron, 3)), new BuildingTier("Королевская ферма","Урожай x4",780f,Cost.Of(ItemId.Wood,35,ItemId.Stone,20,ItemId.Water,6)) } },
            new BuildingDef { Type = BuildingType.Storage, Name = "Амбар", Hint = "40 ячеек, участвует в стройке", Width = 6.4f, Depth = 8.6f, Height = 6.0f, MaxHealth = 700,
                Cost = Cost.Of(ItemId.Wood, 40, ItemId.Stone, 16, ItemId.Iron, 4), MaxDrop = 1.4f, StorageSlots = 40, Upgrades = new[] { new BuildingTier("Большой амбар", "60 ячеек", 1100f, Cost.Of(ItemId.Wood, 30, ItemId.Stone, 24, ItemId.Iron, 4), 60), new BuildingTier("Королевские закрома", "80 ячеек", 1800f, Cost.Of(ItemId.Wood, 30, ItemId.Stone, 44, ItemId.Iron, 9), 80), new BuildingTier("Большие закрома","100 ячеек",2400f,Cost.Of(ItemId.Wood,30,ItemId.Stone,50,ItemId.Iron,14),100) } },
            new BuildingDef { Type = BuildingType.Stable, Name = "Конюшня", Hint = "Конь ночует дома и слышит зов отовсюду", Width = 5.4f, Depth = 3.6f, Height = 3.1f, MaxHealth = 350,
                Cost = Cost.Of(ItemId.Wood, 28, ItemId.Stone, 6), MaxDrop = 0.7f },
            new BuildingDef { Type = BuildingType.Mine, Name = "Рудник", Hint = "Днём добывает железо и камень; забери руду из вагонетки", Width = 4.6f, Depth = 4.2f, Height = 3.4f, MaxHealth = 420,
                Cost = Cost.Of(ItemId.Wood, 20, ItemId.Stone, 14), MaxDrop = 1.4f, StorageSlots = 4,
                Upgrades = new[] { new BuildingTier("Глубокий рудник", "Добыча ускорена, ёмкость x2", 800, Cost.Of(ItemId.Wood, 26, ItemId.Stone, 24, ItemId.Iron, 6), 6),
                    new BuildingTier("Большая шахта", "Два железа за цикл, редкая добыча", 1400, Cost.Of(ItemId.Wood, 34, ItemId.Stone, 50, ItemId.Iron, 16), 8) } },
            new BuildingDef { Type = BuildingType.Well, Name = "Колодец", Hint = "Набирай воду рядом с домом; жители тоже используют", Width = 2f, Depth = 2f, Height = 2.8f, MaxHealth = 350,
                Cost = Cost.Of(ItemId.Wood, 8, ItemId.Stone, 16), MaxDrop = 0.9f },
            new BuildingDef { Type = BuildingType.SignalPost, Name = "Сигнальный пост", Hint = "+3 м дальности башен в радиусе 24 м", Width=2.8f,Depth=2.8f,Height=4.6f,MaxHealth=420,Cost=Cost.Of(ItemId.Wood,22,ItemId.Stone,12,ItemId.Iron,3),MaxDrop=1.2f },
            new BuildingDef { Type = BuildingType.LumberCamp, Name = "Лесной двор", Hint = "+5 дерева за каждое срубленное в 35 м",Width=4.2f,Depth=3.4f,Height=2.8f,MaxHealth=260,Cost=Cost.Of(ItemId.Wood,18,ItemId.Stone,10),MaxDrop=1f },
            new BuildingDef { Type = BuildingType.HealingTent, Name = "Лазарет", Hint = "Ткань и вода превращаются в повязки",Width=3.6f,Depth=3.6f,Height=2.7f,MaxHealth=240,Cost=Cost.Of(ItemId.Wood,18,ItemId.Stone,6,ItemId.Cloth,4),StorageSlots=6,MaxDrop=1f },
            new BuildingDef { Type = BuildingType.FishRack, Name = "Рыбный двор", Hint = "Еда днём; нужен доступ к пресной воде в 120 м",Width=3.8f,Depth=3f,Height=2.8f,MaxHealth=220,Cost=Cost.Of(ItemId.Wood,16,ItemId.Stone,6),StorageSlots=5,MaxDrop=1f },
            new BuildingDef { Type = BuildingType.ForgeWorkshop, Name = "Кузница", Hint = "Производит топоры и кирки",Width=4.4f,Depth=3.5f,Height=3.2f,MaxHealth=550,Cost=Cost.Of(ItemId.Wood,28,ItemId.Stone,24,ItemId.Iron,6),StorageSlots=6,MaxDrop=1f },
            new BuildingDef { Type = BuildingType.Ballista, Name = "Баллиста", Hint = "Стреляет сама. Встань к рычагу — бьёт вдвое сильнее", Width = 2.95f, Depth = 2.34f, Height = 2.02f, MaxHealth = 320f, MaxDrop = .6f, Cost = Cost.Of(ItemId.Wood, 28, ItemId.Iron, 12, ItemId.Cloth, 4) },
            new BuildingDef { Type = BuildingType.Camp, Name = "Военный лагерь", Hint = "Учит жителей: 5 мест для лучников и мечников", Width = 9f, Depth = 7.6f, Height = 3.4f, MaxHealth = 480f, MaxDrop = 1.3f, Blocks = false,
                Cost = Cost.Of(ItemId.Wood, 30, ItemId.Stone, 8, ItemId.Cloth, 6), Upgrades = new[] {
                    new BuildingTier("Лагерь ополчения", "10 мест, учатся трое сразу", 760f, Cost.Of(ItemId.Wood, 34, ItemId.Stone, 20, ItemId.Cloth, 6)),
                    new BuildingTier("Лагерь дружины", "20 мест, учатся четверо сразу", 1100f, Cost.Of(ItemId.Wood, 46, ItemId.Stone, 36, ItemId.Iron, 10)),
                    new BuildingTier("Королевский лагерь", "30 мест, учатся пятеро сразу", 1600f, Cost.Of(ItemId.Wood, 60, ItemId.Stone, 60, ItemId.Iron, 20)),
                    new BuildingTier("Лагерь войска", "50 мест, учатся шестеро сразу", 2300f, Cost.Of(ItemId.Wood, 90, ItemId.Stone, 90, ItemId.Iron, 36)) } },
            new BuildingDef { Type = BuildingType.Market, Name = "Рынок", Hint = "Выставь товар: приезжие торговцы купят его сами", Width = 6f, Depth = 5f, Height = 4.4f, MaxHealth = 420f, StorageSlots = 16, MaxDrop = 1.1f,
                Cost = Cost.Of(ItemId.Wood, 40, ItemId.Stone, 12, ItemId.Cloth, 6) },
            new BuildingDef { Type = BuildingType.Treasury, Name = "Казначейство", Hint = "Хранит золото, собирает налоги и выручку с рынка", Width = 5f, Depth = 4.5f, Height = 6f, MaxHealth = 900f, StorageSlots = 5, MaxDrop = 1.1f,
                Cost = Cost.Of(ItemId.Wood, 30, ItemId.Stone, 50, ItemId.Iron, 8) },
            new BuildingDef { Type = BuildingType.CartYard, Name = "Каретный двор", Hint = "Здесь собирают телеги и повозки", Width = 7f, Depth = 6f, Height = 4f, MaxHealth = 360f, MaxDrop = 1.2f,
                Cost = Cost.Of(ItemId.Wood, 45, ItemId.Stone, 10, ItemId.Iron, 4) },
            new BuildingDef { Type = BuildingType.Campfire, Name = "Костёр", Hint = "Сырое мясо и дрова → готовая еда", Width = 1.5f, Depth = 1.5f, Height = 1.1f, MaxHealth = 120f, StorageSlots = 3, MaxDrop = 0.7f, Cost = Cost.Of(ItemId.Wood, 6, ItemId.Stone, 6) },
            new BuildingDef { Type = BuildingType.FishTrap, Name = "Рыбная верша", Hint = "Ставь у самой воды: рыба ловится сама", Width = 2.2f, Depth = 1.8f, Height = 1.7f, MaxHealth = 140f, StorageSlots = 1, MaxDrop = 1.3f, Shore = true, Cost = Cost.Of(ItemId.Wood, 12, ItemId.Cloth, 2) },
            new BuildingDef { Type = BuildingType.WardStone, Name = "Оберег сердца", Hint = "Кристалл за ночь: уменьшает урон сердцу на четверть в 14 м",Width=2.2f,Depth=2.2f,Height=2.2f,MaxHealth=360,Cost=Cost.Of(ItemId.Stone,14,ItemId.Iron,2,ItemId.Crystal,1),StorageSlots=3,MaxDrop=1f },
            new BuildingDef { Type = BuildingType.Bed, Name = "Кровать", Hint = "В хижину: выспавшийся житель работает быстрее", Width = 0.8f, Depth = 1.96f, Height = 0.42f, MaxHealth = 60f, Furniture = true, Cost = Cost.Of(ItemId.Wood, 6, ItemId.Cloth, 1) },
            new BuildingDef { Type = BuildingType.Table, Name = "Стол", Hint = "В хижину: добавляет уюта", Width = 1.62f, Depth = 0.8f, Height = 0.8f, MaxHealth = 60f, Furniture = true, Cost = Cost.Of(ItemId.Wood, 6) },
            new BuildingDef { Type = BuildingType.Shelf, Name = "Полка", Hint = "В хижину: 8 ячеек, добавляет уюта", Width = 0.9f, Depth = 0.38f, Height = 1.35f, MaxHealth = 60f, Furniture = true, StorageSlots = 8, Cost = Cost.Of(ItemId.Wood, 8) },
            new BuildingDef { Type = BuildingType.Rug, Name = "Ковёр", Hint = "В хижину: добавляет уюта", Width = 1.12f, Depth = 1.88f, Height = 0.03f, MaxHealth = 30f, Furniture = true, Blocks = false, Cost = Cost.Of(ItemId.Cloth, 3) }
        };

        /// <summary>Дверь дома Старого Брода: её не строят, но мертвецы бьют по ней, как по стене.</summary>
        public static readonly BuildingDef HouseDoor = new BuildingDef { Type = BuildingType.Fence, Name = "Дверь", Width = 1.1f, Depth = 0.25f, Height = 2f, MaxHealth = 90, Cost = Cost.Free };

        static readonly Dictionary<BuildingType, BuildingDef> ByType = Index();
        static Dictionary<BuildingType, BuildingDef> Index()
        {
            var d = new Dictionary<BuildingType, BuildingDef>();
            foreach (var b in All) { Levels.Extend(b); d[b.Type] = b; }
            return d;
        }

        public static BuildingDef Get(BuildingType type) => ByType[type];
        public static bool Exists(BuildingType type) => ByType.ContainsKey(type);
    }

    /// <summary>Поставленная постройка: состояние, которое сохраняется.</summary>
    public sealed class Building
    {
        public readonly int Id;
        public readonly BuildingDef Def;
        public Vec2 Position { get; private set; }
        public float Elevation { get; private set; }
        public float Yaw { get; private set; }
        public float Health;
        public bool DoorOpen;
        /// <summary>Ворота открыты от того, кто стоял с фасада: створка ушла назад. Иначе она ушла вперёд.</summary>
        public bool DoorBack;
        /// <summary>Хижина, внутри которой стоит эта вещь: стены дома закрывают её от мертвецов.</summary>
        public Building Host { get; internal set; }
        public readonly Inventory Storage;
        public int Level { get; private set; } = 1;
        /// <summary>Что делают мечники этого лагеря.</summary>
        public CampOrder Order;
        public float MineProgress;
        public int MineCycles;
        public float WorkProgress;
        /// <summary>Костёр: сколько ещё горит нынешнее полено, с. 0 — не горит.</summary>
        public float Burn;
        public int WorkCycles, WardDay;
        /// <summary>Баллиста: куда повёрнуто ложе, когда за ней никто не стоит.</summary>
        public float? Turret;
        /// <summary>Огород: столько ещё считается, что над ним работает фермер, с.</summary>
        internal float Tended;
        public BuildingTier NextTier => Def.Next(Level);
        public string Name => Level == 1 ? Def.Name : Def.Upgrades[Level - 2].Name;
        public float MaxHealth => Level == 1 ? Def.MaxHealth : Def.Upgrades[Level - 2].Health;

        /// <summary>Та же постройка на новом месте: уровень, прочность и вещи остаются при ней.</summary>
        internal void Shift(Vec2 position, float elevation, float yaw) { Position = position; Elevation = elevation; Yaw = yaw; }

        // Preserve the inventory object and every item, even while a storage UI is open.
        internal void SetLevel(int level, bool addHealth)
        {
            float old = MaxHealth;
            Level = Num.Clamp(level, 1, Def.MaxLevel);
            if (Storage != null && Level > 1)
                Storage.Expand(Def.Upgrades[Level - 2].Slots);
            if (addHealth) Health = MathF.Min(MaxHealth, Health + MathF.Max(0f, MaxHealth - old));
        }
        /// <summary>Не null — это дверь дома из деревни, а не постройка игрока.</summary>
        public string HouseId;

        public Building(int id, BuildingDef def, Vec2 position, float elevation, float yaw, int level = 1)
        {
            Id = id; Def = def; Position = position; Elevation = elevation; Yaw = yaw; Health = def.MaxHealth;
            Storage = def.StorageSlots > 0 ? new Inventory(def.StorageSlots) { Accepts = Stores.Filter(def.Type) } : null;
            SetLevel(level, false); Health = MaxHealth;
        }

        /// <summary>Каменная кладка: через неё не перелезть.</summary>
        public bool IsStone => Def.Type == BuildingType.StoneWall || Def.Type == BuildingType.Palisade && Level >= 4;

        public Obb Footprint => new Obb(Position, Def.Width, Def.Depth, Yaw);
        public Vec2 Door => Position + Vec2.FromYaw(Yaw) * Def.DoorOffset;
        /// <summary>С какой стороны человек: 1 — с фасада, −1 — сзади.</summary>
        public int SideOf(Vec2 p) => Vec2.Dot(p - Position, Vec2.FromYaw(Yaw)) >= 0f ? 1 : -1;
        public bool IsAlive => Health > 0f;
        /// <summary>Перекрывает ли проход прямо сейчас: открытые ворота пропускают всех, и зомби тоже.</summary>
        public bool BlocksPath => IsAlive && Def.Blocks && Host == null && !(Def.Type == BuildingType.Gate && DoorOpen);

        /// <summary>Сколько прочности вернёт один ремонт: не больше четверти полной.</summary>
        public float RepairStep => MathF.Min(MaxHealth * 0.25f, MaxHealth - Health);
        /// <summary>Цена одного ремонта: 60% материалов на восстановленную долю.</summary>
        public Cost Invested
        {
            get
            {
                var amounts = new Dictionary<ItemId, int>();
                void Sum(Cost c) { foreach (var x in c.Parts) { amounts.TryGetValue(x.Item, out int n); amounts[x.Item] = n + x.Count; } }
                Sum(Def.Cost);
                for (int i = 0; i < Level - 1; i++) Sum(Def.Upgrades[i].Cost);
                var parts = new List<ItemStack>();
                foreach (var p in amounts) parts.Add(new ItemStack(p.Key, p.Value));
                return new Cost(parts.ToArray());
            }
        }

        public Cost RepairCost => RepairStep <= 0f ? Cost.Free : (Level == 1 ? Def.Cost : Def.Upgrades[Level - 2].Cost).Scaled(0.6f * RepairStep / MaxHealth, true);
    }
}
