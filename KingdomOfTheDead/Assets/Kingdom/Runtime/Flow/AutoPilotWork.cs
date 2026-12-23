using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;
using EntityId = Kotd.Core.EntityId;

namespace Kotd.Game
{
    /// <summary>
    /// Работа руками крупным планом, ключ -kotdWork: рубка тонкого и толстого дерева мечом и топором, камень, корчёвка пня, прыжки.
    /// Камера стоит сбоку, кадры идут подряд — видно, где лезвие останавливается и что остаётся после удара.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator WorkStory()
        {
            yield return Until(() => Game.InMenu, 180f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 60f);
            S.Config.Refugees = false;
            yield return Wait(1f);

            yield return JumpFilm();
            var thin = Tree(0f, 0.27f);
            var thick = Tree(0.6f, 0.8f);
            var middle = Tree(0.4f, 0.55f);
            Check("Нашлись тонкое, среднее и толстое дерево", thin.HasValue && middle.HasValue && thick.HasValue);
            if (!thin.HasValue || !middle.HasValue || !thick.HasValue) yield break;
            yield return Chop(thin.Value, false, "thin", 1, true);
            yield return Chop(thick.Value, false, "thick", 3, true);
            // Свой же пень: корчёвка.
            yield return Chop(thick.Value, false, "stump", 1, false);
            S.Bag.Add(ItemId.StoneAxe, 1);
            yield return Chop(middle.Value, false, "stone_axe", 2, true);
            var rocks = Rocks();
            Check("Нашлись камни", rocks.Count >= 2, rocks.Count.ToString());
            if (rocks.Count < 2) yield break;
            yield return Chop(rocks[0], true, "rock_sword", 2, true);
            S.Bag.Add(ItemId.StonePickaxe, 1);
            yield return Chop(rocks[1], true, "rock_pick", 2, true);
            yield return Rot();
        }

        VhmpRecord? Tree(float min, float max)
        {
            var list = new List<VhmpRecord>();
            Map.Nearby(H.Position, 90f, list, null);
            list.RemoveAll(t => S.Harvest.StateOf(t.Id) != HarvestState.Intact || Map.SpeciesOf(t).Trunk * t.Scale < min || Map.SpeciesOf(t).Trunk * t.Scale > max || Map.Grid.SlopeDegrees(t.Position) > 14f);
            list.Sort((a, b) => Vec2.SqrDistance(a.Position, H.Position).CompareTo(Vec2.SqrDistance(b.Position, H.Position)));
            return list.Count > 0 ? list[0] : (VhmpRecord?)null;
        }

        List<VhmpRecord> Rocks()
        {
            var list = new List<VhmpRecord>();
            Map.Nearby(H.Position, 260f, null, list);
            list.RemoveAll(r => MapData.RockRadius(Map.NameOf(r)) * r.Scale < 0.45f || MapData.RockRadius(Map.NameOf(r)) * r.Scale > 1.1f || Map.Grid.SlopeDegrees(r.Position) > 14f || Map.Grid.IsWater(r.Position));
            list.Sort((a, b) => Vec2.SqrDistance(a.Position, H.Position).CompareTo(Vec2.SqrDistance(b.Position, H.Position)));
            return list;
        }

        /// <summary>Герой подходит, зажимает удар и работает, пока цель не кончится. Первые удары и последний снимаются подряд.</summary>
        IEnumerator Chop(VhmpRecord r, bool rock, string name, int films, bool approach)
        {
            float radius = rock ? MapData.RockRadius(Map.NameOf(r)) * r.Scale : Map.SpeciesOf(r).Trunk * r.Scale;
            if (approach)
            {
                Stand(r.Position + (H.Position - r.Position).Normalized * (radius + 3f));
                yield return Wait(0.6f);
                yield return Go(r.Position, radius + 1.3f, 12f);
            }
            yield return Face(r.Position);
            var before = S.Harvest.StateOf(r.Id);
            int hits = 0, wood = S.Bag.Count(rock ? ItemId.Stone : ItemId.Wood);
            float begin = _clock, first = -1f;
            HarvestResult last = default;
            Action<VhmpRecord, bool, HarvestResult> count = (_, __, h) => { hits++; last = h; if (first < 0f) first = _clock; };
            Game.Play.Hero.Chopped += count;
            Note($"  {name}: {Map.NameOf(r)}, радиус {radius:0.00} м, в руках {H.ActiveTool}");
            C.AttackHeld = true;
            C.Attack = true;
            // Камера справа от героя и чуть сзади: видно и лезвие, и зарубку.
            Func<(Vector3, Vector3)> side = () =>
            {
                var at = r.Position.ToWorld(r.Elevation + (rock ? 0.55f : 0.75f));
                var right = Vec2.FromYaw(H.Yaw + 62f).ToWorld(0f);
                return (at + right * (2.5f + radius) + Vector3.up * 0.55f, at);
            };
            yield return Film(name + "_a", films * 11, 2, side);
            Game.World.Camera.Watch = side;
            while (S.Harvest.StateOf(r.Id) == before && _clock - begin < 40f)
            {
                if (last.HitsLeft == 1) break;
                yield return null;
            }
            if (S.Harvest.StateOf(r.Id) == before) yield return Film(name + "_b", 14, 2, side);
            bool done = S.Harvest.StateOf(r.Id) != before;
            C.AttackHeld = false;
            float spent = _clock - begin;
            if (!rock && before == HarvestState.Intact)
            {
                // Падение видно только издали.
                Func<(Vector3, Vector3)> far = () =>
                {
                    var at = r.Position.ToWorld(r.Elevation + 3.2f);
                    return (at + Vec2.FromYaw(H.Yaw + 180f).ToWorld(0f) * 11f + Vector3.up * 1.5f, at);
                };
                yield return Film(name + "_fall", 14, 4, far);
            }
            else yield return Film(name + "_end", 6, 4, side);
            Game.World.Camera.Watch = null;
            yield return Until(() => !Game.Play.Hero.Busy, 3f);
            Game.Play.Hero.Chopped -= count;
            Check($"Работа {name} сделана", done, $"ударов {hits}, время {spent:0.0} с, первый удар через {first - begin:0.00} с, добыто {S.Bag.Count(rock ? ItemId.Stone : ItemId.Wood) - wood}");
            yield return Shot(name + "_after");
        }

