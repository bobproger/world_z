using System;

namespace Kotd.Core
{
    /// <summary>Рисует карту острова для экрана карты: берег, вода, рельеф, старая деревня. Результат RGBA32, строки снизу вверх.</summary>
    public static class MapPainter
    {
        public static byte[] Paint(PlanningGrid grid, System.Collections.Generic.IReadOnlyList<SettlementBuilding> village, int width, int height,
            System.Collections.Generic.IEnumerable<Vec2[]> roads = null)
        {
            var rgba = new byte[width * height * 4];
            const float spanX = PlanningGrid.SpanEast, spanZ = PlanningGrid.SpanNorth;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    var p = new Vec2(PlanningGrid.OriginEast + (x + 0.5f) / width * spanX, PlanningGrid.OriginNorth + (y + 0.5f) / height * spanZ);
                    float h = grid.Elevation(p);
                    float r, g, b;
                    if (h < 0f || grid.IsWater(p))
                    {
                        float depth = Num.Clamp01(-h / 14f);
                        r = Num.Lerp(0.33f, 0.10f, depth); g = Num.Lerp(0.47f, 0.19f, depth); b = Num.Lerp(0.50f, 0.27f, depth);
                    }
                    else
                    {
                        // Отмывка рельефа светом с северо-запада, как на старых картах.
                        float shade = Num.Clamp(1f + (grid.Elevation(new Vec2(p.X - 6, p.Z + 6)) - grid.Elevation(new Vec2(p.X + 6, p.Z - 6))) * -0.055f, 0.62f, 1.28f);
                        float sand = Num.Clamp01(1f - h / 3f), high = Num.Clamp01((h - 24f) / 40f);
                        r = Num.Lerp(Num.Lerp(0.42f, 0.55f, high), 0.74f, sand) * shade;
                        g = Num.Lerp(Num.Lerp(0.47f, 0.54f, high), 0.66f, sand) * shade;
                        b = Num.Lerp(Num.Lerp(0.29f, 0.46f, high), 0.47f, sand) * shade;
                    }
                    int i = (y * width + x) * 4;
                    rgba[i] = Byte(r); rgba[i + 1] = Byte(g); rgba[i + 2] = Byte(b); rgba[i + 3] = 255;
                }
            if (roads != null)
                foreach (var road in roads)
                    for (int k = 0; k + 1 < road.Length; k++)
                        for (float t = 0f; t < 1f; t += 0.34f)
                        {
                            var p = road[k] + (road[k + 1] - road[k]) * t;
                            int x = (int)((p.X - PlanningGrid.OriginEast) / spanX * width), y = (int)((p.Z - PlanningGrid.OriginNorth) / spanZ * height);
                            if (x < 0 || y < 0 || x >= width || y >= height) continue;
                            int i = (y * width + x) * 4;
                            rgba[i] = 196; rgba[i + 1] = 160; rgba[i + 2] = 104;
                        }
            foreach (var v in village)
            {
                var foot = v.Footprint.Grow(1.5f);
                int cx = (int)((v.Position.X - PlanningGrid.OriginEast) / spanX * width), cy = (int)((v.Position.Z - PlanningGrid.OriginNorth) / spanZ * height);
                int span = Math.Max(2, (int)(foot.Radius / spanX * width) + 1);
                for (int y = cy - span; y <= cy + span; y++)
                    for (int x = cx - span; x <= cx + span; x++)
                    {
                        if (x < 0 || y < 0 || x >= width || y >= height) continue;
                        var p = new Vec2(PlanningGrid.OriginEast + (x + 0.5f) / width * spanX, PlanningGrid.OriginNorth + (y + 0.5f) / height * spanZ);
                        if (!foot.Contains(p)) continue;
                        int i = (y * width + x) * 4;
                        rgba[i] = 92; rgba[i + 1] = 58; rgba[i + 2] = 44;
                    }
            }
            return rgba;
        }

        static byte Byte(float v) => (byte)Num.Clamp((int)(v * 255f + 0.5f), 0, 255);
    }
}
