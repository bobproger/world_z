using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Вид поселения на настоящей сборке, ключ -kotdHome -kotdLook: обнесённый стеной двор со знамёнами днём и с факелами ночью,
    /// на каких кадрах это держится и не мешает ли убранство ходить.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator LookStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            // Самое ровное место вокруг: двор квадратный, стены встают звено к звену.
            const float half = 10.5f;
            var made = new List<Building>();
            int asked = 0;
            Building Set(BuildingType type, float x, float z, float yaw, int level)
            {
                asked++;
                Stand(camp + new Vec2(x, z) + Vec2.FromYaw(yaw) * 5f);
                var b = Raise(type, camp + new Vec2(x, z), yaw);
                if (b == null) return null;
                made.Add(b);
                Promote(b, level);
                return b;
            }
            // Чертежи для высших уровней лежат по острову: здесь смотрим только на вид, поэтому стройка идёт без них.
            S.Config.Endless = true;
            Check("Сердце улучшено", Promote(S.Heart, 5), $"уровень {S.Heart.Level}");
            for (int side = 0; side < 4; side++)
            {
                float yaw = side * 90f;
                var face = Vec2.FromYaw(yaw);
                var along = Vec2.FromYaw(yaw + 90f);
                for (int i = -3; i <= 3; i++)
                {
                    var at = face * half + along * (i * 3f);
                    if (i == 0 && side < 2) Set(BuildingType.Gate, at.X, at.Z, yaw, 3);
                    else Set(BuildingType.Palisade, at.X, at.Z, yaw, side == 1 ? 3 : side == 2 ? 4 : 5);
                }
                var corner = face * (half + 2.2f) + along * (half + 2.2f);
                Set(BuildingType.Tower, corner.X, corner.Z, yaw, side == 0 ? 1 : side == 3 ? 3 : 2);
            }
            var hut = Set(BuildingType.Hut, -5.5f, -5f, 0f, 3);
            Set(BuildingType.Storage, 5.4f, -4.4f, 0f, 2);
            S.Config.Endless = false;
            Check("Двор построен", made.Count > asked * 0.7f, $"{made.Count} из {asked}");
            Stand(camp + new Vec2(0f, 6f));
            yield return Wait(2f);

            var eye = Game.World.Camera;
            (Vector3, Vector3) View(float yaw, float far, float up, float aim = 2f)
            {
                var from = camp + Vec2.FromYaw(yaw) * far;
                return (from.ToWorld(Map.Elevation(from) + up), camp.ToWorld(S.Heart.Elevation + aim));
            }
            IEnumerator Look(string name)
            {
                eye.Watch = () => View(24f, 27f, 8f);
                yield return Wait(0.8f);
                yield return Shot("look_front_" + name);
                eye.Watch = () => View(-140f, 27f, 9f);
                yield return Wait(0.8f);
                yield return Shot("look_back_" + name);
                eye.Watch = () => View(32f, 6.5f, 2.3f, 1.9f);
                yield return Wait(0.8f);
                yield return Shot("look_heart_" + name);
                var gate = made.First(b => b.Def.Type == BuildingType.Gate);
                eye.Watch = () => ((gate.Position + Vec2.FromYaw(gate.Yaw + 18f) * 7f).ToWorld(gate.Elevation + 1.8f), gate.Position.ToWorld(gate.Elevation + 2.2f));
                yield return Wait(0.8f);
                yield return Shot("look_gate_" + name);
                var tower = made.LastOrDefault(b => b.Def.Type == BuildingType.Tower && b.Level == 3) ?? made.Last(b => b.Def.Type == BuildingType.Tower);
                eye.Watch = () => ((tower.Position + Vec2.FromYaw(tower.Yaw + 145f) * 9.5f).ToWorld(tower.Elevation + 3.2f), tower.Position.ToWorld(tower.Elevation + 4.4f));
                yield return Wait(0.8f);
                yield return Shot("look_tower_" + name);
                if (hut != null)
                {
                    eye.Watch = () => ((hut.Position + Vec2.FromYaw(hut.Yaw - 20f) * 8.5f).ToWorld(hut.Elevation + 2f), hut.Position.ToWorld(hut.Elevation + 1.9f));
                    yield return Wait(0.8f);
                    yield return Shot("look_hut_" + name);
                }
                eye.Watch = null;
            }
            IEnumerator Pace(string name)
            {
                eye.Watch = () => View(24f, 27f, 8f);
                yield return Wait(1f);
                _frames.Clear();
                yield return Wait(5f);
                Speed(name);
                eye.Watch = null;
            }
            yield return Look("day");
            yield return Pace("двор днём");

            S.Cycle.SkipTo(4f);
            yield return Until(() => S.Cycle.Phase == DayPhase.Night, 20f);
            yield return Wait(4f);
            Check("Факелы горят", Game.Play.Settlement.Torch.HasValue);
            foreach (var e in S.Enemies) e.Health = Mathf.Min(e.Health, 1f);
            yield return Look("night");
            yield return Pace("двор ночью");

            // Сквозь ворота герой проходит, как и раньше.
            var pass = made.First(b => b.Def.Type == BuildingType.Gate);
            var into = Vec2.FromYaw(pass.Yaw);
            pass.DoorOpen = true;
            Stand(pass.Position + into * 3f);
            H.Yaw = pass.Yaw + 180f;
            eye.Snap(H.Yaw);
            yield return Wait(0.8f);
            C.Move = new Vector2(0f, 1f);
            yield return Wait(2.2f);
            Halt();
            Check("Через ворота с факелами проходят", Vec2.Dot(H.Position - pass.Position, into) < -1f, $"прошёл до {Vec2.Dot(H.Position - pass.Position, into):0.0} м");
            _always = null;
        }
    }
}
