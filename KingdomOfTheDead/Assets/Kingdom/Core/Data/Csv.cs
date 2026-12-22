using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Kotd.Core
{
    /// <summary>Небольшой CSV-разборщик: кавычки, запятые внутри полей, доступ по имени столбца.</summary>
    public sealed class Csv
    {
        readonly Dictionary<string, int> _columns = new Dictionary<string, int>();
        public readonly List<string[]> Rows = new List<string[]>();

        public Csv(string text)
        {
            var records = Split(text);
            if (records.Count == 0) throw new FormatException("CSV без заголовка");
            for (int i = 0; i < records[0].Length; i++) _columns[records[0][i].Trim().TrimStart('\uFEFF')] = i;
            for (int i = 1; i < records.Count; i++) if (records[i].Length > 1 || records[i][0].Length > 0) Rows.Add(records[i]);
        }

        public bool Has(string column) => _columns.ContainsKey(column);
        public string Str(int row, string column)
        {
            if (!_columns.TryGetValue(column, out int c)) throw new FormatException("CSV: нет столбца " + column);
            return c < Rows[row].Length ? Rows[row][c] : "";
        }
        public float Float(int row, string column) => float.Parse(Str(row, column), NumberStyles.Float, CultureInfo.InvariantCulture);
        public bool Bool(int row, string column) => string.Equals(Str(row, column), "True", StringComparison.OrdinalIgnoreCase);

        static List<string[]> Split(string text)
        {
            var records = new List<string[]>();
            var fields = new List<string>();
            var field = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c != '"') field.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { fields.Add(field.ToString()); field.Clear(); }
                else if (c == '\n') { fields.Add(field.ToString()); field.Clear(); records.Add(fields.ToArray()); fields.Clear(); }
                else if (c != '\r') field.Append(c);
            }
            if (field.Length > 0 || fields.Count > 0) { fields.Add(field.ToString()); records.Add(fields.ToArray()); }
            return records;
        }
    }
}
