using System;

namespace Kotd.Core
{
    public enum HudCorner { TopLeft, Top, TopRight, BottomLeft, Bottom, BottomRight }
    [Flags] public enum HudMode { Play = 1, Build = 2, Both = 3 }

    public readonly struct HudRect
    {
        public readonly float X, Y, W, H;
        public HudRect(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public float Right => X + W;
        public float Top => Y + H;
        public float CenterX => X + W * 0.5f;
        public float CenterY => Y + H * 0.5f;
    }

    /// <summary>Место элемента экрана: центр отсчитывается от угла безопасной области внутрь.</summary>
    public sealed class HudSlot
    {
        public readonly string Id;
        public readonly HudCorner Corner;
        public readonly float X, Y, W, H;
        public readonly bool Touch, Round;
        public readonly HudMode Mode;
        public HudSlot(string id, HudCorner corner, float x, float y, float w, float h, HudMode mode, bool touch = true, bool round = true)
        { Id = id; Corner = corner; X = x; Y = y; W = w; H = h; Mode = mode; Touch = touch; Round = round; }

        /// <summary>Прямоугольник в экране width × 1080, начало слева снизу.</summary>
        public HudRect Resolve(float width, float height = HudLayout.Height)
        {
            bool top = Corner <= HudCorner.TopRight;
            int column = (int)Corner % 3;
            float cx = column == 0 ? X : column == 1 ? width * 0.5f + X : width - X, cy = top ? height - Y : Y;
            return new HudRect(cx - W * 0.5f, cy - H * 0.5f, W, H);
        }
    }

    /// <summary>
    /// Раскладка экрана в единицах «высота = 1080». На телефоне 6,5″ одна единица — около 0,065 мм,
    /// поэтому кнопки не мельче 120 единиц (8 мм). Тест проверяет, что на всех пропорциях ничего не пересекается.
    /// </summary>
    public static class HudLayout
    {
        public const float Height = 1080f, MinTouch = 118f, Margin = 24f;

        public static readonly HudSlot[] All =
        {
            new HudSlot("Stick", HudCorner.BottomLeft, 270, 270, 340, 340, HudMode.Both),
            new HudSlot("Vitals", HudCorner.TopLeft, 250, 74, 440, 104, HudMode.Both, false, false),
            new HudSlot("Objective", HudCorner.TopLeft, 290, 193, 520, 60, HudMode.Both, false, false),
            new HudSlot("Cycle", HudCorner.Top, 0, 64, 380, 88, HudMode.Both, false, false),
            new HudSlot("HeartBar", HudCorner.Top, 0, 137, 320, 42, HudMode.Both, false, false),
            new HudSlot("Toasts", HudCorner.Top, 0, 320, 690, 164, HudMode.Both, false, false),
            new HudSlot("Gains", HudCorner.BottomLeft, 177, 610, 306, 270, HudMode.Both, false, false),
            new HudSlot("Pause", HudCorner.TopRight, 90, 84, 120, 120, HudMode.Both),
            new HudSlot("Bag", HudCorner.TopRight, 226, 84, 120, 120, HudMode.Play),
            new HudSlot("Map", HudCorner.TopRight, 362, 84, 120, 120, HudMode.Play),
            new HudSlot("Steed", HudCorner.TopRight, 90, 220, 120, 120, HudMode.Play),
            new HudSlot("Mic", HudCorner.TopRight, 226, 220, 120, 120, HudMode.Play),

            new HudSlot("Attack", HudCorner.BottomRight, 200, 200, 236, 236, HudMode.Play),
            new HudSlot("Block", HudCorner.BottomRight, 418, 150, 168, 168, HudMode.Play),
            new HudSlot("Dismount", HudCorner.BottomRight, 372, 344, 146, 146, HudMode.Play),
            new HudSlot("Jump", HudCorner.BottomRight, 158, 410, 146, 146, HudMode.Play),
            new HudSlot("Build", HudCorner.BottomRight, 104, 580, 132, 132, HudMode.Play),
            new HudSlot("Heal", HudCorner.BottomRight, 270, 540, 124, 124, HudMode.Play),
            new HudSlot("Interact", HudCorner.BottomRight, 566, 356, 152, 152, HudMode.Play),
            new HudSlot("Prompt", HudCorner.BottomRight, 566, 466, 460, 48, HudMode.Play, false, false),
            new HudSlot("Repair", HudCorner.BottomRight, 604, 176, 124, 124, HudMode.Play),
            new HudSlot("Manage", HudCorner.BottomRight, 720, 356, 124, 124, HudMode.Play),

            new HudSlot("Confirm", HudCorner.BottomRight, 170, 380, 196, 196, HudMode.Build),
            new HudSlot("Cancel", HudCorner.BottomRight, 372, 330, 140, 140, HudMode.Build),
            new HudSlot("RotateLeft", HudCorner.BottomRight, 330, 498, 132, 132, HudMode.Build),
            new HudSlot("RotateRight", HudCorner.BottomRight, 160, 560, 132, 132, HudMode.Build),
            new HudSlot("Edit", HudCorner.BottomRight, 530, 330, 124, 124, HudMode.Build),
            new HudSlot("Plan", HudCorner.BottomRight, 512, 484, 132, 132, HudMode.Build),
            new HudSlot("Palette", HudCorner.Bottom, 210, 122, 940, 204, HudMode.Build, true, false)
        };

        public static HudSlot Get(string id)
        {
            foreach (var s in All) if (s.Id == id) return s;
            throw new ArgumentException("Нет элемента экрана " + id);
        }

        public const int Arms = 3;
        /// <summary>
        /// Оружие под рукой: меч, лук, арбалет. Стоит внизу посередине, между джойстиком и кнопками, а на узком экране — над кнопками справа.
        /// </summary>
        public static HudRect Arm(float width, int index)
        {
            const float size = 122f, step = 134f, row = step * Arms - (step - size);
            float from = 440f + 14f, to = width - 666f - 14f;
            return to - from >= row
                ? new HudRect(from + (to - from - row) * 0.5f + index * step, 24f, size, size)
                : new HudRect(width - 800f + index * step, 491f, size, size);
        }

        /// <summary>Лента построек занимает всё место между джойстиком и правым краем, какой бы ширины ни был экран.</summary>
        public static HudRect Palette(float width) => new HudRect(480f, 20f, width - 480f - Margin, 204f);
        /// <summary>Строка с названием, ценой и причиной отказа над лентой построек.</summary>
        public static HudRect PaletteInfo(float width) => new HudRect(480f, 232f, width - 480f - 620f, 104f);
    }

    /// <summary>Имена картинок в атласе UI_Atlas.</summary>
    public static class Icons
    {
        public static string Of(ItemId id) => "Item_" + id;
        public static string Of(BuildingType type) => type switch { BuildingType.Mine=>"Item_Iron", BuildingType.Well=>"Item_Water", BuildingType.SignalPost=>"Build_Tower", BuildingType.Ballista=>"Build_Tower", BuildingType.LumberCamp=>"Item_Wood", BuildingType.HealingTent=>"Item_Bandage", BuildingType.FishRack=>"Item_Food", BuildingType.ForgeWorkshop=>"Build_Workbench", BuildingType.WardStone=>"Item_Crystal", BuildingType.StoneWall=>"Build_StoneWall", _=>"Build_"+type };
    }
}
