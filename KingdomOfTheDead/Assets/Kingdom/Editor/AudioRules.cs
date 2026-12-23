using UnityEditor;
using UnityEngine;

namespace Kotd.EditorTools
{
    /// <summary>Длинные звуки и речь остаются в памяти сжатыми, короткие распакованы: удар звучит без задержки.</summary>
    sealed class AudioRules : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.Contains("/KingdomAudio/")) return;
            var import = (AudioImporter)assetImporter;
            bool big = assetPath.Contains("_Loop") || assetPath.Contains("/Voice/") || assetPath.Contains("Night_Horn") || assetPath.Contains("Victory") || assetPath.Contains("Defeat");
            var s = import.defaultSampleSettings;
            s.loadType = big ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            import.defaultSampleSettings = s;
            import.forceToMono = true;
        }
    }
}
