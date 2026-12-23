using System.Collections;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Речка вброд и вплавь, карточка постройки: улучшить, переставить, снести. Ключ -kotdBuild.</summary>
    public sealed partial class AutoPilot
    {
        IEnumerator BuildStory()
        {
            yield return Until(() => Game.InMenu, 240f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 120f);
            S.Config.Refugees = false;
            var camp = Map.Camps[0].Position;
            foreach (var (item, count) in new[] { (ItemId.Wood, 150), (ItemId.Stone, 80), (ItemId.Iron, 12), (ItemId.Cloth, 6) }) S.Bag.Add(item, count);
            Stand(camp + new Vec2(3f, 0f));
            S.Build(BuildingDef.Get(BuildingType.Heart), camp, 0f, Map, out var placed);
            Check("Сердце стоит", S.Heart != null, placed.Message ?? "");
            yield return Cards(camp);
            yield return River(camp);
        }

        /// <summary>Свободное место для постройки вокруг сердца.</summary>
        Building Put(BuildingType type, Vec2 camp, float distance, float from)
        {
            for (int k = 0; k < 24; k++)
                for (int far = 0; far < 5; far++)
                {
                    float yaw = from + k * 15f;
                    var b = S.Build(BuildingDef.Get(type), camp + Vec2.FromYaw(yaw) * (distance + far * 0.7f), yaw, Map, out _);
                    if (b != null) return b;
                }
            return null;
        }

        IEnumerator Cards(Vec2 camp)
        {
            var wall = Put(BuildingType.Palisade, camp, 6f, 0f);
            var chest = Put(BuildingType.Chest, camp, 4f, 120f);
            Check("Стена и сундук стоят", wall != null && chest != null);
            if (wall == null || chest == null) yield break;
            // Кнопка рядом с постройкой.
            Stand(wall.Position + (camp - wall.Position).Normalized * 1.6f);
            H.Yaw = (wall.Position - H.Position).Yaw;
            Game.World.Camera.Snap(H.Yaw);
            yield return Until(() => Game.Play.Own == wall, 3f);
            Check("Рядом со стеной есть кнопка управления", Game.Play.Own == wall);
            yield return Shot("manage_button");
            // Нажатие пальцем прямо на стену.
            Stand(wall.Position + (camp - wall.Position).Normalized * 5f);
            H.Yaw = (wall.Position - H.Position).Yaw;
            Game.World.Camera.Snap(H.Yaw + 20f);
            yield return Wait(0.6f);
            var screen = Game.World.Camera.Camera.WorldToScreenPoint(wall.Position.ToWorld(wall.Elevation + 1.4f));
            Game.Play.Tap(screen);
            yield return null;
            Check("Нажатие на стену открывает её карточку", Game.Top is BuildingScreen card && card.Building == wall, $"открыт {(Game.Top != null ? Game.Top.GetType().Name : "никакой")}, экран {screen.x:0}×{screen.y:0}");
            yield return Shot("card_wall");
            if (Game.Top is BuildingScreen opened)
            {
                yield return Press(opened, "Улучшить до уровня 2");
                Check("Стена улучшена из карточки", wall.Level == 2, "уровень " + wall.Level);
                yield return Shot("card_wall_2");
                yield return Press(opened, "Переставить");
                Check("Карточка закрылась, постройку несут", Game.Top == null && Game.Play.Build.Moving == wall);
            }
            if (Game.Play.Build.Moving == wall)
            {
                var was = wall.Position;
                for (int a = 0; a < 24; a++)
                {
                    var spot = camp + Vec2.FromYaw(a * 15f + 40f) * 8f;
                    if (Vec2.Distance(spot, was) < 4f || !S.CheckMove(wall, spot, a * 15f + 40f, Map).Ok) continue;
                    Game.Play.Build.Override = spot;
                    Game.Play.Build.Yaw = a * 15f + 40f;
                    break;
                }
                yield return Wait(0.5f);
                yield return Shot("moving");
                bool moved = Game.Play.Build.Confirm(out string problem);
                Game.Play.Build.Override = null;
                yield return Wait(0.8f);
                Check("Стена переставлена с уровнем", moved && wall.Level == 2 && Vec2.Distance(wall.Position, was) > 3f, problem ?? $"{Vec2.Distance(wall.Position, was):0.0} м");
                var hit = Physics.CheckBox(was.ToWorld(wall.Elevation + 1f), new Vector3(0.6f, 0.4f, 0.1f), Quaternion.identity, 1 << Layers.Buildings);
                Check("На старом месте пусто", !hit);
                Stand(wall.Position + (camp - wall.Position).Normalized * 4f);
                Game.World.Camera.Snap((wall.Position - H.Position).Yaw);
                yield return Wait(0.5f);
                yield return Shot("moved");
            }
            // Сундук с вещами: снос с подтверждением возвращает вещи.
            chest.Storage.Add(ItemId.Crystal, 2);
            Stand(chest.Position + (chest.Position - camp).Normalized * 2f);
            H.Yaw = (chest.Position - H.Position).Yaw;
            Game.World.Camera.Snap(H.Yaw);
            yield return Until(() => Game.Play.Own == chest, 3f);
            Game.Play.Manage();
            yield return null;
            yield return Shot("card_chest");
            if (Game.Top is BuildingScreen box)
            {
                yield return Press(box, "Снести");
                Check("Первое нажатие только спрашивает", chest.IsAlive);
                yield return Press(box, "Точно");
                yield return Wait(0.5f);
                Check("Сундук снесён, вещи у героя", !chest.IsAlive && S.Bag.Count(ItemId.Crystal) >= 2 && Game.Top == null, $"кристаллов {S.Bag.Count(ItemId.Crystal)}");
            }
            else Check("Карточка сундука открылась", false);
        }

        /// <summary>Нажимает кнопку экрана по началу её надписи: так же, как палец.</summary>
        IEnumerator Press(BuildingScreen screen, string label)
        {
            foreach (var b in screen.Buttons)
            {
                var text = UiKit.TextOf(b);
                if (text == null || !text.text.StartsWith(label, System.StringComparison.Ordinal) || !b.gameObject.activeInHierarchy) continue;
                if (!b.interactable) { Check("Кнопка «" + label + "» доступна", false, text.text); yield break; }
                b.onClick.Invoke();
                yield return null;
                yield break;
            }
            Check("Кнопка «" + label + "» есть", false);
        }

        /// <summary>Самое глубокое место ручья поблизости и направление поперёк него.</summary>
        bool Ford(Vec2 camp, out Vec2 bank, out float yaw, out float width)
        {
            bank = default; yaw = width = 0f;
            float best = float.MaxValue;
            for (float x = -160f; x <= 160f; x += 4f)
                for (float z = -160f; z <= 160f; z += 4f)
                {
                    var p = camp + new Vec2(x, z);
                    if (Map.WaterDepth(p) < 1.45f || !Map.IsFreshWater(p) || p.Length > 700f) continue;
                    for (int a = 0; a < 180; a += 15)
                    {
                        var d = Vec2.FromYaw(a);
                        float from = 0f, to = 0f;
                        while (from < 16f && Map.WaterDepth(p - d * from) > 0f) from += 0.5f;
                        while (to < 16f && Map.WaterDepth(p + d * to) > 0f) to += 0.5f;
                        if (from >= 16f || to >= 16f) continue;
                        Vec2 a1 = p - d * (from + 3f), b1 = p + d * (to + 3f);
                        float score = from + to + Vec2.Distance(p, camp) * 0.05f;
                        if (score >= best || !Free(a1, b1)) continue;
                        best = score; bank = a1; yaw = a; width = from + to;
                    }
                }
            return best < float.MaxValue;
        }

        /// <summary>Переносит коня вместе с всадником: ехать через весь остров в проверке незачем.</summary>
        void Carry(Vec2 to, float yaw)
        {
            var body = Horse.Transform.GetComponent<CharacterController>();
            body.enabled = false;
            Horse.Transform.position = to.ToWorld(Map.Elevation(to) + 0.05f);
            body.enabled = true;
            S.Steed.Yaw = yaw;
            S.Steed.Carry(to, Map.Elevation(to));
        }

        /// <summary>Куда отсюда можно скакать, не упираясь в дома, деревья и воду.</summary>
        float OpenWay(Vec2 from, float length)
        {
            for (int a = 0; a < 360; a += 10)
            {
                var d = Vec2.FromYaw(a);
                bool ok = true;
                for (float t = 1f; t <= length && ok; t += 1f) { var p = from + d * t; ok = Map.WaterDepth(p) <= 0f && Mathf.Abs(Map.Elevation(p) - Map.Elevation(p - d)) < 0.6f && !Physics.CheckSphere(p.ToWorld(Map.Elevation(p) + 1.4f), 1f, Layers.BarrierMask); }
                if (ok) return a;
            }
            return -1f;
        }

        bool Free(Vec2 a, Vec2 b)
        {
            foreach (var h in Map.Village) if (h.Footprint.Distance(a) < 3f || h.Footprint.Distance(b) < 3f) return false;
            foreach (var p in Map.Props) if (MapData.SolidRadius(p.Model) > 0f && (Vec2.Distance(p.Position, a) < 3f || Vec2.Distance(p.Position, b) < 3f)) return false;
            return Mathf.Abs(Map.Elevation(a) - Map.Elevation(b)) < 2.5f;
        }

        IEnumerator River(Vec2 camp)
        {
            if (!Ford(camp, out var bank, out float yaw, out float width)) { Check("Глубокое место на речке найдено", false); yield break; }
            Note($"Речка: {bank.X:0}, {bank.Z:0}, поперёк {yaw:0}°, ширина {width:0} м, до поселения {Vec2.Distance(bank, camp):0} м");
            foreach (bool riding in new[] { false, true })
            {
                string who = riding ? "Верхом" : "Пешком";
                if (riding)
                {
                    // Садится там, где конь пасётся, а к речке их переносит сценарий.
                    Stand(Approach(S.Steed.Position, S.Steed.Yaw, 4.5f));
                    yield return Wait(1f);
                    yield return Mounting("у речки");
                    if (!Game.Play.Hero.Riding) { Check("Верхом через речку", false, "не сел"); yield break; }
                    Carry(bank, yaw);
                }
                else Stand(bank);
                H.Yaw = yaw;
                Game.World.Camera.Snap(yaw);
                yield return Wait(2f);
                Vec2 At() => riding ? S.Steed.Position : H.Position;
                float High() => riding ? S.Steed.Elevation : H.Elevation;
                var start = At();
                float deepest = 0f, sunk = 0f, time = 0f, force = H.Stamina;
                bool shot = false, over = false;
                for (; time < 40f && !over; time += Frame)
                {
                    Steer(yaw, 1f, false);
                    yield return null;
                    float depth = Map.WaterDepth(At());
                    deepest = Mathf.Max(deepest, depth);
                    sunk = Mathf.Max(sunk, Map.Elevation(At()) + depth - High());
                    if (!shot && depth > 1.4f) { shot = true; Halt(); yield return Shot(riding ? "river_horse" : "river_hero"); }
                    over = Vec2.Dot(At() - start, Vec2.FromYaw(yaw)) > 3f + width && depth <= 0f;
                }
                Halt();
                yield return Wait(0.5f);
                Check(who + " через речку на другой берег", over, $"{time:0.0} с, глубина до {deepest:0.00} м, тело в воде до {sunk:0.00} м, силы {force:0} → {H.Stamina:0}");
                yield return Shot(riding ? "river_horse_over" : "river_hero_over");
                if (riding) yield return Dismounting();
            }
        }
    }
}
