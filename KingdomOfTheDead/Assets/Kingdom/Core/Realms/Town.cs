using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Одно здание города: имя модели без приставки, место и куда смотрит фасад.</summary>
    public readonly struct TownPiece
    {
        public readonly string Model;
        public readonly Vec2 At;
        public readonly float Yaw;
        /// <summary>Пятно, через которое не пройти. У ворот и прилавков его нет или оно своё.</summary>
        public readonly Obb[] Solid;
        /// <summary>Постоянный ID добавленного объекта двора; null у прежней застройки.</summary>
        public readonly string Id;
        public TownPiece(string model, Vec2 at, float yaw, Obb[] solid, string id = null) { Model = model; At = at; Yaw = yaw; Solid = solid; Id = id; }
    }

    public enum ResidentRole { Guard, Trader, Ruler, Folk }

    /// <summary>Житель чужого города: стоит на месте или ходит по улице туда и обратно. Место считается по времени, поэтому сохранять и пересылать его не нужно.</summary>
    public sealed class Resident
    {
        public readonly int Number;
        public readonly ResidentRole Role;
        public readonly Vec2 Post;
        public readonly float Yaw;
        readonly Vec2[] _street;
        readonly float _length, _start;
        const float Pace = 1.25f, Rest = 6f;

        public Resident(int number, ResidentRole role, Vec2 post, float yaw, Vec2[] street = null, float start = 0f)
        {
            Number = number; Role = role; Post = post; Yaw = yaw; _street = street; _start = start;
            if (street != null) for (int i = 1; i < street.Length; i++) _length += Vec2.Distance(street[i - 1], street[i]);
        }

        public bool Walks => _street != null;
        /// <summary>Его путь туда и обратно; у стоящего на месте — null.</summary>
        public IReadOnlyList<Vec2> Street => _street;

        public Vec2 At(double time, out float yaw, out bool moving)
        {
            yaw = Yaw;
            moving = false;
            if (_street == null) return Post;
            float leg = _length / Pace + Rest, t = (float)((time + _start) % (leg * 2f));
            bool back = t >= leg;
            if (back) t -= leg;
            moving = t < _length / Pace;
            float far = MathF.Min(_length, t * Pace);
            if (back) far = _length - far;
            for (int i = 1; i < _street.Length; i++)
            {
                float d = Vec2.Distance(_street[i - 1], _street[i]);
                if (far <= d || i == _street.Length - 1)
                {
                    yaw = (_street[i] - _street[i - 1]).Yaw + (back ? 180f : 0f);
                    // Навстречу друг другу держатся каждый своей стороны.
                    return _street[i - 1] + (_street[i] - _street[i - 1]) * (d > 0.01f ? MathF.Min(1f, far / d) : 0f) + Vec2.FromYaw(yaw + 90f) * 0.7f;
                }
                far -= d;
            }
            return Post;
        }
    }

    /// <summary>
    /// Город соседнего королевства: стены десятиугольником, ворота, замок, улицы, рынок и люди. Раскладка считается по
    /// середине и стороне ворот, поэтому она одинакова на всех телефонах и её знают правила, а не только картинка.
    /// </summary>
    public sealed class Town
    {
        public const float Corner = 64f, Apothem = 60.87f, Radius = 68f;
        public readonly string Key;
        public readonly Vec2 Center;
        public readonly float Elevation, GateYaw;
        public readonly List<TownPiece> Pieces = new List<TownPiece>();
        public readonly List<Resident> People = new List<Resident>();
        /// <summary>Прилавки: у них торгуют.</summary>
        public readonly List<Vec2> Counters = new List<Vec2>();
        /// <summary>Где стоит правитель и где ставят телеги.</summary>
        public Vec2 Throne { get; private set; }
        public readonly Vec2 Square, Gate;
        /// <summary>Главная улица от ворот до площади: по ней приходят и уходят торговцы.</summary>
        public readonly Vec2[] Street;
        /// <summary>Пол замка над землёй, м.</summary>
        public const float KeepFloor = 0.11f;

        readonly Vec2 _in, _right;
        static readonly Obb[] None = Array.Empty<Obb>();

        /// <summary>u — вправо, если войти в ворота, v — вглубь города.</summary>
        public Vec2 Local(float u, float v) => P(u, v);
        Vec2 P(float u, float v) => Center + _right * u + _in * v;

        public Town(string key, Vec2 center, float elevation, Vec2 gate, bool secondGate)
        {
            Key = key; Center = center; Elevation = elevation; Gate = gate;
            GateYaw = MathF.Round((gate - center).Yaw);
            _in = Vec2.FromYaw(GateYaw + 180f);
            _right = Vec2.FromYaw(GateYaw - 90f);
            Square = P(0f, -4f);
            Street = new[] { P(0f, -61f), P(0f, -34f), P(0f, -15f) };
            Walls(secondGate);
            float front = GateYaw, back = GateYaw + 180f, left = GateYaw - 90f, right = GateYaw + 90f;

            // Замок лицом к воротам: внутри зал, поэтому сплошные только стены.
            var keep = P(0f, 33f);
            Pieces.Add(new TownPiece("Keep", keep, front, new[]
            {
                Box(keep, front, -10.2f, 0f, 1.6f, 20f), Box(keep, front, 10.2f, 0f, 1.6f, 20f), Box(keep, front, 0f, -9.2f, 22f, 1.6f),
                Box(keep, front, -6.2f, 9f, 9.6f, 2f), Box(keep, front, 6.2f, 9f, 9.6f, 2f)
            }));
            Throne = keep + Vec2.FromYaw(back) * 3.4f + _right * 1.5f;

            House("Trade", P(-25f, -6f), right, 10f, 8f);
            House("Works", P(25f, -6f), left, 9f, 8f);
            string[] homes = { "House_A", "House_B" };
            var lots = secondGate
                ? new[] { (-14f, -46f, right), (14f, -46f, left), (-13f, -31f, right), (13f, -31f, left), (-32f, -36f, front), (32f, -36f, front), (-53f, -12f, right), (53f, -12f, left), (-45f, 28f, right), (48f, 18f, left) }
                : new[] { (-14f, -46f, right), (14f, -46f, left), (-13f, -31f, right), (13f, -31f, left), (-30f, -36f, front), (30f, -36f, front), (-53f, -12f, right), (53f, -12f, left), (-45f, 28f, right), (45f, 28f, left) };
            for (int i = 0; i < lots.Length; i++) House(homes[i % 2], P(lots[i].Item1, lots[i].Item2), lots[i].Item3, 8f, 7f);

            // Прилавки вокруг площади лицом к её середине: дорога от ворот к замку остаётся свободной.
            foreach (float a in new[] { 52f, 90f, 128f, -52f, -90f, -128f })
            {
                var at = Square + Vec2.FromYaw(back + a) * 11.5f;
                float yaw = (Square - at).Yaw;
                Pieces.Add(new TownPiece("Stall", at, yaw, new[] { new Obb(at, 2.8f, 1.6f, yaw) }));
                Counters.Add(at + Vec2.FromYaw(yaw) * 1.5f);
                People.Add(new Resident(People.Count, ResidentRole.Trader, at - Vec2.FromYaw(yaw) * 1.15f, yaw));
            }
            foreach (float u in new[] { -5.4f, 5.4f }) Pieces.Add(new TownPiece("Banner", P(u, -53f), front, None));
            foreach (float u in new[] { -7f, 7f }) Pieces.Add(new TownPiece("Banner", P(u, 18.5f), front, None));

            foreach (float u in new[] { -3.2f, 3.2f }) People.Add(new Resident(People.Count, ResidentRole.Guard, P(u, -65.5f), front));
            foreach (float u in new[] { -3.4f, 3.4f }) People.Add(new Resident(People.Count, ResidentRole.Guard, P(u, 19.6f), front));
            People.Add(new Resident(People.Count, ResidentRole.Ruler, Throne, front));
            var streets = secondGate
                ? new[] { new[] { P(0f, -52f), P(0f, -18f) }, new[] { P(-16f, -20f), P(-34f, -19f), P(-43f, -1f) }, new[] { P(16f, -22f), P(34f, -20f), P(44f, 0f) }, new[] { P(-4f, 2f), P(-4f, 17f) } }
                : new[] { new[] { P(0f, -52f), P(0f, -18f) }, new[] { P(-16f, -22f), P(-34f, -20f), P(-44f, 0f), P(-36f, 20f) }, new[] { P(16f, -22f), P(34f, -20f), P(44f, 0f), P(36f, 20f) }, new[] { P(-4f, 2f), P(-4f, 17f) } };
            for (int i = 0; i < 8; i++) People.Add(new Resident(People.Count, ResidentRole.Folk, streets[i % 4][0], front, streets[i % 4], i * 17.3f));
            for (int i = 0; i < 2; i++) People.Add(new Resident(People.Count, ResidentRole.Guard, streets[i + 1][0], front, streets[i + 1], 31f + i * 23f));
            CityLivingLayout.Append(this);
            TownYards.Append(this);
        }

        static Obb Box(Vec2 at, float yaw, float right, float forward, float width, float depth) => new Obb(at + Vec2.FromYaw(yaw + 90f) * right + Vec2.FromYaw(yaw) * forward, width, depth, yaw);

        void House(string model, Vec2 at, float yaw, float width, float depth)
        {
            if(PublicVenueLayout.Matches(Key,model)) Pieces.Add(PublicVenueLayout.Build(Key,model,at,yaw));
            else Pieces.Add(new TownPiece(model,at,yaw,new[] {new Obb(at,width,depth,yaw)}));
        }

        /// <summary>Десять сторон: в стороне с воротами между башнями стоит надвратная, в остальных — шесть кусков стены.</summary>
        void Walls(bool secondGate)
        {
            for (int side = 0; side < 10; side++)
            {
                float yaw = GateYaw + side * 36f;
                var outward = Vec2.FromYaw(yaw);
                var along = Vec2.FromYaw(yaw + 90f);
                var middle = Center + outward * Apothem;
                bool gate = side == 0 || secondGate && side == 5;
                for (int i = 0; i < 6; i++)
                {
                    if (gate && (i == 2 || i == 3)) continue;
                    var at = middle + along * ((i - 2.5f) * 6f);
                    Pieces.Add(new TownPiece("Wall", at, yaw, new[] { new Obb(at, 6f, 2f, yaw) }));
                }
                if (gate) Pieces.Add(new TownPiece("Gatehouse", middle, yaw, new[] { new Obb(middle + along * 4.1f, 3.8f, 6f, yaw), new Obb(middle - along * 4.1f, 3.8f, 6f, yaw) }));
                var corner = Center + Vec2.FromYaw(yaw + 18f) * Corner;
                Pieces.Add(new TownPiece("Tower", corner, yaw + 18f, new[] { new Obb(corner, 6f, 6f, yaw + 18f) }));
            }
        }

        public bool Contains(Vec2 p, float margin = 0f) => Vec2.SqrDistance(p, Center) < (Radius + margin) * (Radius + margin);

        /// <summary>Есть ли на этом месте стена или дом.</summary>
        public bool Solid(Vec2 p, float radius)
        {
            if (!Contains(p, 4f)) return false;
            foreach (var piece in Pieces)
            {
                if (piece.Solid.Length == 0 || Vec2.SqrDistance(piece.At, p) > 400f) continue;
                foreach (var box in piece.Solid) if (box.Distance(p) < radius) return true;
            }
            return false;
        }
    }
}
