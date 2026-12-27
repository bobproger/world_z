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
        /// <summary>За сколько секунд тетива натягивается полностью. Отпустить можно и раньше — выстрел будет слабее.</summary>
        public static float Charge(ItemId id) => id == ItemId.Crossbow ? 0.95f : 0.75f;
        /// <summary>Меньше этой доли натяжения стрела не вылетает.</summary>
        public const float MinPull = 0.3f;
        /// <summary>Сила выстрела по натяжению: растёт всё быстрее, как у настоящего лука.</summary>
        public static float Power(float pull) { pull = Num.Clamp01(pull); return (pull * pull + 2f * pull) / 3f; }
        public static float ReleaseSeconds(ItemId id) => id == ItemId.Crossbow ? 23f / 30f : 19f / 30f;
        public static float Recovery(ItemId id) => id == ItemId.Crossbow ? .85f : .48f;
        public static float Range(ItemId id) => id == ItemId.Crossbow ? 44f : 36f;
        public static float Range(ItemId id, float pull) => Range(id) * (0.45f + 0.55f * Power(pull));
        public const float HeadShot = 1.6f;
        /// <summary>Сколько метров мимо тела прощает прицел: на телефоне палец закрывает цель. Дальше — больше, но в градусах это меньше.</summary>
        public static float Assist(float distance) => 0.22f + 0.028f * distance;
        public static string Prefix(ItemId id) => id == ItemId.Crossbow ? "Crossbow_" : "Bow_";
        public static float Damage(ItemId id) => id == ItemId.Crossbow ? 64f : 36f;
        /// <summary>Стрела летит 60 метров в секунду.</summary>
        internal static float Travel(float distance) => Num.Clamp(distance / 60f, .06f, 1f);
    }

    public sealed class ArmoryState
    {
        public ItemId Charging { get; private set; }
        public int Arrows { get; private set; }
        public int Bolts { get; private set; }
        float _started, _next;
        /// <summary>Доля натяжения последнего выстрела, 0–1.</summary>
        public float Pull { get; private set; } = 1f;
        public int Ammo(ItemId weapon) => weapon == ItemId.Crossbow ? Bolts : Arrows;

        /// <summary>Дольше тетиву не держат, с.</summary>
        public const float MaxHold = 60f;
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
                // У баллисты свой запас: она стоит на месте, и носить к ней болты незачем.
                if (!siege && Ammo(weapon) <= 0) return ArmoryResult.NoAmmo;
                Charging = weapon; _started = now;
                return ArmoryResult.Started;
            }
            if (action != ArmoryAction.Release || Charging != weapon) return ArmoryResult.Ignored;
            float held = now - _started;
            Cancel();
            float pull = held / (siege ? SiegeRules.ChargeSeconds : ArmoryRules.Charge(weapon));
            // Сеть доставляет «зажал» и «отпустил» неровно: у самой границы хозяин не придирается.
            if (pull < ArmoryRules.MinPull * 0.6f) return ArmoryResult.TooSoon;
            if (held > MaxHold || !siege && Ammo(weapon) <= 0 || now < _next) return ArmoryResult.Ignored;
            Pull = Num.Clamp(pull + 1e-4f, ArmoryRules.MinPull, 1f);
            if (siege) { }
            else if (weapon == ItemId.Bow) Arrows--; else Bolts--;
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

        internal void OnArmoryLaunched(ArmoryShot shot)
        {
            // Ложе баллисты смотрит туда, куда ушёл болт: у гостя другого знака нет.
            if (shot.Siege) foreach (var b in Buildings) if (b.Def.Type == BuildingType.Ballista && Vec2.Distance(b.Position, shot.From) < 2.2f) b.Turret = (shot.To - shot.From).Yaw;
            ArmoryLaunched?.Invoke(shot);
        }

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
            if (result == ArmoryResult.Fired && !siege) Bag.Remove(ArmoryRules.Ammunition(weapon), 1);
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
            float power = ArmoryRules.Power(state.Pull), damage = (siege ? SiegeRules.Damage * SiegeRules.Power(station.Level) : ArmoryRules.Damage(weapon)) * power;
            float reach = siege ? SiegeRules.Range : ArmoryRules.Range(weapon, state.Pull), fromHeight = height + 1.2f;
            // Друг целится в то, что видит с задержкой сети: ему прощается лишний метр.
            float ease = state == Armory ? 0.1f : 1.1f;
            Vec2 to = origin + Vec2.FromYaw(yaw) * reach;
            float toHeight = fromHeight + MathF.Tan(Num.Clamp(pitch, -80f, 80f) * Angles.Deg2Rad) * reach;
            if (wyrm != null && AimsAt(origin, height, yaw, pitch, reach, wyrm, ease) && !ArmoryBlocked(origin, fromHeight, wyrm.Position, wyrm.Elevation) && Free(origin, fromHeight, wyrm.Position, wyrm.Elevation) >= 1f)
            {
                Loose(origin, fromHeight, wyrm, damage, Shooter(state), weapon, siege);
                return result;
            }
            if (target != null && AimsAt(origin, height, yaw, pitch, reach, target, ease) && !ArmoryBlocked(origin, fromHeight, target.Position, target.Elevation + .95f) && Free(origin, fromHeight, target.Position, target.Elevation + .95f) >= 1f)
            {
                bool head = InHead(origin, height, yaw, pitch, target);
                if (head) damage *= ArmoryRules.HeadShot;
                to = target.Position;
                toHeight = head ? target.Elevation + target.Def.Height * 0.9f
                    : Num.Clamp(Line(fromHeight, pitch, Vec2.Distance(origin, to)), target.Elevation + 0.4f, target.Elevation + target.Def.Height * 0.8f);
            }
            else if (game != null && AimsAt(origin, height, yaw, pitch, reach, game, ease) && !ArmoryBlocked(origin, fromHeight, game.Position, game.Elevation + game.Def.Aim) && Free(origin, fromHeight, game.Position, game.Elevation + game.Def.Aim) >= 1f)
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
                // Ствол на пути ловит стрелу: она остаётся в дереве, а не пролетает лес насквозь.
                float k = Free(origin, fromHeight, to, toHeight);
                if (k < 1f) { toHeight = Num.Lerp(fromHeight, toHeight, k); to = origin + (to - origin) * k; }
            }
            var shot = new ArmoryShot(weapon, origin, fromHeight, to, toHeight, ArmoryRules.Travel(Vec2.Distance(origin, to)), siege);
            if (target != null || game != null) _armoryShots.Add(new PendingArmory { By = Shooter(state), Target = target, Game = game, Shot = shot, Left = shot.Duration, Damage = damage,
                // Пока стрела летит, цель успевает шагнуть: верный прицел за это не наказывают.
                Slack = (game != null ? .9f : .6f) + shot.Duration * (game != null ? game.Def.Run : target.Def.RunPace) });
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

        /// <summary>На какой высоте линия прицела проходит на таком удалении.</summary>
        static float Line(float from, float pitch, float distance) => from + MathF.Tan(Num.Clamp(pitch, -80f, 80f) * Angles.Deg2Rad) * distance;

        public static bool AimsAt(Vec2 origin, float height, float yaw, float pitch, float range, Enemy enemy, float ease = 0f) =>
            enemy != null && enemy.Alive && Passes(origin, height, yaw, pitch, range, enemy.Position, enemy.Elevation + enemy.Def.Height * 0.5f, enemy.Def.Radius, enemy.Def.Height * 0.5f, ease);
        public static bool AimsAt(Vec2 origin, float height, float yaw, float pitch, float range, Beast game, float ease = 0f) =>
            game != null && game.Alive && Passes(origin, height, yaw, pitch, range, game.Position, game.Elevation + game.Def.Aim, game.Def.Radius, game.Def.Aim * 0.5f, ease);

        /// <summary>По летящему целиться труднее, поэтому прицел прощает больше, а видно его издалека: стрела вверх достаёт дальше, чем по пешему.</summary>
        public static bool AimsAt(Vec2 origin, float height, float yaw, float pitch, float range, Dragon d, float ease = 0f) =>
            d != null && d.Alive && d.State != DragonState.Leave && Passes(origin, height, yaw, pitch, range + 14f, d.Position, d.Elevation, Dragon.Radius, Dragon.Radius, ease + 2f);

        /// <summary>Линия прицела проходит через тело или рядом с ним.</summary>
        static bool Passes(Vec2 origin, float height, float yaw, float pitch, float range, Vec2 at, float middle, float radius, float half, float ease)
        {
            var offset = at - origin;
            float d = offset.Length, slack = ArmoryRules.Assist(d) + ease;
            if (d < .35f || d > range + radius) return false;
            float turn = Angles.Delta(yaw, offset.Yaw);
            if (MathF.Abs(turn) > 60f || MathF.Abs(MathF.Sin(turn * Angles.Deg2Rad)) * d > radius + slack) return false;
            return MathF.Abs(Line(height + 1.2f, pitch, d) - middle) <= half + slack;
        }

        /// <summary>Прицел смотрит точно в голову.</summary>
        public static bool InHead(Vec2 origin, float height, float yaw, float pitch, Enemy e)
        {
            var offset = e.Position - origin;
            float d = offset.Length, side = MathF.Abs(MathF.Sin(Angles.Delta(yaw, offset.Yaw) * Angles.Deg2Rad)) * d;
            return side <= e.Def.Radius * 0.8f + 0.004f * d && MathF.Abs(Line(height + 1.2f, pitch, d) - (e.Elevation + e.Def.Height * 0.92f)) <= e.Def.Height * 0.1f + 0.004f * d;
        }

        /// <summary>Докуда стрела героя летит между стволами: 1 — путь свободен, меньше — доля пути до дерева.</summary>
        public Func<Vec2, float, Vec2, float, float> ArmoryTrunk;
        float Free(Vec2 a, float h1, Vec2 b, float h2) => ArmoryTrunk?.Invoke(a, h1, b, h2) ?? 1f;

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
                    || s.ToHeight < e.Elevation - .5f || s.ToHeight > e.Elevation + e.Def.Height + .6f || ArmoryBlocked(s.From, s.FromHeight, s.To, s.ToHeight)) continue;
                OnWoundSeen(e, StrikeEnemy(e, p.Damage, s.From, p.By), s.From);
            }
        }
    }
}
