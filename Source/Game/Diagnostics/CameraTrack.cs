using System;
using System.Globalization;
using System.IO;
using System.Text;
using FlaxEngine;
using Shashki.Core;
using Shashki.Session;

namespace Shashki.Diagnostics
{
    /// <summary>
    /// Покадровая запись камеры относительно видимого кузова: по ней сравниваются 30 и 60 кадров в секунду и проверяется,
    /// что камера не входит в машину и не движется на паузе. Включается ключом <c>-track=файл.csv</c>.
    /// </summary>
    public sealed class CameraTrack
    {
        private const string Header = "time_s,phase,speed_kmh,car_s_cm,car_x_cm,cam_right_cm,cam_up_cm,cam_forward_cm,cam_yaw_deg,cam_pitch_deg,fov_deg\n";

        private readonly string _path;
        private readonly GameRoot _game;
        private readonly StringBuilder _rows = new(Header);

        /// <summary>Запись начинается сразу, файл появляется при <see cref="Save"/>.</summary>
        public CameraTrack(GameRoot game, string path)
        {
            _game = game;
            _path = path;
        }

        /// <summary>Добавляет кадр.</summary>
        public void Add(double time)
        {
            var world = _game.World;
            var root = world.Hero.Root.Transform;
            var local = root.WorldToLocal(_game.View.Position);
            var angles = _game.View.Orientation.EulerAngles;
            _rows.Append(string.Format(CultureInfo.InvariantCulture, "{0:F4},{1},{2:F3},{3:F2},{4:F3},{5:F3},{6:F3},{7:F3},{8:F4},{9:F4},{10:F4}\n", time, _game.State.Phase, world.Car.Telemetry.SpeedKmh,
                world.Origin.ToAbsolute(root.Translation.Z), root.Translation.X, local.X, local.Y, local.Z, angles.Y, angles.X, _game.View.FieldOfView));
        }

        /// <summary>Пишет накопленное на диск.</summary>
        public void Save() => File.WriteAllText(_path, _rows.ToString());
    }
}
