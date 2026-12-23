using System;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.IO;
using System.Linq;
using Kotd.EditorTools;
using Kotd.Game;
using UnityEditor;
using UnityEngine;

namespace Kotd.DryRun
{
    /// <summary>
    /// Сухой прогон: настоящий код сборщика и игры работает на подмене движка из папки Engine с настоящими FBX и картой.
    /// Ловит ошибки выполнения, порядок вызовов, пропавшие имена, путь зомби и сценарий целиком. Это НЕ игра в Unity:
    /// картинка, шейдеры, скорость, точная физика и NavMesh проверяются только в редакторе и на телефоне.
    ///   dotnet run --project Tools/verify/DryRun -- -kotdAutopilot      сценарий приёмки
    ///   dotnet run --project Tools/verify/DryRun -- -kotdNights         десять ночей подряд
    ///   dotnet run --project Tools/verify/DryRun -- screens 2400x1080   все экраны касаниями
    ///   dotnet run --project Tools/verify/DryRun -- hideouts            рассчитать укрытия выживших в домах
    /// </summary>
    static class Program
    {
        static readonly Stopwatch Clock = Stopwatch.StartNew();

        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            string project = AppContext.BaseDirectory;
            while (project != null && !Directory.Exists(Path.Combine(project, "Assets", "Kingdom"))) project = Path.GetDirectoryName(project);
            if (project == null) { Console.Error.WriteLine("Не найден проект: запусти из папки KingdomOfTheDead"); return 2; }
            string mode = args.Length > 0 ? args[0].TrimStart('-') : "help", size = args.Length > 1 ? args[1] : "2400x1080";
            if (mode != "kotdAutopilot" && mode != "kotdNights" && mode != "kotdFolk" && mode != "kotdWork" && mode != "kotdSteed" && mode != "screens" && mode != "doors" && mode != "hideouts") { Console.WriteLine("Укажи -kotdAutopilot (сценарий), -kotdNights (десять ночей), -kotdFolk (жители), -kotdWork (рубка и прыжки), -kotdSteed (конь), doors (все дома), hideouts (рассчитать укрытия выживших) или screens ШИРИНАxВЫСОТА (все экраны)"); return 2; }

            // Рабочая папка своя: исходники видны через ссылку, а сохранения, отчёт и кадры проект не трогают.
            string work = Path.Combine(project, "Tools", "verify", ".build", "dryrun", mode + "_" + size);
            Directory.CreateDirectory(work);
            string link = Path.Combine(work, "Assets"), data = Path.Combine(work, "data");
            if (!Directory.Exists(link)) Directory.CreateSymbolicLink(link, Path.Combine(project, "Assets"));
            if (Directory.Exists(data)) Directory.Delete(data, true);
            Directory.CreateDirectory(data);
            Directory.SetCurrentDirectory(work);
            Engine.DataPath = data;

            var content = Assemble();
            if (content == null) return 1;
            Play(content);
            bool ok = mode == "screens" ? Screens.Run(size) : mode == "doors" ? Doors.Run(size) : mode == "hideouts" ? Hideouts.Run() : Scenario();
            Summary();
            return ok && Engine.Errors.Count == 0 ? 0 : 1;
        }

        public static void Say(string text) => Console.WriteLine($"[{Clock.Elapsed.TotalSeconds,5:0.0} с] {text}");

        // ---------------------------------------------------------------- сборка проекта

        static GameContent Assemble()
        {
            Say("Сборка проекта: импорт FBX, выпечка сеток, материалы, сцена, проверка");
            ProjectBuilder.AssembleOnly();
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(Paths.Content);
            Say($"Сборщик вернул код {EditorApplication.Code}, собранных ассетов {AssetDatabase.Created}; {string.Join("; ", PlayerSettings.Said)}");
            if (EditorApplication.Code != 0 || content == null) return null;
            var copy = Serializer.Copy(content);
            foreach (string lost in Serializer.Lost.Distinct().Take(20)) Debug.LogError("Сериализация: " + lost);
            return copy;
        }

