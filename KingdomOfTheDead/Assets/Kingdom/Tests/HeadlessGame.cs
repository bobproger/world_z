using System;
using System.Collections.Generic;
using Kotd.Core;

namespace Kotd.Tests
{
    /// <summary>
    /// Партия без движка: те же правила, что в игре, плюс простое движение по сетке вместо NavMesh.
    /// Нужна, чтобы проходить сценарий приёмки и сверять баланс за секунды.
    /// </summary>
    public sealed class HeadlessGame
    {
        sealed class Walk { public List<Vec2> Path = new List<Vec2>(); public int Next; public float Age = 99; public bool Complete = true; public TargetKind For; public Building Barrier; }

        public GameSession S;
        public readonly MapData Map;
        public HeroBot Bot;
        readonly Dictionary<int, Walk> _walks = new Dictionary<int, Walk>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>();
        /// <summary>Зомби ворота не проходят, конь проходит, а житель ещё и перелезает через стены: сетки разные, как области NavMesh в игре.</summary>
        GridNav _nav, _folk, _horse;
        int _navVersion = -1, _navFelled;
        Vec2 _navCenter;

        public HeadlessGame(MapData map, int seed, GameConfig config = null)
        {
            Map = map;
            S = Game.New(seed, config);
            map.Harvest = S.Harvest;
            Bot = new HeroBot(this);
        }

        public Building Heart(Vec2 p)
        {
            S.Bag.Add(ItemId.Wood, 12); S.Bag.Add(ItemId.Stone, 6);
            return S.Build(BuildingDef.Get(BuildingType.Heart), p, 0, Map, out var r) ?? throw new Exception(r.Message);
        }

        /// <summary>Замкнутый частокол вокруг точки. Деревья, которые мешают, убираются без добычи.</summary>
        public int Ring(Vec2 c, float radius, bool gate, bool free = true)
        {
            int n = (int)MathF.Ceiling(MathF.PI / MathF.Asin(1.5f / radius) - 0.02f), built = 0;
            for (int i = 0; i < n; i++)
            {
                float a = 360f * i / n;
                var def = BuildingDef.Get(gate && i == 0 ? BuildingType.Gate : BuildingType.Palisade);
                if (free) foreach (var p in def.Cost.Parts) S.Bag.Add(p.Item, p.Count);
                var b = S.Build(def, c + Vec2.FromYaw(a) * (1.5f / MathF.Tan(MathF.PI / n)), a, Map, out var r);
                if (b != null) built++;
                else if (free) throw new Exception($"секция {i}: {r.Message}");
            }
            return built;
        }

        void Navigate()
        {
            var center = S.Heart != null ? S.Heart.Position : S.Hero.Position;
            if (_nav != null && _navVersion == S.BuildingsVersion && Vec2.Distance(center, _navCenter) < 15f && (_folk != null || S.Folk.Count == 0) && (_horse != null || !S.Steed.Owned) && _navFelled == S.Harvest.ChangedCount) return;
            _navVersion = S.BuildingsVersion;
            _navCenter = center;
            _trees.Clear();
            Map.Nearby(center, 105, _trees, null);
            var trunks = new HashSet<int>();
            const float step = 0.5f;
            foreach (var t in _trees)
            {
                if (S.Harvest.StateOf(t.Id) != HarvestState.Intact) continue;
                float r = Map.SpeciesOf(t).Trunk * t.Scale + 0.35f;
                for (float dx = -r; dx <= r; dx += step * 0.5f)
                    for (float dz = -r; dz <= r; dz += step * 0.5f)
                        if (dx * dx + dz * dz <= r * r) trunks.Add(Key(t.Position + new Vec2(dx, dz)));
            }
            GridNav Grid(bool gates, bool climbs)
            {
                var walls = new List<Obb>();
                foreach (var b in S.Buildings) if (b.BlocksPath && (!gates || b.Def.Type != BuildingType.Gate) && !(climbs && Climb.Over(b))) walls.Add(b.Footprint.Grow(0.35f));
                return new GridNav(center, 74, step, p =>
                {
                    if (!PlanningGrid.InBounds(p) || trunks.Contains(Key(p)) || Map.Grid.IsWater(p) && Map.WaterDepth(p) > MapData.WadeDepth) return false;
                    foreach (var w in walls) if (w.Contains(p)) return false;
                    return true;
                }, climbs ? p => Trail.Toll(S.Buildings, p, 0.35f) : (Func<Vec2, float>)null);
            }
            _nav = Grid(false, false);
            _folk = S.Folk.Count > 0 ? Grid(true, true) : null;
            _horse = S.Steed.Owned ? Grid(true, false) : null;
            _navFelled = S.Harvest.ChangedCount;
            foreach (var w in _walks.Values) w.Age = 99;
        }
        static int Key(Vec2 p) => (int)MathF.Round(p.X * 2 + 4000) << 14 | (int)MathF.Round(p.Z * 2 + 4000);

