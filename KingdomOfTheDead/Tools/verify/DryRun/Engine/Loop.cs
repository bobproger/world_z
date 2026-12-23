using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine
{
    /// <summary>Сцена и кадр. Порядок шагов как в Unity: агенты, Start, физика, Update, корутины, LateUpdate, удаление, отрисовка, конец кадра.</summary>
    static class Engine
    {
        public static readonly List<Transform> Roots = new List<Transform>();
        public static readonly HashSet<GameObject> Prefabs = new HashSet<GameObject>();
        public static readonly List<MonoBehaviour> Behaviours = new List<MonoBehaviour>();
        public static readonly List<Object> Doomed = new List<Object>();
        public static int Frame;
        public static float Delta, Scaled, Real;
        public static bool Playing, Mobile, Quiet;
        public static int? Quit;
        public static int Shots;
        public static string DataPath = "";
        public static readonly List<string> Errors = new List<string>(), Warnings = new List<string>();
        /// <summary>Подписчики на показ кадра: статистика, снимки экрана.</summary>
        public static Action Drawn;
        static float _physics;

        public static void Print(LogType type, string text, string stack)
        {
            if (type == LogType.Warning) Warnings.Add(text);
            else if (type != LogType.Log)
            {
                string where = string.Join("\n", (stack ?? "").Split('\n').Where(l => l.Contains("Kotd")).Take(6).Select(l => "      " + l.Trim()));
                Errors.Add(text + (where.Length > 0 ? "\n" + where : ""));
                if (Errors.Count <= 40) Console.WriteLine($"  !! {text}\n{where}");
            }
            if (!Quiet && type != LogType.Exception && type != LogType.Error) Console.WriteLine((type == LogType.Warning ? "  ?  " : "  ") + text);
            Application.Tell(text, stack, type);
        }

        static void Each(Func<MonoBehaviour, Action<MonoBehaviour>> call)
        {
            foreach (var b in Behaviours.OrderBy(b => b.Call.Order).ToArray())
            {
                var c = call(b);
                if (c != null && b.isActiveAndEnabled) c(b);
            }
        }

        static void Routines(bool endOfFrame)
        {
            foreach (var b in Behaviours.ToArray())
                foreach (var r in b.Routines.ToArray())
                {
                    if (b.Dead || !r.Ready(endOfFrame)) continue;
                    r.Step();
                    if (r.Done) b.Routines.Remove(r);
                }
        }

        /// <summary>Запуск сцены: Awake и OnEnable у всего, что в ней стоит, по порядку выполнения.</summary>
        public static void Begin()
        {
            Playing = true;
            foreach (var b in Behaviours.OrderBy(b => b.Call.Order).ToArray()) if (b.Owner.activeInHierarchy) { b.Wake(); if (b.enabled) b.Switched(true); }
        }

        public static void Step(float dt)
        {
            if (Time.captureDeltaTime > 0f) dt = Time.captureDeltaTime;
            Frame++;
            Delta = dt;
            Real += dt;
            Scaled += dt * Time.timeScale;
            AI.NavMesh.Step(Time.deltaTime);
            foreach (var b in Behaviours.ToArray()) if (!b.Started && b.isActiveAndEnabled) { b.Started = true; b.Call.Start?.Invoke(b); }
            _physics += Time.deltaTime;
            if (_physics >= 0.02f) { _physics %= 0.02f; Physics.SyncTransforms(); }
            Each(b => b.Call.Update);
            Routines(false);
            Animations.Graphs.Check();
            Each(b => b.Call.LateUpdate);
            Bury();
            Canvas.ForceUpdateCanvases();
            Drawn?.Invoke();
            Routines(true);
        }

        public static void Bury()
        {
            for (int i = 0; i < Doomed.Count; i++) if (!Doomed[i].Dead) Doomed[i].Kill();
            Doomed.Clear();
        }

        /// <summary>Свернуть и вернуть приложение, как на телефоне.</summary>
        public static void Pause(bool on) { foreach (var b in Behaviours.ToArray()) if (b.isActiveAndEnabled) b.Call.OnApplicationPause?.Invoke(b, on); }
        public static void Stop() { Each(b => b.Call.OnApplicationQuit); foreach (var r in Roots.ToArray()) if (!Prefabs.Contains(r.Owner)) r.Owner.Kill(); Bury(); }
    }
}
