using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Настройки игрока: качество, частота кадров, камера. Хранятся на устройстве.</summary>
    public sealed class GameSettings
    {
        public int Quality, FrameRate;
        public int SoundLevel;
        public float Sensitivity;
        /// <summary>Сколько метров от камеры до героя пешком: ставят здесь или двумя пальцами.</summary>
        public float Eye;
        public bool FollowCamera, ShowFrames, Haptics;

        /// <summary>Больше всего отбитых нападений за одну партию на этом телефоне.</summary>
        public static int Best => PlayerPrefs.GetInt("kotd.best", 0);
        /// <summary>Какое знамя открыл рекорд этого запуска: слова для экрана итога.</summary>
        public static string Opened { get; private set; }
        /// <summary>true — это новый рекорд, и он записан.</summary>
        public static bool Beat(int repelled)
        {
            if (repelled <= Best) return false;
            Opened = Honour.Unlocked(Best, repelled) ?? Opened;
            PlayerPrefs.SetInt("kotd.best", repelled);
            PlayerPrefs.Save();
            return true;
        }

        public GameSettings()
        {
            Quality = PlayerPrefs.GetInt("kotd.quality", Guess());
            FrameRate = PlayerPrefs.GetInt("kotd.fps", Quality == 0 ? 30 : 60);
            Sensitivity = PlayerPrefs.GetFloat("kotd.look", 1f);
            Eye = PlayerPrefs.GetFloat("kotd.eye", OrbitCamera.CloseWalk);
            FollowCamera = PlayerPrefs.GetInt("kotd.follow", 1) == 1;
            SoundLevel = Mathf.Clamp(PlayerPrefs.GetInt("kotd.sfx", 2), 0, 2);
            Haptics = PlayerPrefs.GetInt("kotd.buzz", 1) == 1;
            ShowFrames = PlayerPrefs.GetInt("kotd.frames", 0) == 1;
        }

        /// <summary>Следит, чтобы кадры шли ровно.</summary>
        public readonly Pace Pace = new Pace();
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
            PlayerPrefs.SetFloat("kotd.eye", Eye);
            PlayerPrefs.SetInt("kotd.follow", FollowCamera ? 1 : 0);
            PlayerPrefs.SetInt("kotd.sfx", SoundLevel);
            PlayerPrefs.SetInt("kotd.frames", ShowFrames ? 1 : 0);
            PlayerPrefs.SetInt("kotd.buzz", Haptics ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void Apply(GameContent content, World world)
        {
            int q = Mathf.Clamp(Quality, 0, 2);
            // Уровни качества проекта идут в том же порядке и уже держат нужный ассет URP; прямое назначение — на случай, если их поменяли.
            if (QualitySettings.names.Length == content.Pipelines.Length) QualitySettings.SetQualityLevel(q, true);
            if (QualitySettings.renderPipeline != content.Pipelines[q]) QualitySettings.renderPipeline = content.Pipelines[q];
            QualitySettings.vSyncCount = 0;
            Pace.Reset(Profile, FrameRate);
            world.SetProfile(LodProfile.All[q]);
            Buzz.On = Haptics;
            world.Camera.Walk(Eye);
            GameSound.Master = SoundLevel == 0 ? 0f : SoundLevel == 1 ? .4f : .8f;
        }
    }
}
