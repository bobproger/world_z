using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Kotd.EditorTools
{
    /// <summary>Ход сборки: одна сводка в консоли и в файле Logs/kingdom.txt, чтобы её можно было прислать целиком.</summary>
    sealed class Report
    {
        readonly StringBuilder _text = new StringBuilder();
        readonly string _title;
        public readonly List<string> Failures = new List<string>();
        public int Warnings { get; private set; }

        public Report(string title) { _title = title; _text.AppendLine($"{title}, Unity {Application.unityVersion}, {DateTime.Now:dd.MM.yyyy HH:mm}"); }

        public void Line(string text) => _text.AppendLine("  " + text);
        public void Warn(string text) { Warnings++; _text.AppendLine("? " + text); }
        public void Fail(string text) { Failures.Add(text); _text.AppendLine("! " + text); }

        /// <summary>Условие проверки: выполнено — строка в отчёт, нет — ошибка.</summary>
        public bool Check(bool ok, string text) { if (ok) Line("верно: " + text); else Fail(text); return ok; }

        public void Progress(string step, float k)
        {
            if (Application.isBatchMode) Debug.Log($"[Kingdom] {step}");
            else EditorUtility.DisplayProgressBar(_title, step, k);
        }

        /// <summary>true — без ошибок.</summary>
        public bool Finish()
        {
            if (!Application.isBatchMode) EditorUtility.ClearProgressBar();
            _text.AppendLine(Failures.Count == 0 ? $"Готово, предупреждений: {Warnings}." : $"Ошибок: {Failures.Count}, предупреждений: {Warnings}.");
            Directory.CreateDirectory("Logs");
            File.AppendAllText("Logs/kingdom.txt", _text + "\n");
            if (Failures.Count > 0) Debug.LogError(_text.ToString());
            else if (Warnings > 0) Debug.LogWarning(_text.ToString());
            else Debug.Log(_text.ToString());
            return Failures.Count == 0;
        }
    }
}
