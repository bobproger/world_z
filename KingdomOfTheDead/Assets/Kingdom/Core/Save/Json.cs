using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Kotd.Core
{
    /// <summary>Минимальный JSON для сохранений: объекты, массивы, строки, числа, bool, null. Без отражения, работает с IL2CPP.</summary>
    public static class Json
    {
        public static string Write(object value) { var sb = new StringBuilder(4096); Write(sb, value); return sb.ToString(); }

        static void Write(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case string s: WriteString(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); break;
                case float f: WriteNumber(sb, f, "R"); break;
                case double d: WriteNumber(sb, d, "R"); break;
                case Dictionary<string, object> map:
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in map) { if (!first) sb.Append(','); first = false; WriteString(sb, kv.Key); sb.Append(':'); Write(sb, kv.Value); }
                    sb.Append('}');
                    break;
                case System.Collections.IEnumerable list:
                    sb.Append('[');
                    bool head = true;
                    foreach (var item in list) { if (!head) sb.Append(','); head = false; Write(sb, item); }
                    sb.Append(']');
                    break;
                default: throw new ArgumentException("JSON: тип не поддерживается: " + v.GetType());
            }
        }

        static void WriteNumber(StringBuilder sb, IFormattable v, string format)
        {
            double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
            if (double.IsNaN(d) || double.IsInfinity(d)) throw new ArgumentException("JSON: нечисловое значение");
            sb.Append(v.ToString(format, CultureInfo.InvariantCulture));
        }

        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); else sb.Append(c); break;
                }
            sb.Append('"');
        }

        public static object Parse(string text)
        {
            int i = 0;
            var v = Value(text, ref i, 0);
            Space(text, ref i);
            if (i != text.Length) throw Error(i, "лишние данные");
            return v;
        }

        static FormatException Error(int at, string what) => new FormatException($"JSON, позиция {at}: {what}");
        static void Space(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t')) i++; }

        static object Value(string s, ref int i, int depth)
        {
            if (depth > 64) throw Error(i, "слишком глубокая вложенность");
            Space(s, ref i);
            if (i >= s.Length) throw Error(i, "неожиданный конец");
            switch (s[i])
            {
                case '{':
                {
                    var map = new Dictionary<string, object>();
                    i++;
                    Space(s, ref i);
                    if (i < s.Length && s[i] == '}') { i++; return map; }
                    while (true)
                    {
                        Space(s, ref i);
                        string key = String(s, ref i);
                        Space(s, ref i);
                        if (i >= s.Length || s[i++] != ':') throw Error(i, "ожидалось ':'");
                        map[key] = Value(s, ref i, depth + 1);
                        Space(s, ref i);
                        if (i >= s.Length) throw Error(i, "объект не закрыт");
                        char c = s[i++];
                        if (c == '}') return map;
                        if (c != ',') throw Error(i, "ожидалась ','");
                    }
                }
                case '[':
                {
                    var list = new List<object>();
                    i++;
                    Space(s, ref i);
                    if (i < s.Length && s[i] == ']') { i++; return list; }
                    while (true)
                    {
                        list.Add(Value(s, ref i, depth + 1));
                        Space(s, ref i);
                        if (i >= s.Length) throw Error(i, "массив не закрыт");
                        char c = s[i++];
                        if (c == ']') return list;
                        if (c != ',') throw Error(i, "ожидалась ','");
                    }
                }
                case '"': return String(s, ref i);
                case 't': Word(s, ref i, "true"); return true;
                case 'f': Word(s, ref i, "false"); return false;
                case 'n': Word(s, ref i, "null"); return null;
                default:
                    int start = i;
                    while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                    if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) throw Error(start, "ожидалось значение");
                    return d;
            }
        }

        static void Word(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) throw Error(i, "неизвестное слово");
            i += word.Length;
        }

        static string String(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') throw Error(i, "ожидалась строка");
            var sb = new StringBuilder();
            for (i++; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') { i++; return sb.ToString(); }
                if (c != '\\') { sb.Append(c); continue; }
                if (++i >= s.Length) break;
                switch (s[i])
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 >= s.Length || !ushort.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code)) throw Error(i, "неверный \\u");
                        sb.Append((char)code);
                        i += 4;
                        break;
                    default: sb.Append(s[i]); break;
                }
            }
            throw Error(i, "строка не закрыта");
        }
    }

    /// <summary>Чтение разобранного JSON с понятными ошибками вместо NullReference.</summary>
    public readonly struct JsonNode
    {
        readonly object _value;
        readonly string _path;
        public JsonNode(object value, string path = "$") { _value = value; _path = path; }
        public bool Exists => _value != null;
        /// <summary>Как прочитано: чтобы записать обратно, не разбирая.</summary>
        internal object Raw => _value;
        public JsonNode this[string key] => new JsonNode(_value is Dictionary<string, object> m && m.TryGetValue(key, out var v) ? v : null, _path + "." + key);

        public IEnumerable<JsonNode> Items
        {
            get
            {
                if (!(_value is List<object> list)) throw Wrong("массив");
                for (int i = 0; i < list.Count; i++) yield return new JsonNode(list[i], $"{_path}[{i}]");
            }
        }

        public IEnumerable<KeyValuePair<string, JsonNode>> Pairs
        {
            get
            {
                if (!(_value is Dictionary<string, object> m)) throw Wrong("объект");
                foreach (var kv in m) yield return new KeyValuePair<string, JsonNode>(kv.Key, new JsonNode(kv.Value, _path + "." + kv.Key));
            }
        }
        public string Str => _value as string ?? throw Wrong("строка");
        public double Double => _value is double d ? d : throw Wrong("число");
        public float Float => (float)Double;
        public int Int => checked((int)Math.Round(Double));
        public bool Bool => _value is bool b ? b : throw Wrong("true/false");

        // Поля, которых не было в сохранениях прошлых версий: нет поля — берётся обычное значение, а испорченное остаётся ошибкой.
        public float FloatOr(float usual) => Exists ? Float : usual;
        public int IntOr(int usual) => Exists ? Int : usual;
        public bool BoolOr(bool usual) => Exists ? Bool : usual;
        FormatException Wrong(string type) => new FormatException($"Сохранение: в {_path} ожидалось: {type}");
    }
}
