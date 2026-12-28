using System;
using System.Text;
using FlaxEngine;

namespace Shashki
{
    /// <summary>
    /// Журнал игры. Кириллица переводится в латиницу: на Unix и Android движок 1.13 перекодирует строку журнала
    /// в буфер, рассчитанный на один байт на символ, и русский текст портил бы память.
    /// </summary>
    public static class GameLog
    {
        private const string From = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
        private static readonly string[] To =
        {
            "a", "b", "v", "g", "d", "e", "e", "zh", "z", "i", "y", "k", "l", "m", "n", "o", "p", "r", "s", "t", "u", "f", "h", "ts", "ch", "sh", "sch", "", "y", "", "e", "yu", "ya",
        };

        /// <summary>Сообщение о ходе работы.</summary>
        public static void Info(string text) => Debug.Log(Ascii(text));

        /// <summary>Предупреждение: игра продолжает работать, но что-то настроено неверно.</summary>
        public static void Warning(string text) => Debug.LogWarning(Ascii(text));

        /// <summary>Ошибка с причиной и, если есть, стеком.</summary>
        public static void Error(string text, Exception ex = null) => Debug.LogError(Ascii(ex == null ? text : text + ": " + ex));

        /// <summary>Строка из одних ASCII-символов.</summary>
        public static string Ascii(string text)
        {
            var sb = new StringBuilder(text.Length + 16);
            foreach (char c in text)
            {
                if (c < 128)
                {
                    sb.Append(c);
                    continue;
                }
                char low = char.ToLowerInvariant(c);
                int i = From.IndexOf(low);
                if (i < 0)
                    sb.Append('?');
                else if (low == c || To[i].Length == 0)
                    sb.Append(To[i]);
                else
                    sb.Append(char.ToUpperInvariant(To[i][0])).Append(To[i], 1, To[i].Length - 1);
            }
            return sb.ToString();
        }
    }
}
