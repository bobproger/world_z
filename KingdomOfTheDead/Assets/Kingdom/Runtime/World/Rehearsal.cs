using System;
using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Kotd.Game
{
    /// <summary>
    /// Первый показ любого вида дорог: телефон готовит под него шейдеры и картинки, и игра спотыкается посреди боя.
    /// Поэтому за экраном загрузки все по разу проходят перед камерой: при свете огня и без него.
    /// </summary>
    static class Rehearsal
    {
        /// <summary>Сколько длился смотр, секунд: он удлиняет загрузку, поэтому за ним следит автопрогон.</summary>
        public static float Took { get; private set; }

        public static IEnumerator Run(World world, Action<float, string> progress)
        {
            float begun = Time.realtimeSinceStartup;
            var eye = world.Camera.Camera.transform;
            var stage = world.Root.Child("Смотр").transform;
            stage.SetPositionAndRotation(eye.position + eye.forward * 9f, Quaternion.LookRotation(-eye.forward));
            var content = world.Content;
            var cast = new List<CharacterEntry> { content.Hero, content.Villager, content.Horse, content.Dragon };
            cast.AddRange(content.Zombies);
            cast.AddRange(content.Beasts);
            int shown = 0;
            foreach (var entry in cast)
            {
                if (entry == null || entry.Model == null) continue;
                var body = new CharacterBody(entry, stage);
                body.Pivot.localPosition = new Vector3((shown % 7 - 3) * 1.1f, (shown / 7 - 1) * 1.6f, 0f);
                shown++;
                // Группами: отдельный кадр на каждого растягивал загрузку вдвое.
                if (shown % 7 != 0) continue;
                progress(0.96f, "Собираю войско");
                yield return null;
            }
            // По одной вещи на каждый материал построек, домов и леса.
            var seen = new HashSet<Material>();
            foreach (var set in new[] { content.Buildings, content.Houses, content.Models })
                foreach (var model in set)
                    foreach (var part in model.Parts)
                    {
                        if (part.Material == null || part.Lods.Length == 0 || !seen.Add(part.Material)) continue;
                        var thing = stage.Child(part.Material.name);
                        thing.AddComponent<MeshFilter>().sharedMesh = part.Lods[part.Lods.Length - 1];
                        thing.AddComponent<MeshRenderer>().sharedMaterial = part.Material;
                        thing.transform.localScale = Vector3.one * (0.6f / Mathf.Max(0.5f, model.Bounds.size.magnitude));
                        thing.transform.localPosition = new Vector3((seen.Count % 12 - 6) * 0.6f, 2f + seen.Count / 12 * 0.5f, 0f);
                    }
            var at = stage.position;
            Vector3 along = eye.forward;
            world.Effects.Bleed(at, along, Color.red, 1f);
            world.Effects.Chips(at, along, Color.gray);
            world.Effects.Clang(at);
            world.Effects.Flame(at, 1f, 1f);
            world.Effects.Mist(at, 1f, 3);
            world.Effects.Ember(at, along);
            world.Effects.Splash(at, along, 1f, Effects.Water, 1f);
            world.Effects.Ash(at, 1f);
            world.Effects.Arrow(at - eye.right, at + eye.right, .2f, ItemId.Bow);
            for (int i = 0; i < 4; i++)
            {
                world.Effects.Tick(0.02f);
                world.Light.Fires(i < 2 ? at + Vector3.up : (Vector3?)null, 1f, null, false, i % 2, Time.time);
                progress(0.98f, "Собираю войско");
                yield return null;
            }
            world.Effects.Clear();
            world.Light.Extinguish();
            Object.Destroy(stage.gameObject);
            Took = Time.realtimeSinceStartup - begun;
        }
    }
}
