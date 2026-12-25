using System.Collections.Generic;
using System.IO;
using Kotd.Core;
using Kotd.Game;
using UnityEditor;
using UnityEngine;

namespace Kotd.EditorTools
{
    /// <summary>Герой, зомби, жители и конь: материалы по именам сеток, клипы, рост и направление взгляда, измеренные по самой модели.</summary>
    sealed class CharacterBuilder
    {
        /// <summary>Рост героя в игре, м, и множитель, который его даёт: в исходнике герой ростом 0,976 м. Скорости ходьбы и вылет меча измерены при этом росте.</summary>
        public const float HeroHeight = 1.8f;
        const float HeroScale = 1.844f;
        readonly Report _report;
        readonly MaterialKit _materials;
        CharacterEntry _detailTack;

        public static readonly string[] Kinds = { "Ordinary", "Fast", "Armored", "Mutant", "Knight", "King", "Troll", "Ogre" };

        public CharacterBuilder(Report report, MaterialKit materials) { _report = report; _materials = materials; }

        public CharacterEntry Hero()
        {
            var clips = new List<AnimationClip>();
            // Модель и движения обязаны быть в одном масштабе: иначе тело сжимается к костям в сто раз.
            Metres(Paths.Hero + "Hero_Knight.fbx");
            foreach (string f in Assets.Files(Paths.Hero + "Animations", ".fbx")) { Metres(f); clips.AddRange(Clips(f)); }
            return Entry("Hero", Paths.Hero + "Hero_Knight.fbx", HeroScale, clips, name =>
                name == "Hero_Bow" || name == "Hero_BowString" || name == "Hero_BowStringRelaxed" || name == "Hero_Crossbow" || name == "Hero_Arrow" || name == "Hero_Bolt" ? _materials.DevelopmentAtlas :
                name == "Hero_Body" ? _materials.Hero : name.EndsWith("Axe") || name.EndsWith("axe") ? _materials.Heritage : _materials.Equipment);
        }

        /// <summary>
        /// Все двенадцать жителей и их инструменты лежат в одном файле на скелете героя, поэтому ходят и бьются его клипами,
        /// а рабочие движения берут из своего.
        /// </summary>
        public CharacterEntry Villager()
        {
            var clips = Clips(Paths.Villagers + "Villagers_Work.fbx");
            foreach (string f in new[] { "Idle_relaxed", "Walk_InPlace", "Jog_InPlace", "Sprint_InPlace", "Attack_01", "Attack_02", "Shield_Hit_Front", "Bow_Charge", "Bow_Release", "Tower_Climb", "Tower_Descend" }) clips.AddRange(Clips(Paths.Hero + "Animations/" + f + ".fbx"));
            return Entry("Villager", Paths.Villagers + "Villagers.fbx", HeroScale, clips, _ => _materials.Villagers);
        }

        public CharacterEntry[] Zombies()
        {
            var list = new CharacterEntry[Kinds.Length];
            for (int i = 0; i < list.Length; i++)
            {
                if (((ZombieType)(i + 1)).ToString() != Kinds[i]) _report.Fail("Порядок зомби в сборщике и в правилах разошёлся: " + Kinds[i]);
                string file = $"{Paths.Zombies}{Kinds[i]}/Zombie_{Kinds[i]}.fbx";
                var material = _materials.Zombies[i];
                list[i] = Entry(Kinds[i], file, 1f, Clips(file), _ => material);
            }
            return list;
        }

        /// <summary>Олень, кабан, заяц, курица и медведь в порядке BeastKind.</summary>
        public CharacterEntry[] Beasts()
        {
            var list = new List<CharacterEntry>();
            foreach (var d in BeastDef.All)
            {
                string file = Paths.Animals + d.Kind + ".fbx";
                var material = d.Kind == BeastKind.Bear ? _materials.Bear : d.Kind == BeastKind.Deer ? _materials.Deer : d.Kind == BeastKind.Boar ? _materials.Boar : _materials.Animals;
                list.Add(Entry(d.Kind.ToString(), file, 1f, Clips(file), _ => material));
            }
            return list.ToArray();
        }

        public CharacterEntry Dragon()
        {
            string file = Paths.Dragon + "Dragon.fbx";
            return Entry("Dragon", file, 1f, Clips(file), _ => _materials.Dragon);
        }

        public CharacterEntry Horse()
        {
            // Скелет прежний. Шаг, рысь и галоп сняты с живого движения, остальные клипы берутся из первых наборов.
            var clips = Clips(Paths.Horse + "KD_Horse_Gaits.fbx");
            foreach (string set in new[] { "RidingHorse_Clips.fbx", "KD_Horse_Clips.fbx" })
                foreach (var c in Clips(Paths.Horse + set))
                    if (!clips.Exists(x => x.name == c.name)) clips.Add(c);
            var detailed = ApprovedActorBuilder.Horse(clips.ToArray(), _report, out _detailTack);
            if (detailed != null) return detailed;
            var horse = Entry("Horse", Paths.Horse + "KD_Horse_LOD0.fbx", SteedMotion.Size, clips, _ => _materials.Horse);
            horse.Far = Load(Paths.Horse + "KD_Horse_LOD1.fbx");
            return horse;
        }

        public CharacterEntry Harness(CharacterEntry horse)
        {
            var e = Parts("Harness", Paths.Horse + "KD_Harness.fbx", SteedMotion.Size, new List<AnimationClip>(), _ => _materials.Carts);
            e.Yaw = horse.Yaw;
            return e;
        }