        // ---------------------------------------------------------------- игра

        public static GameRoot Game;

        static void Play(GameContent content)
        {
            Game = Engine.Behaviours.OfType<GameRoot>().Single();
            Game.Content = content;
            Engine.Mobile = true;
            Engine.Drawn = () => { if (Engine.Frame % 8 == 0) Rendered.Frame(Game.Camera, Where); Rendered.Reset(); };
            Say($"Запуск сцены: объектов {Engine.Roots.Count(r => !Engine.Prefabs.Contains(r.gameObject))}");
            Engine.Begin();
        }

        static string Where() => Game.Play != null ? $"{Engine.Scaled:0} с игры, герой {Game.Play.Session.Hero.Position}" : "меню";

        static readonly System.Random Jitter = new System.Random(5);
        /// <summary>Кадры неровные, как на телефоне: около 30 в секунду, изредка с заминкой.</summary>
        public static void Frame()
        {
            Engine.Step(Engine.Frame % 400 == 399 ? 0.14f : 0.026f + 0.015f * (float)Jitter.NextDouble());
            if (Engine.Real >= Trace.From && Engine.Real <= Trace.To && Engine.Frame % 6 == 0 && Game.Play != null) Trail();
        }

        /// <summary>KOTD_TRACE=98:112 — печатать путь героя и то, во что он упирается, в эти секунды прогона.</summary>
        static readonly (float From, float To) Trace = Environment.GetEnvironmentVariable("KOTD_TRACE")?.Split(':') is { Length: 2 } t ? (float.Parse(t[0]), float.Parse(t[1])) : (1f, 0f);
        static void Trail()
        {
            var h = Game.Play.Hero;
            Console.WriteLine($"    {Engine.Real:0.0} герой {h.Position} курс {Game.Play.Session.Hero.Yaw:0} скорость {h.Speed:0.0} |{h.Transform.GetComponent<CharacterController>().Blocker}");
        }

        /// <summary>Меню и новая партия без автопрогона.</summary>
        public static bool StartGame()
        {
            for (int i = 0; i < 4000 && !Game.InMenu; i++) Frame();
            if (!Game.InMenu) { Say("Меню не открылось"); return false; }
            Game.StartNew(7);
            for (int i = 0; i < 2000 && !Game.InGame; i++) Frame();
            Say(Game.InGame ? "Партия началась" : "Партия не началась");
            return Game.InGame;
        }

        static bool Scenario()
        {
            while (Engine.Quit == null && Engine.Real < 4000f && Engine.Errors.Count < 60) Frame();
            string log = Path.Combine(Engine.DataPath, "autopilot", "log.txt");
            Say(Engine.Quit == null ? "Сценарий не закончился" : $"Сценарий закончен, не прошло проверок: {Engine.Quit}. Протокол {log}");
            return Engine.Quit == 0;
        }

        static void Summary()
        {
            Engine.Stop();
            Say($"Кадров {Engine.Frame}, игрового времени {Engine.Scaled / 60f:0.0} мин, запросов физики {Physics.Queries}, сборок NavMesh {UnityEngine.AI.NavMesh.Builds}, проверок анимации {UnityEngine.Animations.Graphs.Checked}");
            Say($"Больше всего треугольников в кадре: {Rendered.MaxTriangles} ({Rendered.MaxAt}), вызовов отрисовки {Rendered.MaxCalls}");
            foreach (var g in Engine.Warnings.GroupBy(w => w)) Console.WriteLine($"  предупреждение ×{g.Count()}: {g.Key}");
            foreach (var g in Engine.Errors.GroupBy(e => e)) Console.WriteLine($"  ОШИБКА ×{g.Count()}: {g.Key}");
            Say(Engine.Errors.Count == 0 ? "Ошибок движка нет" : $"Ошибок движка: {Engine.Errors.Count}");
        }
    }
}
