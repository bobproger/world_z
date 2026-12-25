using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Стрельба на настоящей сборке, ключ -kotdHome -kotdBow: натяжение на ходу, приближение, крестик на теле и на голове,
    /// смена оружия с пояса, баллиста сама и руками героя.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator BowStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            var eye = Game.World.Camera;
            var hero = Game.Play.Hero;
            var shots = new List<ArmoryShot>();
            S.ArmoryLaunched += shots.Add;
            int landed = 0;
            bool headed = false;
            Game.Play.ArrowLanded += (killed, head) => { landed++; headed |= head; };
            S.Bag.Add(ItemId.Bow, 1); S.Bag.Add(ItemId.Crossbow, 1);
            S.Bag.Add(ItemId.Arrow, 40); S.Bag.Add(ItemId.Bolt, 20);

            float Side() => eye.Camera.WorldToViewportPoint(hero.Transform.position + Vector3.up * 1.2f).x;
            // Ведёт камеру так, чтобы крестик лёг на точку: то же, что делает палец.
            void Lead(Vector3 at)
            {
                var want = at - eye.Sight.origin;
                eye.Yaw += Angles.Delta(Mathf.Atan2(eye.Sight.direction.x, eye.Sight.direction.z) * Mathf.Rad2Deg, Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg);
                float now = Mathf.Asin(eye.Sight.direction.normalized.y), then = Mathf.Asin(want.normalized.y);
                eye.Pitch -= (then - now) * Mathf.Rad2Deg;
            }
            IEnumerator Hold(float time, System.Func<Vector3> at = null)
            {
                C.Attack = C.AttackHeld = true;
                yield return null;
                C.Attack = false;
                for (float t = 0f; t < time; t += Frame) { C.AttackHeld = true; if (at != null) Lead(at()); yield return null; }
            }
            IEnumerator Let()
            {
                C.AttackHeld = false; C.AttackReleased = true;
                yield return null;
                C.AttackReleased = false;
                yield return Wait(0.9f);
            }

            Stand(camp + new Vec2(-4f, -3f));
            H.Yaw = 200f;
            eye.Snap(H.Yaw);
            eye.Pitch = 6f;
            Game.Play.Arm(ItemId.Bow);
            yield return Wait(1f);
            Check("Лук взят с пояса", S.Hero.Tool == ItemId.Bow && hero.Ranged == ItemId.Bow);
            yield return Shot("bow_ready");
            float wide = eye.Camera.fieldOfView, back = Vector3.Distance(eye.Camera.transform.position, hero.Transform.position + Vector3.up * 1.4f);
            yield return Hold(0.3f);
            yield return Shot("bow_half");
            yield return Hold(1.1f);
            float near = Vector3.Distance(eye.Camera.transform.position, hero.Transform.position + Vector3.up * 1.4f);
            Check("Зажал — камера приблизилась", hero.Aiming && eye.Camera.fieldOfView < wide - 8f && near < back - .1f, $"угол {wide:0} → {eye.Camera.fieldOfView:0}, {back:0.0} → {near:0.0} м");
            Check("Герой слева от крестика", Side() > 0.12f && Side() < 0.45f, $"{Side():0.00} ширины экрана");
            yield return Shot("bow_full");
            foreach (var (stick, name) in new[] { (new Vector2(-1f, 0f), "left"), (new Vector2(1f, 0f), "right"), (new Vector2(0f, 1f), "forward"), (new Vector2(0f, -1f), "back") })
            {
                var was = H.Position;
                float yaw = eye.Yaw;
                C.Move = stick;
                yield return Hold(1f);
                yield return Shot("bow_walk_" + name);
                var course = (H.Position - was);
                Halt();
                float turn = Mathf.Abs(Angles.Delta(yaw + Mathf.Atan2(stick.x, stick.y) * Mathf.Rad2Deg, course.Yaw));
                Check($"Идёт с натянутым луком: {name}", hero.Aiming && course.Length > 1f && turn < 30f, $"{course.Length:0.0} м, в сторону {turn:0}°");
            }
            eye.Watch = () => ((H.Position + Vec2.FromYaw(H.Yaw + 75f) * 3.2f).ToWorld(H.Elevation + 1.5f), H.Position.ToWorld(H.Elevation + 1.1f));
            yield return Hold(0.5f);
            yield return Shot("bow_pose_side");
            eye.Watch = () => ((H.Position + Vec2.FromYaw(H.Yaw + 8f) * 3.4f).ToWorld(H.Elevation + 1.5f), H.Position.ToWorld(H.Elevation + 1.1f));
            yield return Hold(0.4f);
            yield return Shot("bow_pose_front");
            eye.Watch = null;
            int before = shots.Count;
            yield return Let();
            Check("Отпустил — стрела вылетела", shots.Count == before + 1, $"{shots.Count - before}");

            // Короткое касание тоже стреляет, но слабее.
            before = shots.Count;
            yield return Hold(0.05f);
            yield return Let();
            Check("Короткое касание — слабый выстрел", shots.Count == before + 1, $"{shots.Count - before}");

            // Стрела и болт вблизи: в полёте и в стволе.
            var trees = new List<VhmpRecord>();
            Map.Nearby(H.Position, 42f, trees, null);
            trees.Sort((a, b) => Vec2.Distance(a.Position, H.Position).CompareTo(Vec2.Distance(b.Position, H.Position)));
            var fx = Game.World.Effects;
            foreach (var weapon in new[] { ItemId.Bow, ItemId.Crossbow })
            {
                if (trees.Count == 0) break;
                Vector3 bark = trees[0].Position.ToWorld(Map.Elevation(trees[0].Position) + 1.4f), start = H.Position.ToWorld(H.Elevation + 1.5f);
                if (Physics.Linecast(start, bark, out var hit, Layers.SolidMask, QueryTriggerInteraction.Ignore)) bark = hit.point;
                var side = Vector3.Cross(Vector3.up, (bark - start).normalized);
                fx.Arrow(start, bark, 2.5f, weapon);
                yield return Film("arrow_" + weapon + "_fly", 3, 6, () => (fx.LastArrow.position + side * 1.1f + Vector3.up * 0.25f, fx.LastArrow.position + fx.LastArrow.forward * 0.35f));
                yield return Wait(3f);
                yield return Film("arrow_" + weapon + "_stuck", 1, 10, () => (fx.LastArrow.position + side * 1.0f + Vector3.up * 0.3f, fx.LastArrow.position + fx.LastArrow.forward * 0.4f));
            }
            eye.Watch = null;

            // Настоящий выстрел в дальнее дерево: стволы дальше пятнадцати метров коллайдеров не имеют, но стрелу ловят.
            Vec2 stand = H.Position;
            int far = trees.FindIndex(t => Vec2.Distance(t.Position, stand) > 18f && Game.World.Effects.Trunks.Free(stand, H.Elevation + 1.3f, t.Position, Map.Elevation(t.Position) + 1.5f) > 0.9f
                && !Physics.Linecast(stand.ToWorld(H.Elevation + 1.3f), t.Position.ToWorld(Map.Elevation(t.Position) + 1.5f), Layers.SolidMask, QueryTriggerInteraction.Ignore));
            if (far >= 0)
            {
                var oak = trees[far];
                yield return Hold(1.6f, () => oak.Position.ToWorld(Map.Elevation(oak.Position) + 1.5f));
                before = shots.Count;
                yield return Let();
                float gap = shots.Count > before ? Vec2.Distance(shots[before].To, oak.Position) : 99f;
                Check("Стрела осталась в дальнем дереве", gap < 1.2f && fx.LastArrow.gameObject.activeSelf, $"до дерева {Vec2.Distance(oak.Position, stand):0} м, от ствола {gap:0.00} м");
                var across = Vec2.FromYaw((oak.Position - stand).Yaw + 90f).ToWorld(0f);
                yield return Film("arrow_far_tree", 1, 10, () => (fx.LastArrow.position + across * 1.3f + Vector3.up * 0.3f, fx.LastArrow.position + fx.LastArrow.forward * 0.4f));
                eye.Watch = null;
            }
            else Note("  дальнего дерева на открытой линии нет");

            // Мертвецы стоят на своих местах, чтобы проверялся прицел, а не их бег.
            Dusk(2f);
            yield return Until(() => S.Enemies.Count >= 3, 40f);
            Check("Мертвецы вышли", S.Enemies.Count >= 3, S.Enemies.Count.ToString());
            Stand(camp + new Vec2(-4f, -3f));
            var spots = new Dictionary<int, Vec2>();
            // Ни стрелку, ни камере за его плечом ствол не мешает.
            bool Open(Vec2 a, Vec2 b) => Game.World.Effects.Trunks.Free(a, H.Elevation + 1.5f, b, Map.Elevation(b) + 1.2f) >= 1f;
            Vec2 Clear(float away, float from)
            {
                for (int k = 0; k < 36; k++)
                {
                    var p = H.Position + Vec2.FromYaw(from + (k % 2 == 0 ? k : -k) * 3f) * away;
                    if (!Physics.Linecast(H.Position.ToWorld(H.Elevation + 1.3f), p.ToWorld(Map.Elevation(p) + 1.2f), Layers.SolidMask, QueryTriggerInteraction.Ignore)
                        && Open(H.Position, p) && Open(H.Position + Vec2.FromYaw((p - H.Position).Yaw + 90f) * 0.9f, p)) return p;
                }
                return H.Position + Vec2.FromYaw(from) * away;
            }
            int placed = 0;
            bool posed = false;
            foreach (var e in S.Enemies) if (placed < 3) { spots[e.Id] = Clear(new[] { 9f, 17f, 27f }[placed], 200f + placed * 40f); placed++; }
            _always = () =>
            {
                H.Health = 100f; H.Stamina = 100f;
                foreach (var e in S.Enemies)
                    if (spots.TryGetValue(e.Id, out var p)) { e.Position = p; e.Elevation = Map.Elevation(p); }
                    else if (Vec2.Distance(e.Position, H.Position) < 30f) e.Position = H.Position + (e.Position - H.Position).Normalized * 30f;
            };
            yield return Wait(0.4f);
            foreach (var id in new List<int>(spots.Keys))
            {
                Enemy Target() { foreach (var e in S.Enemies) if (e.Id == id && e.Alive) return e; return null; }
                var foe = Target();
                if (foe == null) continue;
                float away = Vec2.Distance(foe.Position, H.Position), had = foe.Health;
                landed = 0;
                yield return Hold(1f, () => foe.Position.ToWorld(foe.Elevation + foe.Def.Height * .55f));
                bool mark = hero.OnMark;
                yield return Shot($"bow_mark_{away:0}m");
                yield return Let();
                Check($"Попал в тело с {away:0} м", mark && foe.Health < had && landed == 1, $"крестик {mark}, урон {had - foe.Health:0}, отметка {landed}");
            }
            foreach (var id in new List<int>(spots.Keys))
            {
                Enemy foe = null;
                foreach (var e in S.Enemies) if (e.Id == id && e.Alive) foe = e;
                if (foe == null) continue;
                foe.Health = foe.Def.Health;
                Game.Play.Arm(ItemId.Crossbow);
                if (!posed)
                {
                    posed = true;
                    IEnumerator Look(string name, float side, float away)
                    {
                        eye.Watch = () => ((H.Position + Vec2.FromYaw(H.Yaw + side) * away).ToWorld(H.Elevation + 1.5f), H.Position.ToWorld(H.Elevation + 1.15f));
                        yield return Hold(0.12f);
                        yield return Shot(name);
                    }
                    eye.Watch = () => ((H.Position + Vec2.FromYaw(H.Yaw + 40f) * 2.6f).ToWorld(H.Elevation + 1.5f), H.Position.ToWorld(H.Elevation + 1.15f));
                    yield return Wait(0.6f);
                    yield return Shot("crossbow_ready");
                    yield return Look("crossbow_span", 60f, 2.6f);
                    yield return Hold(1.2f);
                    yield return Look("crossbow_side", 80f, 2.6f);
                    yield return Look("crossbow_left", -70f, 2.6f);
                    yield return Look("crossbow_front", 12f, 2.8f);
                    eye.Watch = null;
                    yield return Let();
                }
                yield return Wait(0.5f);
                headed = false;
                yield return Hold(1.3f, () => foe.Position.ToWorld(foe.Elevation + foe.Def.Height * .93f));
                bool head = hero.OnHead;
                yield return Shot("crossbow_head");
                yield return Let();
                Check("Арбалет: в голову", head && headed && foe.Health < foe.Def.Health, $"крестик {head}, урон {foe.Def.Health - foe.Health:0} из {foe.Def.Health:0}");
                break;
            }
            Game.Play.Arm(ItemId.None);
            yield return Wait(0.6f);
            C.Attack = true;
            yield return null;
            C.Attack = false;
            Check("Меч снова в руке", hero.Ranged == ItemId.None && !hero.Aiming);
            yield return Wait(0.3f);
            yield return Shot("belt_sword");

            // Баллиста у пустого места: стреляет сама, а за рычагом — герой.
            Building ballista = null;
            for (int k = 0; k < 24 && ballista == null; k++) ballista = S.Build(BuildingDef.Get(BuildingType.Ballista), camp + Vec2.FromYaw(200f + k * 15f) * 7f, 20f + k * 15f, Map, out _);
            Check("Баллиста стоит", ballista != null);
            if (ballista != null)
            {
                var ahead = ballista.Position + Vec2.FromYaw(ballista.Yaw + 180f) * 17f;
                Stand(camp + new Vec2(0f, 4f));
                foreach (var id in new List<int>(spots.Keys)) spots[id] = ahead + new Vec2(id % 3, id % 2);
                foreach (var e in S.Enemies) if (!spots.ContainsKey(e.Id)) { spots[e.Id] = ahead + new Vec2(-1.5f, 1f); break; }
                foreach (var e in S.Enemies) e.Health = 900f;
                before = shots.Count;
                eye.Watch = () => ((ballista.Position + Vec2.FromYaw(ballista.Yaw + 50f) * 6f).ToWorld(ballista.Elevation + 3f), (ballista.Position + Vec2.FromYaw(ballista.Yaw + 180f) * 3f).ToWorld(ballista.Elevation + 1f));
                yield return Until(() => shots.Count > before && shots[shots.Count - 1].Siege, 12f);
                yield return Shot("ballista_alone");
                float first = Time.time;
                int was = shots.Count;
                yield return Until(() => shots.Count > was, 10f);
                Check("Баллиста стреляет сама", shots.Count > was, $"следующий болт через {Time.time - first:0.0} с");
                eye.Watch = null;
                yield return Man(ballista, "ballista_manned");
                before = shots.Count;
                Enemy foe = null;
                foreach (var e in S.Enemies) if (e.Alive && spots.ContainsKey(e.Id)) foe = e;
                float had = foe != null ? foe.Health : 0f;
                yield return Hold(1.6f, foe == null ? null : () => foe.Position.ToWorld(foe.Elevation + foe.Def.Height * .6f));
                yield return Shot("ballista_aim");
                Check("За рычагом сама не стреляет", shots.Count == before, $"{shots.Count - before}");
                yield return Let();
                Check("Выстрел героя из баллисты", shots.Count == before + 1 && foe != null && foe.Health < had, $"урон {had - (foe?.Health ?? 0f):0}");
                yield return Leave(ballista);
            }
            _always = null;
        }
    }
}
