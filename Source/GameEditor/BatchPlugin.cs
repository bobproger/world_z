using System;
using FlaxEditor;
using FlaxEngine;

namespace Shashki.EditorTools
{
    /// <summary>Пакетный режим редактора: FlaxEditor -project ... -shashki import|scenes|probe.</summary>
    public sealed class BatchPlugin : EditorPlugin
    {
        /// <inheritdoc />
        public override void InitializeEditor()
        {
            base.InitializeEditor();
            Editor.InitializationEnd += OnReady;
        }

        /// <inheritdoc />
        public override void DeinitializeEditor()
        {
            Editor.InitializationEnd -= OnReady;
            base.DeinitializeEditor();
        }

        private void OnReady()
        {
            Debug.Log("SHASHKI: редактор готов, " + Engine.CommandLine);
        }
    }
}
