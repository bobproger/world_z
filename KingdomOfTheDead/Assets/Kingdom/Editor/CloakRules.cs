using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Kotd.EditorTools
{
    /// <summary>
    /// Отмечает ткань на модели рыцаря: красный канал цвета вершин 0 у плеч и 1 у подола. Ткань узнаётся по красной краске картинки,
    /// сама модель и её файл не меняются. Отдельно от ImportRules, чтобы из-за плаща не пересжимались все картинки.
    /// </summary>
    sealed class CloakRules : AssetPostprocessor
    {
        public override uint GetVersion() => 1;
        const float Top = 0.66f, Hem = 0.24f;

        void OnPostprocessModel(GameObject root)
        {
            if (assetPath != Paths.Hero + "Hero_Knight.fbx") return;
            var paint = new Texture2D(2, 2);
            paint.LoadImage(File.ReadAllBytes(Paths.Hero + "Textures/Hero_BaseColor.jpg"));
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                if (mesh == null || skin.name != "Hero_Body") continue;
                Mark(mesh, skin.transform.localToWorldMatrix, paint);
            }
            Object.DestroyImmediate(paint);
        }

        static void Mark(Mesh mesh, Matrix4x4 toRoot, Texture2D paint)
        {
            var at = mesh.vertices; var uv = mesh.uv;
            float top = float.MinValue, foot = float.MaxValue;
            for (int i = 0; i < at.Length; i++) { at[i] = toRoot.MultiplyPoint3x4(at[i]); top = Mathf.Max(top, at[i].y); foot = Mathf.Min(foot, at[i].y); }
            var cloth = new float[at.Length];
            var same = new Dictionary<Vector3Int, float>();
            float scale = 5000f / Mathf.Max(1e-5f, top - foot);
            int marked = 0;
            for (int i = 0; i < at.Length; i++)
            {
                float r = 0f, other = 0f, high = (at[i].y - foot) / (top - foot);
                for (int k = 0; k < 9; k++)
                {
                    var c = paint.GetPixelBilinear(uv[i].x + (k % 3 - 1) * 0.0015f, uv[i].y + (k / 3 - 1) * 0.0015f);
                    r += c.r / 9f; other += Mathf.Max(c.g, c.b) / 9f;
                }
                if (r - other * 1.6f > 0.05f && high < Top) { cloth[i] = Mathf.Clamp01((Top - high) / (Top - Hem)); marked++; }
                // На шве картинки вершина раздвоена: у обеих половин движение должно совпасть, иначе ткань треснет.
                var key = Vector3Int.RoundToInt(at[i] * scale);
                same[key] = same.TryGetValue(key, out float was) ? Mathf.Max(was, cloth[i]) : cloth[i];
            }
            var colors = new Color32[at.Length];
            for (int i = 0; i < at.Length; i++) colors[i] = new Color32((byte)Mathf.RoundToInt(same[Vector3Int.RoundToInt(at[i] * scale)] * 255f), 0, 0, 255);
            mesh.colors32 = colors;
            Debug.Log($"Плащ рыцаря: ткань отмечена у {marked} вершин из {at.Length}");
        }
    }
}