        public void Step(float dt)
        {
            S.Tick(dt);
            Bot?.Tick(dt);
            foreach (var v in S.Folk.People) if (v.Stage != VillagerStage.Hidden) Move(v, dt);
            MoveSteed(dt);
            if (S.Enemies.Count == 0) return;
            Navigate();
            for (int i = S.Enemies.Count - 1; i >= 0; i--)
            {
                var e = S.Enemies[i];
                if (!e.Alive) { _walks.Remove(e.Id); S.Forget(e); continue; }
                Move(e, dt);
            }
        }

        void Move(Enemy e, float dt)
        {
            if (!_walks.TryGetValue(e.Id, out var w)) _walks[e.Id] = w = new Walk();
            var home = S.Aim(e);
            var desired = e.Brain.Desired == TargetKind.None ? (home != null ? TargetKind.Heart : TargetKind.Hero) : e.Brain.Desired;
            bool heart = desired == TargetKind.Heart && home != null;
            bool alive = S.Hunt(e, out var spot);
            var solid = heart ? S.Heart : desired == TargetKind.Building ? e.Brain.Nest : null;
            bool back = e.Lair != null && e.Brain.Desired == TargetKind.None;
            var goal = back ? e.Bed : solid != null ? solid.Position : desired == TargetKind.Villager ? e.Brain.Prey.Position : spot;
            w.Age += dt;
            if (w.Age > (solid != null ? 2f : 0.4f) || w.For != desired)
            {
                float near = solid != null ? solid.Footprint.Radius + 0.75f : 1.0f;
                w.Complete = _nav.Connected(e.Position, goal, near);
                if (!w.Complete) w.Barrier = WeakSpot.Pick(e, goal, S, w.Barrier);
                else
                {
                    float way = 0f;
                    var road = desired == TargetKind.Villager ? null : _nav.Find(e.Position, goal, out _, near);
                    for (int i = 1; road != null && i < road.Count; i++) way += Vec2.Distance(road[i - 1], road[i]);
                    w.Barrier = road == null ? null : WeakSpot.Shortcut(e, goal, way, S, w.Barrier);
                    if (w.Barrier != null) w.Complete = false;
                }
                w.Path = w.Barrier != null ? _nav.Find(e.Position, w.Barrier.Footprint.Closest(e.Position), out _, 0.9f) : e.Post.HasValue && desired == TargetKind.Hero ? _nav.Find(e.Position, e.Post.Value, out _, 0.4f) : _nav.Find(e.Position, goal, out _, near);
                w.Next = 1; w.Age = 0; w.For = desired;
            }
            var senses = new ZombieSenses
            {
                Self = e.Position, Hero = spot, Yaw = e.Yaw, HeroAlive = alive, Heart = home, Bed = e.Lair != null ? e.Bed : (Vec2?)null, PathComplete = w.Complete,
                Barrier = w.Barrier, Prey = S.PreyFor(e), Post = e.Post, Around = e.Around, Grudge = e.Grudge
            };
            var intent = e.Brain.Tick(dt, senses);
            if (intent.Turn) e.Yaw = Angles.MoveTowards(e.Yaw, intent.FaceYaw, 240f * dt);
            if (intent.Move)
            {
                float left = (intent.Run ? e.Def.RunPace : e.Def.WalkPace) * dt;
                while (left > 0 && w.Next < w.Path.Count)
                {
                    var to = w.Path[w.Next] - e.Position;
                    float d = to.Length;
                    if (d <= left) { e.Position = w.Path[w.Next++]; left -= d; continue; }
                    e.Position += to * (left / d);
                    left = 0;
                }
                e.Elevation = Map.Grid.Elevation(e.Position);
            }
            if (!intent.Contact) return;
            var hit = S.ResolveEnemyContact(e);
            if (hit.Landed) Bot?.OnHit(hit);
        }

