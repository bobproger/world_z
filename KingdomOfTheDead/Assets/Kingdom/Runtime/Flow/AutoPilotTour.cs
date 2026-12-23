using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Показ: каждая постройка на каждом уровне и все места острова, снятые в настоящей игре. Ключ -kotdTour.</summary>
    public sealed partial class AutoPilot
    {
        IEnumerator TourStory()
        {
            yield return Until(() => Game.InMenu, 240f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 120f);
            var camp = Map.Camps[0].Position;
            var spots = new List<Vec2>();
            Vec2? Free(BuildingDef def)
            {
                for (int r = 0; r < 60; r++)
                    for (int i = 0; i < 6 + r * 3; i++)
                    {
                        var p = camp + Vec2.FromYaw(i * 360f / (6 + r * 3)) * (r * 1.5f);
                        bool far = true;
                        foreach (var q in spots) far &= Vec2.Distance(p, q) > 10f;
                        if (far && S.CheckPlacement(def, p, 0f, Map).Ok) return p;
                    }
                return null;
            }
            void Fill()
            {
                for (int i = 0; i < S.Bag.SlotCount; i++) S.Bag.ClearSlot(i);
                foreach (var (item, count) in new[] { (ItemId.Wood, 200), (ItemId.Stone, 200), (ItemId.Iron, 40), (ItemId.Cloth, 10), (ItemId.Food, 4), (ItemId.Water, 6), (ItemId.Crystal, 1) }) S.Bag.Add(item, count);
            }
            var heart = BuildingDef.Get(BuildingType.Heart);
            Fill();
            Stand(camp + new Vec2(3f, 0f));
            S.Build(heart, camp, 0f, Map, out var placed);
            Check("Сердце стоит", S.Heart != null, placed.Message ?? "");
            spots.Add(camp);
            var camera = Game.World.Camera;
            foreach (var type in new[] { BuildingType.Heart, BuildingType.Palisade, BuildingType.Tower, BuildingType.Hut, BuildingType.Mine, BuildingType.Well, BuildingType.Gate, BuildingType.Farm, BuildingType.Storage })
            {
                var def = BuildingDef.Get(type);
                Building b = S.Heart;
                if (type != BuildingType.Heart)
                {
                    var at = Free(def);
                    if (at == null) { Check(def.Name, false, "нет места"); continue; }
                    Fill();
                    Stand(at.Value + new Vec2(0f, def.Depth * 0.5f + 1.4f));
                    b = S.Build(def, at.Value, 0f, Map, out placed);
                    if (b == null) { Check(def.Name, false, placed.Message); continue; }
                    spots.Add(at.Value);
                }
                float size = Mathf.Max(def.Width, def.Height, 3f);
                var target = b.Position.ToWorld(b.Elevation + def.Height * 0.45f);
                var from = (b.Position + Vec2.FromYaw(28f) * (size * 1.25f + 2.5f)).ToWorld(b.Elevation + def.Height * 0.55f + 1.4f);
                for (int level = 1; ; level++)
                {
                    camera.Watch = () => (from, target);
                    yield return Wait(1.2f);
                    yield return Shot($"{type}_{level}");
                    if (b.NextTier == null) break;
                    Fill();
                    Stand(b.Position + new Vec2(0f, def.Depth * 0.5f + 1.2f));
                    if (!S.Upgrade(b, out string problem)) { Check(b.Name + " улучшается", false, problem); break; }
                }
                Check($"{def.Name}: {b.Level} из {def.MaxLevel}", b.Level == def.MaxLevel);
                camera.Watch = null;
            }
            foreach (var site in Map.ExplorationSites)
            {
                Stand(site.Position);
                camera.Watch = null;
                yield return Wait(2.5f);
                float y = Map.Elevation(site.Position);
                for (int k = 0; k < 2; k++)
                {
                    var eye = site.Position + Vec2.FromYaw(150f + k * 120f) * 15f;
                    camera.Watch = () => (eye.ToWorld(Mathf.Max(Map.Elevation(eye), y) + 4.5f), site.Position.ToWorld(y + 1.2f));
                    yield return Wait(0.6f);
                    yield return Shot($"{site.Id}_{k}");
                }
                Check("Место: " + site.Id, Mathf.Abs(H.Elevation - y) < 1f, $"высота {H.Elevation:0.0} и {y:0.0}");
            }
            camera.Watch = null;
        }
    }
}
