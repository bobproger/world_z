using System;

namespace Kotd.Core
{
    /// <summary>
    /// Поза тела в один миг: где стоит, что делает и сколько уже делает. Одинаково описывает героя, мертвеца, жителя и коня,
    /// а смысл Act, Part и Flags у каждого свой.
    /// </summary>
    public struct Snap
    {
        /// <summary>Биты героя.</summary>
        public const int Alive = 1, Riding = 2, Block = 4, ToolShift = 4;
        /// <summary>Биты жителя.</summary>
        public const int Walking = 1, Climbing = 2, Vaulting = 4, Doorway = 8;

        /// <summary>Когда так было, по часам того, кто прислал, с.</summary>
        public float T;
        public Vec2 Position;
        public float Elevation, Yaw, Speed;
        /// <summary>Act — главное действие, Time — сколько оно длится. Part и Extra — второе: удар, верхняя половина тела, здоровье.</summary>
        public int Act, Part, Flags;
        public float Time, Extra;

        public bool Has(int flag) => (Flags & flag) != 0;

        public void Write(WireWriter w)
        {
            w.Place(Position);
            w.Cm(Elevation);
            w.Angle(Yaw);
            w.Cm(Speed);
            w.Byte(Act);
            w.Cm(Time);
            w.Byte(Part);
            w.Cm(Extra);
            w.UInt((uint)Flags);
        }

        public static Snap Read(WireReader r, float t) => new Snap
        {
            T = t, Position = r.Place(), Elevation = r.Cm(), Yaw = r.Angle(), Speed = r.Cm(), Act = r.Byte(), Time = r.Cm(), Part = r.Byte(), Extra = r.Cm(), Flags = (int)r.UInt()
        };

        /// <summary>Поза между двумя присланными. Новое действие начинается тогда, когда началось на самом деле, а не с приходом сообщения.</summary>
        public static Snap Between(in Snap a, in Snap b, float t)
        {
            float k = Num.Clamp01((t - a.T) / MathF.Max(1e-4f, b.T - a.T));
            bool same = a.Act == b.Act && b.Time >= a.Time - 0.25f, begun = same || t >= b.T - b.Time;
            var s = begun ? b : a;
            s.T = t;
            s.Time = !begun ? a.Time + (t - a.T) : same ? Num.Lerp(a.Time, b.Time, k) : MathF.Max(0f, b.Time - (b.T - t));
            // Скачок — это возвращение к жизни, а не бег: по дороге тело не показывается.
            if (Vec2.SqrDistance(a.Position, b.Position) > 25f) { var at = k < 1f ? a : b; s.Position = at.Position; s.Elevation = at.Elevation; s.Yaw = at.Yaw; return s; }
            s.Position = a.Position + (b.Position - a.Position) * k;
            s.Elevation = Num.Lerp(a.Elevation, b.Elevation, k);
            s.Yaw = a.Yaw + Angles.Delta(a.Yaw, b.Yaw) * k;
            s.Speed = Num.Lerp(a.Speed, b.Speed, k);
            return s;
        }
    }

    /// <summary>Последние присланные позы одного тела. Показывается недавнее прошлое, поэтому движение ровное при любой связи.</summary>
    public sealed class Track
    {
        const int Size = 12;
        readonly Snap[] _ring = new Snap[Size];
        int _next, _count;

        public bool Any => _count > 0;
        public Snap Last => _ring[(_next + Size - 1) % Size];
        public void Clear() => _count = 0;

        public void Push(in Snap s)
        {
            if (_count > 0 && s.T <= Last.T) return;
            _ring[_next] = s;
            _next = (_next + 1) % Size;
            if (_count < Size) _count++;
        }

        public Snap At(float t)
        {
            var b = Last;
            if (t >= b.T || _count < 2) { b.Time += MathF.Max(0f, MathF.Min(0.4f, t - b.T)); return b; }
            for (int i = 2; i <= _count; i++)
            {
                var a = _ring[(_next + Size - i) % Size];
                if (t >= a.T) return Snap.Between(a, b, t);
                b = a;
            }
            return b;
        }
    }

    /// <summary>Часы другого телефона. Сообщения идут неровно, поэтому показ отстаёт ровно настолько, чтобы их всегда хватало.</summary>
    public sealed class RemoteClock
    {
        float _offset, _late = 0.04f, _delay = 0.16f, _shown = float.MinValue;
        bool _any;

        public void Hear(float sent, float now)
        {
            float offset = sent - now;
            if (!_any || MathF.Abs(offset - _offset) > 3f) { _offset = offset; _any = true; _shown = float.MinValue; return; }
            float late = _offset - offset;
            if (late <= 0f) { _offset = offset; late = 0f; }
            else _offset -= late * 0.01f;
            _late = MathF.Max(late, _late * 0.99f);
        }

        /// <summary>Какой миг чужого времени показывать сейчас. Назад не идёт.</summary>
        public float At(float now, float dt)
        {
            float want = Num.Clamp(0.1f + _late * 1.1f, 0.12f, 0.6f);
            _delay += Num.Clamp(want - _delay, -0.05f * dt, 0.35f * dt);
            _shown = MathF.Max(_shown, now + _offset - _delay);
            return _shown;
        }
    }

    /// <summary>Другой игрок в этом же мире. Его героем правит его телефон, сюда приходят только позы.</summary>
    public sealed class Companion
    {
        /// <summary>0 — хозяин мира, дальше номера гостей.</summary>
        public readonly int Number;
        public readonly string Name, Device;
        public readonly Track Track = new Track();
        public readonly RemoteClock Clock = new RemoteClock();
        /// <summary>Поза, которая сейчас на экране.</summary>
        public Snap Shown;

        public Companion(int number, string name, string device) { Number = number; Name = name; Device = device; }

        public Vec2 Position => Shown.Position;
        public float Elevation => Shown.Elevation;
        public bool Here => Track.Any;
        public bool Alive => Here && Shown.Has(Snap.Alive);
        public bool Riding => Shown.Has(Snap.Riding);
        /// <summary>Куда его бить.</summary>
        public Vec2 Spot(Vec2 from) => Riding ? GameSession.RiderSpot(Shown.Position, Shown.Yaw, from) : Shown.Position;
        public void Tick(float now, float dt) { if (Track.Any) Shown = Track.At(Clock.At(now, dt)); }

        /// <summary>Имя приходит с чужого телефона: только буквы, цифры и пробелы, не длиннее строки над головой.</summary>
        public static string CleanName(string name, string fallback)
        {
            var b = new System.Text.StringBuilder();
            foreach (char c in name ?? "") if (b.Length < 16 && (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_')) b.Append(c);
            string s = b.ToString().Trim();
            return s.Length > 0 ? s : fallback;
        }
    }
}
