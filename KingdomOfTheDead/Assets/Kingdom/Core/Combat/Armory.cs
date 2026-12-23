using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    public enum ArmoryAction { Begin = 1, Release = 2, Cancel = 3, Craft = 4 }
    public enum ArmoryResult { Ignored, Started, NoAmmo, TooSoon, Fired }

    public static class ArmoryRules
    {
        public const int GuestCapacity = 90;
        public static ItemId Ammunition(ItemId weapon) => weapon == ItemId.Crossbow ? ItemId.Bolt : ItemId.Arrow;
        public static bool IsAmmo(ItemId item) => item == ItemId.Arrow || item == ItemId.Bolt;
        public static bool Ranged(ItemId id) => id == ItemId.Bow || id == ItemId.Crossbow;
        // Invented game tuning only, shared by local and host rules.
        public static float Charge(ItemId id) => id == ItemId.Crossbow ? 17f / 30f : 20f / 30f;
        public static float ReleaseSeconds(ItemId id) => id == ItemId.Crossbow ? 23f / 30f : 19f / 30f;
        public static float Recovery(ItemId id) => id == ItemId.Crossbow ? .85f : .48f;
        public static float Range(ItemId id) => id == ItemId.Crossbow ? 22f : 18f;
        public static string Prefix(ItemId id) => id == ItemId.Crossbow ? "Crossbow_" : "Bow_";
        internal static float Damage(ItemId id) => id == ItemId.Crossbow ? 45f : 31f;
        internal static float Travel(float distance) => Num.Clamp(distance * .022f, .12f, .52f);
    }

    public sealed class ArmoryState
    {
        public ItemId Charging { get; private set; }
        public int Arrows { get; private set; }
        public int Bolts { get; private set; }
        float _started, _next;
        public int Ammo(ItemId weapon) => weapon == ItemId.Crossbow ? Bolts : Arrows;

        public void Cancel() { Charging = ItemId.None; _started = 0f; }
        public void Sync(int arrows, int bolts) { Arrows = Math.Max(0, arrows); Bolts = Math.Max(0, bolts); }
        public void Grant(ItemId item, int count)
        {
            if (count <= 0) return;
            if (item == ItemId.Arrow) Arrows = Math.Min(ArmoryRules.GuestCapacity, Arrows + count);
            if (item == ItemId.Bolt) Bolts = Math.Min(ArmoryRules.GuestCapacity, Bolts + count);
        }
        public ArmoryResult Change(ArmoryAction action, ItemId weapon, float now, bool siege = false)
        {
            if (action == ArmoryAction.Cancel) { Cancel(); return ArmoryResult.Ignored; }
            if (float.IsNaN(now) || float.IsInfinity(now)) return ArmoryResult.Ignored;
            if (!ArmoryRules.Ranged(weapon)) return ArmoryResult.Ignored;
            if (action == ArmoryAction.Begin)
            {
                if (Charging == weapon || now < _next) return ArmoryResult.Ignored;
                Cancel();
                if (Ammo(weapon) <= 0) return ArmoryResult.NoAmmo;
                Charging = weapon; _started = now;
                return ArmoryResult.Started;
            }
            if (action != ArmoryAction.Release || Charging != weapon) return ArmoryResult.Ignored;
            float held = now - _started;
            Cancel();
            if (held + 1e-5f < (siege ? SiegeRules.ChargeSeconds : ArmoryRules.Charge(weapon))) return ArmoryResult.TooSoon;
            if (held > 15f || Ammo(weapon) <= 0 || now < _next) return ArmoryResult.Ignored;
            if (weapon == ItemId.Bow) Arrows--; else Bolts--;
            _next = now + (siege ? SiegeRules.RecoverSeconds : ArmoryRules.Recovery(weapon));
            return ArmoryResult.Fired;
        }
    }

    public readonly struct ArmoryShot
    {
        public readonly ItemId Weapon;
        public readonly Vec2 From, To;
        public readonly float FromHeight, ToHeight, Duration;
        public readonly bool Siege;
        public ArmoryShot(ItemId weapon, Vec2 from, float fromHeight, Vec2 to, float toHeight, float duration, bool siege = false)
        { Weapon = weapon; From = from; FromHeight = fromHeight; To = to; ToHeight = toHeight; Duration = duration; Siege = siege; }
    }

    public sealed partial class GameSession
    {
        sealed class PendingArmory { public object By; public Enemy Target; public Beast Game; public Dragon Wyrm; public ArmoryShot Shot; public float Left, Damage, Slack; }
        readonly List<PendingArmory> _armoryShots = new List<PendingArmory>();
        internal readonly Dictionary<string, ArmoryState> GuestArmory = new Dictionary<string, ArmoryState>();
        public readonly ArmoryState Armory = new ArmoryState();
        public int Ammo(ItemId weapon) => Owner is GuestSide ? Armory.Ammo(weapon) : Bag.Count(ArmoryRules.Ammunition(weapon));
        public event Action<ArmoryShot> ArmoryLaunched;

        /// <summary>Unity binds the same solid-world check on the authority; a missing callback falls back to the planning grid.</summary>
        public Func<Vec2, float, Vec2, float, bool> ArmoryObstructed;

        internal void OnArmoryLaunched(ArmoryShot shot) => ArmoryLaunched?.Invoke(shot);

        public ArmoryResult UseArmory(ArmoryAction action, ItemId weapon, int enemy, float yaw, float pitch)
        {
            if (Owner is GuestSide guest) { guest.Armory(action, weapon, enemy, yaw, pitch); return ArmoryResult.Ignored; }
            if (Owner != null) return ArmoryResult.Ignored;
            var station = HeroStation;
            bool siege = station?.Def.Type == BuildingType.Ballista;
            if (action != ArmoryAction.Cancel && (!Hero.Alive || Steed.Ridden || station != null && (!station.IsAlive || !StationReady("", (float)PlayTime)) ||
                (siege ? weapon != ItemId.Crossbow : Hero.Tool != weapon || Bag.Count(weapon) == 0))) return ArmoryResult.Ignored;
            Armory.Sync(Bag.Count(ItemId.Arrow), Bag.Count(ItemId.Bolt));
            var result = ApplyArmory(Armory, action, weapon, enemy, Hero.Position, Hero.Elevation, Hero.Yaw, yaw, pitch, (float)PlayTime, station);
            if (result == ArmoryResult.Fired) Bag.Remove(ArmoryRules.Ammunition(weapon), 1);
            return result;
        }

        internal ArmoryResult ApplyArmory(ArmoryState state, ArmoryAction action, ItemId weapon, int enemyId, Vec2 origin, float height, float bodyYaw, float yaw, float pitch, float now, Building station = null)
        {
            bool siege = station?.Def.Type == BuildingType.Ballista;
            if (station != null && !station.IsAlive) return ArmoryResult.Ignored;
            if (siege)
            {
                if (MathF.Abs(Angles.Delta(station.Yaw + 180f, yaw)) > SiegeRules.AimArc + .5f) return ArmoryResult.Ignored;
                origin = station.Position + Vec2.FromYaw(yaw) * 1.75f;
                height = station.Elevation + .64f;
            }
            if (action != ArmoryAction.Cancel && (!PlanningGrid.InBounds(origin) || !Finite(height) || !Finite(bodyYaw) || !Finite(yaw) || !Finite(pitch)
                || MathF.Abs(Angles.Delta(bodyYaw, yaw)) > 105f)) return ArmoryResult.Ignored;
            var result = state.Change(action, weapon, now, siege);
            if (result != ArmoryResult.Fired) return result;
            Enemy target = null;
            Beast game = null;
            Dragon wyrm = null;
            if (enemyId >= Dragon.AimBase) wyrm = Sky.Get(enemyId - Dragon.AimBase);
            else if (enemyId >= Beast.AimBase) { game = Wild.Get(enemyId - Beast.AimBase); if (game != null && !(game.Present && game.Alive)) game = null; }
            else foreach (var e in Enemies) if (e.Id == enemyId && e.Alive) { target = e; break; }
            float reach = siege ? 31f : ArmoryRules.Range(weapon), fromHeight = height + 1.2f;
            Vec2 to = origin + Vec2.FromYaw(yaw) * reach;
            float toHeight = fromHeight + MathF.Tan(Num.Clamp(pitch, -55f, 55f) * Angles.Deg2Rad) * reach;
            if (wyrm != null && AimsAt(origin, height, yaw, pitch, weapon, wyrm, siege) && !ArmoryBlocked(origin, fromHeight, wyrm.Position, wyrm.Elevation))
            {
                Loose(origin, fromHeight, wyrm, siege ? 68f : ArmoryRules.Damage(weapon), Shooter(state), weapon, siege);
                return result;
            }
            if (target != null && AimsAt(origin, height, yaw, pitch, weapon, target, siege) && !ArmoryBlocked(origin, fromHeight, target.Position, target.Elevation + .95f))
            { to = target.Position; toHeight = target.Elevation + .95f; }
            else if (game != null && AimsAt(origin, height, yaw, pitch, weapon, game, siege) && !ArmoryBlocked(origin, fromHeight, game.Position, game.Elevation + game.Def.Aim))
            { to = game.Position; toHeight = game.Elevation + game.Def.Aim; }
            else
            {
                target = null; game = null;
                // Misses end at their first solid obstruction, not visibly through buildings.
                for (int i = 1; i <= 28; i++)
                {
                    float t = i / 28f;
                    var p = origin + (to - origin) * t;
                    float h = Num.Lerp(fromHeight, toHeight, t);
                    if (!ArmoryBlocked(origin, fromHeight, p, h)) continue;
                    to = p; toHeight = h; break;
                }
            }
            var shot = new ArmoryShot(weapon, origin, fromHeight, to, toHeight, ArmoryRules.Travel(Vec2.Distance(origin, to)), siege);
            if (target != null || game != null) _armoryShots.Add(new PendingArmory { By = Shooter(state), Target = target, Game = game, Shot = shot, Left = shot.Duration, Damage = siege ? 68f : ArmoryRules.Damage(weapon), Slack = game != null ? 1.1f : .6f });
            OnArmoryLaunched(shot);
            return result;
        }

        /// <summary>Долетит ли стрела лучника до середины туловища.</summary>
        internal bool Sees(Vec2 from, float floor, Enemy e) => !ArmoryBlocked(from, floor + Volley.Shoulder, e.Position, e.Elevation + .95f);

        /// <summary>
        /// Выстрел лучника поселения: та же стрела и та же проверка стен, что у героя. Промах прощается больше: он бьёт туда,
        /// где мертвец стоял, а тот за время полёта сделал шаг.
        /// </summary>
        internal void Loose(Vec2 from, float floor, Enemy target, float damage, Villager by)
        {
            float height = floor + Volley.Shoulder;
            var shot = new ArmoryShot(ItemId.Bow, from, height, target.Position, target.Elevation + .95f, ArmoryRules.Travel(Vec2.Distance(from, target.Position)));
            _armoryShots.Add(new PendingArmory { By = by, Target = target, Shot = shot, Left = shot.Duration, Damage = damage, Slack = 1.5f });
            OnArmoryLaunched(shot);
        }

        /// <summary>Учебная стрела: летит в щит лагеря и никого не ранит.</summary>
        public event Action<ArmoryShot> ArrowPractised;
        internal void ShowArrow(Vec2 from, float height, Vec2 to, float toHeight) =>
            ArrowPractised?.Invoke(new ArmoryShot(ItemId.Bow, from, height, to, toHeight, ArmoryRules.Travel(Vec2.Distance(from, to))));

        /// <summary>Чей это колчан: свой или друга.</summary>
        object Shooter(ArmoryState state)
        {
            if (state == Armory) return Hero;
            foreach (var f in Friends) if (GuestArmory.TryGetValue(f.Device, out var own) && own == state) return f;
            return null;
        }

        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);

        public static bool AimsAt(Vec2 origin, float height, float yaw, float pitch, ItemId weapon, Enemy enemy, bool siege = false) =>
            enemy != null && enemy.Alive && AimsAt(origin, height, yaw, pitch, weapon, enemy.Position, enemy.Elevation + .95f, enemy.Def.Radius, siege);
        public static bool AimsAt(Vec2 origin, float height, float yaw, float pitch, ItemId weapon, Beast game, bool siege = false) =>
            game != null && game.Alive && AimsAt(origin, height, yaw, pitch, weapon, game.Position, game.Elevation + game.Def.Aim, game.Def.Radius, siege);

        /// <summary>По летящему целиться труднее, поэтому прицел прощает больше, а видно его издалека: стрела вверх достаёт дальше, чем по пешему.</summary>
        public static bool AimsAt(Vec2 origin, float height, float yaw, float pitch, ItemId weapon, Dragon d, bool siege = false) =>
            d != null && d.Alive && d.State != DragonState.Leave && AimsAt(origin, height, yaw, pitch, weapon, d.Position, d.Elevation, Dragon.Radius + 14f, siege, 9f);

        static bool AimsAt(Vec2 origin, float height, float yaw, float pitch, ItemId weapon, Vec2 at, float middle, float radius, bool siege, float ease = 0f)
        {
            if (!ArmoryRules.Ranged(weapon)) return false;
            var offset = at - origin;
            float d = offset.Length;
            float y = MathF.Atan2(middle - (height + 1.2f), MathF.Max(.1f, d)) * Angles.Rad2Deg;
            return d >= .35f && d <= (siege ? 31f : ArmoryRules.Range(weapon)) + radius
                   && MathF.Abs(Angles.Delta(yaw, offset.Yaw)) <= 13f + ease * 0.5f && MathF.Abs(pitch - y) <= 16f + ease;
        }

        bool ArmoryBlocked(Vec2 a, float h1, Vec2 b, float h2)
        {
            if (ArmoryObstructed != null) return ArmoryObstructed(a, h1, b, h2);
            int steps = Math.Max(1, (int)MathF.Ceiling(Vec2.Distance(a, b) / .7f));
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                var p = a + (b - a) * t;
                float y = Num.Lerp(h1, h2, t);
                if (Grid.Elevation(p) > y + .12f) return true;
                foreach (var box in Buildings)
                    if (box.IsAlive && box.Def.Blocks && !(box.Def.Type == BuildingType.Gate && box.DoorOpen)
                        && box.Footprint.Distance(p) < .04f && y < box.Elevation + 2.6f) return true;
            }
            return false;
        }

        void TickArmory(float dt)
        {
            for (int i = _armoryShots.Count - 1; i >= 0; i--)
            {
                var p = _armoryShots[i]; p.Left -= dt;
                if (p.Left > 0f) continue;
                _armoryShots.RemoveAt(i);
                var e = p.Target; var s = p.Shot;
                if (p.Wyrm != null)
                {
                    float up = p.Wyrm.Elevation - s.ToHeight, miss = Vec2.Distance(p.Wyrm.Position, s.To);
                    if (p.Wyrm.Alive && miss * miss + up * up < (p.Slack + Dragon.Radius) * (p.Slack + Dragon.Radius)) Sky.Strike(p.Wyrm, p.Damage, s.From);
                    continue;
                }
                if (p.Game != null)
                {
                    var g = p.Game;
                    if (g.Alive && Vec2.Distance(g.Position, s.To) <= p.Slack + g.Def.Radius && !ArmoryBlocked(s.From, s.FromHeight, s.To, s.ToHeight)) Wild.Strike(g, p.Damage, s.From);
                    continue;
                }
                if (!e.Alive || Vec2.Distance(e.Position, s.To) > p.Slack + e.Def.Radius
                    || MathF.Abs(e.Elevation + .95f - s.ToHeight) > .8f || ArmoryBlocked(s.From, s.FromHeight, s.To, s.ToHeight)) continue;
                OnWoundSeen(e, StrikeEnemy(e, p.Damage, s.From, p.By), s.From);
            }
        }
    }
}
