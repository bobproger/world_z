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
        public const int Alive = 1, Riding = 2, Block = 4, Aim = 8, ToolShift = 4, Ballista = 4096;
        /// <summary>Биты жителя.</summary>
        public const int Walking = 1, Climbing = 2, Vaulting = 4, Doorway = 8;

        /// <summary>Когда так было, по часам того, кто прислал, с.</summary>
        public float T;
        public Vec2 Position;
        public float Elevation, Yaw, Speed;
        /// <summary>Act — главное действие, Time — сколько оно длится. Part и Extra — второе: удар, верхняя половина тела, здоровье.</summary>
        public int Act, Part, Flags;
        public float Time, Extra;

        public ItemId Tool => (ItemId)((Flags >> ToolShift) & 255);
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

    /// <summary>Компактная запись изменившихся полей относительно предыдущей принятой позы.
    /// Полный кадр раз в секунду и при входе задаёт абсолютную базу. Все дельты целочисленные:
    /// одинаковая сантиметровая квантизация на обоих телефонах не накапливает ошибку.</summary>
    public static class PoseDelta
    {
        const int X=1, Z=2, Y=4, Turn=8, Speed=16, Act=32, Time=64, Part=128, Extra=256, Flags=512, Full=1024;
        static int Cm(float v) => (int)MathF.Round(Num.Clamp(v,-1e7f,1e7f)*100f);
        static int Angle(float v) => (int)MathF.Round(v/360f*65536f)&65535;
        static float Metres(int v) => v*.01f;
        static int Diff(float a,float b) => Cm(b)-Cm(a);
        public static void Write(WireWriter w,in Snap old,in Snap next,bool full)
        {
            if(full) { w.UInt(Full); next.Write(w); return; }
            int dx=Diff(old.Position.X,next.Position.X), dz=Diff(old.Position.Z,next.Position.Z), dy=Diff(old.Elevation,next.Elevation);
            int turn=unchecked((short)(Angle(next.Yaw)-Angle(old.Yaw)));
            int speed=Diff(old.Speed,next.Speed), time=Diff(old.Time,next.Time), extra=Diff(old.Extra,next.Extra);
            int mask=(dx!=0?X:0)|(dz!=0?Z:0)|(dy!=0?Y:0)|(turn!=0?Turn:0)|(speed!=0?Speed:0)
                |(next.Act!=old.Act?Act:0)|(time!=0?Time:0)|(next.Part!=old.Part?Part:0)|(extra!=0?Extra:0)|(next.Flags!=old.Flags?Flags:0);
            w.UInt((uint)mask);
            if((mask&X)!=0)w.Int(dx); if((mask&Z)!=0)w.Int(dz); if((mask&Y)!=0)w.Int(dy);
            if((mask&Turn)!=0)w.Int(turn); if((mask&Speed)!=0)w.Int(speed);
            if((mask&Act)!=0)w.Byte(next.Act); if((mask&Time)!=0)w.Int(time);
            if((mask&Part)!=0)w.Byte(next.Part); if((mask&Extra)!=0)w.Int(extra); if((mask&Flags)!=0)w.UInt((uint)next.Flags);
        }
        public static Snap Read(WireReader r,in Snap old,float sent,bool haveBase,out bool valid)
        {
            int mask=r.Count(Full);
            if(mask==Full){valid=true;return Snap.Read(r,sent);}
            var snap=old;snap.T=sent;
            int x=Cm(old.Position.X),z=Cm(old.Position.Z);
            if((mask&X)!=0)x+=r.Int();if((mask&Z)!=0)z+=r.Int();
            snap.Position=new Vec2(Metres(x),Metres(z));
            if((mask&Y)!=0)snap.Elevation=Metres(Cm(old.Elevation)+r.Int());
            if((mask&Turn)!=0)snap.Yaw=((Angle(old.Yaw)+r.Int())&65535)*(360f/65536f);
            if((mask&Speed)!=0)snap.Speed=Metres(Cm(old.Speed)+r.Int());
            if((mask&Act)!=0)snap.Act=r.Byte();if((mask&Time)!=0)snap.Time=Metres(Cm(old.Time)+r.Int());
            if((mask&Part)!=0)snap.Part=r.Byte();if((mask&Extra)!=0)snap.Extra=Metres(Cm(old.Extra)+r.Int());
            if((mask&Flags)!=0)snap.Flags=(int)r.UInt();
            valid=haveBase;return snap;
        }
    }

    /// <summary>Решение о передаче абсолютной позы. Никаких накопительных дельт:
    /// поздний/пропущенный кадр не может испортить координаты следующего.</summary>
    public static class PoseCadence
    {
        public const float KeyframeSeconds = 1f, FarSeconds = 0.30f, IdleSeconds = 0.35f;
        public const float NearMetres = 48f;
        public static bool Due(in Snap previous, float sentAt, in Snap next, float now, bool near)
        {
            float elapsed = now - sentAt;
            if (elapsed >= IdleSeconds || elapsed < 0f) return true;
            if (next.Act != previous.Act || next.Part != previous.Part || next.Flags != previous.Flags
                || MathF.Abs(next.Extra - previous.Extra) > 0.05f || next.Time < previous.Time - 0.15f
                || Vec2.SqrDistance(next.Position, previous.Position) > 25f) return true;
            if (!near && elapsed < FarSeconds) return false;
            float step = near ? 0.045f : 0.12f;
            return Vec2.SqrDistance(next.Position, previous.Position) >= step * step
                || MathF.Abs(next.Elevation - previous.Elevation) >= step
                || MathF.Abs(Angles.Delta(next.Yaw, previous.Yaw)) >= (near ? 1.5f : 4f)
                || MathF.Abs(next.Speed - previous.Speed) >= 0.09f;
        }
    }

    /// <summary>Последние присланные позы одного тела. Показывается недавнее прошлое, поэтому движение ровное при любой связи.</summary>
    public sealed class Track
    {
        const int Size = 12;
        readonly Snap[] _ring = new Snap[Size];
        int _next, _count;
        float _asked = float.MinValue, _ex, _ez, _ey;

        public bool Any => _count > 0;
        public Snap Last => _ring[(_next + Size - 1) % Size];
        public void Clear() { _count = 0; _asked = float.MinValue; _ex = _ez = _ey = 0f; }

        public void Push(in Snap s)
        {
            if (_count > 0 && s.T <= Last.T) return;
            // Тело уже показано впереди последней позы: новая поправит догадку плавно, а не скачком.
            bool ahead = _count > 0 && _asked > Last.T;
            var guess = ahead ? Raw(_asked) : default;
            _ring[_next] = s;
            _next = (_next + 1) % Size;
            if (_count < Size) _count++;
            if (!ahead) return;
            var truth = Raw(_asked);
            _ex += guess.Position.X - truth.Position.X;
            _ez += guess.Position.Z - truth.Position.Z;
            _ey += guess.Elevation - truth.Elevation;
            if (_ex * _ex + _ez * _ez > 9f || MathF.Abs(_ey) > 2f) _ex = _ez = _ey = 0f;
        }

        public Snap At(float t)
        {
            var s = Raw(t);
            if (_ex != 0f || _ez != 0f || _ey != 0f)
            {
                float k = MathF.Exp(-7f * Num.Clamp(t - _asked, 0f, 1f));
                _ex *= k; _ez *= k; _ey *= k;
                if (_ex * _ex + _ez * _ez + _ey * _ey < 1e-5f) _ex = _ez = _ey = 0f;
                s.Position += new Vec2(_ex, _ez);
                s.Elevation += _ey;
            }
            _asked = MathF.Max(_asked, t);
            return s;
        }

        /// <summary>Новой позы ещё нет, а тело шло: полсекунды оно идёт дальше, постепенно останавливаясь.</summary>
        Snap Ahead(Snap b, float over)
        {
            b.Time += MathF.Min(0.4f, over);
            if (_count < 2 || b.Speed < 0.3f) return b;
            var a = _ring[(_next + Size - 2) % Size];
            float dt = b.T - a.T;
            var way = b.Position - a.Position;
            if (dt < 0.02f || dt > 0.6f || a.Speed < 0.1f || way.Length > dt * 14f) return b;
            float x = MathF.Min(0.5f, over);
            x -= x * x;
            b.Position += way * (x / dt);
            b.Elevation += (b.Elevation - a.Elevation) * (x / dt);
            return b;
        }

        Snap Raw(float t)
        {
            var b = Last;
            if (t >= b.T) return Ahead(b, t - b.T);
            if (_count < 2) return b;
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
        float _offset, _late = 0.04f, _gap = 0.08f, _delay = 0.16f, _shown = float.MinValue, _sent;
        bool _any;

        /// <summary>steady — друг движется и шлёт позы подряд: по таким видно, как часто они теперь приходят.</summary>
        public void Hear(float sent, float now, bool steady = true)
        {
            float gap = Num.Clamp(sent - _sent, 0f, 0.5f);
            _sent = sent;
            if (steady && _any) _gap = gap > _gap ? Num.Lerp(_gap, gap, 0.5f) : Num.Lerp(_gap, gap, 0.04f);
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
            float want = Num.Clamp(0.02f + _gap + _late * 1.1f, 0.12f, 0.8f);
            _delay += Num.Clamp(want - _delay, -0.05f * dt, 0.35f * dt);
            _shown = MathF.Max(_shown, now + _offset - _delay);
            return _shown;
        }
    }

    /// <summary>
    /// Сколько сеть успевает. Каждый возвращает другому его же время: если ответ идёт дольше обычного, значит где-то по дороге стоит очередь,
    /// и тогда позы шлются реже, а голос — проще. Очередь рассосалась — всё возвращается.
    /// </summary>
    public sealed class LinkPace
    {
        const float Slow = 0.32f;
        float _best = 30f, _every = Online.FrameEvery, _heard = -1f, _weakUntil = -1f;
        /// <summary>За сколько письмо доходит туда и обратно, с.</summary>
        public float Round { get; private set; }

        public void Hear(float round, float now)
        {
            if (round < 0f || round > 30f) return;
            _heard = now;
            Round = Round <= 0f ? round : Num.Lerp(Round, round, 0.2f);
            _best = MathF.Min(round, _best + 0.0006f);
            float queue = round - _best;
            if (queue > 0.25f) _every = MathF.Min(Slow, _every * 1.25f);
            else if (queue < 0.12f) _every = MathF.Max(Online.FrameEvery, _every * 0.97f);
            if (queue > 0.4f || _every > 0.25f) _weakUntil = now + 6f;
        }
        public void Forget() { _best = 30f; Round = 0f; _heard = -1f; _every = Online.FrameEvery; }

        /// <summary>Друг давно молчит: пока он не отзовётся, хватит и двух поз в секунду.</summary>
        bool Quiet(float now) => _heard >= 0f && now - _heard > 1.2f;
        public float Every(float now) => Quiet(now) ? 0.5f : _every;
        public bool Weak(float now) => now < _weakUntil || Quiet(now);
    }

    /// <summary>Другой игрок в этом же мире. Его героем правит его телефон, сюда приходят только позы.</summary>
    public sealed class Companion
    {
        /// <summary>0 — хозяин мира, дальше номера гостей.</summary>
        public readonly int Number;
        public readonly string Name, Device;
        public readonly Track Track = new Track();
        public readonly RemoteClock Clock = new RemoteClock();
        public readonly LinkPace Pace = new LinkPace();
        /// <summary>Поза пришла: время друга и моё в тот миг.</summary>
        public float SentAt, HeardAt = -1f;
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