        IEnumerator JumpFilm()
        {
            Func<(Vector3, Vector3)> side = () =>
            {
                var at = H.Position.ToWorld(Map.Elevation(H.Position) + 0.95f);
                return (at + Vec2.FromYaw(H.Yaw + 90f).ToWorld(0f) * 4.6f, at);
            };
            float floor = H.Elevation, top = floor;
            C.Jump = true;
            yield return Film("jump_up", 22, 2, side, () => top = Mathf.Max(top, H.Elevation));
            Check("Прыжок с места", top - floor > 0.65f && top - floor < 1f, $"высота {top - floor:0.00} м");
            Game.World.Camera.Watch = null;
            yield return Until(() => !Game.Play.Hero.Busy, 3f);

            // С разбега: по ровному месту у начальной точки.
            float yaw = 0f, best = float.MaxValue;
            for (int i = 0; i < 24; i++)
            {
                float worst = 0f;
                for (float d = 1f; d < 16f; d += 1f)
                {
                    var p = H.Position + Vec2.FromYaw(i * 15f) * d;
                    worst += Mathf.Abs(Map.Elevation(p) - H.Elevation) + (Physics.CheckSphere(p.ToWorld(Map.Elevation(p) + 1.1f), 0.6f, Layers.BarrierMask) ? 4f : 0f);
                }
                if (worst < best) { best = worst; yaw = i * 15f; }
            }
            for (float t = 0f; t < 1.3f; t += Frame) { Steer(yaw, 1f, false); yield return null; }
            var from = H.Position;
            floor = top = H.Elevation;
            C.Jump = true;
            yield return Film("jump_run", 20, 2, side, () => { top = Mathf.Max(top, H.Elevation - Map.Elevation(H.Position)); Steer(yaw, 1f, false); });
            Check("Прыжок с разбега", Vec2.Distance(from, H.Position) > 3f, $"{Vec2.Distance(from, H.Position):0.0} м за съёмку");
            Halt();
            Game.World.Camera.Watch = null;
            yield return Wait(0.4f);
        }

        /// <summary>Пень стареет: время проматывается, последние секунды — на глазах.</summary>
        IEnumerator Rot()
        {
            var tree = Tree(0.3f, 0.5f);
            if (!tree.HasValue) yield break;
            var r = tree.Value;
            Stand(r.Position + Vec2.FromYaw(200f) * 2.6f);
            Game.World.Camera.Yaw = 20f;
            yield return Wait(0.5f);
            S.Harvest.HitTree(r.Id, 1f, 1e6f);
            S.Harvest.Restore(r.Id, HarvestState.Felled, 0f, HarvestLedger.StumpLife - 1.5f, 0f);
            Game.World.Stream.OnHarvest(r.Id, HarvestState.Felled);
            Func<(Vector3, Vector3)> near = () => { var at = r.Position.ToWorld(r.Elevation + 0.25f); return (at + new Vector3(2.2f, 1.3f, -2.2f), at); };
            yield return Film("rot", 12, 12, near);
            Game.World.Camera.Watch = null;
            Check("Старый пень исчез", S.Harvest.StateOf(r.Id) == HarvestState.Removed);
        }

        /// <summary>Лента: count кадров, каждый every-й шаг игры. Камера сторонняя, интерфейс виден: по нему понятно, что это игра.</summary>
        IEnumerator Film(string name, int count, int every, Func<(Vector3 From, Vector3 To)> camera, Action each = null)
        {
            int sparse = OnDemandRendering.renderFrameInterval;
            Game.World.Camera.Watch = camera;
            for (int i = 0; i < count; i++)
            {
                OnDemandRendering.renderFrameInterval = 1;
                for (int k = 0; k < every; k++) { each?.Invoke(); if (k < every - 1) yield return null; }
                int before = _taken;
                StartCoroutine(Grab($"film_{name}_{i:00}.png"));
                while (_taken == before) yield return null;
            }
            OnDemandRendering.renderFrameInterval = sparse;
        }

        IEnumerator Grab(string file)
        {
            yield return new WaitForEndOfFrame();
            var t = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_folder, file), t.EncodeToPNG());
            Destroy(t);
            _taken++;
        }
    }
}
