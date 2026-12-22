using System;
using System.Globalization;

namespace Kotd.Core
{
    /// <summary>Стабильный ID дерева или природного объекта карты Вейрхольм (из чанков VHMP).</summary>
    public readonly struct EntityId : IEquatable<EntityId>
    {
        // Порядок и число цифр заданы Chunk_Manifest.json комплекта.
        static readonly string[] Prefixes = { "VH-BU-", "VH-FE-", "VH-GR-", "VH-RE-", "VH-RO-", "VH-RP-", "VH-RP-V5-", "VH-T" };
        static readonly int[] Digits = { 6, 6, 6, 6, 6, 6, 5, 5 };
        public const byte TreePrefix = 7, RockPrefix = 4;

        public readonly byte Prefix;
        public readonly uint Number;
        public EntityId(byte prefix, uint number)
        {
            if (prefix >= Prefixes.Length) throw new FormatException("Неизвестный префикс ID: " + prefix);
            Prefix = prefix; Number = number;
        }

        public bool IsTree => Prefix == TreePrefix;
        public bool IsRock => Prefix == RockPrefix;
        public ulong Key => ((ulong)Prefix << 32) | Number;

        public override string ToString() => Prefixes[Prefix] + Number.ToString(CultureInfo.InvariantCulture).PadLeft(Digits[Prefix], '0');

        public static bool TryParse(string s, out EntityId id)
        {
            id = default;
            if (string.IsNullOrEmpty(s)) return false;
            // Длинный префикс VH-RP-V5- обязан проверяться раньше VH-RP-.
            for (int i = Prefixes.Length - 1; i >= 0; i--)
            {
                string p = Prefixes[i];
                if (s.Length != p.Length + Digits[i] || !s.StartsWith(p, StringComparison.Ordinal)) continue;
                if (!uint.TryParse(s.Substring(p.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint n)) continue;
                id = new EntityId((byte)i, n);
                return true;
            }
            return false;
        }

        public bool Equals(EntityId o) => Prefix == o.Prefix && Number == o.Number;
        public override bool Equals(object obj) => obj is EntityId e && Equals(e);
        public override int GetHashCode() => Key.GetHashCode();
    }
}
