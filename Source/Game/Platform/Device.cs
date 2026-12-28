using System;
using System.Globalization;
using FlaxEngine;
using Shashki.Diagnostics;

namespace Shashki.Platforms
{
    /// <summary>Отступы безопасной зоны экрана в пикселях: вырез, скругления, системные жесты.</summary>
    public struct SafeInsets
    {
        public float Left, Top, Right, Bottom;
    }

    /// <summary>Возможности телефона, которых нет в Flax: вибрация и вырез экрана.</summary>
    public interface IDevice
    {
        /// <summary>Безопасные отступы сейчас; меняются при повороте.</summary>
        SafeInsets Insets { get; }
        /// <summary>Короткая вибрация.</summary>
        /// <param name="milliseconds">Длительность.</param>
        /// <param name="strength">Сила 0..1.</param>
        void Vibrate(int milliseconds, float strength);
    }

    /// <summary>Компьютер: вибрации нет, вырез задаётся ключом <c>-safe=лево,верх,право,низ</c> для проверки вёрстки.</summary>
    public sealed class DesktopDevice : IDevice
    {
        private readonly SafeInsets _insets;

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

        private static float Parse(string text) => float.Parse(text, CultureInfo.InvariantCulture);
    }
}

namespace Shashki.Platforms
{
    /// <summary>Выбирает реализацию под платформу.</summary>
    public static class DeviceFactory
    {
        /// <summary>Устройство, на котором запущена игра.</summary>
        public static IDevice Create() => new DesktopDevice();
    }
}
