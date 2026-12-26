using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Живое вблизи на настоящей сборке, ключ -kotdHome -kotdFalls: шаг и бег зверей, падения зверей, мертвецов и героя, ходы коня,
    /// рост дерева и дом поверх травы и кустов. Каждое движение снимается несколькими кадрами подряд.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator FallsStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            bool only = Has("-kotdOnly");
            if (!only || Has("-kotdBeasts")) foreach (var kind in new[] { BeastKind.Deer, BeastKind.Boar }) yield return BeastFilm(kind, camp);
            if (!only || Has("-kotdZombies")) yield return ZombieFilm(camp);
            if (!only || Has("-kotdGrass")) { yield return Overgrown(camp); yield return Sapling(camp); }
            if (!only || Has("-kotdHorse")) yield return HorseFilm(camp);
            if (Has("-kotdSword")) yield return SwordRide(camp);
            _always = null;
            if (!only || Has("-kotdZombies")) yield return HeroFalls(camp);
        }

        /// <summary>Камера сбоку от движущегося тела, на постоянном расстоянии.</summary>
        static System.Func<(Vector3, Vector3)> Beside(Transform t, float turn, float away, float up, float aim)
            => () => (t.position + Quaternion.Euler(0f, t.eulerAngles.y + turn, 0f) * new Vector3(0f, up, away), t.position + Vector3.up * aim);

        IEnumerator BeastFilm(BeastKind kind, Vec2 camp)
        {
            var b = Closest(kind, camp);
            if (b == null) { Check($"{kind} найден", false); yield break; }
            Stand(b.Position + Vec2.FromYaw(40f) * 12f);
            yield return Until(() => b.Present && Game.Play.Herd.Find(b) != null, 6f);
            var actor = Game.Play.Herd.Find(b);
            if (actor == null) { Check($"{kind} на экране", false); yield break; }
            float size = b.Def.Aim, away = 1.6f + size * 2.9f;
            yield return Wait(0.6f);
            yield return Film(kind + "_stand", 2, 20, Beside(actor.Transform, 62f, away * 0.9f, 0.5f + size * 0.8f, size * 0.8f));
            yield return Until(() => b.State == BeastState.Walk && b.Speed > b.Def.Walk * 0.7f, 25f);
            yield return Film(kind + "_walk", 8, 4, Beside(actor.Transform, 88f, away, 0.4f + size * 0.5f, size * 0.75f));
            Stand(b.Position + Vec2.FromYaw(b.Yaw + 180f) * (b.Def.Radius + 2f));
            for (float t = 0f; t < 6f && b.Speed < b.Def.Run * 0.75f; t += Frame) { Steer((b.Position - H.Position).Yaw, 1f, true); yield return null; }
            Halt();
            Note($"  {b.Def.Name}: {b.State}, скорость {b.Speed:0.0} м/с");
            yield return Film(kind + "_run", 10, 1, Beside(actor.Transform, 88f, away * 1.15f, 0.4f + size * 0.5f, size * 0.75f));
            // Герой не заслоняет зверя, а камера идёт за тушей, а не за местом удара.
            Stand(b.Position + Vec2.FromYaw(b.Yaw - 100f) * 5f);
            Transform hips = actor.Transform;
            foreach (var t in actor.Transform.GetComponentsInChildren<Transform>()) if (t.name == "Hips") hips = t;
            // Удар сбоку на бегу: тело должно полететь дальше своим ходом.
            var from = b.Position + Vec2.FromYaw(b.Yaw + 90f) * 2f;
            float yaw = actor.Transform.eulerAngles.y;
            S.HeroStrike(b, 999f, from);
            Check($"{b.Def.Name} убит", !b.Alive);
            yield return Film(kind + "_fall", 12, 3, () => (hips.position + Quaternion.Euler(0f, yaw + 80f, 0f) * new Vector3(0f, 0.9f, away), hips.position));
            yield return Film(kind + "_lies", 1, 40, () => (hips.position + Quaternion.Euler(0f, yaw + 120f, 0f) * new Vector3(0f, 2f, away * 0.8f), hips.position));
            Game.World.Camera.Watch = null;
        }

        IEnumerator ZombieFilm(Vec2 camp)
        {
            if (!Corridor(camp, 14f, out var middle, out float along)) middle = camp + new Vec2(0f, 9f);
            int turn = 0;
            foreach (var type in new[] { ZombieType.Ordinary, ZombieType.Fast, ZombieType.Armored, ZombieType.Ogre })
            {
                float facing = along + turn * 90f;
                var at = middle + Vec2.FromYaw(along) * (turn * 2f - 3f);
                Stand(at + Vec2.FromYaw(facing) * 6f);
                var e = S.Summon(type, at, facing);
                yield return Until(() => Vec2.Distance(e.Position, H.Position) < 3.4f || !e.Alive, 6f);
                float big = type == ZombieType.Ogre ? 2f : 1f;
                // Клинок спереди, сзади, сбоку; великан — от болта в грудь.
                var from = e.Position + Vec2.FromYaw(e.Yaw + turn * 75f) * 1.4f;
                float yaw = e.Yaw;
                S.HeroStrike(e, 9999f, from);
                Check($"{e.Def.Name} упал", !e.Alive);
                yield return Film("zombie_" + type, 12, 3, () => ((e.Position + Vec2.FromYaw(yaw + 85f) * (3.6f * big)).ToWorld(e.Elevation + 1.3f * big), e.Position.ToWorld(e.Elevation + 0.6f * big)));
                turn++;
            }
            Game.World.Camera.Watch = null;
        }

        /// <summary>Меч верхом: посадка, покой, ход, удары подряд в обе стороны, топор в руках перед посадкой, высадка. Клинок ни на миг не пропадает.</summary>
        IEnumerator SwordRide(Vec2 camp)
        {
            var hero = Game.Play.Hero;
            string seen = "", lost = "";
            var always = _always;
            _always = () => { always?.Invoke(); H.Health = 100f; H.Stamina = 100f; if (!seen.Contains(hero.Sword)) seen += " " + hero.Sword; if (hero.Sword == "нет" || hero.Riding && hero.Sword != "в руке") lost = $"в седле {hero.Riding}, меч {hero.Sword}"; };
            float yaw = -1f;
            for (int i = 0; i < 12 && yaw < 0f; i++) { var spot = camp + Vec2.FromYaw(i * 30f) * 14f; if (Map.WaterDepth(spot) > 0f) continue; Carry(spot, 0f); yield return Wait(.5f); yaw = OpenWay(S.Steed.Position, 40f); }
            Stand(Approach(S.Steed.Position, S.Steed.Yaw, 3f));
            S.Bag.Add(ItemId.Axe, 1);
            Game.Play.Arm(ItemId.Axe);
            yield return Wait(.6f);
            yield return Film("sword_axe", 1, 5, Beside(hero.Transform, 200f, 2.6f, 1.3f, 1.1f));
            Game.World.Camera.Watch = null;
            yield return Go(S.Steed.Position + (H.Position - S.Steed.Position).Normalized * 1.7f, .5f, 10f);
            yield return Face(S.Steed.Position);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Steed, 3f);
            C.Interact = true;
            yield return null;
            yield return Until(() => hero.Mounted > 0f, 8f);
            yield return Film("sword_mount", 8, 6, Beside(Horse.Transform, 230f, 4f, 1.7f, 1.2f));
            yield return Until(() => hero.Riding, 6f);
            Check("Сел в седло", hero.Riding);
            if (!hero.Riding) { _always = always; yield break; }
            Game.World.Camera.Watch = null;
            Game.World.Camera.Snap(S.Steed.Yaw);
            yield return Wait(1f);
            yield return Shot("sword_ride_view");
            foreach (var (turn, name) in new[] { (90f, "right"), (45f, "front45"), (270f, "left") }) yield return Film("sword_idle_" + name, 1, 5, Beside(Horse.Transform, turn, 3.8f, 1.7f, 1.5f));
            foreach (var (tilt, sprint, name) in new[] { (.35f, false, "walk"), (1f, true, "gallop") })
            {
                for (float t = 0f; t < 1.6f; t += Frame) { Steer(yaw, tilt, sprint); yield return null; }
                yield return Film("sword_" + name, 4, 4, Beside(Horse.Transform, 80f, 4.6f, 1.6f, 1.4f), () => Steer(yaw, tilt, sprint));
            }
            Halt();
            yield return Wait(1.5f);
            foreach (float side in new[] { 90f, -90f })
            {
                var e = S.Summon(ZombieType.Ordinary, S.Steed.Position + Vec2.FromYaw(S.Steed.Yaw + side) * 2.1f, S.Steed.Yaw + side + 180f);
                int blows = 0;
                System.Action<Enemy, HitReport> hit = (_, r) => blows++;
                hero.Hit += hit;
                yield return Film(side > 0f ? "sword_cut_right" : "sword_cut_left", 14, 3, Beside(Horse.Transform, side > 0f ? 50f : -50f, 4f, 1.9f, 1.4f), () => C.AttackHeld = true);
                Game.World.Camera.Watch = null;
                for (float t = 0f; t < 3f && e.Alive; t += Frame) { C.AttackHeld = true; yield return null; }
                C.AttackHeld = false;
                hero.Hit -= hit;
                Check(side > 0f ? "Рубит с седла направо" : "Рубит с седла налево", blows > 0, $"ударов дошло {blows}");
                if (e.Alive) S.HeroStrike(e, 9999f, H.Position);
                yield return Wait(.8f);
            }
            // То же глазами игрока: обычная камера, замах, касание и завершение с каждой стороны.
            foreach (float side in new[] { 90f, -90f })
            {
                Game.World.Camera.Snap(S.Steed.Yaw);
                var e = S.Summon(ZombieType.Ordinary, S.Steed.Position + Vec2.FromYaw(S.Steed.Yaw + side * 0.75f) * 2.2f, S.Steed.Yaw + side + 180f);
                yield return Wait(.4f);
                yield return Film(side > 0f ? "sword_eye_right" : "sword_eye_left", 14, 3, null, () => C.AttackHeld = true);
                C.AttackHeld = false;
                if (e.Alive) S.HeroStrike(e, 9999f, H.Position);
                yield return Wait(.8f);
            }
            C.Dismount = true;
            yield return Until(() => !hero.Riding, 6f);
            yield return Film("sword_dismount", 5, 7, Beside(Horse.Transform, 230f, 4f, 1.7f, 1.2f));
            yield return Until(() => hero.Mounted < .01f, 6f);
            Game.World.Camera.Watch = null;
            yield return Wait(.5f);
            Check("Меч ни на миг не пропал", lost.Length == 0 && seen.Contains("в руке") && seen.Contains("на поясе"), lost.Length > 0 ? lost : "был:" + seen);
            _always = always;
        }

        IEnumerator HorseFilm(Vec2 camp)
        {
            Stand(Approach(S.Steed.Position, S.Steed.Yaw, 4.5f));
            yield return Wait(1f);
            yield return Mounting("falls");
            if (!Game.Play.Hero.Riding) { Check("Герой в седле", false); yield break; }
            float yaw = -1f;
            for (int i = 0; i < 12 && yaw < 0f; i++) { var spot = camp + Vec2.FromYaw(i * 30f) * 14f; if (Map.WaterDepth(spot) > 0f) continue; Carry(spot, 0f); yield return Wait(0.6f); yaw = OpenWay(S.Steed.Position, 60f); }
            Check("Открытое место для скачки найдено", yaw >= 0f);
            S.Cycle.Restore(DayPhase.Day, S.Cycle.Day, S.Config.DayLength * 0.3f);
            yield return Wait(1.5f);
            foreach (var (tilt, sprint, name, warm, every) in new[] { (0.35f, false, "walk", 2f, 5), (0.6f, false, "trot", 1.6f, 3), (0.95f, false, "canter", 1.6f, 3), (1f, true, "gallop", 1.8f, 2) })
            {
                for (float t = 0f; t < warm; t += Frame) { Steer(yaw, tilt, sprint); yield return null; }
                Note($"  {name}: {Horse.Speed:0.0} м/с, кругов в секунду {SteedMotion.Cycles(name == "walk" ? SteedGait.Walk : name == "trot" ? SteedGait.Trot : SteedGait.Gallop, Horse.Speed):0.00}");
                yield return Film("horse_" + name, 8, every, Beside(Horse.Transform, 88f, 5.2f, 1.2f, 1.1f), () => Steer(yaw, tilt, sprint));
            }
            Halt();
            yield return Wait(2f);
            // Портреты стоящего коня днём: сбоку, под 45° спереди и сзади, морда крупно.
            foreach (var (name, turn, away, up, look) in new[] { ("side", 90f, 4.4f, 1.3f, 1.15f), ("front45", 42f, 4.2f, 1.6f, 1.2f), ("back45", 140f, 4.2f, 1.8f, 1.2f), ("head", 50f, 2.7f, 1.8f, 1.55f) })
                yield return Film("horse_" + name, 1, 40, Beside(Horse.Transform, turn, away, up, look));
            Game.World.Camera.Watch = null;
            yield return Wait(1f);
        }

        /// <summary>Дом ставится поверх травы, папоротника и кустов, и вокруг него становится чисто.</summary>
        IEnumerator Overgrown(Vec2 camp)
        {
            var def = BuildingDef.Get(BuildingType.Workbench);
            Vec2 best = camp;
            int most = -1;
            for (int a = 0; a < 360; a += 12)
                for (float r = 7f; r < 24f; r += 1.5f)
                {
                    var p = camp + Vec2.FromYaw(a) * r;
                    if (S.CheckPlacement(def, p, 0f, Map).Ok == false) continue;
                    int plants = Plants(p, 2f);
                    if (plants > most) { most = plants; best = p; }
                }
            Check("Заросшее место для стройки найдено", most > 0, $"растений вокруг {most}");
            Stand(best + new Vec2(4f, 3f));
            System.Func<(Vector3, Vector3)> view = () => ((best + new Vec2(4.2f, -3.4f)).ToWorld(Map.Elevation(best) + 2.6f), best.ToWorld(Map.Elevation(best) + 0.3f));
            yield return Film("grass_before", 1, 60, view);
            var built = Raise(BuildingType.Workbench, best, 0f);
            Check("Постройка встала поверх растений", built != null);
            yield return Film("grass_after", 1, 60, view);
            Game.World.Camera.Watch = null;
        }

        /// <summary>Сколько растений карты растёт вокруг точки.</summary>
        int Plants(Vec2 p, float radius)
        {
            var chunk = Map.Chunk(VhmpChunk.IndexEast(p.X), VhmpChunk.IndexNorth(p.Z));
            int n = 0;
            if (chunk != null) foreach (var r in chunk.Plants) if (Vec2.Distance(r.Position, p) < radius) n++;
            return n;
        }

        /// <summary>Одно дерево: пень, росток, молодое, взрослое.</summary>
        IEnumerator Sapling(Vec2 camp)
        {
            var near = new List<VhmpRecord>();
            Map.Nearby(camp, 40f, near, null);
            near.Sort((x, y) => Vec2.Distance(x.Position, camp).CompareTo(Vec2.Distance(y.Position, camp)));
            if (near.Count == 0) { Check("Дерево рядом есть", false); yield break; }
            // У самого сердца и у построек лес не отрастает нарочно: там двор. Нужно дерево подальше.
            int far = near.FindIndex(t => Vec2.Distance(t.Position, S.Heart.Position) > 14f && !S.Buildings.Exists(b => b.Footprint.Distance(t.Position) < 6f));
            var tree = near[far < 0 ? near.Count - 1 : far];
            Stand(tree.Position + new Vec2(3f, 1f));
            System.Func<(Vector3, Vector3)> view = () => ((tree.Position + new Vec2(9f, 5f)).ToWorld(Map.Elevation(tree.Position) + 3f), tree.Position.ToWorld(Map.Elevation(tree.Position) + 2.6f));
            yield return Film("tree_0_grown", 1, 40, view);
            foreach (var (step, name) in new[] { (1, "sprout"), (4, "sapling"), (11, "young"), (18, "tall") })
            {
                S.Harvest.Restore(tree.Id, HarvestState.Removed, 0f, HarvestLedger.SproutAfter + HarvestLedger.GrowTime * (step + 0.01f) / 24f, 0f, 1f, tree.Position);
                yield return Wait(2.5f);
                var (state, size) = (S.Harvest.Raw(tree.Id).state, S.Harvest.Raw(tree.Id).size);
                Check($"Дерево растёт, {name}: рост {size:0.00}", state == HarvestState.Growing && size < 1f);
                yield return Film("tree_" + step.ToString("00") + "_" + name, 1, 20, view);
            }
            Game.World.Camera.Watch = null;
        }

        IEnumerator HeroFalls(Vec2 camp)
        {
            Stand(camp + new Vec2(-5f, -4f));
            H.Yaw = 200f;
            yield return Wait(1f);
            var hero = Game.Play.Hero.Transform;
            float yaw = hero.eulerAngles.y;
            H.Health = 1f;
            S.Summon(ZombieType.Ordinary, H.Position + Vec2.FromYaw(H.Yaw) * 1.6f, H.Yaw + 180f);
            yield return Until(() => !H.Alive, 12f);
            Check("Герой упал", !H.Alive);
            yield return Film("hero_fall", 14, 3, () => (hero.position + Quaternion.Euler(0f, yaw + 80f, 0f) * new Vector3(0f, 1.3f, 3.6f), hero.position + Vector3.up * 0.6f));
        }
    }
}
