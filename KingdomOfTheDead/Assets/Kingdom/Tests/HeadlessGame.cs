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
        GridNav _nav;
        int _navVersion = -1;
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
            if (_nav != null && _navVersion == S.BuildingsVersion && Vec2.Distance(center, _navCenter) < 15f) return;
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
            var walls = new List<Obb>();
            foreach (var b in S.Buildings) if (b.BlocksPath) walls.Add(b.Footprint.Grow(0.35f));
            _nav = new GridNav(center, 74, step, p =>
            {
                if (!PlanningGrid.InBounds(p) || trunks.Contains(Key(p)) || Map.Grid.IsWater(p) && Map.WaterDepth(p) > MapData.WadeDepth) return false;
                foreach (var w in walls) if (w.Contains(p)) return false;
                return true;
            });
            foreach (var w in _walks.Values) w.Age = 99;
        }
        static int Key(Vec2 p) => (int)MathF.Round(p.X * 2 + 4000) << 14 | (int)MathF.Round(p.Z * 2 + 4000);

        public void Step(float dt)
        {
            S.Tick(dt);
            Bot?.Tick(dt);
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
            var desired = e.Brain.Desired == TargetKind.None ? (S.Heart != null ? TargetKind.Heart : TargetKind.Hero) : e.Brain.Desired;
            bool heart = desired == TargetKind.Heart && S.Heart != null;
            var goal = heart ? S.Heart.Position : S.Hero.Position;
            w.Age += dt;
            if (w.Age > (heart ? 2f : 0.4f) || w.For != desired)
            {
                float near = heart ? S.Heart.Footprint.Radius + 0.75f : 1.0f;
                w.Complete = _nav.Connected(e.Position, goal, near);
                w.Barrier = w.Complete ? null : BarrierPicker.Pick(e.Position, goal, S.Buildings);
                w.Path = w.Barrier != null ? _nav.Find(e.Position, w.Barrier.Footprint.Closest(e.Position), out _, 0.9f) : _nav.Find(e.Position, goal, out _, near);
                w.Next = 1; w.Age = 0; w.For = desired;
            }
            var senses = new ZombieSenses
            {
                Self = e.Position, Hero = S.Hero.Position, Yaw = e.Yaw, HeroAlive = S.Hero.Alive, Heart = S.Heart, PathComplete = w.Complete,
                Barrier = w.Barrier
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
            Enemy near = null; float best = 40;
            foreach (var e in S.Enemies) { if (!e.Alive) continue; float d = Vec2.Distance(e.Position, h.Position); if (d < best) { best = d; near = e; } }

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
            if (near == null) return;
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