        // ---------------------------------------------------------------- жители и конь

        sealed class Trip { public Journey Way; public List<Vec2> Path = new List<Vec2>(); public int Next; public Vec2 Goal = new Vec2(-9999, 0); public GridNav On; public bool Blocked, Arrived; public float Age; }
        readonly Dictionary<int, Trip> _trips = new Dictionary<int, Trip>();
        readonly Trip[] _steeds = new Trip[Stud.Count];
        /// <summary>Наибольшая глубина, где побывал хоть один житель или конь, и наибольший шаг за тик сверх возможного: телепортов быть не должно.</summary>
        public float FolkDeepest, FolkJump;
        /// <summary>Хоть один житель перелез через стену.</summary>
        public bool Climbed;
        static readonly Vec2 Nowhere = new Vec2(-9999, 0);

        /// <summary>То же, что делает в игре Walker: у сердца — по навигации поселения, дальше — по тропе.</summary>
        Vec2 Travel(Trip t, bool horse, Vec2 at, Vec2 goal, float near, float slack, float step, float dt)
        {
            t.Blocked = t.Arrived = false;
            if (!t.Way.Choose(at, goal, S.Heart != null ? S.Heart.Position : Nowhere)) { t.Blocked = t.Way.Trail.Failed; return at; }
            if (t.Way.ByTrail)
            {
                t.Goal = Nowhere;
                at = t.Way.Trail.Walk(at, step);
                t.Arrived = t.Way.Arrived;
                return at;
            }
            Navigate();
            var net = horse ? _horse : _folk;
            // Перелезть через стену дольше, чем пройти то же место шагом.
            if (!horse) foreach (var b in S.Buildings) if (b.BlocksPath && Climb.Over(b) && b.Footprint.Distance(at) < 0.4f) { step = Math.Min(step, 2f * Climb.Gap(b.Def) / new Climb(b.Def).Length * dt); Climbed = true; break; }
            bool last = Vec2.Distance(t.Way.Target, goal) < 0.1f;
            t.Age += dt;
            if (t.On != net || Vec2.Distance(t.Goal, t.Way.Target) > 0.4f || t.Next >= t.Path.Count && t.Age > 0.5f)
            {
                // Сначала вплотную, как в игре, а если не пускают — на допустимое расстояние.
                float close = last ? Math.Max(0.55f, near) : 1.5f;
                t.On = net; t.Goal = t.Way.Target; t.Next = 1; t.Age = 0f;
                if (last && !net.Connected(at, t.Goal, close)) close = Math.Max(close, slack);
                if (!net.Connected(at, t.Goal, close)) { t.Blocked = true; t.Path.Clear(); return at; }
                t.Path = net.Find(at, t.Goal, out _, close);
            }
            while (step > 0 && t.Next < t.Path.Count)
            {
                var to = t.Path[t.Next] - at;
                float d = to.Length;
                if (d <= step) { at = t.Path[t.Next++]; step -= d; continue; }
                at += to * (step / d);
                step = 0;
            }
            t.Arrived = last && t.Next >= t.Path.Count;
            return at;
        }

