using System;
using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Конь на настоящей сборке, ключ -kotdSteed: найти, сесть, шаг и галоп, дорога из деревни к поселению, прыжок через ограду,
    /// ворота из седла, удар и таран, высадка, зов, конюшня, сохранение в седле.
    /// </summary>
    public sealed partial class AutoPilot
    {
        SteedActor Horse => Game.Play.Steed;

        IEnumerator SteedStory()
        {
            yield return Until(() => Game.InMenu, 180f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 60f);
            S.Config.Refugees = false;
            Note("Герой переносится к коню: дорога до деревни проверена в основном сценарии");
            Stand(Approach(S.Steed.Position, S.Steed.Yaw, 4.5f));
            yield return Wait(1f);
            yield return Mounting("mount");
            if (!Game.Play.Hero.Riding) yield break;
            var camp = Map.Camps[0].Position;
            yield return Paces(camp);
            yield return FenceJump(camp);
            yield return GateRide(camp);
            yield return SaddleFight(camp);
            yield return Dismounting();
            yield return Calling(camp);
            yield return SavedInSaddle();
        }

        /// <summary>Откуда к коню можно подойти напрямик: корыто, забор и стена кузницы не мешают.</summary>
        Vec2 Approach(Vec2 horse, float yaw, float distance)
        {
            foreach (float turn in new[] { -75f, 75f, -105f, 105f, -40f, 40f, -140f, 140f, 0f, 180f })
            {
                var spot = horse + Vec2.FromYaw(yaw + turn) * distance;
                Vector3 at = spot.ToWorld(Map.Elevation(spot)), to = horse.ToWorld(Map.Elevation(horse));
                if (Physics.CheckCapsule(at + Vector3.up * 0.5f, at + Vector3.up * 1.4f, 0.35f, Layers.BarrierMask)) continue;
                if (Physics.SphereCast(at + Vector3.up * 0.7f, 0.3f, (to - at).normalized, out _, distance - 0.6f, Layers.BarrierMask, QueryTriggerInteraction.Ignore)) continue;
                return spot;
            }
            return horse + Vec2.FromYaw(yaw - 75f) * distance;
        }

        // ---------------------------------------------------------------- шаги

        IEnumerator Mounting(string name)
        {
            var horse = S.Steed;
            yield return Go(horse.Position + (H.Position - horse.Position).Normalized * 1.7f, 0.5f, 10f);
            yield return Face(horse.Position);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Steed, 3f);
            bool found = Game.Play.Current.Kind == InteractionKind.Steed;
            if (!found) { Check($"Кнопка «Сесть верхом», {name}", false, $"под рукой {Game.Play.Current.Kind}, до коня {Vec2.Distance(H.Position, horse.Position):0.0} м"); yield break; }
            C.Interact = true;
            yield return null;
            var middle = horse.Position;
            float height = horse.Elevation + 1.15f, side = Side(middle, height, horse.Yaw, 4.4f);
            yield return Film(name, name == "guest_mount" ? 6 : 24, name == "guest_mount" ? 12 : 3, () => (middle.ToWorld(height) + Vec2.FromYaw(horse.Yaw + side).ToWorld(0.18f) * 4.4f, middle.ToWorld(height)));
            Game.World.Camera.Watch = null;
            yield return Until(() => Game.Play.Hero.Riding, 6f);
            Check($"Герой сел в седло, {name}", Game.Play.Hero.Riding && horse.Ridden && horse.Owned, horse.Status);
            yield return Wait(0.4f);
            Seated(name);
            yield return Shot(name);
        }

        /// <summary>Сидит ли на самом деле: таз над седлом, ступни не в земле, повод в руке.</summary>
        void Seated(string when)
        {
            var bones = Game.Play.Hero.Transform.GetComponentsInChildren<Transform>();
            Transform Bone(string name) => Array.Find(bones, t => t.name == name);
            Transform hips = Bone("Hips"), left = Bone("Left_Foot"), right = Bone("Right_Foot");
            Horse.Seat(out var seat, out var turn);
            float off = hips != null ? Vector3.Distance(hips.position, seat) : 9f, ground = Map.Elevation(S.Steed.Position);
            float low = left != null && right != null ? Mathf.Min(left.position.y, right.position.y) - ground : 9f;
            // Без видеокарты кости стоят в позе покоя.
            bool bodiless = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
            Check($"Посадка, {when}", bodiless || off < 0.35f && low > 0.35f && low < 1f, $"таз от гнезда {off:0.00} м, стопы над землёй {low:0.00} м, наклон седла {Vector3.Angle(turn * Vector3.up, Vector3.up):0}°");
        }

        /// <summary>От кузницы до поселения верхом: шаг, рысца, галоп. Дорога настоящая, со стволами, камнями и ручьём.</summary>
        IEnumerator Paces(Vec2 camp)
        {
            var horse = S.Steed;
            var trail = new Trail(Map, S.Buildings, Steed.Radius, false);
            var goal = camp + (horse.Position - camp).Normalized * 9f;
            trail.Go(horse.Position, goal);
            yield return Until(trail.Poll, 8f);
            if (!trail.Ready) { Check("Дорога для коня есть", false, "от кузницы до поселения не проехать"); yield break; }
            float start = _clock, stuck = 0f, longest = 0f, walk = 0f, canter = 0f, gallop = 0f, way = 0f, jump = 0f;
            Vec2 mark = horse.Position, last = horse.Position;
            var filmed = new HashSet<string>();
            // Каждый кадр, и во время съёмки тоже.
            _always = () =>
            {
                float step = Vec2.Distance(horse.Position, last);
                way += step;
                jump = Mathf.Max(jump, step - SteedMotion.Gallop * 1.15f * Frame);
                last = horse.Position;
                if (Vec2.Distance(horse.Position, mark) > 1f) { mark = horse.Position; stuck = 0f; } else longest = Mathf.Max(longest, stuck += Frame);
            };
            while (_clock - start < 150f && Vec2.Distance(horse.Position, goal) > 5f)
            {
                float t = _clock - start;
                bool sprint = t > 22f;
                float tilt = t < 8f ? 0.35f : 1f;
                Steer(Lead(trail, t < 8f ? 2f : sprint ? 6f : 3.5f), tilt, sprint);
                yield return null;
                float speed = Horse.Speed;
                if (t < 8f) walk = Mathf.Max(walk, speed); else if (!sprint) canter = Mathf.Max(canter, speed); else gallop = Mathf.Max(gallop, speed);
                string name = t > 5f && t < 8f ? "walk" : t > 14f && !sprint && speed > 4.5f ? "canter" : sprint && speed > 8.5f ? "gallop" : null;
                if (name != null && filmed.Add(name)) yield return RideFilm(name, 16, name == "walk" ? 3 : 1);
            }
            Halt();
            _always = null;
            Check("Верхом до поселения", Vec2.Distance(horse.Position, goal) <= 5f && longest < 4f && jump < 0.5f, $"{way:0} м за {_clock - start:0} с, дольше всего стоял {longest:0.0} с, лишний скачок {jump:0.00} м");
            Check("Три хода", walk > 1f && walk < 2f && canter > 4.6f && canter < 6.2f && gallop > 8.5f, $"шаг {walk:0.0}, рысь {canter:0.0}, галоп {gallop:0.0} м/с");
            Speed("верхом по лесу");
            yield return Until(() => Horse.Speed < 0.2f, 4f);
            Check("Конь остановился", Horse.Speed < 0.2f);
        }

        /// <summary>Камера едет рядом с конём.</summary>
        IEnumerator RideFilm(string name, int count, int every)
        {
            var horse = S.Steed;
            float yaw = horse.Yaw, side = Side(horse.Position + Vec2.FromYaw(yaw) * 2f, horse.Elevation + 1.2f, yaw, 5f);
            yield return Film(name, count, every, () =>
            {
                var at = Horse.Transform.position + Vector3.up * 1.1f;
                return (at + Vec2.FromYaw(yaw + side).ToWorld(0.14f) * 5f, at);
            });
            Game.World.Camera.Watch = null;
        }

        /// <summary>Ровный прямой коридор у сердца: без стволов, камней и уклона, посередине — место для ограды.</summary>
        bool Corridor(Vec2 camp, float length, out Vec2 middle, out float yaw)
        {
            var trees = new List<VhmpRecord>();
            var rocks = new List<VhmpRecord>();
            float best = float.MaxValue;
            middle = camp;
            yaw = 0f;
            for (float r = 14f; r <= 46f; r += 4f)
                for (int a = 0; a < 360; a += 15)
                    for (int turn = 0; turn < 180; turn += 15)
                    {
                        var at = camp + Vec2.FromYaw(a) * r;
                        var along = Vec2.FromYaw(turn);
                        float low = float.MaxValue, high = float.MinValue;
                        bool clear = true;
                        for (float d = -length * 0.5f; d <= length * 0.5f && clear; d += 1.5f)
                        {
                            var p = at + along * d;
                            if (!PlanningGrid.InBounds(p) || Map.WaterDepth(p) > 0.1f) { clear = false; break; }
                            float h = Map.Grid.Elevation(p);
                            low = Mathf.Min(low, h);
                            high = Mathf.Max(high, h);
                            if (high - low > length * 0.16f) clear = false;
                            foreach (var b in S.Buildings) if (b.Footprint.Distance(p) < 2.5f) clear = false;
                        }
                        if (!clear || high - low >= best) continue;
                        trees.Clear();
                        rocks.Clear();
                        Map.Nearby(at, length * 0.5f + 3f, trees, rocks);
                        bool Blocks(VhmpRecord o)
                        {
                            if (S.Harvest.StateOf(o.Id) == HarvestState.Removed) return false;
                            var d = o.Position - at;
                            return Mathf.Abs(Vec2.Dot(d, along)) < length * 0.5f + 1f && Mathf.Abs(Vec2.Dot(d, Vec2.FromYaw(turn + 90f))) < 3.4f;
                        }
                        if (trees.Exists(Blocks) || rocks.Exists(Blocks)) continue;
                        best = high - low;
                        middle = at;
                        yaw = turn;
                    }
            return best < float.MaxValue;
        }

        /// <summary>Подъехать к точке верхом и развернуться мордой к курсу.</summary>
        IEnumerator RideTo(Vec2 target, float limit, float near = 1.5f)
        {
            var horse = S.Steed;
            var trail = new Trail(Map, S.Buildings, Steed.Radius, false);
            trail.Go(horse.Position, target);
            yield return Until(trail.Poll, 8f);
            for (float t = 0f; t < limit && trail.Ready && Vec2.Distance(horse.Position, target) > near; t += Frame)
            {
                float left = Vec2.Distance(horse.Position, target);
                Steer(Lead(trail, left > 9f ? 3.5f : 1.5f), left > 9f ? 1f : 0.35f, false);
                yield return null;
            }
            Halt();
        }

        /// <summary>Куда править, чтобы идти по тропе: на точку в стольких метрах впереди.</summary>
        float Lead(Trail trail, float ahead) => (trail.Walk(S.Steed.Position, ahead) - S.Steed.Position).Yaw;

        IEnumerator FenceJump(Vec2 camp)
        {
            Supply();
            Raise(BuildingType.Heart, camp, 0f);
            Check("Сердце поставлено", S.Heart != null);
            if (S.Heart == null) yield break;
            if (!Corridor(camp, 34f, out var middle, out float yaw)) { Check("Нашлось место для разбега", false); yield break; }
            Vec2 along = Vec2.FromYaw(yaw), across = Vec2.FromYaw(yaw + 90f);
            var fences = new List<Building>();
            for (int i = -1; i <= 1; i++) fences.Add(Raise(BuildingType.Fence, middle + across * (i * 2.2f), yaw));
            if (fences.Contains(null)) { Check("Ограда поставлена", false); yield break; }
            // Разбег с ближней стороны.
            if (Vec2.Distance(S.Steed.Position, middle - along * 15f) > Vec2.Distance(S.Steed.Position, middle + along * 15f)) { along = along * -1f; yaw += 180f; }
            yield return RideTo(middle - along * 15f, 40f);
            for (float t = 0f; t < 6f && Mathf.Abs(Angles.Delta(S.Steed.Yaw, (middle - S.Steed.Position).Yaw)) > 5f; t += Frame) { Steer((middle - S.Steed.Position).Yaw, 0.2f, false); yield return null; }
            float top = 0f, side = Side(middle, Map.Elevation(middle) + 1.2f, yaw, 5.5f);
            bool asked = false, flew = false;
            var start = _clock;
            while (_clock - start < 8f && Vec2.Dot(S.Steed.Position - middle, along) < 4f)
            {
                Steer((middle + along * 12f - S.Steed.Position).Yaw, 1f, true);
                float far = -Vec2.Dot(S.Steed.Position - middle, along);
                if (!asked && far < 8f)
                {
                    asked = true;
                    C.Jump = true;
                    yield return null;
                    var eye = middle.ToWorld(Map.Elevation(middle) + 1.2f);
                    yield return Film("jump_fence", 20, 2, () => (eye + Vec2.FromYaw(yaw + side).ToWorld(0.1f) * 5.5f, eye), () =>
                    {
                        Steer((middle + along * 12f - S.Steed.Position).Yaw, 1f, true);
                        flew |= Horse.Flying;
                        top = Mathf.Max(top, S.Steed.Elevation - Map.Elevation(S.Steed.Position));
                    });
                    Game.World.Camera.Watch = null;
                }
                yield return null;
            }
            Halt();
            float past = Vec2.Dot(S.Steed.Position - middle, along);
            Check("Прыжок через ограду", flew && past > 1.5f && Game.Play.Hero.Riding && fences.TrueForAll(b => b.IsAlive), $"за оградой на {past:0.0} м, конь поднимался на {top:0.00} м, скорость {Horse.Speed:0.0}");
            yield return Until(() => Horse.Speed < 0.2f, 4f);
            foreach (var b in fences) S.Demolish(b, out _);
        }

        /// <summary>Из седла открыть ворота и проехать насквозь.</summary>
        IEnumerator GateRide(Vec2 camp)
        {
            if (!Corridor(camp, 26f, out var middle, out float yaw)) { Check("Нашлось место для ворот", false); yield break; }
            Vec2 along = Vec2.FromYaw(yaw), across = Vec2.FromYaw(yaw + 90f);
            Supply();
            var gate = Raise(BuildingType.Gate, middle, yaw);
            var left = Raise(BuildingType.Palisade, middle - across * 3f, yaw);
            var right = Raise(BuildingType.Palisade, middle + across * 3f, yaw);
            if (gate == null || left == null || right == null) { Check("Ворота поставлены", false); yield break; }
            if (Vec2.Distance(S.Steed.Position, middle - along * 8f) > Vec2.Distance(S.Steed.Position, middle + along * 8f)) along = along * -1f;
            yield return RideTo(middle - along * 8f, 40f);
            float closed = 0f;
            // Закрытые ворота коня не пускают.
            for (float t = 0f; t < 6f; t += Frame) { Steer((middle + along * 6f - S.Steed.Position).Yaw, 0.35f, false); closed = Vec2.Dot(S.Steed.Position - middle, along); yield return null; if (closed > -2.2f && Horse.Speed < 0.1f) break; }
            Halt();
            bool stopped = closed < -0.8f;
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Door, 2f);
            C.Interact = true;
            yield return Wait(1.6f);
            Check("Ворота открыты из седла", stopped && gate.DoorOpen, $"конь встал в {-closed:0.0} м от створки, под рукой {Game.Play.Current.Title}");
            yield return Shot("gate_saddle");
            for (float t = 0f; t < 9f && Vec2.Dot(S.Steed.Position - middle, along) < 3.5f; t += Frame) { Steer((middle + along * 9f - S.Steed.Position).Yaw, 0.45f, false); yield return null; }
            Halt();
            float past = Vec2.Dot(S.Steed.Position - middle, along);
            Check("Проехал в ворота", past >= 3f, $"{past:0.0} м за воротами");
            yield return Until(() => Horse.Speed < 0.2f, 3f);
            foreach (var b in new[] { gate, left, right }) S.Demolish(b, out _);
        }

        /// <summary>Ночь верхом: сбить мертвеца грудью и достать клинком сбоку.</summary>
        IEnumerator SaddleFight(Vec2 camp)
        {
            H.Heal(HeroState.MaxHealth);
            Dusk(1.5f);
            yield return Until(() => S.Cycle.Phase == DayPhase.Night && S.Enemies.Count > 0, 40f);
            if (S.Enemies.Count == 0) { Check("Ночью пришёл мертвец", false); yield break; }
            var horse = S.Steed;
            bool cut = false, rammed = false, filmed = false;
            void Hit(Enemy e, HitReport r) { cut |= r.Landed; }
            void Ram(Enemy e, HitReport r) => rammed |= r.Landed;
            Game.Play.Hero.Hit += Hit;
            horse.Trampled += Ram;
            float start = _clock;
            int kills = S.Kills;
            Vec2 pass = default;
            bool passing = false;
            while (_clock - start < 140f && S.Enemies.Count > 0 && !(cut && rammed && S.Kills > kills))
            {
                var e = S.Enemies[0];
                float far = Vec2.Distance(e.Position, horse.Position);
                // Проскакал мимо — отъехал и разворачивается на новый заход, как сделал бы игрок.
                if (passing && (Vec2.Distance(horse.Position, pass) < 3f || _clock % 7f < 0.05f)) passing = false;
                if (!passing && far < 1.6f) { passing = true; pass = horse.Position + Vec2.FromYaw(horse.Yaw) * 13f; }
                var side = Vec2.FromYaw((e.Position - horse.Position).Yaw + 90f) * (rammed ? 1.25f : 0f);
                Steer(((passing ? pass : e.Position + side) - horse.Position).Yaw, 1f, far > 7f || passing);
                C.AttackHeld = rammed && far < 2.6f;
                if (!filmed && rammed && far < 4.5f && !passing)
                {
                    filmed = true;
                    yield return Film("slash", 16, 2, () =>
                    {
                        var at = Horse.Transform.position + Vector3.up * 1.2f;
                        return (at + (Vec2.FromYaw(horse.Yaw + 35f)).ToWorld(0.25f) * 4.6f, at);
                    }, () => { Steer((e.Position + side - horse.Position).Yaw, 0.8f, false); C.AttackHeld = Vec2.Distance(e.Position, horse.Position) < 2.6f; });
                    Game.World.Camera.Watch = null;
                }
                yield return null;
            }
            C.AttackHeld = false;
            Halt();
            Game.Play.Hero.Hit -= Hit;
            horse.Trampled -= Ram;
            Check("Бой верхом", cut && rammed && S.Kills > kills && Game.Play.Hero.Riding, $"клинок достал {cut}, конь сбил {rammed}, убито {S.Kills - kills} за {_clock - start:0} с, здоровье героя {H.Health:0}");
            yield return Sweep();
        }

        /// <summary>Ночь длится, пока жив последний мертвец: робот снимает остальных сам, иначе они тем временем разрушат сердце и партия кончится.</summary>
        IEnumerator Sweep(float limit = 160f)
        {
            var left = new List<Enemy>();
            for (float t = 0f; t < limit && S.Cycle.Phase != DayPhase.Day && S.Status == SessionStatus.Playing; t += 0.5f)
            {
                left.Clear();
                foreach (var e in S.Enemies) if (e.Alive) left.Add(e);
                foreach (var e in left) S.HeroStrike(e, 99999f, e.Position + Vec2.FromYaw(e.Yaw) * 1.2f);
                H.Health = 100f;
                yield return Wait(0.5f);
            }
            Check("Ночь кончилась вместе с мертвецами", S.Cycle.Phase == DayPhase.Day, $"{S.Cycle.Phase}, {S.Status}, живых {S.Enemies.Count}");
        }

        IEnumerator Dismounting()
        {
            yield return Until(() => Horse.Speed < 0.2f, 4f);
            var horse = S.Steed;
            C.Dismount = true;
            yield return null;
            var middle = horse.Position;
            float height = horse.Elevation + 1.15f, side = Side(middle, height, horse.Yaw, 4.4f);
            yield return Film("dismount", 16, 3, () => (middle.ToWorld(height) + Vec2.FromYaw(horse.Yaw + side).ToWorld(0.18f) * 4.4f, middle.ToWorld(height)));
            Game.World.Camera.Watch = null;
            yield return Until(() => !horse.Ridden, 6f);
            float ground = Map.Elevation(H.Position);
            Check("Слез кнопкой", !horse.Ridden && !Game.Play.Hero.Riding && Mathf.Abs(H.Elevation - ground) < 0.4f && Vec2.Distance(H.Position, horse.Position) < 1.6f, $"до коня {Vec2.Distance(H.Position, horse.Position):0.0} м, над землёй {H.Elevation - ground:0.00} м");
            var from = H.Position;
            for (float t = 0f; t < 1.2f; t += Frame) { Steer((H.Position - horse.Position).Yaw, 1f, false); yield return null; }
            Halt();
            Check("Снова ходит сам", Vec2.Distance(from, H.Position) > 1.5f, $"{Vec2.Distance(from, H.Position):0.0} м");
        }

        IEnumerator Calling(Vec2 camp)
        {
            var horse = S.Steed;
            Stand(camp + (camp - horse.Position).Normalized * 6f);
            yield return Wait(0.5f);
            float far = Vec2.Distance(H.Position, horse.Position);
            C.CallSteed = true;
            float start = _clock;
            yield return Until(() => horse.Errand != SteedErrand.Come && _clock - start > 1f, 45f);
            Check("Конь пришёл на зов", Vec2.Distance(H.Position, horse.Position) < 3.4f, $"был в {far:0} м, пришёл за {_clock - start:0} с, теперь в {Vec2.Distance(H.Position, horse.Position):0.0} м");
            yield return Shot("called_horse");

            Supply();
            Building stable = null;
            for (float r = 8f; r < 30f && stable == null; r += 3f)
                for (int a = 0; a < 360 && stable == null; a += 30)
                    if (S.CheckPlacement(BuildingDef.Get(BuildingType.Stable), camp + Vec2.FromYaw(a) * r, a, Map).Ok) stable = Raise(BuildingType.Stable, camp + Vec2.FromYaw(a) * r, a);
            if (stable == null) { Check("Конюшня поставлена", false); yield break; }
            Stand(stable.Position + Vec2.FromYaw(stable.Yaw) * 9f + Vec2.FromYaw(stable.Yaw + 90f) * 3f);
            Game.World.Camera.Yaw = (stable.Position - H.Position).Yaw;
            start = _clock;
            yield return Until(() => horse.Errand == SteedErrand.Stall, 70f);
            var stall = new Stall(stable);
            Check("Конь сам зашёл в стойло", horse.Errand == SteedErrand.Stall && Vec2.Distance(horse.Position, stall.Place) < 0.3f && Mathf.Abs(Angles.Delta(horse.Yaw, stall.Yaw)) < 8f, $"{horse.Status} за {_clock - start:0} с, от места {Vec2.Distance(horse.Position, stall.Place):0.00} м, поворот {Angles.Delta(horse.Yaw, stall.Yaw):0}°");
            yield return Wait(0.6f);
            yield return Shot("stable");
            C.CallSteed = true;
            start = _clock;
            yield return Until(() => horse.Errand != SteedErrand.Come && _clock - start > 1f, 45f);
            Check("Вышел из стойла на зов", Vec2.Distance(H.Position, horse.Position) < 3.4f, $"за {_clock - start:0} с, до героя {Vec2.Distance(H.Position, horse.Position):0.0} м");
        }

        IEnumerator SavedInSaddle()
        {
            yield return Mounting("mount_again");
            var at = S.Steed.Position;
            Game.SaveNow();
            Game.Continue();
            yield return Until(() => Game.InGame, 60f);
            yield return Wait(0.5f);
            Check("Загрузка вернула в седло", S.Steed.Ridden && Game.Play.Hero.Riding && Vec2.Distance(at, S.Steed.Position) < 0.5f, $"{S.Steed.Status}, сдвиг {Vec2.Distance(at, S.Steed.Position):0.00} м");
            // Невидимое тело Unity не двигает: кости стоят в позе покоя, пока камера не встала на место.
            var skins = Game.Play.Hero.Transform.GetComponentsInChildren<SkinnedMeshRenderer>();
            yield return Until(() => Array.Exists(skins, r => r.isVisible), 5f);
            yield return Wait(0.2f);
            Check("После загрузки героя видно", SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || Array.Exists(skins, r => r.isVisible), "");
            Seated("после загрузки");
            yield return Shot("saddle_loaded");
            yield return Shot("loaded_saddle");
        }
    }
}
