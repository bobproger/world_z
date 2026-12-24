using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Kotd.Game
{
    /// <summary>Сколько времени кадра уходит на каждую часть игры. Включает только автопрогон, в обычной игре это одна проверка флага.</summary>
    public static class Meter
    {
        sealed class Part { public long Sum, Worst; public int Count; }
        public static bool On { get; private set; }
        static readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>();
        static long _from, _memory, _garbage;
        static int _frames;

        public static void Begin() { Parts.Clear(); _garbage = 0; _frames = 0; _memory = GC.GetTotalMemory(false); On = true; }
        public static void Start() { if (On) _from = Stopwatch.GetTimestamp(); }

        /// <summary>Время с прошлой отметки — этой части.</summary>
        public static void Lap(string name)
        {
            if (!On) return;
            long now = Stopwatch.GetTimestamp(), spent = now - _from;
            if (!Parts.TryGetValue(name, out var p)) Parts[name] = p = new Part();
            p.Sum += spent; p.Count++;
            if (spent > p.Worst) p.Worst = spent;
            _from = Stopwatch.GetTimestamp();
        }

        public static void Frame()
        {
            if (!On) return;
            long now = GC.GetTotalMemory(false);
            if (now > _memory) _garbage += now - _memory;
            _memory = now;
            _frames++;
        }

        public static string End()
        {
            On = false;
            double ms = 1000.0 / Stopwatch.Frequency;
            int frames = Math.Max(1, _frames);
            return $"кадров {_frames}, мусора {_garbage / 1024.0 / frames:0.0} КБ за кадр; " + string.Join(", ", Parts.OrderByDescending(p => p.Value.Sum).Select(p => $"{p.Key} {p.Value.Sum * ms / frames:0.00} (худш. {p.Value.Worst * ms:0.0})"));
        }
    }
}
