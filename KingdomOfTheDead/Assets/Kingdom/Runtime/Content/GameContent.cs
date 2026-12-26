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
        /// <summary>Стены на высоте груди, без свеса крыши и крыльца: x вправо, y назад.</summary>
        public Rect Walls;
        /// <summary>Верх печной трубы жилого дома; ноль — трубы нет.</summary>
        public Vector3 Chimney;
        public ModelPart Part(string role)
        {
            foreach (var p in Parts) if (p.Role == role) return p;
            return null;
        }
    }

    public enum GroundKind { Land, Ocean, Stream, Road, Foundation }

    [Serializable]
    public sealed class FolkSkin
    {
        public Mesh Mesh;
        public string[] Bones, Slots;
        public string Root;
        public Bounds Bounds;
    }

    /// <summary>Вид одного жителя: тело вблизи и вдали и его краски. Надевается на скелет прежнего жителя.</summary>
    [System.Serializable]
    public sealed class FolkLook
    {
        public string Name;
        public FolkSkin Near, Far;
        public Material[] NearPaint, FarPaint;
    }

    [System.Serializable]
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
        /// <summary>Та же модель попроще для дальнего вида: сетка переносится на кости ближней.</summary>
        public GameObject Far;
        [SerializeField] ApprovedActorVisual _art;
        /// <summary>Сохраняя ассет, Unity кладёт на место null пустой объект, поэтому «нет» — это и пустой список сеток.</summary>
        public ApprovedActorVisual ApprovedArt { get => _art != null && _art.Lods != null && _art.Lods.Length > 0 ? _art : null; set => _art = value; }
        public int ArtLook;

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
        /// <summary>Телеги с грузом, города двух королевств, мосты и мелочь вроде зелий: ищутся по имени.</summary>
        public ModelEntry[] Realms;
        // Original FBX (not flattened): North0, North1, Gold0, Gold1; share one material.
        public Quaternion HallImportRotation = Quaternion.identity; // MeshBaker Coordinate_Check, same basis as Keep Body
        public Quaternion[] HallLayerFrames;
        public Quaternion HallFrame(int index) => HallLayerFrames!=null && index>=0 && index<HallLayerFrames.Length ?
            HallLayerFrames[index] : Quaternion.identity;
        public GameObject[] HallLayers;
        public Material HallMaterial, PavingNorth, PavingGold, TownEarth, Yard, Meadow;
        /// <summary>Новый вид жителей по имени тела. Пусто — остаются прежние.</summary>
        public FolkLook[] Folk;
        public FolkLook FolkOf(string body) { if (Folk != null) foreach (var f in Folk) if (f.Name == body) return f; return null; }
        /// <summary>Живой луг: пять лоскутов и сетка, где луг, а где лес.</summary>
        public Mesh[] MeadowPatches;
        /// <summary>Лесная мелочь: бревно, пень, боровики, ветки, опята — в порядке ForestLitter.Kind.</summary>
        public Mesh[] Litter;
        public Material[] LitterPaint;
        [HideInInspector] public byte[] GroundCover, GroundRoads;
        public GameObject[] PublicRoomLayers;
        public Quaternion[] PublicRoomFrames;
        public ModelEntry ArrowModel, BoltModel, MeatModel;
        /// <summary>Лук и арбалет в руках, стрела и болт к ним; в полёте — те же стрелы.</summary>
        public ModelEntry WarBow, WarCrossbow, WarArrow, WarBolt;
        [Header("Персонажи")]
        public CharacterEntry Hero, Villager, Horse;
        /// <summary>Седло и уздечка в осях модели коня: отдельные детали без костей и клипов.</summary>
        public CharacterEntry Tack;
        /// <summary>Масти диких лошадей: гнедая, вороная, серая, соловая, пегая.</summary>
        public Material[] HorseCoats;
        /// <summary>Грива и хвост к каждой масти, в том же порядке.</summary>
        public Material[] HorseManes;
        public CharacterEntry[] Zombies;
        /// <summary>Торговцы, стража и правители: у каждого своя модель на скелете жителя.</summary>
        public CharacterEntry[] Royals;
        /// <summary>Хомут и вожжи упряжной лошади, драконьи наплечники и гребень героя: ездят на тех же костях.</summary>
        public CharacterEntry Harness, DragonParts;
        /// <summary>Огненный меч в осях обычного: его сетки надеваются на тот же меч в руке.</summary>
        public GameObject FireSword;
        public Material Treasures;
        /// <summary>Звери по порядку BeastKind.</summary>
        public CharacterEntry[] Beasts;
        public CharacterEntry Dragon;
        [Header("Материалы")]
        /// <summary>Знамёна по рекорду: красное, синее, чёрное (Honour).</summary>
        public Material[] HonourBanners;
        public Material GhostGood, Masonry, Banner, FireGlow, HeartFire;
        public Material GhostBad, GhostPlan, Sky, Weather, Flutter, Rays, Particle, Chip, Line, Glow, Mist, FreshWood, FreshRock;
        [Header("Интерфейс")]
        public Texture2D UiAtlas, ArmoryIcons;
        public TextAsset UiSprites, FontLicense;
        public Font Font, FontBold;
        [Header("Качество: низкое, среднее, высокое, максимальное")]
        public RenderPipelineAsset[] Pipelines;
        public VolumeProfile FilmProfile;

        public CharacterEntry Zombie(ZombieType type) => Zombies[(int)type - 1];

        /// <summary>У этих построек на каждом уровне своя модель.</summary>
        public static bool Tiered(BuildingType type) => Shapes(type) > 1;

        /// <summary>Сколько разных моделей есть у постройки. Дальше растёт убранство: см. SettlementTrim.</summary>
        public static int Shapes(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Palisade: case BuildingType.Camp: case BuildingType.Tower: case BuildingType.Hut: return 5;
                case BuildingType.Market: case BuildingType.Treasury: return 3;
                case BuildingType.StoneWall: return 2;
                default: return 1;
            }
        }

        /// <summary>Какая по счёту модель у такого уровня.</summary>
        public static int Shape(BuildingType type, int level) => Mathf.Clamp(type == BuildingType.StoneWall ? Levels.Look(level) - 2 : Levels.Look(level), 1, Shapes(type));

        public ModelEntry Realm(string name)
        {
            foreach (var m in Realms) if (m.Name == name) return m;
            throw new KeyNotFoundException("Нет модели " + name);
        }

        public CharacterEntry Royal(string name)
        {
            foreach (var r in Royals) if (r.Name == name) return r;
            throw new KeyNotFoundException("Нет персонажа " + name);
        }

        public ModelEntry Building(BuildingType type, int level = 1)
        {
            int shape = Shape(type, level);
            string name = shape > 1 ? type + "_" + shape : type.ToString();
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
