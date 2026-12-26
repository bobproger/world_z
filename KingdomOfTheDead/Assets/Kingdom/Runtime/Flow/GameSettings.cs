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
            // «Максимум» в прошлый раз не дожил и до десяти секунд: возвращаем «Высокое».
            if (Quality >= 3 && PlayerPrefs.GetInt(Trial, 0) >= 2) { Quality = 2; PlayerPrefs.SetInt("kotd.quality", 2); PlayerPrefs.DeleteKey(Trial); PlayerPrefs.Save(); }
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
        public LodProfile Profile => LodProfile.All[Fit(Quality)];

        /// <summary>Первый запуск: по памяти и числу ядер. Дальше решает игрок.</summary>
        static int Guess()
        {
            if (!Application.isMobilePlatform) return 2;
            if (SystemInfo.systemMemorySize < 3600 || SystemInfo.processorCount < 6) return 0;
            return SystemInfo.systemMemorySize > 7400 && SystemInfo.graphicsMemorySize > 2000 ? 2 : 1;
        }

        const string Trial = "kotd.ultra.trial";
        float _proved;

        /// <summary>Потянет ли этот телефон «Максимум»: иначе вместо чёрного экрана будет «Высокое».</summary>
        public static bool UltraFits => !Application.isMobilePlatform || SystemInfo.systemMemorySize > 5400 && SystemInfo.graphicsShaderLevel >= 45 && SystemInfo.maxTextureSize >= 8192
            && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR) && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Shadowmap);

        static int Fit(int q) => q >= 3 && !UltraFits ? 2 : Mathf.Clamp(q, 0, LodProfile.All.Length - 1);

        /// <summary>«Максимум» включают с пометкой «проба». Пометку снимают десять секунд нормальных кадров; если игра закрылась раньше, в следующий раз запустится «Высокое».</summary>
        public void Prove(float real)
        {
            if (Quality < 3 || _proved < 0f || real > 0.5f) return;
            _proved += real;
            if (_proved < 10f) return;
            _proved = -1f;
            PlayerPrefs.DeleteKey(Trial); PlayerPrefs.Save();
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
            if (Quality >= 3 && !UltraFits) Quality = 2;
            int q = Fit(Quality);
            // Две неудачные пробы подряд, а не одна: игру могли просто закрыть рукой.
            if (q >= 3 && _proved >= 0f) { PlayerPrefs.SetInt(Trial, PlayerPrefs.GetInt(Trial, 0) + (_proved == 0f ? 1 : 0)); PlayerPrefs.Save(); _proved = 0.001f; }
            // Уровни качества проекта идут в том же порядке и уже держат нужный ассет URP; прямое назначение — на случай, если их поменяли.
            if (QualitySettings.names.Length == content.Pipelines.Length) QualitySettings.SetQualityLevel(q, true);
            if (QualitySettings.renderPipeline != content.Pipelines[q]) QualitySettings.renderPipeline = content.Pipelines[q];
            QualitySettings.vSyncCount = 0;
            Pace.Reset(Profile, FrameRate);
            world.SetProfile(LodProfile.All[q]);
            // На слабом телефоне картинки грузятся вдвое меньшего размера.
            QualitySettings.globalTextureMipmapLimit = q == 0 ? 1 : 0;
            Buzz.On = Haptics;
            world.Camera.Walk(Eye);
            GameSound.Master = SoundLevel == 0 ? 0f : SoundLevel == 1 ? .4f : .8f;
        }
    }
}
