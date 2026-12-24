using System;
using System.Collections.Generic;
using System.IO;
using Kotd.Core;
using Kotd.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.EditorTools
{
    /// <summary>Optional V4. Ни исходные FBX, ни игровые скелеты не редактируются.</summary>
    static class ApprovedActorBuilder
    {
        public static CharacterEntry Royal(string name, AnimationClip[] clips, Report report)
        {
            string folder = Paths.Royals + "V4/", stem = folder + "KD_" + name;
            if (!File.Exists(stem + "_LOD0.fbx")) return null;
            try
            {
                string court = name.EndsWith("_Gold", StringComparison.Ordinal) ? "Court_Gold" : "Court_North";
                string texture = folder + "Textures/";
                // Контракт: R=metallic, A=smoothness; лицо и волосы — разные UV.
                var outfit = Lit("V4_" + court + "_Outfit", texture + court + "_Color.jpg", texture + court + "_MetalSmooth.png", null, 1f);
                var skin = Lit("V4_" + name + "_SkinEyes", texture + name + "_SkinEyes.jpg", null, null, .36f);
                var groom = Lit("V4_" + name + "_Groom", texture + name + "_Groom.png", null, null, .27f, .30f);
                var e = Entry(name, stem, 1f, 1f, clips,
                    i => ApprovedActorPolicy.RoyalSlots(name, i),
                    new[] { new[] { outfit, skin, groom } }, 67);
                report.Line(name + ": V4, три проверенных LOD, материалы по имени слота");
                return e;
            }
            catch (Exception e)
            {
                report.Warn(name + ": V4 не выбран (" + e.Message + "); используется прежний комплект.");
                return null;
            }
        }

        public static CharacterEntry Horse(AnimationClip[] clips, Report report, out CharacterEntry tack)
        {
            tack = null;
            string folder = Paths.Horse + "Detail/";
            if (!File.Exists(folder + "KD_Horse_LOD0.fbx")) return null;
            try
            {
                string tex = folder + "Textures/";
                string[] coats = { "Bay", "Black", "Grey", "Palomino", "Pinto" };
                var looks = new Material[coats.Length][];
                var dark = Lit("Detail_Horse_GroomDark", tex + "Horse_Mane.png", tex + "Horse_Groom_MetallicSmoothness.png", null, 1f, .26f);
                var light = Lit("Detail_Horse_GroomLight", tex + "Horse_Mane_Palomino.png", tex + "Horse_Groom_MetallicSmoothness.png", null, 1f, .26f);
                for (int i = 0; i < coats.Length; i++)
                    looks[i] = new[]
                    {
                        Lit("Detail_Horse_" + coats[i], tex + "Horse_" + coats[i] + ".png", tex + "Horse_MetallicSmoothness.png", tex + "Horse_Normal.png", .72f),
                        i == 3 ? light : dark
                    };
                var e = Entry("Horse", folder + "KD_Horse", SteedMotion.Size, ApprovedActorPolicy.HorseOuterScale, clips,
                    _ => ApprovedActorPolicy.HorseSlots(), looks, 51);
                // Новый конь выбирается только если также присутствует совместимая комплектная сбруя.
                tack = DetailedTack(e);
                if (tack == null) throw new InvalidOperationException("нет совместимой сбруи");
                e.ApprovedArt.Horse = true;
                report.Line("Horse: Detail, 3 LOD, 5 мастей, общий нормал/packed smoothness, внешний Visual scale .975");
                return e;
            }
            catch (Exception e)
            {
                tack = null;
                report.Warn("Horse Detail не выбран (" + e.Message + "); используется прежний комплект.");
                return null;
            }
        }

        public static CharacterEntry DetailedTack(CharacterEntry horse)
        {
            string folder = Paths.Horse + "Detail/";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "KD_Horse_Tack.fbx");
            if (model == null) return null;
            var bones = new HashSet<string>();
            foreach (var t in horse.Model.GetComponentsInChildren<Transform>(true)) bones.Add(t.name);
            var nodes = new Dictionary<string, Transform>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) nodes.Add(t.name, t);
            if (!bones.Contains("RiderSocket")) return null;
            foreach (var (piece, bone) in SteedActor.Straps)
                if (!nodes.ContainsKey(piece) || !bones.Contains(bone)) return null;
            var leather = Lit("Detail_Horse_Tack", folder + "Textures/Horse_Tack_Leather.png", null, null, .35f);
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length != 4) return null;
            var names = new string[renderers.Length]; var materials = new Material[renderers.Length];
            for (int i = 0; i < renderers.Length; i++) { names[i] = renderers[i].name; materials[i] = leather; }
            return new CharacterEntry { Name = "Tack", Model = model, Scale = SteedMotion.Size, Yaw = horse.Yaw,
                MeshNames = names, MeshMaterials = materials, Clips = new AnimationClip[0] };
        }

        static CharacterEntry Entry(string name, string stem, float scale, float outerScale, AnimationClip[] clips,
            Func<int, string[]> expected, Material[][] looks, int expectedBones)
        {
            var lods = new ApprovedActorLod[3];
            SkinnedMeshRenderer baseline = null;
            GameObject first = null;
            float yaw = 0f;
            for (int i = 0; i < lods.Length; i++)
            {
                string path = stem + "_LOD" + i + ".fbx";
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) throw new InvalidOperationException("нет " + path);
                var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (skins.Length != 1 || model.GetComponentsInChildren<Renderer>(true).Length != 1 || skins[0].sharedMesh == null)
                    throw new InvalidOperationException("ожидалась одна skinned mesh: " + path);
                var r = skins[0];
                if (i == 0)
                {
                    first = model; baseline = r;
                    if (!CharacterBuilder.TryFacing(model.transform, out yaw)) throw new InvalidOperationException("неизвестное направление");
                    if (r.bones.Length == 0 || r.bones.Length > expectedBones) throw new InvalidOperationException("число костей");
                    // Каждый path уже существующих клипов должен находиться от того же Animator host.
                    CheckClips(model, clips);
                }
                else CheckRig(baseline, first, r, model);
                var source = r.sharedMaterials;
                var names = Array.ConvertAll(source, m => m != null ? m.name : "");
                var mapping = ApprovedActorPolicy.SlotMap(names, expected(i));
                if (mapping == null || source.Length != r.sharedMesh.subMeshCount)
                    throw new InvalidOperationException("слоты " + path + ": " + string.Join(", ", names));
                var variants = new ActorMaterialSlots[looks.Length];
                for (int v = 0; v < variants.Length; v++)
                {
                    var slots = new Material[mapping.Length];
                    for (int j = 0; j < slots.Length; j++) slots[j] = looks[v][mapping[j]];
                    variants[v] = new ActorMaterialSlots { Shared = slots };
                }
                lods[i] = new ApprovedActorLod { Source = model, Looks = variants };
            }
            return new CharacterEntry
            {
                Name = name, Model = first, Scale = scale, Yaw = -yaw, Clips = clips,
                MeshNames = new[] { baseline.name }, MeshMaterials = new[] { lods[0].Looks[0].Shared[0] },
                ApprovedArt = new ApprovedActorVisual { Lods = lods, OuterScale = outerScale }
            };
        }

        static void CheckClips(GameObject model, AnimationClip[] clips)
        {
            var host = model.transform.Find("GameSpace") ?? model.transform;
            foreach (var clip in clips)
                foreach (var curve in AnimationUtility.GetCurveBindings(clip))
                {
                    if (curve.type == typeof(Transform) && curve.path.Length > 0 && host.Find(curve.path) == null)
                        throw new InvalidOperationException("нет пути " + clip.name + ": " + curve.path);
                }
        }

        static bool Similar(Matrix4x4 a, Matrix4x4 b)
        {
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 4; col++)
                    if (Mathf.Abs(a[row,col] - b[row,col]) > .001f) return false;
            return true;
        }

        static void CheckRig(SkinnedMeshRenderer a, GameObject am, SkinnedMeshRenderer b, GameObject bm)
        {
            var ar = am.transform.worldToLocalMatrix;
            var br = bm.transform.worldToLocalMatrix;
            if (!Similar(am.transform.localToWorldMatrix, bm.transform.localToWorldMatrix)
                || !Similar(ar * a.transform.localToWorldMatrix, br * b.transform.localToWorldMatrix))
                throw new InvalidOperationException("положение сетки LOD изменилось");
            var ap = a.sharedMesh.bindposes; var bp = b.sharedMesh.bindposes;
            if (a.bones.Length != ap.Length || b.bones.Length != bp.Length)
                throw new InvalidOperationException("число bind pose LOD");
            var map = new Dictionary<string, int>();
            var all = new Dictionary<string, Transform>();
            foreach (var t in am.GetComponentsInChildren<Transform>(true)) all[t.name] = t;
            for (int i = 0; i < a.bones.Length; i++) map.Add(a.bones[i].name, i);
            for (int i = 0; i < b.bones.Length; i++)
            {
                var t = b.bones[i];
                if (!all.TryGetValue(t.name, out var other)
                    || !Similar(ar * other.localToWorldMatrix, br * t.localToWorldMatrix))
                    throw new InvalidOperationException("положение кости " + t.name);
                // Некоторые импортёры выбрасывают из массива skinning неиспользуемые кости.
                // Новый LOD может иметь другой порядок или подмножество, но bind pose той же кости неизменен.
                Matrix4x4 want = map.TryGetValue(t.name, out int j) ? ap[j] : other.worldToLocalMatrix * a.transform.localToWorldMatrix;
                if (!Similar(want, bp[i])) throw new InvalidOperationException("разошлась привязка кости " + t.name);
            }
            if (a.rootBone?.name != b.rootBone?.name) throw new InvalidOperationException("корневая кость");
        }

        static Texture2D Texture(string path)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) throw new InvalidOperationException("нет " + path);
            return t;
        }

        public static Material Lit(string name, string color, string metal, string normal, float smoothness, float cutoff = 0f)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("нет URP Lit");
            var baseMap = Texture(color);
            var metalMap = metal == null ? null : Texture(metal);
            var normalMap = normal == null ? null : Texture(normal);
            var m = new Material(shader) { name = name, enableInstancing = true };
            m.SetTexture("_BaseMap", baseMap);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smoothness);
            if (metalMap != null)
            {
                m.SetTexture("_MetallicGlossMap", metalMap);
                m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            if (normalMap != null) { m.SetTexture("_BumpMap", normalMap); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (cutoff > 0f)
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", cutoff);
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.renderQueue = (int)RenderQueue.AlphaTest;
                m.doubleSidedGI = true;
            }
            return Assets.Save(m, Paths.Materials + name + ".mat");
        }
    }
}
