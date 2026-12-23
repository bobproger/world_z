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
        public const float Reach = 1.2f, ClimbSeconds = 2.9f, DescendSeconds = 2.3f, ChargeSeconds = .9f, RecoverSeconds = 1.4f, AimArc = 58f;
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
