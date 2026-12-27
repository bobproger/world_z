using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>
    /// Дом и хозяйство на настоящей сборке, ключ -kotdHome: цоколи на склоне, огород за плетнём, дом, который обставляют жители,
    /// ночёвка в кроватях, разделы ремесла, лук и баллиста, окружение героя толпой. Материалы выданы, герой переносится.
    /// С ключом -kotdYard — двор: склоны, огород, верстак, лук, баллиста, башня; без него — хижина, жители, ночь. С ключом -kotdTrial — «Быстрая проба» из меню.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator HomeStory()
        {
            if (Has("-kotdTrial")) { yield return TrialStory(); yield break; }
            yield return Until(() => Game.InMenu, 240f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 120f);
            S.Config.Refugees = false;
            var camp = Map.Camps[0].Position;
            Stand(camp + new Vec2(3f, 0f));
            Supply();
            yield return Wait(1f);
            if (Has("-kotdHunted")) { yield return HuntedStory(camp); yield break; }
            Raise(BuildingType.Heart, camp, 0f);
            Check("Сердце стоит", S.Heart != null);
            if (S.Heart == null) yield break;
            Game.Play.Notice += text => Note("  на экране: " + text);
            if (Has("-kotdTower")) { yield return Towers(camp); yield break; }
            if (Has("-kotdHunt")) { yield return HuntStory(camp); yield break; }
            if (Has("-kotdBag")) { yield return BagStory(camp); yield break; }
            if (Has("-kotdBow")) { yield return BowStory(camp); yield break; }
            if (Has("-kotdEye")) { yield return EyeStory(camp); yield break; }
            if (Has("-kotdFalls")) { yield return FallsStory(camp); yield break; }
            if (Has("-kotdRaid")) { yield return RaidStory(camp); yield break; }
            if (Has("-kotdLair")) { yield return LairStory(camp); yield break; }
            if (Has("-kotdScreens")) { yield return ScreensStory(camp); yield break; }
            if (Has("-kotdPerf")) { yield return PerfStory(camp); yield break; }
            if (Has("-kotdDawn")) { yield return DawnStory(camp); yield break; }
            if (Has("-kotdAir") || Has("-kotdAirFilm")) { yield return AirStory(camp); yield break; }
            if (Has("-kotdLook")) { yield return LookStory(camp); yield break; }
            if (Has("-kotdLegion")) { yield return LegionStory(camp); yield break; }
            if (Has("-kotdGreat")) { yield return GreatStory(camp); yield break; }
            if (Has("-kotdSky")) { yield return SkyStory(camp); yield break; }
            if (Has("-kotdArmy")) { yield return ArmyStory(camp); yield break; }
            if (Has("-kotdYard"))
            {
                yield return Slopes(camp);
                yield return Garden(camp);
                yield return Smithy(camp);
                yield return Ranged(camp);
                yield break;
            }
            var hut = Put(BuildingType.Hut, camp, 9f, 200f);
            Check("Хижина стоит", hut != null);
            if (hut != null) { yield return Decorate(hut); yield return Residents(hut); }
            if (hut != null) yield return Sleepers(hut);
            yield return Crowd(camp);
        }

        /// <summary>Самое наклонное место, где постройка ещё разрешена.</summary>
        bool Steepest(BuildingType type, Vec2 camp, out Vec2 at, out float yaw, out float drop)
        {
            at = default; yaw = drop = 0f;
            var def = BuildingDef.Get(type);
            for (int k = 0; k < 900; k++)
            {
                var p = camp + Vec2.FromYaw(k * 137.5f) * (14f + k * 0.045f);
                float a = k * 40f % 360f;
                var foot = new Obb(p, def.Width, def.Depth, a);
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < 4; i++) { float h = Map.Elevation(foot.Corner(i)); min = Mathf.Min(min, h); max = Mathf.Max(max, h); }
                if (max - min <= drop || max - min > def.MaxDrop || !S.CheckPlacement(def, p, a, Map).Ok) continue;
                drop = max - min; at = p; yaw = a;
            }
            return drop > 0.25f;
        }

        IEnumerator Slopes(Vec2 camp)
        {
            foreach (var type in new[] { BuildingType.Hut, BuildingType.Storage, BuildingType.Tower, BuildingType.Palisade, BuildingType.Well, BuildingType.Farm })
            {
                Supply();
                if (!Steepest(type, camp, out var at, out float yaw, out float drop)) { Note($"  {type}: склона рядом нет"); continue; }
                var b = Raise(type, at, yaw);
                if (b == null) { Check($"{b?.Name ?? type.ToString()} на склоне", false); continue; }
                yield return Wait(0.8f);
                // Ниже всего земля у одного из углов: под ним и проверяется щель.
                int low = 0;
                var foot = b.Footprint;
                for (int i = 1; i < 4; i++) if (Map.Elevation(foot.Corner(i)) < Map.Elevation(foot.Corner(low))) low = i;
                var corner = foot.Corner(low);
                var side = (corner - b.Position).Normalized;
                float ground = Map.Elevation(corner), gap = b.Elevation - ground;
                bool closed = gap < 0.25f || Physics.Raycast((corner + side * 1.6f).ToWorld(ground + gap * 0.5f), new Vector3(-side.X, 0f, -side.Z), 3.4f, 1 << Layers.Buildings);
                Check($"{b.Name} на склоне без щели", closed, $"перепад {drop:0.00} м, под углом {gap:0.00} м");
                Stand(corner + side * (3.2f + b.Footprint.Radius * 0.55f));
                H.Yaw = (b.Position - H.Position).Yaw;
                Game.World.Camera.Snap(H.Yaw);
                Game.World.Camera.Pitch = 12f;
                yield return Wait(0.7f);
                yield return Shot("slope_" + type);
                if (type == BuildingType.Hut)
                {
                    // Крыльцо достаёт до земли, и по нему можно войти.
                    var outward = Vec2.FromYaw(b.Yaw);
                    var foot2 = b.Door + outward * 4.6f;
                    Stand(foot2 + new Vec2(outward.Z, -outward.X) * 2.2f);
                    Game.World.Camera.Snap((b.Door - H.Position).Yaw);
                    yield return Wait(0.6f);
                    yield return Shot("slope_porch");
                    if (!b.DoorOpen) S.ToggleDoor(b);
                    Stand(foot2);
                    yield return Wait(1f);
                    yield return Walk(HutRoom.Place(b, new Vec2(0f, 0.6f)), 0.7f, 9f);
                    Check("Герой вошёл по крыльцу", HutRoom.Around(H.Position, S.Buildings) == b && Mathf.Abs(H.Elevation - HutRoom.Floor(b)) < 0.3f, $"высота {H.Elevation - b.Elevation:0.00} м над порогом земли");
                    S.ToggleDoor(b);
                }
                Stand(camp + new Vec2(3f, 0f));
                S.Demolish(b, out _);
                yield return Wait(0.2f);
            }
            Game.World.Camera.Pitch = 18f;
        }

        Villager Hire(int id, Job job, Vec2 at)
        {
            var v = S.Folk.Get(id);
            v.Stage = VillagerStage.Settled;
            v.Position = at;
            v.Elevation = Map.Elevation(at);
            // Бойцом в игре становятся только через лагерь: здесь обучение пропущено.
            if (CampRules.Teaches(job)) { v.Job = job; v.Health = v.MaxHealth; } else S.Folk.Assign(v, job);
            return v;
        }

        IEnumerator Garden(Vec2 camp)
        {
            var farm = Put(BuildingType.Farm, camp, 8f, 60f);
            Check("Огород разбит", farm != null);
            if (farm == null) yield break;
            S.Resources();
            var v = Hire(4, Job.Farmer, camp + new Vec2(-2.5f, 1.5f));
            var walker = Hire(5, Job.None, farm.Position + farm.Footprint.Right * 5f);
            float inside = 0f, fence = 0f, trampled = 0f;
            bool shot = false;
            for (float t = 0f; t < 55f; t += Frame)
            {
                foreach (var p in new[] { v, walker })
                    foreach (var piece in GardenPlot.Fence(farm))
                    {
                        // Живот человека внутри плетня — значит, прошёл сквозь него.
                        var local = Quaternion.Inverse(piece.Turn) * (p.Position.ToWorld(piece.Center.y) - piece.Center);
                        if (Mathf.Abs(local.x) < piece.Size.x * 0.5f && Mathf.Abs(local.z) < piece.Size.z * 0.5f) fence += Frame;
                    }
                if (farm.Footprint.Grow(-0.2f).Contains(v.Position)) inside += Frame;
                if (farm.Footprint.Grow(-0.2f).Contains(walker.Position)) trampled += Frame;
                if (!shot && inside > 3f)
                {
                    shot = true;
                    Stand(farm.Position + farm.Footprint.Forward * 5.2f + farm.Footprint.Right * 2.4f);
                    H.Yaw = (farm.Position - H.Position).Yaw;
                    Game.World.Camera.Snap(H.Yaw);
                    Game.World.Camera.Pitch = 24f;
                    yield return Wait(0.6f);
                    yield return Shot("garden");
                }
                yield return null;
            }
            Check("Фермер работает на проходе между грядками", inside > 6f, $"{inside:0} с в огороде, дело: {v.Status}");
            Check("Сквозь плетень никто не ходит", fence < 0.15f, $"{fence:0.00} с");
            Check("Без дела по грядкам не гуляют", trampled < 1f, $"{trampled:0.0} с");
            // Грядки по стадиям: от посадки до урожая, и сбор рукой.
            S.Folk.Assign(v, Job.None);
            Stand(farm.Position + farm.Footprint.Forward * 3.6f + farm.Footprint.Right * 1.2f);
            foreach (var (grown, name) in new[] { (0.02f, "planted"), (0.3f, "sprouts"), (0.65f, "growing"), (1f, "ripe") })
            {
                for (float t = 0f; t < 3.4f; t += Frame) { farm.WorkProgress = grown; yield return null; }
                H.Yaw = (farm.Position - H.Position).Yaw;
                Game.World.Camera.Snap(H.Yaw);
                Game.World.Camera.Pitch = 26f;
                yield return Wait(0.3f);
                yield return Shot("garden_" + name);
            }
            int fed = S.Bag.Count(ItemId.Food);
            Stand(farm.Position + farm.Footprint.Forward * 2.8f);
            H.Yaw = (farm.Position - H.Position).Yaw;
            yield return Wait(0.4f);
            var pick = Game.Play.Current;
            Check("Созревший урожай предлагают собрать", pick.Building == farm && pick.Verb == "Собрать урожай", $"{pick.Kind} {pick.Verb}");
            Game.Play.Interact();
            yield return Wait(1.6f);
            Check("Урожай собран рукой", S.Bag.Count(ItemId.Food) >= fed + S.Config.FarmFood && farm.WorkProgress < 0.1f, $"еды {fed} → {S.Bag.Count(ItemId.Food)}, грядки: {farm.WorkProgress:0.00}");
            // Герой входит в калитку, а плетень его держит.
            var gate = farm.Position + farm.Footprint.Forward * 3.4f;
            Stand(gate);
            yield return Wait(0.5f);
            yield return Walk(farm.Position, 0.5f, 6f);
            Check("Герой входит в калитку", Vec2.Distance(H.Position, farm.Position) < 0.8f, $"до середины {Vec2.Distance(H.Position, farm.Position):0.0} м");
            Game.World.Camera.Snap(farm.Yaw + 160f);
            yield return Wait(0.4f);
            yield return Shot("garden_inside");
            Stand(farm.Position + farm.Footprint.Right * 4f);
            yield return Wait(0.3f);
            yield return Walk(farm.Position, 0.5f, 3f);
            Check("Плетень держит героя", farm.Footprint.Distance(H.Position) < 0.6f && !farm.Footprint.Grow(-0.3f).Contains(H.Position), $"{Vec2.Distance(H.Position, farm.Position):0.0} м от середины");
        }

        IEnumerator Decorate(Building hut)
        {
            Supply();
            if (!hut.DoorOpen) S.ToggleDoor(hut);
            Stand(hut.Door + Vec2.FromYaw(hut.Yaw) * 2.4f);
            yield return Wait(1f);
            yield return Walk(HutRoom.Place(hut, new Vec2(0f, 1f)), 0.6f, 8f);
            H.Yaw = hut.Yaw + 180f;
            Game.World.Camera.Snap(H.Yaw);
            yield return Wait(0.5f);
            Check("Герой в хижине", HutRoom.Around(H.Position, S.Buildings) == hut);
            // Внутри хозяйничают жители: герою отказано и в мебели, и в сундуке с верстаком.
            var build = Game.Play.Build;
            string allowed = "", why = "";
            foreach (var type in new[] { BuildingType.Bed, BuildingType.Table, BuildingType.Chest, BuildingType.Workbench })
            {
                build.Open(BuildingDef.Get(type));
                build.Override = HutRoom.Place(hut, new Vec2(1.42f, 1.86f));
                build.Yaw = hut.Yaw + 180f;
                yield return Wait(0.3f);
                if (type == BuildingType.Chest) yield return Shot("indoors_refused");
                if (build.Confirm(out string problem)) allowed += " " + type; else why = problem;
                build.Override = null;
                build.Close();
                yield return Wait(0.2f);
            }
            Check("Герой внутри дома ничего не ставит", allowed.Length == 0 && S.Inner(hut).Count == 0, allowed.Length > 0 ? allowed : why);
        }

        /// <summary>Быстрая проба из меню: бесконечные припасы, люди приходят сами, ночь через минуту.</summary>
        IEnumerator TrialStory()
        {
            yield return Until(() => Game.InMenu, 240f);
            yield return Wait(0.5f);
            yield return Shot("menu");
            Tap(b => UiKit.TextOf(b) != null && UiKit.TextOf(b).text == "Быстрая проба");
            yield return Until(() => Game.InGame, 120f);
            yield return Wait(1f);
            yield return Shot("trial_start");
            var camp = Map.Camps[0].Position;
            Stand(camp + new Vec2(3f, 0f));
            yield return Wait(0.5f);
            Raise(BuildingType.Heart, camp, 0f);
            var hut = Put(BuildingType.Hut, camp, 9f, 200f);
            Put(BuildingType.Farm, camp, 9f, 60f);
            var tower = Put(BuildingType.Tower, camp, 9f, 320f);
            Check("Сердце, хижина и башня без добычи материалов", S.Heart != null && hut != null && tower != null, $"дерева в сумке {S.Bag.Count(ItemId.Wood)}");
            if (hut == null) yield break;
            string stuck = null;
            Check("Улучшение без материалов и чертежей", S.Upgrade(S.Heart, out stuck) && S.Upgrade(hut, out stuck) && S.Upgrade(tower, out stuck), stuck);
            Stand(hut.Door + Vec2.FromYaw(hut.Yaw) * 5f);
            H.Yaw = hut.Yaw + 180f;
            Game.World.Camera.Snap(H.Yaw);
            bool shot = false;
            float first = 0f;
            for (float t = 0f; t < 70f && S.Cycle.Phase == DayPhase.Day; t += Frame)
            {
                if (first == 0f && S.Inner(hut).Count > 0) first = (float)S.PlayTime;
                if (!shot && S.PlayTime > 20f) { shot = true; yield return Shot("trial_people"); }
                yield return null;
            }
            Check("Ночь через минуту", S.Cycle.Phase == DayPhase.Night && S.PlayTime > 58f && S.PlayTime < 63f, $"{S.PlayTime:0} с");
            Check("Люди пришли сами", S.Folk.Settled == S.Folk.Beds, $"{S.Folk.Settled} из {S.Folk.Beds}");
            Check("Жители обставляют дом", S.Inner(hut).Count > 0, $"вещей {S.Inner(hut).Count}, первая на {first:0} с");
            Stand(HutRoom.Place(hut, new Vec2(0f, 1.1f)));
            H.Yaw = hut.Yaw + 180f;
            Game.World.Camera.Snap(H.Yaw);
            yield return Wait(1f);
            yield return Shot("trial_room");
            Stand(S.Heart.Position + new Vec2(3f, 0f));
            for (float t = 0f; t < 60f && S.Enemies.FindAll(e => e.Alive && Vec2.Distance(e.Position, H.Position) < 14f).Count < 3; t += Frame) yield return null;
            yield return Shot("trial_night");
            Check("Мертвецы пришли", S.Enemies.Count > 0, $"рядом {S.Enemies.FindAll(e => e.Alive && Vec2.Distance(e.Position, H.Position) < 14f).Count}");
            S.Hero.Heal(1000f);
            foreach (var e in S.Enemies.ToArray()) if (e.Alive) S.StrikeEnemy(e, 99999f, H.Position);
            for (float t = 0f; t < 120f && S.Cycle.Day < 2; t += Frame)
            {
                foreach (var e in S.Enemies.ToArray()) if (e.Alive) S.StrikeEnemy(e, 99999f, H.Position);
                yield return null;
            }
            Check("Наступил второй день", S.Cycle.Day == 2 && S.Status == SessionStatus.Playing, $"день {S.Cycle.Day}, {S.Status}");
            string saved = Game.SaveNow();
            Check("Проба не трогает сохранение", saved.Contains("не сохраняется"), saved);
        }

        IEnumerator Residents(Building hut)
        {
            // Дорогу из деревни проверяет -kotdFolk: здесь люди уже дома и занимаются бытом.
            for (int id = 1; id <= 3; id++) Hire(id, Job.None, hut.Door + Vec2.FromYaw(hut.Yaw + id * 25f - 50f) * 3f);
            int before = S.Inner(hut).Count;
            bool shot = false;
            Stand(HutRoom.Place(hut, new Vec2(1.4f, 0.8f)));
            float t = 0f;
            for (; t < 230f && S.Inner(hut).Count < before + 3; t += Frame)
            {
                foreach (var v in S.Folk.People)
                    if (!shot && v.Inside == hut && Game.Play.People.Find(v) is VillagerActor a && a.Act == VillagerAct.Hammer)
                    {
                        shot = true;
                        H.Yaw = (v.Position - H.Position).Yaw;
                        Game.World.Camera.Snap(H.Yaw);
                        yield return Wait(0.8f);
                        yield return Shot("furnishing");
                    }
                yield return null;
            }
            Check("Жители сами обставили дом", S.Inner(hut).Count >= before + 3, $"было {before}, стало {S.Inner(hut).Count} за {t:0} с, уют {HutRoom.Comfort(hut, S.Buildings)}");
            Stand(HutRoom.Place(hut, new Vec2(0f, 1.1f)));
            H.Yaw = hut.Yaw + 180f;
            Game.World.Camera.Snap(H.Yaw);
            yield return Wait(0.8f);
            yield return Shot("room_furnished");
        }

        IEnumerator Smithy(Vec2 camp)
        {
            var bench = Put(BuildingType.Workbench, camp, 5f, 300f);
            Check("Верстак стоит", bench != null);
            if (bench == null) yield break;
            Stand(bench.Position + bench.Footprint.Forward * 1.3f);
            H.Yaw = (bench.Position - H.Position).Yaw;
            Supply();
            foreach (var (item, count) in new[] { (ItemId.Iron, 30), (ItemId.Gold, 6), (ItemId.Crystal, 2), (ItemId.Cloth, 6) }) S.Bag.Add(item, count);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Craft, 3f);
            C.Interact = true;
            yield return Until(() => Game.Top is BagScreen, 3f);
            Check("Экран ремесла открыт", Game.Top is BagScreen);
            foreach (var (tab, name) in new[] { ("Инструменты", "craft_tools"), ("Оружие", "craft_weapons"), ("Доспехи", "craft_armor"), ("Еда и зелья", "craft_supplies") })
            {
                Tap(b => UiKit.TextOf(b) != null && UiKit.TextOf(b).text == tab);
                yield return Drawn();
                yield return Shot(name);
            }
            Game.Back();
            yield return Wait(0.3f);
            string failed = "";
            foreach (var item in new[] { ItemId.SteelSword, ItemId.Gambeson, ItemId.IronShield, ItemId.HealPotion, ItemId.Bow, ItemId.Arrow })
            {
                Supply();
                if (!Game.Play.Craft(System.Array.Find(Recipe.All, r => r.Result.Item == item), out string problem)) failed += $" {Kotd.Core.Items.Name(item)}: {problem};";
            }
            Check("Меч, доспех, щит, зелье и лук сделаны", failed.Length == 0, failed);
            Check("Меч и доспех действуют", S.Might > 1.2f && S.Ward > 0.1f, $"сила ×{S.Might:0.00}, защита {S.Ward * 100f:0}%");
        }

        IEnumerator Ranged(Vec2 camp)
        {
            int shots = 0;
            void Launched(ArmoryShot shot) => shots++;
            S.ArmoryLaunched += Launched;
            S.Bag.Add(ItemId.Arrow, 10);
            Stand(camp + new Vec2(-3f, -3f));
            if (S.Hero.Tool != ItemId.Bow) Game.Play.Use(ItemId.Bow, out _);
            yield return Wait(0.5f);
            C.Attack = C.AttackHeld = true;
            yield return null;
            C.Attack = false;
            for (float t = 0f; t < 1.4f; t += Frame) { C.AttackHeld = true; yield return null; }
            Check("Герой целится из лука", Game.Play.Hero.Aiming);
            yield return Shot("bow_aim");
            C.AttackHeld = false; C.AttackReleased = true;
            yield return null;
            C.AttackReleased = false;
            yield return Wait(1f);
            Check("Стрела выпущена", shots == 1, shots.ToString());
            Game.Play.Use(ItemId.Bow, out _);

            Supply();
            var ballista = Put(BuildingType.Ballista, camp, 7f, 100f);
            Check("Баллиста стоит", ballista != null);
            if (ballista != null)
            {
                S.Bag.Add(ItemId.Bolt, 5);
                yield return Man(ballista, "ballista");
                C.Attack = C.AttackHeld = true;
                yield return null;
                C.Attack = false;
                for (float t = 0f; t < 1.6f; t += Frame) { C.AttackHeld = true; yield return null; }
                C.AttackHeld = false; C.AttackReleased = true;
                yield return null;
                C.AttackReleased = false;
                yield return Wait(1f);
                Check("Баллиста выстрелила", shots == 2, shots.ToString());
                yield return Leave(ballista);
            }
            S.ArmoryLaunched -= Launched;
            yield return Towers(camp);
        }

        /// <summary>Улучшает постройку до уровня по правилам игры, материалы выданы.</summary>
        bool Promote(Building b, int level)
        {
            while (b.Level < level)
            {
                Supply();
                if (b.NextTier == null) return false;
                foreach (var part in b.NextTier.Cost.Parts) if (S.Bag.Count(part.Item) < part.Count) S.Bag.Add(part.Item, part.Count);
                Stand(b.Position + Vec2.FromYaw(b.Yaw) * (b.Def.Depth * 0.5f + 1.2f));
                if (S.Upgrade(b, out string problem)) continue;
                Note($"  {b.Name} не улучшается: {problem}");
                return false;
            }
            return true;
        }

        /// <summary>Башня каждого уровня: подъём, стойка с луком наверху, снимок со стороны, спуск.</summary>
        IEnumerator Towers(Vec2 camp)
        {
            Supply();
            var tower = Put(BuildingType.Tower, camp, 8f, 150f);
            Check("Башня стоит", tower != null);
            if (tower == null) yield break;
            if (S.Bag.Count(ItemId.Bow) == 0) { S.Bag.Add(ItemId.Bow, 1); S.Bag.Add(ItemId.Arrow, 20); }
            for (int level = 1; level <= 1 + tower.Def.Upgrades.Length; level++)
            {
                if (tower.Level < level && !(Promote(S.Heart, level) && Promote(tower, level))) yield break;
                yield return Wait(0.6f);
                yield return Man(tower, $"tower_{level}");
                if (S.HeroStation != tower) yield break;
                if (S.Hero.Tool != ItemId.Bow) Game.Play.Use(ItemId.Bow, out _);
                yield return Wait(0.4f);
                C.Attack = C.AttackHeld = true;
                yield return null;
                C.Attack = false;
                for (float t = 0f; t < 1.2f; t += Frame) { C.AttackHeld = true; yield return null; }
                yield return Shot($"tower_{level}_aim");
                // Взгляд со стороны: не упирается ли голова в крышу.
                var eye = Game.World.Camera;
                var was = eye.Watch;
                var head = H.Position.ToWorld(H.Elevation + 1.2f);
                eye.Watch = () => (head + Quaternion.Euler(0f, tower.Yaw + 55f, 0f) * new Vector3(0f, 0.35f, 4.6f), head);
                C.AttackHeld = true;
                yield return Wait(0.3f);
                yield return Shot($"tower_{level}_side");
                eye.Watch = was;
                C.AttackHeld = false; C.AttackReleased = true;
                yield return null;
                C.AttackReleased = false;
                yield return Wait(1f);
                var ceiling = Physics.Raycast(H.Position.ToWorld(H.Elevation + 0.4f), Vector3.up, out var hit, 6f, 1 << Layers.Buildings) ? hit.distance + 0.4f : -1f;
                Note($"  Башня, уровень {level}: площадка на {H.Elevation - tower.Elevation:0.00} м, до крыши {ceiling:0.00} м");
                yield return Leave(tower);
            }
        }

        IEnumerator Man(Building b, string shot)
        {
            var a = S.Anchor(b);
            var outward = (a.Entry - b.Position).Normalized;
            Stand(a.Entry + outward * 0.6f);
            H.Yaw = (b.Position - H.Position).Yaw;
            Game.World.Camera.Snap(H.Yaw);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Station && Game.Play.Current.Building == b, 3f);
            C.Interact = true;
            yield return Until(() => S.HeroStation == b && !Game.Play.Hero.StationTransition, 6f);
            Check(b.Name + ": герой на месте", S.HeroStation == b, $"высота {H.Elevation - b.Elevation:0.0} м, до входа {Vec2.Distance(H.Position, S.Anchor(b).Entry):0.0} м, вход {(S.Anchor(b).Valid ? "свободен" : "закрыт")}, рядом: {Game.Play.Current.Kind} {Game.Play.Current.Building?.Name}, занят {Game.Play.Hero.Busy}");
            yield return Wait(0.6f);
            yield return Shot(shot);
        }

        IEnumerator Leave(Building b)
        {
            C.Interact = true;
            yield return Until(() => S.HeroStation == null && !Game.Play.Hero.StationTransition, 6f);
            Check(b.Name + ": герой сошёл", S.HeroStation == null);
        }

        IEnumerator Sleepers(Building hut)
        {
            Dusk(75f);
            Stand(S.Heart.Position + new Vec2(2.6f, 0f));
            int Beds() { int n = 0; foreach (var b in S.Inner(hut)) if (b.Def.Type == BuildingType.Bed) n++; return n; }
            int Lying() { int n = 0; foreach (var v in S.Folk.People) if (v.Inside == hut && Game.Play.People.Find(v)?.Act == VillagerAct.Sleep) n++; return n; }
            yield return Until(() => S.Cycle.Phase == DayPhase.Night, 120f);
            _always = () => { H.Health = 100f; if (S.Heart != null) S.Heart.Health = S.Heart.MaxHealth; };
            Stand(HutRoom.Place(hut, new Vec2(0f, 0.9f)));
            H.Yaw = hut.Yaw + 180f;
            Game.World.Camera.Snap(H.Yaw);
            yield return Until(() => Lying() >= Mathf.Min(3, Beds()), 25f);
            yield return Wait(1.5f);
            int inside = 0;
            foreach (var v in S.Folk.People) if (v.Inside == hut) inside++;
            Check("Ночью жители спят в кроватях", Lying() >= 1 && Lying() >= Mathf.Min(inside, Beds()), $"в доме {inside}, кроватей {Beds()}, спят лёжа {Lying()}");
            yield return Shot("sleepers");
        }

        IEnumerator Crowd(Vec2 camp)
        {
            // Открытое место у сердца, герой не отбивается: видно, как подходит толпа.
            Stand(camp + new Vec2(0f, -3.4f));
            H.Yaw = 180f;
            Game.World.Camera.Snap(180f);
            float widest = 0f, struck = 0f;
            int most = 0;
            _always = () => { if (H.Health < 100f) struck += 1f; H.Health = 100f; H.Stamina = 100f; if (S.Heart != null) S.Heart.Health = S.Heart.MaxHealth; };
            for (float t = 0f; t < 110f && widest < 230f; t += Frame)
            {
                var yaws = new List<float>();
                foreach (var e in S.Enemies) if (e.Alive && Vec2.Distance(e.Position, H.Position) < 3f) yaws.Add(Mathf.Repeat((e.Position - H.Position).Yaw, 360f));
                most = Mathf.Max(most, yaws.Count);
                if (yaws.Count >= 3)
                {
                    yaws.Sort();
                    float gap = 360f - yaws[yaws.Count - 1] + yaws[0];
                    for (int i = 1; i < yaws.Count; i++) gap = Mathf.Max(gap, yaws[i] - yaws[i - 1]);
                    widest = Mathf.Max(widest, 360f - gap);
                }
                yield return null;
            }
            Game.World.Camera.Pitch = 42f;
            yield return Wait(0.4f);
            yield return Shot("surrounded");
            Check("Толпа окружает героя", widest > 150f, $"охват {widest:0}°, рядом до {most}");
            Check("И бьёт его", struck > 2f, $"{struck:0} ударов");
            _always = null;
        }
    }
}
