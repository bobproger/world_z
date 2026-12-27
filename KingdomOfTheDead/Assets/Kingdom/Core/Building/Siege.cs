using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    public readonly struct StationAnchor
    {
        public readonly Vec2 Entry, Hold;
        public readonly float Floor, Deck;
        public readonly bool Valid;
        public StationAnchor(Vec2 entry, float floor, Vec2 hold, float deck, bool valid = true)
        { Entry = entry; Floor = floor; Hold = hold; Deck = deck; Valid = valid; }
    }

    public static class SiegeRules
    {
        public const float Reach = 1.2f, ClimbSeconds = 2.9f, DescendSeconds = 2.3f, ChargeSeconds = .9f, RecoverSeconds = 1.1f, AimArc = 58f;
        /// <summary>Выстрел с рук сильнее и точнее, чем у взведённой, которая бьёт сама.</summary>
        public const float Damage = 95f, Range = 48f, OwnDamage = 44f, OwnRange = 27f, OwnEvery = 3.6f;
        /// <summary>Во сколько раз сильнее бьёт улучшенная баллиста: третий уровень — в 1,5, пятнадцатый — в 2,25.</summary>
        public static float Power(int level) => 1f + 0.25f * (Levels.Rank(level) - 1f);
        public static bool Station(Building b) => b != null && (b.Def.Type == BuildingType.Tower || b.Def.Type == BuildingType.Ballista);
        public static bool Station(BuildingType type) => type == BuildingType.Tower || type == BuildingType.Ballista;
        /// <summary>Где стоят перед лестницей башни или ложем баллисты.</summary>
        public static Vec2 Entry(BuildingType type, Vec2 position, float yaw) => position + Vec2.FromYaw(yaw) * (type == BuildingType.Tower ? 1.95f : 1.63f);
        /// <summary>Просвет, который обязан остаться у входа.</summary>
        public const float Doorway = 0.45f;
        public static float Aim(Building b, float yaw) => b.Def.Type == BuildingType.Ballista
            ? (b.Yaw + 180f) + Num.Clamp(Angles.Delta(b.Yaw + 180f, yaw), -AimArc, AimArc) : yaw;
    }

    public sealed partial class GameSession
    {
        const string LocalStationKey = "";
        readonly Dictionary<string, float> _stationReady = new Dictionary<string, float>();
        readonly Dictionary<string, Building> _stations = new Dictionary<string, Building>();
        public Building HeroStation { get; private set; }
        public event Action<Building, StationAnchor> HeroStationChanged;
        public Func<Building, StationAnchor> StationGeometry;
        public Func<Vec2, float, Vec2, float, bool> StationAccessBlocked;
        public Func<Vec2, float> StationGround;
        public Func<Vec2, float, bool> StationGroundBlocked;
        public Building StationFor(string device) => _stations.TryGetValue(device, out var station) ? station : null;

        public StationAnchor Anchor(Building b)
        {
            if (StationGeometry != null) return StationGeometry(b);
            var face = Vec2.FromYaw(b.Yaw);
            bool tower = b.Def.Type == BuildingType.Tower;
            var entry = SiegeRules.Entry(b.Def.Type, b.Position, b.Yaw);
            float ground = StationGround?.Invoke(entry) ?? Grid.Elevation(entry);
            bool free = FreeGround(b, entry, ground);
            // Прямо перед лестницей что-то стоит, как в старых сохранениях: подойти можно и чуть сбоку.
            for (int i = 0; i < 4 && !free; i++)
            {
                var aside = SiegeRules.Entry(b.Def.Type, b.Position, b.Yaw) + Vec2.FromYaw(b.Yaw + 90f) * ((i % 2 == 0 ? 1f : -1f) * (i < 2 ? 0.55f : 1.05f));
                float level = StationGround?.Invoke(aside) ?? Grid.Elevation(aside);
                if (!FreeGround(b, aside, level)) continue;
                entry = aside;
                ground = level;
                free = true;
            }
            return new StationAnchor(entry, ground, tower ? b.Position : b.Position + face * 1.064f,
                b.Elevation + (tower ? (b.Level == 2 ? 3.75f : 3.76f) : .191f), free);
        }

        // ---------------------------------------------------------------- баллиста без стрелка

        /// <summary>Сколько баллисте ещё взводиться, с.</summary>
        readonly Dictionary<int, float> _loading = new Dictionary<int, float>();

        /// <summary>За баллистой сейчас стоит герой или друг: он и стреляет.</summary>
        public bool Operated(Building b) { if (HeroStation == b) return true; foreach (var s in _stations.Values) if (s == b) return true; return false; }

        /// <summary>
        /// Баллиста бьёт и сама: взводится, поворачивается к ближайшему мертвецу перед собой и стреляет. Реже и слабее, чем с рук.
        /// Башня без лучника не стреляет: её стрелы — это стрелы людей на площадке.
        /// </summary>
        void BallistaTick(float dt)
        {
            if (Enemies.Count == 0 && Sky.Alive == 0) return;
            foreach (var b in Buildings)
            {
                if (b.Def.Type != BuildingType.Ballista || !b.IsAlive || Operated(b)) continue;
                _loading.TryGetValue(b.Id, out float wait);
                wait -= dt;
                var wyrm = Sky.InRange(b.Position, SiegeRules.OwnRange);
                if (wyrm != null && MathF.Abs(Angles.Delta(b.Yaw + 180f, (wyrm.Position - b.Position).Yaw)) > SiegeRules.AimArc) wyrm = null;
                Enemy target = null;
                if (wyrm == null)
                {
                    float best = SiegeRules.OwnRange;
                    foreach (var e in Enemies)
                    {
                        if (!e.Alive || e.Brain.State == ZombieState.Asleep) continue;
                        float d = Vec2.Distance(e.Position, b.Position);
                        if (d >= best || d < 2.2f || MathF.Abs(Angles.Delta(b.Yaw + 180f, (e.Position - b.Position).Yaw)) > SiegeRules.AimArc) continue;
                        if (wait <= 0f && !Clear(b, e)) continue;
                        best = d;
                        target = e;
                    }
                }
                if (wyrm != null || target != null) b.Turret = ((wyrm != null ? wyrm.Position : target.Position) - b.Position).Yaw;
                if (wait <= 0f && (wyrm != null || target != null))
                {
                    // Сначала ложе доворачивается, потом летит болт.
                    wait = SiegeRules.OwnEvery;
                    var from = Muzzle(b, b.Turret.Value, out float height);
                    if (wyrm != null) Loose(from, height, wyrm, SiegeRules.OwnDamage * SiegeRules.Power(b.Level), b, ItemId.Crossbow, true);
                    else
                    {
                        var shot = new ArmoryShot(ItemId.Crossbow, from, height, target.Position, target.Elevation + target.Def.Height * 0.55f, ArmoryRules.Travel(Vec2.Distance(from, target.Position)), true);
                        _armoryShots.Add(new PendingArmory { By = b, Target = target, Shot = shot, Left = shot.Duration, Damage = SiegeRules.OwnDamage * SiegeRules.Power(b.Level), Slack = .8f + shot.Duration * target.Def.RunPace });
                        OnArmoryLaunched(shot);
                    }
                }
                _loading[b.Id] = MathF.Max(wait, 0f);
            }
        }

        static Vec2 Muzzle(Building b, float yaw, out float height) { height = b.Elevation + .64f + 1.2f; return b.Position + Vec2.FromYaw(yaw) * 1.75f; }
        bool Clear(Building b, Enemy e) { var from = Muzzle(b, (e.Position - b.Position).Yaw, out float h); return !ArmoryBlocked(from, h, e.Position, e.Elevation + .95f); }

        internal string EnterStation(string key, Building b, Vec2 feet, float floor, bool alive, bool riding, float now)
        {
            if (!alive || riding || Status != SessionStatus.Playing || StationFor(key) != null) return "Нельзя занять позицию";
            if (!SiegeRules.Station(b) || !b.IsAlive || !Buildings.Contains(b)) return "Позиции больше нет";
            foreach (var occupied in _stations.Values) if (occupied == b) return "Позиция занята";
            var a = Anchor(b);
            if (!a.Valid || Vec2.Distance(feet, a.Entry) > SiegeRules.Reach || MathF.Abs(floor - a.Floor) > .9f ||
                StationAccessBlocked != null && StationAccessBlocked(feet, floor, a.Entry, a.Floor)) return "Подойди к входу";
            _stations[key] = b;
            _stationReady[key] = now + (b.Def.Type == BuildingType.Tower ? SiegeRules.ClimbSeconds : .18f);
            return null;
        }

        internal void ExitStation(string key) { _stations.Remove(key); _stationReady.Remove(key); }
        internal bool StationReady(string key, float now) => !_stationReady.TryGetValue(key, out float ready) || now + .02f >= ready;
        bool FreeGround(Building own, Vec2 at, float height)
        {
            if (!PlanningGrid.InBounds(at) || StationGroundBlocked != null && StationGroundBlocked(at, height)) return false;
            foreach (var b in Buildings)
                if (b != own && b.IsAlive && b.Def.Blocks && !(b.Def.Type == BuildingType.Gate && b.DoorOpen) && b.Footprint.Distance(at) < .38f) return false;
            return true;
        }
        internal StationAnchor EmergencyExit(Building b)
        {
            var a = Anchor(b);
            if (a.Valid) return a;
            for (int ring = 3; ring <= 9; ring++)
                for (int angle = 0; angle < 360; angle += 30)
                {
                    var p = b.Position + Vec2.FromYaw(b.Yaw + angle) * ring;
                    float y = StationGround?.Invoke(p) ?? Grid.Elevation(p);
                    if (FreeGround(b, p, y)) return new StationAnchor(p, y, p, y);
                }
            var fallback = Heart != null ? Heart.Position + Vec2.FromYaw(Heart.Yaw) * 4f : StartPosition;
            float floor = StationGround?.Invoke(fallback) ?? Grid.Elevation(fallback);
            return new StationAnchor(fallback, floor, fallback, floor);
        }

        public string ToggleStation(Building b)
        {
            if (Owner is GuestSide g) { g.Station(b?.Id ?? 0); return null; }
            if (HeroStation != null)
            {
                if (b != null) return "Сначала покинь позицию";
                var a = Anchor(HeroStation);
                if (!a.Valid) return "Выход перекрыт";
                ExitStation(LocalStationKey);
                Armory.Cancel();
                ApplyStation(null, a.Entry, a.Floor);
                return null;
            }
            var error = EnterStation(LocalStationKey, b, Hero.Position, Hero.Elevation, Hero.Alive, Steed.Ridden, (float)PlayTime);
            if (error == null)
            {
                Armory.Cancel();
                var a = Anchor(b);
                ApplyStation(b, a.Hold, a.Deck);
            }
            return error;
        }

        public void ApplyStation(Building b, Vec2 feet, float floor)
        {
            HeroStation = b;
            Hero.Position = feet;
            Hero.Elevation = floor;
            HeroStationChanged?.Invoke(b, new StationAnchor(feet, floor, feet, floor));
        }

        internal void RestoreStation(int id)
        {
            foreach (var b in Buildings)
            {
                if (b.Id != id || !SiegeRules.Station(b) || !b.IsAlive || !Hero.Alive) continue;
                _stations[LocalStationKey] = b;
                HeroStation = b;
                return;
            }
        }

        public void EjectHeroStation() { if (HeroStation != null) ClearBrokenStation(HeroStation); }

        void ClearBrokenStation(Building b)
        {
            if (HeroStation != b || Owner != null) return;
            var a = EmergencyExit(b);
            ExitStation(LocalStationKey);
            Armory.Cancel();
            ApplyStation(null, a.Entry, a.Floor);
            Say("Позиция разрушена");
        }
    }
}
