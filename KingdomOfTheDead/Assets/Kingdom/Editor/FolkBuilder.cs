using System;
using System.Collections.Generic;
using System.IO;
using Kotd.Game;
using UnityEditor;
using UnityEngine;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Жители и бойцы поселения из людей королевств: те же лица, руки и крой, но без корон, мехов и золота, в крестьянских тканях.
    /// Скелет у них общий с жителями, поэтому движения, инструменты и ноша остаются прежними. Исходные FBX не меняются.
    /// </summary>
    static class FolkBuilder
    {
        // Какая одежда: чьё тело берём и что с него снимаем.
        static readonly Dictionary<string, string> Bodies = new Dictionary<string, string>
        { ["Bare"] = "King_North", ["Hood"] = "Trader_North", ["Coif"] = "Trader_Gold", ["Dress"] = "Queen_Gold", ["Guard"] = "Guard_North" };

        // Кто как выглядит: тело, ткань, чьё лицо. Женщины — 1, 3, 5, 8, 11.
        static readonly (string Name, string Body, string Cloth, string Face)[] People =
        {
            ("Villager_01", "Dress", "Madder", "Queen_Gold"), ("Villager_02", "Bare", "Brown", "King_North"), ("Villager_03", "Coif", "Woad", "Trader_Gold"),
            ("Villager_04", "Hood", "Moss", "Trader_North"), ("Villager_05", "Dress", "Weld", "Trader_Gold"), ("Villager_06", "Bare", "Woad", "Guard_North"),
            ("Villager_07", "Hood", "Grey", "Guard_North"), ("Villager_08", "Dress", "Woad", "Queen_Gold"), ("Villager_09", "Bare", "Moss", "Trader_North"),
            ("Villager_10", "Hood", "Brown", "King_North"), ("Villager_11", "Coif", "Moss", "Queen_Gold"), ("Villager_12", "Bare", "Grey", "King_North"),
            ("Soldier_Archer", "Hood", "Soldier", "Trader_North"), ("Soldier_Sword", "Guard", "Soldier", "Guard_North")
        };

        public static FolkLook[] Build(CharacterEntry villager, Report report)
        {
            string folder = Paths.Royals + "V4/", art = folder + "Textures/";
            if (villager == null || !File.Exists(folder + "KD_King_North_LOD1.fbx")) return new FolkLook[0];
            try
            {
                var bodies = new Dictionary<string, (FolkSkin near, FolkSkin far)>();
                foreach (var pair in Bodies) bodies[pair.Key] = (Skin(folder, pair.Value, 1, villager), Skin(folder, pair.Value, 2, villager));
                var list = new List<FolkLook>();
                foreach (var p in People)
                {
                    string source = Bodies[p.Body];
                    var cloth = ApprovedActorBuilder.Lit("Folk_" + p.Cloth + (p.Body == "Guard" ? "_Steel" : ""), Paths.Villagers + "Folk/Folk_" + p.Cloth + "_Color.jpg", p.Body == "Guard" ? art + "Court_North_MetalSmooth.png" : null, null, p.Body == "Guard" ? 1f : .12f);
                    var skin = ApprovedActorBuilder.Lit("V4_" + p.Face + "_SkinEyes", art + p.Face + "_SkinEyes.jpg", null, null, .36f);
                    var groom = ApprovedActorBuilder.Lit("V4_" + source + "_Groom", art + source + "_Groom.png", null, null, .27f, .30f);
                    Material[] Slots(FolkSkin s) => Array.ConvertAll(s.Slots, n => n.Contains("Outfit") ? cloth : n.Contains("Skin") ? skin : groom);
                    var (near, far) = bodies[p.Body];
                    list.Add(new FolkLook { Name = p.Name, Near = near, Far = far, NearPaint = Slots(near), FarPaint = Slots(far) });
                }
                report.Line("жители из людей королевств: " + list.Count + ", треугольников вблизи " + bodies["Bare"].near.Mesh.triangles.Length / 3 + ", вдали " + bodies["Bare"].far.Mesh.triangles.Length / 3);
                return list.ToArray();
            }
            catch (Exception e)
            {
                report.Warn("Жители V4 не собраны (" + e.Message + "); остаются прежние.");
                return new FolkLook[0];
            }
        }

        static FolkSkin Skin(string folder, string name, int lod, CharacterEntry villager)
        {
            string path = folder + "KD_" + name + "_LOD" + lod + ".fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new InvalidOperationException("нет " + path);
            var r = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var source = r.sharedMesh;
            var at = source.vertices; var uv = source.uv; var normals = source.normals; var weights = source.boneWeights;
            var place = r.transform.localToWorldMatrix;
            var world = Array.ConvertAll(at, v => place.MultiplyPoint3x4(v));
            float low = float.MaxValue, high = float.MinValue;
            foreach (var w in world) { low = Mathf.Min(low, w.y); high = Mathf.Max(high, w.y); }
            if (high - low < 1.4f || high - low > 2.1f) throw new InvalidOperationException(name + ": рост " + (high - low));

            // Отдельные куски одежды: корона, ожерелье, мех лежат своими островками.
            var root = new int[at.Length];
            var seen = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < at.Length; i++)
            {
                root[i] = i;
                var key = Vector3Int.RoundToInt(world[i] * 10000f);
                if (seen.TryGetValue(key, out int same)) root[i] = same; else seen[key] = i;
            }
            int Find(int i) { while (root[i] != i) { root[i] = root[root[i]]; i = root[i]; } return i; }
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var t = source.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3) { int a = Find(t[i]); root[Find(t[i + 1])] = a; root[Find(t[i + 2])] = a; }
            }
            var bottom = new Dictionary<int, float>();
            for (int i = 0; i < at.Length; i++) { int k = Find(i); bottom[k] = Mathf.Min(bottom.TryGetValue(k, out float b) ? b : 9f, world[i].y); }

            var slots = Array.ConvertAll(r.sharedMaterials, m => m != null ? m.name : "");
            var used = new Dictionary<int, int>(); var order = new List<int>(); var faces = new List<int[]>(); var names = new List<string>();
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var t = source.GetTriangles(s); var kept = new List<int>();
                bool outfit = slots[s].Contains("Outfit");
                for (int i = 0; i < t.Length; i += 3)
                {
                    if (outfit)
                    {
                        var c = (uv[t[i]] + uv[t[i + 1]] + uv[t[i + 2]]) / 3f;
                        int column = Mathf.Clamp((int)(Mathf.Repeat(c.x, 1f) * 4f), 0, 3), row = Mathf.Clamp((int)(Mathf.Repeat(c.y, 1f) * 5f), 0, 4);
                        bool fur = column == 2 && row == 3, gold = column == 0 && row == 2, jewel = row == 1 && column >= 2;
                        if (name != "Guard_North" && (fur || (gold || jewel) && bottom[Find(t[i])] - low > 1.15f)) continue;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        if (!used.TryGetValue(t[i + k], out int n)) { used[t[i + k]] = n = order.Count; order.Add(t[i + k]); }
                        kept.Add(n);
                    }
                }
                if (kept.Count == 0) continue;
                faces.Add(kept.ToArray()); names.Add(slots[s]);
            }
            T[] Take<T>(T[] all) { var some = new T[order.Count]; for (int i = 0; i < some.Length; i++) some[i] = all[order[i]]; return some; }
            var mesh = new Mesh { name = "Folk_" + name + "_LOD" + lod, vertices = Take(at), normals = Take(normals), uv = Take(uv), boneWeights = Take(weights), bindposes = source.bindposes, subMeshCount = faces.Count };
            for (int s = 0; s < faces.Count; s++) mesh.SetTriangles(faces[s], s);
            mesh.RecalculateBounds();
            mesh.Optimize();
            var skin = new FolkSkin
            {
                Mesh = Assets.Save(mesh, Paths.Meshes + mesh.name + ".asset"), Bones = Array.ConvertAll(r.bones, b => b.name), Root = r.rootBone != null ? r.rootBone.name : "",
                Bounds = r.localBounds, Slots = names.ToArray()
            };
            Fits(skin, name, villager);
            return skin;
        }

        /// <summary>Тело надевается на скелет жителя в той же позе и того же роста, иначе берутся прежние жители.</summary>
        static void Fits(FolkSkin skin, string name, CharacterEntry villager)
        {
            var body = UnityEngine.Object.Instantiate(villager.Model);
            try
            {
                body.transform.localScale = villager.Model.transform.localScale * villager.Scale;
                var bones = new Dictionary<string, Transform>();
                foreach (var t in body.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
                var place = new Matrix4x4[skin.Bones.Length];
                for (int i = 0; i < place.Length; i++)
                {
                    if (!bones.TryGetValue(skin.Bones[i], out var bone)) throw new InvalidOperationException(name + ": нет кости " + skin.Bones[i]);
                    place[i] = bone.localToWorldMatrix * skin.Mesh.bindposes[i];
                }
                var at = skin.Mesh.vertices; var weights = skin.Mesh.boneWeights;
                var box = new Bounds(); bool first = true;
                for (int i = 0; i < at.Length; i += 7)
                {
                    var w = weights[i]; var p = Vector3.zero;
                    p += place[w.boneIndex0].MultiplyPoint3x4(at[i]) * w.weight0 + place[w.boneIndex1].MultiplyPoint3x4(at[i]) * w.weight1 + place[w.boneIndex2].MultiplyPoint3x4(at[i]) * w.weight2 + place[w.boneIndex3].MultiplyPoint3x4(at[i]) * w.weight3;
                    if (first) { box = new Bounds(p, Vector3.zero); first = false; } else box.Encapsulate(p);
                }
                if (box.size.y < 1.6f || box.size.y > 1.95f || box.min.y < -0.08f || box.min.y > 0.08f || Mathf.Max(box.size.x, box.size.z) > 1.15f)
                    throw new InvalidOperationException(name + " не сел на скелет: от " + box.min + " до " + box.max);
            }
            finally { UnityEngine.Object.DestroyImmediate(body); }
        }
    }
}
