using System;
using System.IO;
using Kotd.Core;

namespace Kotd.Tests
{
    /// <summary>Настоящие данные карты из Assets/Veyrholm/MapData. Работает и в Unity Test Runner, и в dotnet test.</summary>
    public sealed class TestMap : IMapFiles
    {
        static readonly Lazy<MapData> Loaded = new Lazy<MapData>(Fresh);
        readonly string _root;
        TestMap(string root) { _root = root; }

        /// <summary>Общая карта для чтения. Тесты, которые рубят лес, берут Fresh.</summary>
        public static MapData Shared => Loaded.Value;
        public static MapData Fresh() => new MapData(new TestMap(Folder));

        public static string Folder
        {
            get
            {
                foreach (string start in new[] { Directory.GetCurrentDirectory(), AppDomain.CurrentDomain.BaseDirectory })
                    for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                    {
                        string path = Path.Combine(d.FullName, "Assets", "Veyrholm", "MapData");
                        if (Directory.Exists(path)) return path;
                    }
                throw new DirectoryNotFoundException("Не найдена папка Assets/Veyrholm/MapData");
            }
        }

        public byte[] Bytes(string name) { string p = Path.Combine(_root, name); return File.Exists(p) ? File.ReadAllBytes(p) : null; }
        public string Text(string name) { string p = Path.Combine(_root, name); return File.Exists(p) ? File.ReadAllText(p) : null; }
    }
}
