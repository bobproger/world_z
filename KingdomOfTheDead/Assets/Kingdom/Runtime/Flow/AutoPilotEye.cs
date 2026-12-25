using System.Collections;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Камера за плечом на настоящей сборке, ключ -kotdHome -kotdEye: герой в нижней половине экрана, середина открыта — в поле, на бегу,
    /// у стены, в доме, в толпе, с луком, в стройке, верхом и когда герой пал.
    /// </summary>
    public sealed partial class AutoPilot
    {
        /// <summary>Где на экране герой: макушка и низ по высоте (0 — нижний край), середина и ближний к прицелу бок по ширине.</summary>
        (float Top, float Feet, float X, float Edge) Framing()
        {
            var cam = Game.World.Camera.Camera;
            var feet = Game.Play.Hero.Position;
            var right = cam.transform.right;
            return (cam.WorldToViewportPoint(feet + Vector3.up * 1.84f).y, cam.WorldToViewportPoint(feet).y,
                cam.WorldToViewportPoint(feet + Vector3.up * 1.2f).x, cam.WorldToViewportPoint(feet + Vector3.up * 1.35f + right * 0.34f).x);
        }

        IEnumerator EyeStory(Vec2 camp)
        {
            var eye = Game.World.Camera;
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            string Say() { var f = Framing(); return $"макушка {f.Top:P0}, стопы {f.Feet:P0}, середина {f.X:P0}, правый бок {f.Edge:P0}, до камеры {Vector3.Distance(eye.Camera.transform.position, Game.Play.Hero.Position + Vector3.up * 1.5f):0.0} м"; }

            if (!Corridor(camp, 14f, out var field, out float along)) { field = camp + new Vec2(0f, 9f); along = 0f; }
            var start = field - Vec2.FromYaw(along) * 6f;
            foreach (var (walk, name) in new[] { (3.85f, "was"), (2.9f, "middle"), (2.4f, "240"), (OrbitCamera.CloseWalk, "close") })
            {
                Stand(start); H.Yaw = along; eye.Snap(along); eye.Walk(walk);
                yield return Wait(1f);
                yield return Shot("eye_" + name);
                Note($"  {name}: {Say()}");
            }
            var now = Framing();
            Check("Герой занимает около половины экрана снизу", now.Top > .44f && now.Top < .62f && now.Feet < .02f, Say());
            Check("Середина экрана открыта", now.Edge < .475f, Say());

            float low = 1f, high = 0f;
            for (float t = 0f; t < 1.6f; t += Frame) { Steer(along, 1f, true); yield return null; if (t > .5f) { var f = Framing(); low = Mathf.Min(low, f.Top); high = Mathf.Max(high, f.Top); } }
            yield return Shot("eye_run");
            Halt();
            Check("На бегу герой не прыгает по экрану", high - low < .08f, $"макушка от {low:P0} до {high:P0}");
            foreach (var (pitch, name) in new[] { (-20f, "up"), (45f, "down") }) { eye.Pitch = pitch; yield return Wait(.6f); yield return Shot("eye_" + name); Note($"  {name}: {Say()}"); }

            // Толпа: камера чуть отходит, чтобы видеть тех, кто сбоку.
            Stand(field); H.Yaw = along; eye.Snap(along);
            yield return Wait(.6f);
            float calm = Vector3.Distance(eye.Camera.transform.position, Game.Play.Hero.Position);
            var foes = new System.Collections.Generic.List<Enemy>();
            foreach (float turn in new[] { -35f, 15f, 75f }) foes.Add(S.Summon(ZombieType.Ordinary, field + Vec2.FromYaw(along + turn) * 4f, along + turn + 180f));
            yield return Wait(1.6f);
            float busy = Vector3.Distance(eye.Camera.transform.position, Game.Play.Hero.Position);
            Check("В толпе камера отходит", busy > calm + .3f, $"{calm:0.0} → {busy:0.0} м");
            yield return Shot("eye_fight");
            C.AttackHeld = true; C.Attack = true; yield return null; C.Attack = false;
            yield return Wait(.35f);
            yield return Shot("eye_strike");
            C.AttackHeld = false;
            foreach (var e in foes) if (e.Alive) S.HeroStrike(e, 9999f, H.Position);

            S.Bag.Add(ItemId.Bow, 1); S.Bag.Add(ItemId.Arrow, 20);
            yield return Wait(.3f);
            Game.Play.Arm(ItemId.Bow);
            Stand(start); H.Yaw = along; eye.Snap(along); eye.Pitch = 5f;
            yield return Wait(1f);
            C.Attack = true; C.AttackHeld = true; yield return null; C.Attack = false;
            for (float t = 0f; t < 1.5f; t += Frame) { C.AttackHeld = true; yield return null; }
            yield return Shot("eye_bow");
            Check("С луком середина открыта", Game.Play.Hero.Aiming && Framing().Edge < .46f, Say());
            C.AttackHeld = false; C.AttackCancelled = true; yield return null; C.AttackCancelled = false;

            var hut = Put(BuildingType.Hut, camp, 9f, 200f);
            Check("Хижина стоит", hut != null);
            if (hut != null)
            {
                var outward = Vec2.FromYaw(hut.Yaw);
                Stand(hut.Door + outward * 1.2f); H.Yaw = hut.Yaw; eye.Snap(hut.Yaw);
                yield return Wait(1f);
                yield return Shot("eye_wall");
                Note($"  спиной к стене: {Say()}");
                Stand(HutRoom.Place(hut, new Vec2(0f, .6f))); H.Yaw = hut.Yaw + 180f; eye.Snap(hut.Yaw + 180f);
                yield return Wait(1.6f);
                yield return Shot("eye_room");
                Note($"  в доме: {Say()}");
                eye.Yaw = hut.Yaw + 90f; yield return Wait(1.2f); yield return Shot("eye_room_side");
            }

            Stand(Approach(S.Steed.Position, S.Steed.Yaw, 4.5f));
            yield return Wait(1f);
            yield return Mounting("eye");
            if (Game.Play.Hero.Riding)
            {
                float yaw = -1f;
                for (int i = 0; i < 12 && yaw < 0f; i++) { var spot = camp + Vec2.FromYaw(i * 30f) * 14f; if (Map.WaterDepth(spot) > 0f) continue; Carry(spot, 0f); yield return Wait(.6f); yaw = OpenWay(S.Steed.Position, 40f); }
                eye.Snap(yaw);
                yield return Wait(1f);
                yield return Shot("eye_saddle");
                for (float t = 0f; t < 1.6f; t += Frame) { Steer(yaw, 1f, true); yield return null; }
                yield return Shot("eye_gallop");
                Halt();
                var ride = Framing();
                Check("Всадник не закрывает середину", ride.Edge < .5f && ride.Feet > -.2f, Say());
            }
            else Check("Герой в седле", false);
            _always = null;
            C.Dismount = true;
            yield return Until(() => !Game.Play.Hero.Riding && Game.Play.Hero.Mounted < .01f, 8f);
            H.Health = 1f;
            S.Summon(ZombieType.Ordinary, H.Position + Vec2.FromYaw(H.Yaw) * 1.6f, H.Yaw + 180f);
            yield return Until(() => !H.Alive, 14f);
            yield return Wait(1.3f);
            var body = Framing();
            Check("Павшего героя видно", !H.Alive && body.Feet > .02f && body.Feet < .5f, Say());
            yield return Shot("eye_down");
        }
    }
}
