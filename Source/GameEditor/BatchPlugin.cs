using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FlaxEditor;
using FlaxEngine;

namespace Shashki.EditorTools
{
    /// <summary>
    /// Пакетный режим редактора: <c>FlaxEditor -project=... -shashki=settings,import,scenes</c>.
    /// Задачи идут по порядку, каждая растянута на кадры редактора. Результат и код выхода пишутся в журнал.
    /// </summary>
    public sealed class BatchPlugin : EditorPlugin
    {
        private IEnumerator<int> _running;
        private int _framesToSkip;

        /// <inheritdoc />
        public override void InitializeEditor()
        {
            base.InitializeEditor();
            AndroidPackage.Attach();
            if (Editor.IsInitialized)
            {
                OnReady();
                return;
            }
            Editor.InitializationEnd += OnReady;
        }

        /// <inheritdoc />
        public override void DeinitializeEditor()
        {
            Editor.InitializationEnd -= OnReady;
            AndroidPackage.Detach();
            Stop();
            base.DeinitializeEditor();
        }

        private void OnReady()
        {
            var match = Regex.Match(Engine.CommandLine, "-shashki=([A-Za-z0-9_,:.-]+)");
            if (!match.Success)
                return;
            _running = Run(match.Groups[1].Value.Split(','));
            _framesToSkip = 5;
            Editor.EditorUpdate += OnUpdate;
        }

        private void Stop()
        {
            if (_running == null)
                return;
            Editor.EditorUpdate -= OnUpdate;
            _running.Dispose();
            _running = null;
        }

        private void OnUpdate()
        {
            if (_framesToSkip-- > 0)
                return;
            try
            {
                if (_running.MoveNext())
                {
                    _framesToSkip = _running.Current;
                    return;
                }
                Debug.Log("SHASHKI-OK: все задачи выполнены");
                Stop();
                Engine.RequestExit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Debug.LogError("SHASHKI-FAIL: " + ex.Message);
                Stop();
                Engine.RequestExit(1);
            }
        }

        private static IEnumerator<int> Run(string[] tasks)
        {
            foreach (var task in tasks)
            {
                Debug.Log("SHASHKI-TASK: " + task);
                IEnumerator<int> steps = task switch
                {
                    "settings" => ProjectSetup.Run(),
                    "import" => AssetImporter.Run(),
                    "textures" => AssetImporter.Run(false),
                    "materials" => MaterialCheck.Run(),
                    "models" => AssetImporter.Run(true),
                    "collision" => CollisionBaker.Run(),
                    "scenes" => SceneBuilder.Run(),
                    _ => throw new ArgumentException($"Неизвестная задача '{task}'. Доступны: settings, textures, materials, models, import, collision, scenes"),
                };
                using (steps)
                {
                    while (steps.MoveNext())
                        yield return steps.Current;
                }
            }
        }
    }
}