        static Vec2 Straight(Vec2 at, Vec2 to, float step) { var d = to - at; return d.Length <= step ? to : at + d * (step / d.Length); }

        void Move(Villager v, float dt)
        {
            if (!_trips.TryGetValue(v.Def.Id, out var t)) _trips[v.Def.Id] = t = new Trip { Way = new Journey(Map, S.Buildings) };
            var intent = v.Brain.Tick(dt, S, new VillagerSenses { Blocked = t.Blocked, Arrived = t.Arrived });
            if (intent.Turn) v.Yaw = Angles.MoveTowards(v.Yaw, intent.FaceYaw, 360f * dt);
            t.Blocked = t.Arrived = false;
            if (!intent.Move) return;
            var before = v.Position;
            float step = (intent.Run ? Villager.RunPace : Villager.WalkPace) * dt;
            if (intent.Straight)
            {
                v.Position = Straight(v.Position, intent.Destination, step);
                v.Elevation = v.Hideout?.Elevation ?? v.Elevation;
                t.Goal = Nowhere;
            }
            else
            {
                if (S.Heart == null) return;
                v.Position = Travel(t, false, v.Position, intent.Destination, intent.Near, intent.Slack, step, dt);
                v.Elevation = Map.Grid.Elevation(v.Position);
                FolkDeepest = Math.Max(FolkDeepest, Map.WaterDepth(v.Position));
            }
            if (Vec2.Distance(before, v.Position) > 0.001f) v.Yaw = (v.Position - before).Yaw;
            FolkJump = Math.Max(FolkJump, Vec2.Distance(before, v.Position) - Villager.RunPace * dt);
        }

        /// <summary>Конь без всадника. Под седлом его ведёт Ride.</summary>
        void MoveSteed(float dt)
        {
            foreach (var h in S.Stud.All) if (!h.Wild && !h.Ridden && h.Rider == null) MoveSteed(h, dt);
        }

        void MoveSteed(Steed h, float dt)
        {
            var t = _steeds[h.Index] ??= new Trip { Way = new Journey(Map, S.Buildings, Steed.Radius, false) };
            var intent = h.Tick(dt, t.Blocked, t.Arrived);
            t.Blocked = t.Arrived = false;
            if (intent.Turn) h.Yaw = Angles.MoveTowards(h.Yaw, intent.FaceYaw, 90f * dt);
            if (!intent.Move) return;
            var before = h.Position;
            float step = intent.Pace * dt;
            if (intent.Straight) { h.Carry(Straight(before, intent.Destination, step), Map.Grid.Elevation(before)); t.Goal = Nowhere; }
            else
            {
                var at = Travel(t, true, before, intent.Destination, 0.1f, intent.Slack, step, dt);
                h.Carry(at, Map.Grid.Elevation(at));
                FolkDeepest = Math.Max(FolkDeepest, Map.WaterDepth(at));
            }
            if (!intent.Back && Vec2.Distance(before, h.Position) > 0.001f) h.Yaw = (h.Position - before).Yaw;
            FolkJump = Math.Max(FolkJump, Vec2.Distance(before, h.Position) - step);
        }

        /// <summary>Езда: джойстик отклонён на tilt в сторону course.</summary>
        public void Ride(float tilt, bool sprint, float course, float dt)
        {
            var h = S.Steed;
            SteedMotion.Ride(ref h.Speed, ref h.Yaw, tilt, sprint, course, dt);
            var at = h.Position + Vec2.FromYaw(h.Yaw) * (h.Speed * dt);
            h.Carry(at, Map.Grid.Elevation(at));
        }
    }

