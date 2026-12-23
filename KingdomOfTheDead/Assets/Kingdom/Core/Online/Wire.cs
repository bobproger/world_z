using System;
using System.Collections.Generic;
using System.Text;

namespace Kotd.Core
{
    /// <summary>Пишет сообщение в байты: число занимает столько места, сколько ему нужно.</summary>
    public sealed class WireWriter
    {
        byte[] _b = new byte[256];
        public int Length { get; private set; }

        public WireWriter() { }
        public WireWriter(int first) { Byte(first); }
        public WireWriter(int first, int second) { Byte(first); Byte(second); }

        public void Clear() => Length = 0;
        public byte[] ToArray() { var r = new byte[Length]; Buffer.BlockCopy(_b, 0, r, 0, Length); return r; }
        public bool Same(byte[] o)
        {
            if (o == null || o.Length != Length) return false;
            for (int i = 0; i < Length; i++) if (_b[i] != o[i]) return false;
            return true;
        }

        void Room(int n) { if (Length + n > _b.Length) Array.Resize(ref _b, Math.Max(_b.Length * 2, Length + n)); }
        public void Byte(int v) { Room(1); _b[Length++] = (byte)v; }
        public void Bool(bool v) => Byte(v ? 1 : 0);
        public void UInt(ulong v) { while (v >= 128) { Byte((int)(v & 127) | 128); v >>= 7; } Byte((int)v); }
        public void Int(int v) => UInt((uint)((v << 1) ^ (v >> 31)));
        /// <summary>Метры и секунды с точностью до сотой.</summary>
        public void Cm(float v) => Int((int)MathF.Round(Num.Clamp(v, -1e7f, 1e7f) * 100f));
        public void Place(Vec2 p) { Cm(p.X); Cm(p.Z); }
        public void Angle(float degrees)
        {
            int a = (int)MathF.Round(degrees / 360f * 65536f) & 0xFFFF;
            Byte(a & 255);
            Byte(a >> 8);
        }
        public void Text(string s) => Bytes(Encoding.UTF8.GetBytes(s ?? ""));
        public void Bytes(byte[] v) { UInt((uint)v.Length); Room(v.Length); Buffer.BlockCopy(v, 0, _b, Length, v.Length); Length += v.Length; }
        public void Append(WireWriter o) { Room(o.Length); Buffer.BlockCopy(o._b, 0, _b, Length, o.Length); Length += o.Length; }
        public void Stack(ItemStack s) { UInt((uint)s.Item); UInt((uint)Math.Max(0, s.Count)); }
        public void Stacks(IReadOnlyList<ItemStack> list) { UInt((uint)list.Count); foreach (var s in list) Stack(s); }
    }

    /// <summary>Читает сообщение. Чужим данным не верит: за край не выходит и о любой несуразице говорит исключением.</summary>
    public sealed class WireReader
    {
        readonly byte[] _b;
        int _at;
        readonly int _end;

        public WireReader(byte[] b, int from = 0) : this(b, from, b.Length) { }
        WireReader(byte[] b, int from, int end) { _b = b; _at = from; _end = end; }

        public bool End => _at >= _end;
        static Exception Broken() => new FormatException("Сообщение повреждено");

        public int Byte() => _at < _end ? _b[_at++] : throw Broken();
        public bool Bool() => Byte() != 0;
        public ulong UInt()
        {
            ulong v = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                int b = Byte();
                v |= (ulong)(b & 127) << shift;
                if (b < 128) return v;
            }
            throw Broken();
        }
        public int Int() { uint v = (uint)UInt(); return (int)(v >> 1) ^ -(int)(v & 1); }
        public int Count(int most) { ulong n = UInt(); return n <= (ulong)most ? (int)n : throw Broken(); }
        public float Cm() => Int() * 0.01f;
        public Vec2 Place() { float x = Cm(); return new Vec2(x, Cm()); }
        public float Angle() { int a = Byte(); return (a | Byte() << 8) * (360f / 65536f); }
        public string Text() { int n = Count(_end - _at); string s = Encoding.UTF8.GetString(_b, _at, n); _at += n; return s; }
        public byte[] Bytes() { int n = Count(_end - _at); var r = new byte[n]; Buffer.BlockCopy(_b, _at, r, 0, n); _at += n; return r; }
        /// <summary>Вложенный кусок: его разбор не собьёт остальное, даже если внутри что-то незнакомое.</summary>
        public WireReader Part() { int n = Count(_end - _at); var r = new WireReader(_b, _at, _at + n); _at += n; return r; }
        public ItemStack Stack()
        {
            var item = (ItemId)(int)UInt();
            int n = Count(100000);
            return n > 0 && Items.IsKnown(item) ? new ItemStack(item, n) : default;
        }
        public List<ItemStack> Stacks() { int n = Count(512); var list = new List<ItemStack>(n); for (int i = 0; i < n; i++) list.Add(Stack()); return list; }
    }
}
