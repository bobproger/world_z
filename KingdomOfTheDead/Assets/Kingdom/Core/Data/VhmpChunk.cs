using System;

namespace Kotd.Core
{
    public readonly struct VhmpRecord
    {
        public readonly ushort Asset;
        public readonly byte Flags;
        public readonly EntityId Id;
        public readonly float East, North, Elevation, YawDeg, Scale;

        public VhmpRecord(ushort asset, byte flags, EntityId id, float east, float north, float elevation, float yaw, float scale)
        { Asset = asset; Flags = flags; Id = id; East = east; North = north; Elevation = elevation; YawDeg = yaw; Scale = scale; }

        public bool IsHarvestableTree => (Flags & 1) != 0;
        public bool IsInteractiveNature => (Flags & 2) != 0;
        public Vec2 Position => new Vec2(East, North);
        /// <summary>То же дерево, но ещё не выросшее.</summary>
        public VhmpRecord Sized(float size) => new VhmpRecord(Asset, Flags, Id, East, North, Elevation, YawDeg, Scale * size);
    }

    /// <summary>Чанк 256 м формата VHMP v1 (little endian), 28 байт на запись.</summary>
    public static class VhmpChunk
    {
        public const float ChunkSize = 256f;
        const int HeaderSize = 12, RecordSize = 28;

        public static VhmpRecord[] Parse(byte[] data)
        {
            if (data == null || data.Length < HeaderSize) throw new FormatException("VHMP: файл короче заголовка");
            if (data[0] != 'V' || data[1] != 'H' || data[2] != 'M' || data[3] != 'P') throw new FormatException("VHMP: неверная сигнатура");
            int version = U16(data, 4), size = U16(data, 6);
            uint count = U32(data, 8);
            if (version != 1 || size != RecordSize) throw new FormatException($"VHMP: версия {version}, запись {size} байт не поддерживаются");
            if (data.Length != HeaderSize + (long)count * RecordSize) throw new FormatException("VHMP: размер файла не совпадает с числом записей");
            var result = new VhmpRecord[count];
            for (int i = 0, o = HeaderSize; i < result.Length; i++, o += RecordSize)
                result[i] = new VhmpRecord((ushort)U16(data, o), data[o + 3], new EntityId(data[o + 2], U32(data, o + 4)),
                    F32(data, o + 8), F32(data, o + 12), F32(data, o + 16), F32(data, o + 20), F32(data, o + 24));
            return result;
        }

        /// <summary>Имя чанка вида E04_N03 по координатам: сетка 256 м от угла (-1280; -960).</summary>
        public static string NameAt(float east, float north) => Name(IndexEast(east), IndexNorth(north));
        public static string Name(int e, int n) => $"E{e:00}_N{n:00}";
        public static int IndexEast(float east) => (int)MathF.Floor((east + 1280f) / ChunkSize);
        public static int IndexNorth(float north) => (int)MathF.Floor((north + 960f) / ChunkSize);

        static int U16(byte[] d, int o) => d[o] | d[o + 1] << 8;
        static uint U32(byte[] d, int o) => (uint)(d[o] | d[o + 1] << 8 | d[o + 2] << 16 | d[o + 3] << 24);
        static float F32(byte[] d, int o) => BitConverter.Int32BitsToSingle((int)U32(d, o));
    }
}
