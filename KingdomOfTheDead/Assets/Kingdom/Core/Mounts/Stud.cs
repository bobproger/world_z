using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Все лошади Вейрхольма: старый конь из деревни и шесть диких. Дикие вольно бродят по лугам, пугаются бега и мертвецов,
    /// а к тому, кто идёт шагом, привыкают: три угощения — и лошадь твоя. Приручённая ничем не отличается от первого коня.
    /// </summary>
    public sealed class Stud
    {
        public const int Wild = 6, Count = Wild + 1;
        /// <summary>Дальше этого от людей дикая лошадь просто стоит: её никто не видит.</summary>
        public const float Wake = 170f;
        /// <summary>Как далеко друг от друга живут дикие и как далеко от стоянок и городов.</summary>
        const float Apart = 300f, FromCamp = 70f, FromTown = 150f;
        static readonly string[] Coats = { "Рыжий", "Гнедой", "Вороной", "Серый", "Соловый", "Пегий" };

        readonly GameSession _s;
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>();
        MapData _map;
        public readonly List<Steed> All = new List<Steed>();

        /// <summary>Конь героя этого телефона: тот, на котором он едет или ездил последним.</summary>
        public Steed Mine { get; private set; }

        public Stud(GameSession s)
        {
            _s = s;
            for (int i = 0; i < Count; i++) All.Add(new Steed(s, i));
            Mine = All[0];
        }

        public static string CoatName(int coat) => Coats[Num.Clamp(coat, 0, Coats.Length - 1)];
        internal MapData Map => _map;

        /// <summary>Выбирает, на какого сесть. Сидя в седле, коня не меняют.</summary>
        public void Choose(Steed h) { if (h != null && !Mine.Ridden) Mine = h; }

        public Steed Of(Companion who) { foreach (var h in All) if (h.Rider == who && who != null) return h; return null; }
        public int Owned { get { int n = 0; foreach (var h in All) if (h.Owned) n++; return n; } }

        /// <summary>Конюшни делят лошадей по порядку: первая — первой, вторая — следующей. Кому не хватило, пасётся рядом.</summary>
        internal Building StableOf(Steed h)
        {
            int nth = 0;
            foreach (var x in All) { if (x == h) break; if (x.Owned) nth++; }
            foreach (var b in _s.Buildings) if (b.IsAlive && b.Def.Type == BuildingType.Stable && nth-- == 0) return b;
            return null;
        }
        internal bool AnyStable { get { foreach (var b in _s.Buildings) if (b.IsAlive && b.Def.Type == BuildingType.Stable) return true; return false; } }

        /// <summary>Свист: приходит тот, на ком ездили последним, а если он занят или не слышит — ближайший свой.</summary>
        public bool Call(out string problem)
        {
            if (Mine.Owned && Mine.Call(out problem)) return true;
            Steed near = null;
            foreach (var h in All)
                if (h != Mine && h.Owned && h.Rider == null && (AnyStable || Vec2.Distance(h.Position, _s.Hero.Position) < Steed.Hearing)
                    && (near == null || Vec2.SqrDistance(h.Position, _s.Hero.Position) < Vec2.SqrDistance(near.Position, _s.Hero.Position))) near = h;
            if (near == null) return Mine.Call(out problem);
            Choose(near);
            return near.Call(out problem);
        }

        // ---------------------------------------------------------------- луга

        /// <summary>Карта известна: диким лошадям находятся луга. Место зависит только от номера партии.</summary>
        internal void Enter(MapData map)
        {
            if (_map != null) return;
            _map = map;
            var rng = Rng.For(_s.Seed, "stud", 0);
            for (int i = 1; i < All.Count; i++)
            {
                var h = All[i];
                // Две на старом острове, четыре на новых землях.
                bool west = i <= 2;
                Vec2 best = default;
                for (int attempt = 0; attempt < 400; attempt++)
                {
                    var p = west ? new Vec2(rng.Range(-1150f, 1150f), rng.Range(-830f, 830f)) : new Vec2(rng.Range(1500f, PlanningGrid.OriginEast + PlanningGrid.SpanEast - 60f), rng.Range(-830f, 830f));
                    if (!Meadow(p, attempt < 250)) continue;
                    bool alone = true;
                    for (int k = 1; k < i; k++) alone &= Vec2.Distance(All[k].Meadow, p) > Apart * (attempt < 250 ? 1f : 0.5f);
                    if (!alone) continue;
                    best = p;
                    break;
                }
                if (best.X == 0f && best.Z == 0f) best = map.Camps[(i * 2) % map.Camps.Count].Position + new Vec2(80f, 40f);
                h.Settle(best, map.Elevation(best), rng.Range(0f, 360f));
            }
        }

        /// <summary>Открытое пологое место без воды, подальше от людей и домов.</summary>
        bool Meadow(Vec2 p, bool strict)
        {
            if (!PlanningGrid.InBounds(p) || !Trail.Passable(_map, p) || _map.Grid.SlopeDegrees(p) > 9f || _map.WaterDepth(p) > 0f || _map.InVillage(p) || Vec2.Distance(p, _map.Start.Position) < 120f) return false;
            foreach (var c in _map.Camps) if (Vec2.Distance(c.Position, p) < FromCamp) return false;
            foreach (var k in _map.Kingdoms) if (Vec2.Distance(k.Position, p) < FromTown) return false;
            foreach (var site in _map.ExplorationSites) if (Vec2.Distance(site.Position, p) < 60f) return false;
            _trees.Clear();
            _map.Nearby(p, 16f, _trees, null);
            if (_trees.Count > (strict ? 3 : 8)) return false;
            // Рядом должно быть куда убежать.
            for (int i = 0; i < 6; i++) if (!Trail.Passable(_map, p + Vec2.FromYaw(i * 60f) * 22f)) return false;
            return true;
        }

        // ---------------------------------------------------------------- время

        internal void Tick(float dt)
        {
            if (_map == null) return;
            foreach (var h in All) if (h.Wild) h.Roam(dt, _map);
        }

        /// <summary>
        /// Герой протянул угощение или просто погладил. Еда берётся из сумки того, кто кормит. false — лошадь сейчас не подпустит.
        /// </summary>
        public bool Treat(Steed h)
        {
            if (h == null || !h.Wild || !_s.Hero.Alive || h.Busy) return false;
            bool fed = _s.Bag.Remove(ItemId.Food, 1);
            if (_s.Owner != null) { _s.Owner.Treated(h, fed); return true; }
            h.Soothe(null, fed);
            return true;
        }
    }
}
