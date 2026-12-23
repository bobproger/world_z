using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum BuildingType { Heart = 1, Foundation = 2, Hut = 3, Palisade = 4, Gate = 5, Fence = 6, Chest = 7, Tower = 8, Farm = 9, Storage = 10, Workbench = 11, Stable = 12 }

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
        /// <summary>Причина, по которой постройка пока закрыта; null — доступна.</summary>
        public string Locked;

        public static readonly BuildingDef[] All =
        {
            new BuildingDef { Type = BuildingType.Heart, Name = "Сердце поселения", Hint = "Защищай его: разрушено — поражение", Width = 3.0f, Depth = 3.0f, Height = 2.5f, MaxHealth = 1200,
                Cost = Cost.Of(ItemId.Wood, 12, ItemId.Stone, 6), MaxDrop = 0.6f },
            new BuildingDef { Type = BuildingType.Palisade, Name = "Частокол", Hint = "Держит зомби снаружи", Width = 3.0f, Depth = 0.5f, Height = 2.4f, MaxHealth = 260,
                Cost = Cost.Of(ItemId.Wood, 8), MaxDrop = 1.1f, IsWall = true },
            new BuildingDef { Type = BuildingType.Gate, Name = "Ворота", Hint = "Открываются и закрываются", Width = 3.0f, Depth = 0.6f, Height = 2.7f, MaxHealth = 320,
                Cost = Cost.Of(ItemId.Wood, 14), MaxDrop = 0.6f, IsWall = true, HasDoor = true },
            new BuildingDef { Type = BuildingType.Fence, Name = "Ограда", Hint = "Дешёвая преграда", Width = 2.2f, Depth = 0.25f, Height = 0.95f, MaxHealth = 80,
                Cost = Cost.Of(ItemId.Wood, 3), MaxDrop = 0.8f, IsWall = true },
            new BuildingDef { Type = BuildingType.Tower, Name = "Сторожевая башня", Hint = "Стреляет по зомби в 18 м", Width = 3.0f, Depth = 3.0f, Height = 6.3f, MaxHealth = 450,
                Cost = Cost.Of(ItemId.Wood, 24, ItemId.Stone, 8, ItemId.Iron, 2), MaxDrop = 0.8f },
            new BuildingDef { Type = BuildingType.Foundation, Name = "Фундамент", Hint = "Ровная площадка для построек", Width = 4.0f, Depth = 4.0f, Height = 0.36f, MaxHealth = 400,
                Cost = Cost.Of(ItemId.Wood, 8, ItemId.Stone, 8), MaxDrop = 0.65f, Blocks = false },
            new BuildingDef { Type = BuildingType.Chest, Name = "Сундук", Hint = "12 ячеек, участвует в стройке", Width = 1.05f, Depth = 0.7f, Height = 0.65f, MaxHealth = 120,
                Cost = Cost.Of(ItemId.Wood, 8), MaxDrop = 0.25f, StorageSlots = 12 },
            new BuildingDef { Type = BuildingType.Workbench, Name = "Верстак", Hint = "Топор и кирка", Width = 1.9f, Depth = 0.9f, Height = 0.95f, MaxHealth = 150,
                Cost = Cost.Of(ItemId.Wood, 10), MaxDrop = 0.3f },
            new BuildingDef { Type = BuildingType.Hut, Name = "Хижина", Hint = "Отдых: лечит у порога", Width = 6.6f, Depth = 6.2f, Height = 5.6f, MaxHealth = 600,
                Cost = Cost.Of(ItemId.Wood, 30, ItemId.Stone, 10, ItemId.Cloth, 4), MaxDrop = 0.7f, HasDoor = true, DoorOffset = 2.37f },
            new BuildingDef { Type = BuildingType.Farm, Name = "Ферма", Hint = "Еда каждое утро", Width = 4.8f, Depth = 3.8f, Height = 0.9f, MaxHealth = 150,
                Cost = Cost.Of(ItemId.Wood, 10, ItemId.Water, 2, ItemId.Food, 2), MaxDrop = 0.45f, Blocks = false },
            new BuildingDef { Type = BuildingType.Storage, Name = "Амбар", Hint = "40 ячеек, участвует в стройке", Width = 6.4f, Depth = 8.6f, Height = 6.0f, MaxHealth = 700,
                Cost = Cost.Of(ItemId.Wood, 40, ItemId.Stone, 16, ItemId.Iron, 4), MaxDrop = 0.8f, StorageSlots = 40 },
            new BuildingDef { Type = BuildingType.Stable, Name = "Конюшня", Hint = "Конь ночует дома и слышит зов отовсюду", Width = 5.4f, Depth = 3.6f, Height = 3.1f, MaxHealth = 350,
                Cost = Cost.Of(ItemId.Wood, 28, ItemId.Stone, 6), MaxDrop = 0.5f }
        };

        /// <summary>Дверь дома Старого Брода: её не строят, но мертвецы бьют по ней, как по стене.</summary>
        public static readonly BuildingDef HouseDoor = new BuildingDef { Type = BuildingType.Fence, Name = "Дверь", Width = 1.1f, Depth = 0.25f, Height = 2f, MaxHealth = 90, Cost = Cost.Free };

        static readonly Dictionary<BuildingType, BuildingDef> ByType = Index();
        static Dictionary<BuildingType, BuildingDef> Index()
        {
            var d = new Dictionary<BuildingType, BuildingDef>();
            foreach (var b in All) d[b.Type] = b;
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
        public readonly Vec2 Position;
        public readonly float Elevation, Yaw;
        public float Health;
        public bool DoorOpen;
        /// <summary>Ворота открыты от того, кто стоял с фасада: створка ушла назад. Иначе она ушла вперёд.</summary>
        public bool DoorBack;
        public readonly Inventory Storage;
        /// <summary>Не null — это дверь дома из деревни, а не постройка игрока.</summary>
        public string HouseId;

        public Building(int id, BuildingDef def, Vec2 position, float elevation, float yaw)
        {
            Id = id; Def = def; Position = position; Elevation = elevation; Yaw = yaw; Health = def.MaxHealth;
            Storage = def.StorageSlots > 0 ? new Inventory(def.StorageSlots) : null;
        }

        public Obb Footprint => new Obb(Position, Def.Width, Def.Depth, Yaw);
        public Vec2 Door => Position + Vec2.FromYaw(Yaw) * Def.DoorOffset;
        /// <summary>С какой стороны человек: 1 — с фасада, −1 — сзади.</summary>
        public int SideOf(Vec2 p) => Vec2.Dot(p - Position, Vec2.FromYaw(Yaw)) >= 0f ? 1 : -1;
        public bool IsAlive => Health > 0f;
        /// <summary>Перекрывает ли проход прямо сейчас: открытые ворота пропускают всех, и зомби тоже.</summary>
        public bool BlocksPath => IsAlive && Def.Blocks && !(Def.Type == BuildingType.Gate && DoorOpen);

        /// <summary>Сколько прочности вернёт один ремонт: не больше четверти полной.</summary>
        public float RepairStep => MathF.Min(Def.MaxHealth * 0.25f, Def.MaxHealth - Health);
        /// <summary>Цена одного ремонта: 60% материалов на восстановленную долю.</summary>
        public Cost RepairCost => RepairStep <= 0f ? Cost.Free : Def.Cost.Scaled(0.6f * RepairStep / Def.MaxHealth, true);
    }
}
