using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Кровь, пыль, след клинка и звук каждого действия, снятые в настоящей игре. Ключ -kotdFx.</summary>
    public sealed partial class AutoPilot
    {
        IEnumerator FxStory()
        {
            var heard = new Dictionary<string, bool>();
            GameSound.Played = (name, own) => heard[name] = own;
            yield return Until(() => Game.InMenu, 240f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 120f);
            var camp = Map.Camps[0].Position;
            foreach (var (item, count) in new[] { (ItemId.Wood, 60), (ItemId.Stone, 60), (ItemId.Iron, 5), (ItemId.Cloth, 4), (ItemId.Crystal, 1), (ItemId.Bandage, 2) }) S.Bag.Add(item, count);
            Stand(camp + new Vec2(3f, 0f));
            S.Build(BuildingDef.Get(BuildingType.Heart), camp, 0f, Map, out var placed);
            Check("Сердце стоит", S.Heart != null, placed.Message ?? "");
            yield return Shot("heart_dust");

            // Дерево: последний удар, падение, пыль.
            var tree = Tree(0f, 0.27f);
            if (tree.HasValue) yield return Chop(tree.Value, false, "tree", 0, true);
            for (int i = 0; i < 6; i++) { yield return Wait(0.45f); yield return Shot("tree_" + i); }

            // Бой: мертвец рядом, герой бьёт сам.
            S.Cycle.SkipTo(4f);
            yield return Until(() => S.Enemies.Count > 0, 40f);
            Check("Мертвец пришёл", S.Enemies.Count > 0);
            if (S.Enemies.Count == 0) yield break;
            var e = S.Enemies[0];
            Stand(e.Position + Vec2.FromYaw(e.Yaw) * 5f);
            H.Yaw = e.Yaw + 180f;
            Game.World.Camera.Snap(H.Yaw);
            bool struck = false;
            int cuts = 0;
            Game.Play.HeroStruck += (power, shield) => struck = true;
            Game.Play.EnemyHurt += actor => cuts++;
            for (float t = 0f; t < 25f && !struck; t += Frame) { Game.World.Camera.Yaw = (e.Position - H.Position).Yaw; yield return null; }
            yield return Shot("hero_bleeds");
            Check("Мертвец ранил героя", struck);
            H.Health = 100f;
            int seen = 0, film = 0;
            for (float t = 0f; t < 60f && e.Alive && H.Alive; t += Frame)
            {
                var to = e.Position - H.Position;
                Game.World.Camera.Yaw = to.Yaw + 35f;
                if (to.Length > 1.7f) { C.AttackHeld = false; Steer(to.Yaw, 1f, false); } else { Halt(); C.AttackHeld = true; }
                if (cuts != seen && film < 4) { seen = cuts; film++; yield return null; yield return Shot("cut_" + film); }
                yield return null;
            }
            C.AttackHeld = false;
            Halt();
            Check("Мертвец убит", !e.Alive, $"ударов {cuts}");
            yield return Shot("kill");
            yield return Wait(1.6f);
            yield return Shot("pool");
            H.Health = 60f;
            Game.Play.Heal();
            foreach (var b in S.Buildings.ToArray()) if (b.Def.Type != BuildingType.Heart) S.Demolish(b, out _);
            yield return Wait(2f);
            var all = new List<string>(heard.Keys);
            all.Sort();
            foreach (string name in all) Note((heard[name] ? "Звук: " : "Звук без своей записи: ") + name);
            Check("Звуки действий сыграны", heard.Count >= 12, heard.Count.ToString());
            GameSound.Played = null;
        }
    }
}
