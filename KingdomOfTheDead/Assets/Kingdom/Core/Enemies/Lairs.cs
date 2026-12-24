using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Место на острове, где лежат мертвецы. Пока их не перебили, место не твоё.</summary>
    public sealed class Lair
    {
        public readonly MapPoint Site;
        /// <summary>Номер места и его опасность от 1 до 3.</summary>
        public readonly int Index, Danger;
        /// <summary>День, когда здесь никого не осталось. 0 — мертвецы на месте.</summary>
        public int ClearedOn { get; internal set; }
        public bool Cleared => ClearedOn > 0;
        /// <summary>Сколько раз место уже зачищали: второй раз добра меньше.</summary>
        public int Times { get; internal set; }
        /// <summary>Кто остался лежать, если герой ушёл. null — весь отряд, его состав зависит от дня.</summary>
        internal List<ZombieType> Rest;
        internal readonly List<Enemy> Guards = new List<Enemy>();
        internal readonly List<ZombieType> Coming = new List<ZombieType>();
        internal bool Laid;
        internal int Placed;
        internal float Quiet, Stir;

        public Lair(MapPoint site, int index, int danger) { Site = site; Index = index; Danger = danger; }
    }

    /// <summary>
    /// Мертвецы новых мест. Днём и ночью лежат как трупы и встают, когда герой подошёл вплотную или кто-то рядом уже встал.
    /// Далеко от своего места не уходят. Всех перебили — остаётся добро, а через несколько дней место могут занять снова.
    /// </summary>
    public sealed class Lairs
    {
        /// <summary>Тела появляются задолго до того, как их видно, и пропадают, когда все герои далеко, м.</summary>
        public const float Shows = 78f, Folds = 104f;
        /// <summary>Ближе этого лежащий слышит шаги. Дальше Leash от места никто не гонится.</summary>
        public const float Hears = 8f, Leash = 42f;
        /// <summary>Рядом с сердцем мертвецы не лежат: это уже поселение.</summary>
        public const float Tamed = 95f;
        /// <summary>Через столько дней пустое место могут занять снова.</summary>
        public const int Fallow = 3;
        const float Every = 0.25f, Call = 0.8f;
        const int Most = 8;

        readonly GameSession _s;
        readonly List<Obstacle> _obstacles = new List<Obstacle>();
        MapData _map;
        float _wait;
        bool _fresh = true;

        public readonly List<Lair> All = new List<Lair>();
        /// <summary>Выключается только в проверках, которым мертвецы на местах мешают.</summary>
        public bool Enabled = true;
        /// <summary>Первый встал; место очищено, и вот где лежит добро.</summary>
        public event Action<Lair, Enemy> Woken;
        public event Action<Lair, Vec2> Won;

        public Lairs(GameSession session) { _s = session; }

        /// <summary>Погост и алтарь — самые мёртвые места, заставу и двор брали приступом.</summary>
        static int DangerOf(string id) => id == "KD-E-GR" || id == "KD-E-AL" || id == "KD-N-BG" || id == "KD-N-MN" ? 3
            : id == "KD-E-NW" || id == "KD-E-S" || id == "KD-E-BU" || id == "KD-N-CP" || id == "KD-N-FM" || id == "KD-N-ST" ? 2 : 1;

        public void Enter(MapData map)
        {
            if (_map == map) return;
            _map = map;
            if (All.Count == 0) for (int i = 0; i < map.ExplorationSites.Count; i++) All.Add(new Lair(map.ExplorationSites[i], i, DangerOf(map.ExplorationSites[i].Id)));
            Recall();
        }

        public Lair Get(string id) { foreach (var l in All) if (l.Site.Id == id) return l; return null; }

        /// <summary>Место, куда нужна своя навигация: там сейчас лежат или ходят мертвецы.</summary>
        public Lair Lively(Vec2 near)
        {
            Lair best = null;
            foreach (var l in All) if (l.Laid && l.Guards.Count > 0 && (best == null || Vec2.SqrDistance(l.Site.Position, near) < Vec2.SqrDistance(best.Site.Position, near))) best = l;
            return best;
        }

        /// <summary>Сколько мертвецов стоит на ногах у места рядом с этой точкой. Работает и в мире друга.</summary>
        public Lair Fight(Vec2 at, out int foes)
        {
            foes = 0;
            foreach (var l in All)
            {
                if (l.Cleared || Vec2.SqrDistance(l.Site.Position, at) > Leash * Leash) continue;
                bool up = false;
                foreach (var e in _s.Enemies)
                    if (e.Alive && Vec2.SqrDistance(e.Position, l.Site.Position) < Leash * Leash) { foes++; up |= e.Brain.State != ZombieState.Asleep; }
                return up ? l : null;
            }
            return null;
        }

        /// <summary>Отряд места: чем опаснее место и чем позже день, тем больше и злее. Старший — первый.</summary>
        public static List<ZombieType> Band(int seed, Lair lair, int day)
        {
            var rng = Rng.For(seed, "lair", lair.Index * 100 + lair.Times);
            int count = Math.Min(Most, 2 + lair.Danger + Math.Max(0, day - 1) / 2);
            var band = new List<ZombieType>
            {
                lair.Danger == 3 ? day >= 3 ? ZombieType.Knight : ZombieType.Armored
                : lair.Danger == 2 ? day >= 6 ? ZombieType.Knight : day >= 2 ? ZombieType.Armored : ZombieType.Ordinary
                : day >= 5 ? ZombieType.Armored : ZombieType.Ordinary
            };
            while (band.Count < count)
            {
                float roll = rng.Range(0f, 1f);
                band.Add(day >= 4 && lair.Danger >= 2 && roll < 0.15f ? ZombieType.Armored : day >= 2 && roll < 0.4f ? ZombieType.Fast : ZombieType.Ordinary);
            }
            return band;
        }

        /// <summary>Добро старшего мертвеца.</summary>
        public static List<ItemStack> Trove(Lair lair)
        {
            var list = new List<ItemStack>();
            void Put(ItemId item, int count) { if (lair.Times > 1) count /= 2; if (count > 0) list.Add(new ItemStack(item, count)); }
            Put(ItemId.Iron, 2 + lair.Danger * 2);
            Put(ItemId.Gold, lair.Danger * 2);
            Put(ItemId.Arrow, 6 + lair.Danger * 4);
            Put(ItemId.Cloth, 2 + lair.Danger);
            if (lair.Danger >= 2) Put(ItemId.Bandage, 2);
            if (lair.Danger >= 3) { Put(ItemId.Crystal, 2); Put(ItemId.HealPotion, 2); }
            return list;
        }

        bool Settled(Lair l) => _s.Heart != null && Vec2.Distance(_s.Heart.Position, l.Site.Position) < Tamed;

        /// <summary>Сколько метров отсюда до ближайшего живого героя.</summary>
        float Near(Vec2 p)
        {
            float best = _s.Hero.Alive ? Vec2.Distance(_s.Hero.Position, p) : float.MaxValue;
            foreach (var f in _s.Friends) if (f.Here && f.Alive) best = MathF.Min(best, Vec2.Distance(f.Position, p));
            return best;
        }

        public void Tick(float dt)
        {
            if (_map == null || !Enabled || _s.Owner != null) return;
            _wait -= dt;
            if (_wait > 0f) return;
            _wait = Every;
            foreach (var l in All)
            {
                float far = Near(l.Site.Position);
                if (!l.Laid)
                {
                    if (l.Cleared || far > Shows || Settled(l)) continue;
                    l.Laid = true;
                    l.Placed = 0;
                    l.Quiet = l.Stir = 0f;
                    l.Coming.Clear();
                    l.Coming.AddRange(l.Rest ?? Band(_s.Seed, l, _s.Cycle.Day));
                    l.Rest = null;
                }
                // По одному телу за раз: тогда ничего не дёргается. После загрузки прямо на месте — все сразу.
                do if (l.Coming.Count > 0) { Lay(l, l.Coming[0], far); l.Coming.RemoveAt(0); }
                while (_fresh && l.Coming.Count > 0);
                if (l.Guards.Count == 0 && l.Coming.Count == 0) { l.Laid = false; l.ClearedOn = Math.Max(1, _s.Cycle.Day); continue; }
                l.Quiet = far > Folds ? l.Quiet + Every : 0f;
                if (l.Quiet > 5f) Fold(l);
                else Listen(l);
            }
            _fresh = false;
        }

        void Lay(Lair l, ZombieType type, float far)
        {
            if (!Bed(l, l.Placed++, out var at, out float yaw)) return;
            var e = _s.Bury(type, at, _map.Elevation(at), yaw, l);
            l.Guards.Add(e);
        }

        /// <summary>Сухое ровное место у самых руин: не в доме, не в дереве и не на другом теле.</summary>
        bool Bed(Lair l, int index, out Vec2 at, out float yaw)
        {
            var rng = Rng.For(_s.Seed, "lair-bed", (l.Index * 50 + l.Times) * 100 + index);
            if (index == 0) { _obstacles.Clear(); _map.Obstacles(l.Site.Position, 18f, _obstacles); }
            for (int i = 0; i < 80; i++)
            {
                float wide = i / 80f * 5f;
                at = l.Site.Position + Vec2.FromYaw(rng.Range(0f, 360f)) * (index == 0 ? rng.Range(2.5f, 5f + wide) : rng.Range(4f, 11f + wide));
                yaw = rng.Range(0f, 360f);
                if (!_map.Grid.IsRoute(at) || _map.IsWater(at) || _map.Grid.SlopeDegrees(at) > (i < 50 ? 13f : 22f)) continue;
                bool taken = false;
                foreach (var o in _obstacles) if (Vec2.Distance(o.Position, at) < o.Radius + 0.75f) { taken = true; break; }
                if (!taken) foreach (var h in _map.Village) if (h.Footprint.Distance(at) < 0.9f) { taken = true; break; }
                if (!taken) foreach (var b in _s.Buildings) if (b.Footprint.Distance(at) < 0.9f) { taken = true; break; }
                if (!taken) foreach (var g in l.Guards) if (Vec2.Distance(g.Bed, at) < 1.9f) { taken = true; break; }
                if (!taken) return true;
            }
            at = default; yaw = 0f;
            return false;
        }

        /// <summary>Кто услышал шаги — встаёт. Один уже на ногах — по очереди поднимаются и остальные.</summary>
        void Listen(Lair l)
        {
            bool up = false;
            foreach (var g in l.Guards) up |= g.Brain.State != ZombieState.Asleep;
            Enemy next = null;
            float best = float.MaxValue;
            foreach (var g in l.Guards)
            {
                if (g.Brain.State != ZombieState.Asleep) continue;
                float d = Near(g.Position);
                if (d < best) { best = d; next = g; }
            }
            if (next == null) return;
            l.Stir = up ? l.Stir + Every : 0f;
            if (best > Hears && (l.Stir < Call || best > Leash)) return;
            l.Stir = 0f;
            Wake(next, !up);
        }

        void Wake(Enemy e, bool first)
        {
            e.Brain.Wake();
            if (!first) return;
            Woken?.Invoke(e.Lair, e);
            _s.Tell("Мертвецы встают!");
        }

        /// <summary>Лежащего ранили, и он пережил удар.</summary>
        internal void OnHurt(Enemy e)
        {
            bool first = true;
            foreach (var g in e.Lair.Guards) if (g != e && g.Brain.State != ZombieState.Asleep) first = false;
            Wake(e, first);
        }

        internal void OnKilled(Enemy e)
        {
            var l = e.Lair;
            l.Guards.Remove(e);
            if (l.Guards.Count > 0 || l.Coming.Count > 0) return;
            l.Laid = false;
            l.ClearedOn = Math.Max(1, _s.Cycle.Day);
            l.Times++;
            foreach (var item in Trove(l)) _s.Drop(item, e.Position, e.Elevation);
            _s.Tell($"{l.Site.Name}: место очищено. Забери добычу");
            Won?.Invoke(l, e.Position);
        }

        /// <summary>Герои ушли: тела исчезают, а кто остался — запоминается.</summary>
        void Fold(Lair l)
        {
            l.Rest = Left(l);
            l.Laid = false;
            foreach (var g in l.Guards) _s.Unearth(g);
            l.Guards.Clear();
            l.Coming.Clear();
        }

        /// <summary>Кто сейчас держит место, для сохранения. null — отряд ещё не считали.</summary>
        internal List<ZombieType> Left(Lair l)
        {
            if (!l.Laid) return l.Rest;
            var rest = new List<ZombieType>();
            foreach (var g in l.Guards) rest.Add(g.Def.Type);
            rest.AddRange(l.Coming);
            return rest;
        }

        /// <summary>Утром: на пустое место могут прийти новые мертвецы, не чаще одного места за день.</summary>
        internal void Morning(int day)
        {
            if (_s.Owner != null || All.Count == 0) return;
            var rng = Rng.For(_s.Seed, "lair-return", day);
            int from = rng.RangeInclusive(0, All.Count - 1);
            if (rng.Range(0f, 1f) > 0.6f) return;
            for (int i = 0; i < All.Count; i++)
            {
                var l = All[(from + i) % All.Count];
                if (!l.Cleared || day - l.ClearedOn < Fallow || Settled(l) || Near(l.Site.Position) < Folds) continue;
                l.ClearedOn = 0;
                l.Rest = null;
                _s.Tell($"Мертвецы снова заняли место: {l.Site.Name}");
                return;
            }
        }

        // ---------------------------------------------------------------- сеть и сохранение

        /// <summary>Какие места очищены, по биту на место: этого друзьям достаточно, тела им приходят как любые мертвецы.</summary>
        internal int Mask { get { int m = 0; foreach (var l in All) if (l.Cleared) m |= 1 << l.Index; return m; } }
        internal void Mirror(int mask) { foreach (var l in All) l.ClearedOn = (mask >> l.Index & 1) != 0 ? Math.Max(1, l.ClearedOn) : 0; }
        internal void Restore(string id, int cleared, int times, List<ZombieType> rest) => _saved[id] = (cleared, times, rest);
        readonly Dictionary<string, (int cleared, int times, List<ZombieType> rest)> _saved = new Dictionary<string, (int, int, List<ZombieType>)>();
        /// <summary>Сохранение читается раньше, чем известна карта.</summary>
        void Recall()
        {
            foreach (var l in All) if (_saved.TryGetValue(l.Site.Id, out var was)) { l.ClearedOn = was.cleared; l.Times = was.times; l.Rest = was.rest; }
            _saved.Clear();
        }
        internal IEnumerable<(string id, int cleared, int times, List<ZombieType> rest)> Entries()
        {
            foreach (var l in All) { var rest = Left(l); if (l.Cleared || l.Times > 0 || rest != null) yield return (l.Site.Id, l.ClearedOn, l.Times, rest); }
            foreach (var kv in _saved) yield return (kv.Key, kv.Value.cleared, kv.Value.times, kv.Value.rest);
        }
    }

    public sealed partial class GameSession
    {
        public readonly Lairs Lairs;

        internal Enemy Bury(ZombieType type, Vec2 at, float elevation, float yaw, Lair lair) => AddEnemy(type, at, elevation, yaw, ZombieDef.Get(type).Health, _nextEnemy++, lair);
        /// <summary>Тело убрано далеко от всех глаз: это не смерть.</summary>
        internal void Unearth(Enemy e) { if (Enemies.Remove(e)) EnemyGone?.Invoke(e); }
        public event Action<Enemy> EnemyGone;

        /// <summary>К какому сердцу идёт этот мертвец. Тем, кто держит своё место, сердце не нужно.</summary>
        public Building Aim(Enemy e) => e.Lair != null ? null : Heart;
        /// <summary>Кого из людей он видит.</summary>
        public Villager PreyFor(Enemy e)
        {
            var v = Folk.Nearest(e.Position);
            return v != null && e.Lair != null && Vec2.Distance(v.Position, e.Lair.Site.Position) > Lairs.Leash ? null : v;
        }
    }
}
