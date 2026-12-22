using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Настройки игрока: качество, частота кадров, камера. Хранятся на устройстве.</summary>
    public sealed class GameSettings
    {
        public int Quality, FrameRate;
        public float Sensitivity;
        public bool FollowCamera, ShowFrames;

        public GameSettings()
        {
            Quality = PlayerPrefs.GetInt("kotd.quality", Guess());
            FrameRate = PlayerPrefs.GetInt("kotd.fps", Quality == 0 ? 30 : 60);
            Sensitivity = PlayerPrefs.GetFloat("kotd.look", 1f);
            FollowCamera = PlayerPrefs.GetInt("kotd.follow", 1) == 1;
            ShowFrames = PlayerPrefs.GetInt("kotd.frames", 0) == 1;
        }

        public LodProfile Profile => LodProfile.All[Mathf.Clamp(Quality, 0, 2)];

        /// <summary>Первый запуск: по памяти и числу ядер. Дальше решает игрок.</summary>
        static int Guess()
        {
            if (!Application.isMobilePlatform) return 2;
            if (SystemInfo.systemMemorySize < 3600 || SystemInfo.processorCount < 6) return 0;
            return SystemInfo.systemMemorySize > 7400 && SystemInfo.graphicsMemorySize > 2000 ? 2 : 1;
        }

        public void Save()
        {
            PlayerPrefs.SetInt("kotd.quality", Quality);
            PlayerPrefs.SetInt("kotd.fps", FrameRate);
            PlayerPrefs.SetFloat("kotd.look", Sensitivity);
            PlayerPrefs.SetInt("kotd.follow", FollowCamera ? 1 : 0);
            PlayerPrefs.SetInt("kotd.frames", ShowFrames ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void Apply(GameContent content, World world)
        {
            int q = Mathf.Clamp(Quality, 0, 2);
            if (q < content.Pipelines.Length && content.Pipelines[q] != null) QualitySettings.renderPipeline = content.Pipelines[q];
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = FrameRate;
            world.SetProfile(LodProfile.All[q]);
        }
    }
}