    /// <summary>Игрок средней руки: собирает ресурсы, строится, ночью дерётся сериями ударов, иногда закрывается щитом.</summary>
    public sealed class HeroBot
    {
        readonly HeadlessGame _g;
        readonly HeroAttackRun _attack = new HeroAttackRun();
        Rng _rng = new Rng(99);
        float _blockFor, _stunned, _rest;
        public float BlockSkill = 0.5f;
        public bool Fights = true;
        public int BlocksDone, HitsTaken, Swings;
        public Func<float, bool> Day;

        public HeroBot(HeadlessGame g) { _g = g; }
        GameSession S => _g.S;

        public void OnHit(HitReport r) { if (r.Side == ShieldSide.Front && r.Blocked) BlocksDone++; if (r.Dealt > 0) { HitsTaken++; if (!r.Blocked) { _stunned = 0.35f; _attack.Cancel(); } } }

        public void Tick(float dt)
        {
            var h = S.Hero;
            if (!h.Alive) { _attack.Cancel(); return; }
            if (_stunned > 0) { _stunned -= dt; return; }
            if (S.Cycle.Phase != DayPhase.Night || S.Enemies.Count == 0) { h.Blocking = false; if (!_attack.Active) Day?.Invoke(dt); }
            if (!Fights && !_attack.Active) return;
            // Игрок держится у сердца: за дальним мертвецом в лес не убегает.
            Enemy near = null; float best = 40;
            foreach (var e in S.Enemies)
            {
                float d = e.Alive ? Vec2.Distance(e.Position, h.Position) : 99f;
                if (d < best && (d < 4f || S.Heart == null || Vec2.Distance(e.Position, S.Heart.Position) < 18f)) { best = d; near = e; }
            }

            if (_attack.Active)
            {
                _attack.Tick(dt, out int window, out _);
                if (window >= 0)
                {
                    var w = HeroAttack.All[_attack.Index].Windows[window];
                    foreach (var e in S.Enemies.ToArray()) if (e.Alive && GameSession.CanStrike(h.Position, h.Yaw, e.Position, e.Def.Radius, w.Reach)) S.StrikeEnemy(e, w.Damage, h.Position);
                }
                if (_attack.Active && !_attack.CanChain) return;
            }
            if (near == null)
            {
                if (S.Cycle.Phase != DayPhase.Night) return;
                h.Blocking = false;
                var home = S.Heart != null ? S.Heart.Position - h.Position : default;
                if (home.Length > 3.5f) { h.Position += home.Normalized * (4.5f * dt); h.Yaw = home.Yaw; }
                return;
            }
            if (h.Health < 45 && (S.Bag.Count(ItemId.Food) > 0 && S.Use(ItemId.Food, out _))) return;

            _blockFor -= dt;
            _rest = h.Stamina < 12 ? 1.6f : _rest - dt;
            bool threatened = near.Brain.State == ZombieState.Attack && near.Brain.Target == TargetKind.Hero && near.Brain.StateTime < 0.15f && best < 3;
            if (threatened && _blockFor <= 0 && _rng.Chance(BlockSkill * dt / 0.15f * 1.6f)) _blockFor = 0.75f;
            h.Yaw = Angles.MoveTowards(h.Yaw, (near.Position - h.Position).Yaw, 540 * dt);
            h.Blocking = _blockFor > 0 || _rest > 0 && best < 2.2f;
            if (h.Blocking) return;
            float reach = HeroAttack.All[HeroAttack.Next(_attack.Index, false)].Windows[0].Reach + near.Def.Radius - 0.15f;
            if (best > reach) { h.Position += (near.Position - h.Position).Normalized * Math.Min(best - reach + 0.05f, (_rest > 0 ? 1f : 4.5f) * dt); return; }
            int next = HeroAttack.Next(_attack.Index, false);
            if (h.TrySpend(HeroAttack.All[next].Stamina)) { _attack.Start(next); Swings++; }
        }
    }
}