        public CharacterEntry DragonParts(CharacterEntry hero)
        {
            var e = Parts("DragonParts", Paths.Hero + "KD_DragonArmor_Parts.fbx", HeroScale, new List<AnimationClip>(), _ => _materials.Treasures);
            e.Yaw = hero.Yaw;
            return e;
        }

        /// <summary>Торговцы, стража и правители двух королевств: скелет и движения жителей, рост уже игровой.</summary>
        public CharacterEntry[] Royals(CharacterEntry villager)
        {
            var list = new List<CharacterEntry>();
            foreach (string name in new[] { "Trader_North", "Trader_Gold", "Guard_North", "Guard_Gold", "King_North", "Queen_Gold" })
            {
                var clips = new List<AnimationClip>(villager.Clips);
                var e = ApprovedActorBuilder.Royal(name, clips.ToArray(), _report);
                if (e == null)
                {
                    e = Entry(name, Paths.Royals + "KD_" + name + "_LOD0.fbx", 1f, clips, _ => _materials.Royals);
                    e.Far = Load(Paths.Royals + "KD_" + name + "_LOD1.fbx");
                }
                list.Add(e);
            }
            return list.ToArray();
        }

        GameObject Load(string file)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(file);
            if (model == null) _report.Fail("Нет модели " + file);
            return model;
        }

        /// <summary>Сбруя сделана по форме коня в его же осях, поэтому доворот у неё тот же. Клипов нет: детали ездят на костях коня.</summary>
        public CharacterEntry Tack(CharacterEntry horse)
        {
            if (horse.ApprovedArt != null && horse.ApprovedArt.Horse)
                return _detailTack;
            var tack = Parts("Tack", Paths.Horse + "Horse_Tack.fbx", SteedMotion.Size, new List<AnimationClip>(), _ => _materials.Villagers);
            tack.Yaw = horse.Yaw;
            return tack;
        }

        CharacterEntry Entry(string name, string file, float scale, List<AnimationClip> clips, System.Func<string, Material> material)
        {
            var entry = Parts(name, file, scale, clips, material);
            if (entry.Model == null) return entry;
            if (clips.Count == 0) _report.Fail("У персонажа нет клипов: " + file);
            if (TryFacing(entry.Model.transform, out float facing)) entry.Yaw = -facing;
            else _report.Fail($"{name}: не нашлись кости, по которым видно, куда он смотрит");
            return entry;
        }

        CharacterEntry Parts(string name, string file, float scale, List<AnimationClip> clips, System.Func<string, Material> material)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(file);
            var entry = new CharacterEntry { Name = name, Model = model, Scale = scale, Clips = clips.ToArray(), MeshNames = new string[0], MeshMaterials = new Material[0] };
            if (model == null) { _report.Fail("Нет персонажа " + file); return entry; }
            var names = new List<string>();
            var materials = new List<Material>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) { names.Add(r.name); materials.Add(material(r.name)); }
            entry.MeshNames = names.ToArray();
            entry.MeshMaterials = materials.ToArray();
            if (names.Count == 0) _report.Fail("У персонажа нет сеток: " + file);
            return entry;
        }

        void Metres(string file)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(file);
            var root = model == null ? null : model.transform.Find("Armature");
            if (root != null && (root.localScale - Vector3.one).magnitude > 0.01f)
                _report.Fail($"{Path.GetFileName(file)} сохранён не в метрах (масштаб корня {root.localScale.x:0.##}): почини через Tools/assets/hero_units.py");
        }

        List<AnimationClip> Clips(string file)
        {
            var list = new List<AnimationClip>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(file))
                if (o is AnimationClip c && !c.name.StartsWith("__preview__")) list.Add(c);
            foreach (var c in list) if (Still(c)) _report.Fail($"{System.IO.Path.GetFileName(file)}: клип {c.name} неподвижен");
            return list;
        }

        /// <summary>Клип без единого поворота кости: файл записан с потерянной дорожкой, тело ездило бы столбом.</summary>
        static bool Still(AnimationClip clip)
        {
            foreach (var b in AnimationUtility.GetCurveBindings(clip))
            {
                if (!b.propertyName.StartsWith("m_LocalRotation") && !b.propertyName.StartsWith("localEuler")) continue;
                float low = float.MaxValue, high = float.MinValue;
                foreach (var k in AnimationUtility.GetEditorCurve(clip, b).keys) { low = Mathf.Min(low, k.value); high = Mathf.Max(high, k.value); }
                if (high - low > 0.002f) return false;
            }
            return true;
        }

        /// <summary>Куда смотрит модель: у людей — направление от левого бедра к правому, повёрнутое к груди, у коня — от хвоста к голове. 0 — вдоль +Z.</summary>
        public static bool TryFacing(Transform model, out float yaw)
        {
            Transform left = null, right = null, tail = null, head = null;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "LeftUpperLeg" || t.name == "Left_UpperLeg") left = t;
                if (t.name == "RightUpperLeg" || t.name == "Right_UpperLeg") right = t;
                if (t.name == "Tail1" || t.name == "Tail_01" || t.name == "Tail" || t.name == "tail1") tail = t;
                if (t.name == "Head" || t.name == "Skull" || t.name == "head") head = t;
            }
            yaw = 0f;
            Vector3 forward;
            if (left != null && right != null) forward = Vector3.Cross(right.position - left.position, Vector3.up);
            else if (tail != null && head != null) forward = Vector3.ProjectOnPlane(head.position - tail.position, Vector3.up);
            else return false;
            // Модели смотрят вдоль осей, а несколько градусов сверху даёт поза, в которой сохранён скелет.
            yaw = Mathf.Round(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg / 45f) * 45f;
            return forward.sqrMagnitude > 1e-6f;
        }
    }
}
