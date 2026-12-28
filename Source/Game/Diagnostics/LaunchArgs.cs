using System;
using System.Globalization;
using FlaxEngine;

namespace Shashki.Diagnostics
{
    /// <summary>Параметры командной строки вида <c>-ключ=значение</c>. На Android строка пустая, и все значения берутся по умолчанию.</summary>
    public static class LaunchArgs
    {
        /// <summary>Значение ключа или null.</summary>
        public static string Get(string key)
        {
            var line = " " + (Engine.CommandLine ?? string.Empty) + " ";
            var token = " -" + key + "=";
            int start = line.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
                return null;
            start += token.Length;
            return line.Substring(start, line.IndexOf(' ', start) - start).Trim('"');
        }

        /// <summary>Есть ли флаг <c>-ключ</c> или <c>-ключ=...</c>.</summary>
        public static bool Has(string key)
        {
            var line = " " + (Engine.CommandLine ?? string.Empty) + " ";
            return line.IndexOf(" -" + key + " ", StringComparison.OrdinalIgnoreCase) >= 0 || Get(key) != null;
        }

        /// <summary>Число или значение по умолчанию. Непонятное значение - ошибка запуска, а не тихая подмена.</summary>
        public static double Number(string key, double fallback)
        {
            var text = Get(key);
            if (text == null)
                return fallback;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                throw new FormatException("-" + key + "=" + text + ": ожидалось число");
            return value;
        }
    }
}
