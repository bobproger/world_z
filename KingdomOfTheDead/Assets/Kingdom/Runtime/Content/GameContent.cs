using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Часть модели в игровых осях: X — восток, Y — вверх, Z — север при нулевом повороте. Начало координат — точка опоры части.
    /// Сетки переводит в эти оси сборщик проекта, поэтому в игре нет поправок на импорт FBX.
    /// </summary>
    [Serializable]
    public sealed class ModelPart
    {
        /// <summary>Whole, Fell, Stump у деревьев; Body, Lid, Door, Glow, Extra у остального.</summary>
        public string Role;
        public Mesh[] Lods;
        public Vector3 Pivot;
        public Material Material;
        /// <summary>Углы створки вокруг вертикальной оси шарнира: закрыта и открыта.</summary>
        public float Shut, Open;
        public Mesh Lod(int i) => Lods[Mathf.Clamp(i, 0, Lods.Length - 1)];
    }

    [Serializable]
    public sealed class ModelEntry
    {
        public string Name, Category;
        public ModelPart[] Parts;
        public Bounds Bounds;
        /// <summary>Пятно опоры на земле: x вправо, y назад. Под ним кладётся цоколь.</summary>
        public Rect[] Base;
        public ModelPart Part(string role)
        {
            foreach (var p in Parts) if (p.Role == role) return p;
            return null;
        }
    }

    public enum GroundKind { Land, Ocean, Stream, Road, Foundation }

    [Serializable]
    public sealed class GroundPart
    {
        public string Name;
        public GroundKind Kind;
        public Mesh Mesh;
        public Material Material;
    }

    [Serializable]
    public sealed class CharacterEntry
    {
        public string Name;
        public GameObject Model;
        /// <summary>Имя сетки в модели → материал.</summary>
        public string[] MeshNames;
        public Material[] MeshMaterials;
        /// <summary>Масштаб до игрового роста и доворот, при котором лицо смотрит в +Z.</summary>
        public float Scale = 1f, Yaw;
        public AnimationClip[] Clips;

        public AnimationClip Clip(string name)
        {
            foreach (var c in Clips) if (c != null && c.name == name) return c;
            throw new KeyNotFoundException($"{Name}: нет клипа {name}");
        }
    }

    /// <summary>Всё, на что ссылается игра. Файл создаёт меню Kingdom → Собрать проект, руками его не правят.</summary>
    public sealed class GameContent : ScriptableObject
    {
        public string Stamp;
        [Header("Карта")]
        public string[] MapNames;
        public TextAsset[] MapFiles;
        public GroundPart[] Ground;
        public ModelEntry[] Models, Houses, Buildings;
        public ModelEntry ArrowModel, BoltModel, MeatModel;
        [Header("Персонажи")]
        public CharacterEntry Hero, Villager, Horse;
        /// <summary>Седло и уздечка в осях модели коня: отдельные детали без костей и клипов.</summary>
        public CharacterEntry Tack;
        public CharacterEntry[] Zombies;
        /// <summary>Звери по порядку BeastKind.</summary>
        public CharacterEntry[] Beasts;
        public CharacterEntry Dragon;
        [Header("Материалы")]
        public Material GhostGood, SettlementDetails, Masonry, Banner;
        public Material GhostBad, GhostPlan, Sky, Particle, Chip, Line, Glow, Mist, FreshWood, FreshRock;
        [Header("Интерфейс")]
        public Texture2D UiAtlas, ArmoryIcons;
        public TextAsset UiSprites, FontLicense;
        public Font Font, FontBold;
        [Header("Качество: низкое, среднее, высокое")]
        public RenderPipelineAsset[] Pipelines;
        public VolumeProfile FilmProfile;

        public CharacterEntry Zombie(ZombieType type) => Zombies[(int)type - 1];

        /// <summary>У этих построек на каждом уровне своя модель.</summary>
        public static bool Tiered(BuildingType type) => type == BuildingType.Palisade || type == BuildingType.Tower || type == BuildingType.Hut || type == BuildingType.Camp;

        public ModelEntry Building(BuildingType type, int level = 1)
        {
            string name = level > 1 && Tiered(type) ? type + "_" + level : type.ToString();
            foreach (var b in Buildings) if (b.Name == name) return b;
            throw new KeyNotFoundException("Нет модели постройки " + name);
        }
    }

    /// <summary>Файлы карты, упакованные в контент, для ядра.</summary>
    public sealed class ContentMapFiles : IMapFiles
    {
        readonly Dictionary<string, TextAsset> _files = new Dictionary<string, TextAsset>();
        public ContentMapFiles(GameContent content) { for (int i = 0; i < content.MapNames.Length; i++) _files[content.MapNames[i]] = content.MapFiles[i]; }
        public byte[] Bytes(string name) => _files.TryGetValue(name, out var t) ? t.bytes : null;
        public string Text(string name) => _files.TryGetValue(name, out var t) ? t.text : null;
    }
}
