using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Мост через реку. Оба конца настила лежат на высоте берега, поэтому въезжают на него без ступеньки.</summary>
    public sealed class Deck
    {
        public readonly string Model;
        public readonly Vec2 Center;
        /// <summary>Вдоль моста; высота настила у начала и у конца этого направления.</summary>
        public readonly float Yaw, Low, High;
        /// <summary>Половина длины и половина прохода между перилами.</summary>
        public readonly float Half, Wide;
        /// <summary>Насколько середина каменного моста выше его концов: под горбом видны арки. Та же кривая в модели — Tools/assets/build_bridge.py.</summary>
        public readonly float Rise;
        readonly Vec2 _along;

        public Deck(string model, Vec2 center, float yaw, float low, float high)
        {
            Model = model; Center = center; Yaw = yaw; Low = low; High = high;
            Half = model.EndsWith("Stone", StringComparison.Ordinal) ? 9f : 6f;
            Wide = model.EndsWith("Stone", StringComparison.Ordinal) ? 1.6f : 1.45f;
            Rise = model.EndsWith("Stone", StringComparison.Ordinal) ? 0.95f : 0f;
            _along = Vec2.FromYaw(yaw);
        }

        /// <summary>Высота настила в стольких метрах от середины. Въезды пологие: горб начинается и кончается вровень с дорогой.</summary>
        public float Height(float along)
        {
            float t = Num.Clamp(along / Half, -1f, 1f), hump = 1f - t * t;
            return Low + (High - Low) * (t * 0.5f + 0.5f) + Rise * hump * hump;
        }

        /// <summary>Высота настила в этой точке; false — точка не на мосту.</summary>
        public bool At(Vec2 p, out float top)
        {
            var d = p - Center;
            float along = d.X * _along.X + d.Z * _along.Z, side = d.X * _along.Z - d.Z * _along.X;
            top = Height(along);
            return MathF.Abs(along) <= Half && MathF.Abs(side) <= Wide;
        }
    }

    /// <summary>Скала на круче: её не рубят и не разбирают, только обходят.</summary>
    public readonly struct Cliff
    {
        public readonly string Model;
        public readonly Vec2 Position;
        public readonly float Elevation, Yaw, Scale;
        public Cliff(string model, Vec2 position, float elevation, float yaw, float scale) { Model = model; Position = position; Elevation = elevation; Yaw = yaw; Scale = scale; }
        public float Radius => (Model == "Cliff_01" ? 4.2f : Model == "Cliff_02" ? 5.4f : 4.9f) * Scale;
    }

    public partial class MapData
    {
        public readonly List<Deck> Bridges = new List<Deck>();
        public readonly List<Cliff> Cliffs = new List<Cliff>();

        void LoadLandmarks(string bridges, string cliffs)
        {
            if (bridges != null)
            {
                var t = new Csv(bridges);
                for (int i = 0; i < t.Rows.Count; i++)
                    Bridges.Add(new Deck(t.Str(i, "model"), new Vec2(t.Float(i, "east"), t.Float(i, "north")), t.Float(i, "yaw"), t.Float(i, "low"), t.Float(i, "high")));
            }
            if (cliffs == null) return;
            var c = new Csv(cliffs);
            for (int i = 0; i < c.Rows.Count; i++)
                Cliffs.Add(new Cliff(c.Str(i, "model"), new Vec2(c.Float(i, "east"), c.Float(i, "north")), c.Float(i, "elevation"), c.Float(i, "yaw"), c.Float(i, "scale")));
        }

        /// <summary>На мосту опора — настил, а не дно под ним.</summary>
        protected float Over(Vec2 p, float ground)
        {
            foreach (var b in Bridges)
                if (MathF.Abs(p.X - b.Center.X) < 10f && MathF.Abs(p.Z - b.Center.Z) < 10f && b.At(p, out float top) && top > ground) return top;
            return ground;
        }
    }
}
