using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Источники лута на карте. Содержимое выбирается один раз и хранится по ID; забранное второй раз не появляется,
    /// а то, что не влезло в сумку, остаётся лежать.
    /// </summary>
    public sealed class LootLedger
    {
        readonly Dictionary<string, List<ItemStack>> _opened = new Dictionary<string, List<ItemStack>>();
        readonly int _seed;
        public LootLedger(int seed) { _seed = seed; }

        public bool IsOpened(string id) => _opened.ContainsKey(id);
        public bool IsEmptied(string id) => _opened.TryGetValue(id, out var left) && left.Count == 0;
        public int OpenedCount => _opened.Count;

        /// <summary>Забирает всё, что помещается. Возвращает полученное; Leftover = осталось ли что-то внутри.</summary>
        public List<ItemStack> Take(string id, string table, Inventory target, out bool leftover)
        {
            if (!_opened.TryGetValue(id, out var content)) _opened[id] = content = LootTables.Roll(table, _seed, id);
            var taken = new List<ItemStack>();
            for (int i = content.Count - 1; i >= 0; i--)
            {
                int rest = target.Add(content[i].Item, content[i].Count);
                int got = content[i].Count - rest;
                if (got > 0) taken.Add(new ItemStack(content[i].Item, got));
                if (rest == 0) content.RemoveAt(i);
                else content[i] = new ItemStack(content[i].Item, rest);
            }
            leftover = content.Count > 0;
            taken.Reverse();
            return taken;
        }

        public IEnumerable<KeyValuePair<string, List<ItemStack>>> Entries => _opened;
        public void Restore(string id, List<ItemStack> left) => _opened[id] = left;
        public List<ItemStack> Left(string id) => _opened.TryGetValue(id, out var left) ? left : new List<ItemStack>();
    }

    /// <summary>Разведанная карта: клетки 64 м.</summary>
    public sealed class ExplorationMap
    {
        public const int Columns = 80, Rows = 30, OldColumns = 40;
        public const float Cell = 64f;
        readonly bool[] _seen = new bool[Columns * Rows];
        public int SeenCount { get; private set; }

        public bool IsSeen(int column, int row) => column >= 0 && row >= 0 && column < Columns && row < Rows && _seen[row * Columns + column];
        public bool IsSeen(Vec2 p) => IsSeen((int)MathF.Floor((p.X + 1280f) / Cell), (int)MathF.Floor((p.Z + 960f) / Cell));

        /// <summary>Открывает клетки в радиусе обзора. true, если открылось новое.</summary>
        public bool Reveal(Vec2 p, float radius = 70f)
        {
            bool changed = false;
            int c0 = (int)MathF.Floor((p.X - radius + 1280f) / Cell), c1 = (int)MathF.Floor((p.X + radius + 1280f) / Cell);
            int r0 = (int)MathF.Floor((p.Z - radius + 960f) / Cell), r1 = (int)MathF.Floor((p.Z + radius + 960f) / Cell);
            for (int r = Math.Max(0, r0); r <= Math.Min(Rows - 1, r1); r++)
                for (int c = Math.Max(0, c0); c <= Math.Min(Columns - 1, c1); c++)
                {
                    if (_seen[r * Columns + c]) continue;
                    _seen[r * Columns + c] = true;
                    SeenCount++;
                    changed = true;
                }
            return changed;
        }

        public string Encode()
        {
            var bytes = new byte[(_seen.Length + 7) / 8];
            for (int i = 0; i < _seen.Length; i++) if (_seen[i]) bytes[i >> 3] |= (byte)(1 << (i & 7));
            return Convert.ToBase64String(bytes);
        }

        public void Decode(string text)
        {
            var bytes = Convert.FromBase64String(text);
            SeenCount = 0;
            // Записи до новых земель хранили половину ширины: клетки те же, но в строке их было сорок.
            int width = bytes.Length <= (OldColumns * Rows + 7) / 8 ? OldColumns : Columns;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Columns; c++)
                {
                    int i = r * width + c;
                    bool seen = c < width && (i >> 3) < bytes.Length && (bytes[i >> 3] & (1 << (i & 7))) != 0;
                    _seen[r * Columns + c] = seen;
                    if (seen) SeenCount++;
                }
        }
    }
}
