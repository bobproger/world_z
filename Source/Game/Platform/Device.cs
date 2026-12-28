using System;
using System.Globalization;
using FlaxEngine;
using Shashki.Core;
using Shashki.Diagnostics;

namespace Shashki.Platforms
{
    /// <summary>Отступы безопасной зоны экрана в пикселях: вырез, скругления, системные жесты.</summary>
    public struct SafeInsets
    {
        public float Left, Top, Right, Bottom;
    }

    /// <summary>Возможности телефона, которых нет в Flax: вибрация, вырез экрана и датчик наклона.</summary>
    public interface IDevice
    {
        /// <summary>Безопасные отступы сейчас; меняются при повороте.</summary>
        SafeInsets Insets { get; }
        /// <summary>Короткая вибрация.</summary>
        /// <param name="milliseconds">Длительность.</param>
        /// <param name="strength">Сила 0..1.</param>
        void Vibrate(int milliseconds, float strength);
        /// <summary>Есть ли датчик наклона. Без него управление наклоном не предлагается.</summary>
        bool HasTilt { get; }
        /// <summary>Включает датчик только на время, когда он нужен.</summary>
        void TrackTilt(bool on);
        /// <summary>Крен телефона вправо, градусы, или NaN, если показаний ещё нет.</summary>
        double ReadTilt();
        /// <summary>Подбирать разрешение картинки под мощность. На компьютере включается ключом <c>-adaptive</c>.</summary>
        bool AdaptiveResolution { get; }
    }

    /// <summary>Компьютер: вибрации нет, вырез задаётся ключом <c>-safe=лево,верх,право,низ</c>, а датчик наклона - ключом <c>-tilt=градусы</c>.</summary>
    public sealed class DesktopDevice : IDevice
    {
        private readonly SafeInsets _insets;
        private bool _tilt;

        /// <summary>Читает отступы из командной строки.</summary>
        public DesktopDevice()
        {
            var text = LaunchArgs.Get("safe");
            if (text == null)
                return;
            var p = text.Split(',');
            if (p.Length != 4)
                throw new FormatException("-safe: ожидалось четыре числа через запятую");
            _insets = new SafeInsets { Left = Parse(p[0]), Top = Parse(p[1]), Right = Parse(p[2]), Bottom = Parse(p[3]) };
        }

        /// <inheritdoc />
        public SafeInsets Insets => _insets;

        /// <summary>Сколько раз просили вибрацию: видно в проверках.</summary>
        public int VibrationRequests { get; private set; }

        /// <inheritdoc />
        public void Vibrate(int milliseconds, float strength) => VibrationRequests++;

        /// <inheritdoc />
        public bool HasTilt => LaunchArgs.Has("tilt");

        /// <inheritdoc />
        public void TrackTilt(bool on) => _tilt = on;

        /// <inheritdoc />
        public double ReadTilt() => _tilt ? LaunchArgs.Number("tilt", 0) : double.NaN;

        /// <inheritdoc />
        public bool AdaptiveResolution => LaunchArgs.Has("adaptive");

        private static float Parse(string text) => float.Parse(text, CultureInfo.InvariantCulture);
    }

#if PLATFORM_ANDROID
    /// <summary>Телефон: вырез экрана и вибрация через функции, добавленные в движок заплатой Tools/engine/patches/0004.</summary>
    public sealed class AndroidDevice : IDevice
    {
        /// <inheritdoc />
        public SafeInsets Insets
        {
            get
            {
                var v = AndroidPlatform.SafeInsets;
                return new SafeInsets { Left = v.X, Top = v.Y, Right = v.Z, Bottom = v.W };
            }
        }

        /// <inheritdoc />
        public void Vibrate(int milliseconds, float strength) => AndroidPlatform.Vibrate(milliseconds, strength);

        /// <inheritdoc />
        public bool HasTilt { get; } = AndroidSensors.HasGravity;

        /// <inheritdoc />
        public void TrackTilt(bool on) => AndroidSensors.TrackGravity(on);

        /// <inheritdoc />
        public bool AdaptiveResolution => true;

        /// <inheritdoc />
        public double ReadTilt()
        {
            var g = AndroidSensors.Gravity;
            return TiltMath.RollDegrees(g.X, g.Y, g.Z, (int)g.W);
        }
    }
#endif

    /// <summary>Выбирает реализацию под платформу.</summary>
    public static class DeviceFactory
    {
        /// <summary>Устройство, на котором запущена игра.</summary>
        public static IDevice Create()
        {
#if PLATFORM_ANDROID
            return new AndroidDevice();
#else
            return new DesktopDevice();
#endif
        }
    }
}
