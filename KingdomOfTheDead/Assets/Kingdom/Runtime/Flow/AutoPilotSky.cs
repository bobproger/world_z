using System.Collections;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Девятая ночь на настоящей сборке, ключ -kotdHome -kotdSky: прилетает ли дракон к сильному сердцу, как летает, жжёт и падает,
    /// приходят ли тролль и огр. Дни до неё пропущены правкой сохранения, рядовые мертвецы гибнут сразу, герой и сердце не гибнут:
    /// проверяется поведение, а не сложность.
    /// </summary>
    public sealed partial class AutoPilot
    {
        IEnumerator SkyStory(Vec2 camp)
        {
            Clear(camp, 14f);
            Supply();
            var hut = Put(BuildingType.Hut, camp, 9f, 200f);
            Supply();
            var tower = Put(BuildingType.Tower, camp, 9f, 60f);
            for (int i = -2; i <= 2; i++) { Supply(); Raise(BuildingType.Palisade, camp + new Vec2(13f, i * 3.1f), 90f); }
            Check("Сердце крепости", Promote(S.Heart, 3) && S.Heart.Level == 3, $"уровень {S.Heart.Level}");
            Hire(1, Job.Guard, camp + new Vec2(-3f, 2f));
            S.Bag.Add(ItemId.Arrow, 60);
            S.Bag.Add(ItemId.Bow, 1);
            string body = SaveCodec.Encode(S), was = $"\"day\":{{\"n\":{S.Cycle.Day}";
            Check("В сохранении есть день", body.Contains(was));
            Game.SaveNow();
            new SaveStore(Application.persistentDataPath).Write(body.Replace(was, $"\"day\":{{\"n\":{9}"));
            Game.Continue();
            yield return Until(() => Game.InGame, 90f);
            yield return Wait(0.5f);
            Check("Открылся девятый день", S.Cycle.Day == 9 && S.Heart?.Level == 3, $"день {S.Cycle.Day}, сердце {S.Heart?.Level}");
            tower = S.Buildings.Find(b => b.Def.Type == BuildingType.Tower);

            int troll = 0, ogre = 0;
            S.EnemySpawned += e => { if (e.Def.Type == ZombieType.Troll) troll++; if (e.Def.Type == ZombieType.Ogre) ogre++; };
            Enemy giant = null;
            _always = () =>
            {
                H.Health = 100f; H.Stamina = 100f;
                if (S.Heart != null) S.Heart.Health = S.Heart.MaxHealth;
                if (tower != null && tower.IsAlive) tower.Health = tower.MaxHealth;
                foreach (var v in S.Folk.People) if (v.Settled) v.Health = v.MaxHealth;
                foreach (var e in S.Enemies.ToArray())
                    if (e.Alive && (e.Def.Type != ZombieType.Troll && e.Def.Type != ZombieType.Ogre || giant != null && e != giant && giant.Alive && e.Def.Type == giant.Def.Type)) S.StrikeEnemy(e, 99999f, e.Position);
            };
            Stand(camp + new Vec2(3f, -3f));
            S.Sky.Summon();
            Dusk(6f);
            yield return Until(() => S.Cycle.Phase == DayPhase.Night, 40f);
            Check("Счёт врагов учитывает дракона", S.Sky.Left == 1, $"ждём драконов: {S.Sky.Left}");
            _frames.Clear();
            yield return Wyrm(camp);
            Speed("ночь с драконом");
            // Следующей ночью — именно «Великаны»: в обычном нападении тролль и огр приходят не каждый раз, а вместе с драконом мешали бы стрелять.
            yield return Until(() => S.Cycle.Phase == DayPhase.Day, 90f);
            S.Raids.Summon(14, RaidKind.Giants);
            S.Cycle.SkipTo(6f);
            yield return Giants(camp, () => giant, e => giant = e);
            Check("Тролль и огр пришли", troll >= 1 && ogre >= 1, $"троллей {troll}, огров {ogre}");
            giant = null;
            for (float t = 0f; t < 90f && S.Cycle.Phase == DayPhase.Night; t += Frame) { foreach (var e in S.Enemies.ToArray()) if (e.Alive) S.StrikeEnemy(e, 99999f, e.Position); yield return null; }
            yield return Until(() => S.Cycle.Phase == DayPhase.Day, 60f);
            Check("После ночи великанов рассвело", S.Cycle.Day == 9 + 2, $"день {S.Cycle.Day}, фаза {S.Cycle.Phase}");
            _always = null;
        }

        IEnumerator Watching(DragonActor a, float turn, float away, float up, string name, float wait = 0f)
        {
            var eye = Game.World.Camera;
            var was = eye.Watch;
            eye.Watch = () => (a.Body + Quaternion.Euler(0f, a.Transform.eulerAngles.y + turn, 0f) * new Vector3(0f, up, away), a.Body + Vector3.down * 0.4f);
            yield return Wait(0.2f + wait);
            yield return Shot(name);
            eye.Watch = was;
        }

        IEnumerator Wyrm(Vec2 camp)
        {
            var eye = Game.World.Camera;
            yield return Until(() => S.Sky.Dragons.Count > 0, 60f);
            var d = S.Sky.Dragons.Count > 0 ? S.Sky.Dragons[0] : null;
            Check("Дракон прилетел", d != null);
            if (d == null) yield break;
            yield return null;
            var a = Game.Play.Flock.Find(d);
            Check("У дракона есть тело", a != null && a.Transform.gameObject.activeInHierarchy);
            if (a == null) yield break;
            float low = 99f, skip = 0f;
            var last = d.Position;
            int singed = 0, hits = 0, flown = 0, breaths = 0;
            bool fire = false;
            S.Sky.Singed += (_, _) => singed++;
            S.Sky.Wounded += (_, _, from) => { if (Vec2.Distance(from, H.Position) < 1f) hits++; };
            S.ArmoryLaunched += shot => { if (shot.Weapon == ItemId.Bow && Vec2.Distance(shot.From, H.Position) < 1f) flown++; };
            System.Action follow = () =>
            {
                if (d.Alive) low = Mathf.Min(low, d.Elevation - Mathf.Max(0f, Map.Elevation(d.Position)));
                skip = Mathf.Max(skip, Vec2.Distance(last, d.Position));
                last = d.Position;
                if (d.Burns && !fire) breaths++;
                fire = d.Burns;
            };
            var guard = _always;
            _always = () => { guard(); follow(); };

            yield return Until(() => Vec2.Distance(d.Position, camp) < 34f, 25f);
            yield return Watching(a, 62f, 11f, 1.5f, "dragon_fly");
            yield return Watching(a, 150f, 9f, 3.5f, "dragon_back", 0.3f);

            // Как его видит игрок с земли.
            H.Yaw = (d.Position - H.Position).Yaw;
            var look = Game.World.Camera;
            void Track() { look.Yaw = (d.Position - H.Position).Yaw; look.Pitch = -Mathf.Atan2(d.Elevation - H.Elevation - 1.4f, Vec2.Distance(d.Position, H.Position)) * Mathf.Rad2Deg; }
            for (float t = 0f; t < 1.2f; t += Frame) { Track(); yield return null; }
            yield return Shot("dragon_from_ground");

            yield return Until(() => d.State == DragonState.Dive, 40f);
            Check("Дракон заходит на цель", d.State == DragonState.Dive, d.State.ToString());
            yield return Until(() => d.Burns && d.StateTime > 1.35f, 30f);
            Check("Дракон дышит огнём", d.Burns, $"{d.State}, высота {d.Elevation - Map.Elevation(d.Position):0.0} м");
            yield return Watching(a, 74f, 15f, -2f, "dragon_fire");
            var spot = d.Hearth.ToWorld(Map.Elevation(d.Hearth));
            var keep = eye.Watch;
            eye.Watch = () => (spot + new Vector3(5f, 2.6f, 5f), spot + Vector3.up * 0.3f);
            yield return Wait(0.6f);
            yield return Shot("dragon_ground_fire");
            eye.Watch = keep;

            // Бить его настоящим выстрелом: прицел камерой, натяжение, спуск.
            Stand(camp + new Vec2(3f, -3f));
            if (S.Hero.Tool != ItemId.Bow) Game.Play.Use(ItemId.Bow, out _);
            yield return Wait(0.4f);
            hits = flown = 0;
            for (int i = 0; i < 24 && hits < 3 && d.Alive; i++)
            {
                C.Attack = C.AttackHeld = true;
                Track();
                yield return null;
                C.Attack = false;
                for (float t = 0f; t < 1.5f; t += Frame) { C.AttackHeld = true; Track(); yield return null; }
                if (i == 1) yield return Shot("dragon_aim");
                Track();
                C.AttackHeld = false; C.AttackReleased = true;
                yield return null;
                C.AttackReleased = false;
                for (float t = 0f; t < 1.3f; t += Frame) { Track(); yield return null; }
                if (S.Bag.Count(ItemId.Arrow) < 5) S.Bag.Add(ItemId.Arrow, 20);
            }
            Check("Стрелы героя достают дракона", hits >= 2 && flown >= hits, $"выстрелов {flown}, попаданий {hits}, здоровье {d.Health:0} из {Dragon.MaxHealth:0}");
            Check("В полёте не опускается к земле", low > 5f, $"ниже всего {low:0.0} м");
            Check("Летит без скачков", skip < 1.2f, $"самый длинный шаг {skip:0.00} м за кадр");

            yield return Until(() => d.State == DragonState.Circle && Vec2.Distance(d.Position, camp) < 32f, 30f);
            int kills = S.Kills;
            S.Sky.Strike(d, 99999f, H.Position);
            Check("Сбитый засчитан", !d.Alive && S.Kills == kills + 1 && S.Sky.Quiet);
            yield return Watching(a, 80f, 12f, 1f, "dragon_falls", 0.4f);
            yield return Until(() => d.State == DragonState.Down, 8f);
            yield return Watching(a, 60f, 10f, 3.5f, "dragon_down", 1.8f);
            Check("Упал на землю и оставил добычу", d.State == DragonState.Down && S.Piles.Exists(p => Vec2.Distance(p.Position, d.Position) < 3f), $"кадров огня {breaths}, ожогов героя {singed}");
            _always = guard;
        }

        IEnumerator Giants(Vec2 camp, System.Func<Enemy> now, System.Action<Enemy> choose)
        {
            foreach (var type in new[] { ZombieType.Troll, ZombieType.Ogre })
            {
                Enemy Seek() => S.Enemies.Find(e => e.Alive && e.Def.Type == type);
                choose(null);
                yield return Until(() => Seek() != null, 150f);
                var e = Seek();
                Check($"{ZombieDef.Get(type).Name}: вышел из леса", e != null);
                if (e == null) continue;
                choose(e);
                string file = type.ToString().ToLowerInvariant();
                Stand(camp + new Vec2(3f, -3f));
                yield return Wait(1.5f);
                yield return Beholding(e, file + "_walks");
                yield return Until(() => !e.Alive || e.Brain.State == ZombieState.Attack, 90f);
                yield return Wait(0.55f);
                yield return Beholding(e, file + "_strikes");
                Check($"{e.Def.Name}: дошёл и бьёт", e.Alive && e.Brain.State != ZombieState.Dead, $"здоровье {e.Health:0} из {e.Def.Health:0}");
                S.StrikeEnemy(e, 99999f, H.Position);
                yield return Wait(1.6f);
                yield return Beholding(e, file + "_dead");
            }
        }
    }
}
