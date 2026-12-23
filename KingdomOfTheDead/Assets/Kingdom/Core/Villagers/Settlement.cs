using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Место, где на самом деле набирают воду: сухая точка на берегу или у колодца и сама вода перед ней.</summary>
    public sealed class Spring
    {
        public readonly Vec2 Bank, Water;
        public Spring(Vec2 bank, Vec2 water) { Bank = bank; Water = water; }
    }

    /// <summary>
    /// Жители и поселение: кто найден и чем занят, где жить, что есть, куда носить, что строить. Меняет только состояние партии;
    /// ходят жители снаружи, как и зомби.
    /// </summary>
    public sealed class Settlement
    {
        /// <summary>За столько секунд до ночи мирные жители бросают работу.</summary>
        public const float HideBefore = 50f;
        /// <summary>Ближе этого к сердцу пришедший считается дошедшим.</summary>
        public const float ArriveDistance = 12f;
        public const float TreeRadius = 55f, WaterRadius = 260f, PileRadius = 60f;
        public const int HeartBeds = 2, HutBeds = 3, WoodLoad = 6, MaxPlans = 24;

        readonly GameSession _s;
        public readonly List<Villager> People = new List<Villager>();
        public readonly List<Plan> Plans = new List<Plan>();
        /// <summary>Растёт при каждом изменении планов: по нему обновляются призраки построек.</summary>
        public int PlansVersion { get; private set; }
        /// <summary>Карта нужна для деревьев и воды. Подключается вместе с партией.</summary>
        public MapData Map { get; private set; }

        public event Action<Villager> Called, Arrived, Hurt, Fell;
        /// <summary>Удар топора: для щепок, звука и падения дерева.</summary>
        public event Action<Villager, VhmpRecord, HarvestResult> TreeStruck;
        public event Action<Villager, Enemy, HitReport> GuardStruck;

        readonly List<VhmpRecord> _trees = new List<VhmpRecord>();
        List<Spring> _springs;
        Vec2 _springsFor;

        public Settlement(GameSession s) { _s = s; foreach (var d in VillagerDef.All) People.Add(new Villager(d)); }

        public void Enter(MapData map) { Map = map; _springs = null; }

        // ---------------------------------------------------------------- люди

        public Villager Get(int id) { foreach (var v in People) if (v.Def.Id == id) return v; return null; }

        /// <summary>Сколько людей поселение держит: два места у сердца и по три в каждой хижине.</summary>
        public int Beds
        {
            get
            {
                int n = _s.Heart != null ? HeartBeds : 0;
                foreach (var b in _s.Buildings) if (b.IsAlive && b.Def.Type == BuildingType.Hut) n += HutBeds;
                return n;
            }
        }

        /// <summary>Пришли или уже идут.</summary>
        public int Count { get { int n = 0; foreach (var v in People) if (v.Stage != VillagerStage.Hidden) n++; return n; } }
        public int HiddenCount => People.Count - Count;

        /// <summary>Ближайший житель, которого может достать мертвец.</summary>
        public Villager Nearest(Vec2 p)
        {
            Villager best = null;
            float nearest = float.MaxValue;
            foreach (var v in People)
            {
                if (!v.Exposed) continue;
                float d = Vec2.SqrDistance(v.Position, p);
                if (d < nearest) { nearest = d; best = v; }
            }
            return best;
        }

        public int Workers(Job job) { int n = 0; foreach (var v in People) if (v.Settled && v.Job == job) n++; return n; }

        /// <summary>Позвать выжившего из укрытия. Сам идёт к сердцу пешком, поэтому дорога для него настоящая.</summary>
        public bool Call(Villager v, out string problem)
        {
            problem = null;
            if (v.Stage != VillagerStage.Hidden) { problem = v.Name + " уже с тобой"; return false; }
            if (_s.Heart == null) { problem = "Сначала поставь сердце поселения"; return false; }
            if (_s.Cycle.Phase != DayPhase.Day) { problem = "Ночью не пойдёт: приходи днём"; return false; }
            if (Count >= Beds) { problem = "Негде поселить: построй хижину"; return false; }
            v.Stage = VillagerStage.Travelling;
            v.Brain.Leave(v.Hideout);
            _s.Opened.Add(v.Def.House);
            _s.Say(v.Def.Woman ? $"{v.Name} пошла к твоему сердцу" : $"{v.Name} пошёл к твоему сердцу");
            Called?.Invoke(v);
            return true;
        }

        internal void Arrive(Villager v)
        {
            v.Stage = VillagerStage.Settled;
            v.Brain.Reconsider();
            _s.Say(v.Def.Woman ? $"{v.Name} пришла. Дай ей работу у сердца" : $"{v.Name} пришёл. Дай ему работу у сердца");
            Arrived?.Invoke(v);
        }

        public void Assign(Villager v, Job job)
        {
            if (v.Stage == VillagerStage.Hidden || v.Job == job) return;
            float share = v.Health / v.MaxHealth;
            v.Job = job;
            v.Health = share * v.MaxHealth;
            v.Brain.Reconsider();
        }

        /// <summary>Удар мертвеца. Насмерть жителей не убивают: упавший лежит раненым до утра.</summary>
        public float Wound(Villager v, float damage)
        {
            if (!v.Exposed) return 0f;
            float dealt = MathF.Min(v.Health, v.Job == Job.Guard ? damage * 0.55f : damage);
            v.Health -= dealt;
            Hurt?.Invoke(v);
            if (v.Health > 0.01f) return dealt;
            v.Health = 0f;
            if (!v.Carried.IsEmpty) { _s.Drop(v.Carried, v.Position, v.Elevation); v.Carried = default; }
            _s.Say(v.Def.Woman ? $"{v.Name} ранена" : $"{v.Name} ранен");
            Fell?.Invoke(v);
            return dealt;
        }

        internal void Tick(float dt)
        {
            if (_s.Cycle.Phase != DayPhase.Day) return;
            foreach (var v in People) if (v.Settled && !v.Wounded && v.Health < v.MaxHealth) v.Health = MathF.Min(v.MaxHealth, v.Health + dt * 0.4f);
        }

        /// <summary>Утро: раненые встают, каждый съедает порцию еды и выпивает порцию воды.</summary>
        public void Morning()
        {
            int food = 0, water = 0;
            foreach (var v in People)
            {
                if (v.Stage == VillagerStage.Hidden) continue;
                if (v.Wounded) v.Health = v.MaxHealth * 0.5f;
                v.Brain.Reconsider();
                if (!v.Settled) continue;
                bool ate = Consume(ItemId.Food), drank = Consume(ItemId.Water);
                if (!ate) food++;
                if (!drank) water++;
                v.Hungry = !ate || !drank;
            }
            if (food + water == 0) return;
            _s.Say(food == 0 ? $"Жителям не хватило воды: {water}" : water == 0 ? $"Жителям не хватило еды: {food}" : $"Жителям не хватило еды: {food} и воды: {water}");
        }

        /// <summary>Одна порция из запасов: сначала хранилища, потом куча у сердца, и только потом сумка героя.</summary>
        internal bool Consume(ItemId item)
        {
            foreach (var b in _s.Buildings) if (b.IsAlive && b.Storage != null && b.Storage.Remove(item, 1)) return true;
            if (_s.Heart != null)
                foreach (var p in _s.Piles) if (Vec2.Distance(p.Position, _s.Heart.Position) < 6f && _s.TakeFromPile(p, item, 1) > 0) return true;
            return _s.Bag.Remove(item, 1);
        }

        // ---------------------------------------------------------------- поручения

        /// <summary>Следующее дело жителя. null — дела нет, причина записана в его состоянии.</summary>
        internal Errand Choose(Villager v, bool night)
        {
            if (_s.Heart == null) return v.Brain.Excuse("Ждёт: сердца больше нет");
            if (v.Job == Job.Guard) return Guard(v, night);
            if (night) return Hide(v);
            if (v.Hungry && Consume(ItemId.Food)) v.Hungry = !Consume(ItemId.Water);
            // Груз от прежней работы сначала относит.
            if (!v.Carried.IsEmpty && v.Carried.Item != Produce(v.Job)) return Bring(v);
            switch (v.Job)
            {
                case Job.Woodcutter: return Woodcutter(v);
                case Job.Builder: return Builder(v);
                case Job.Farmer: return Farmer(v);
                case Job.WaterCarrier: return v.Carried.IsEmpty ? Water(v) : Bring(v);
                default: return new Stroll(_s, v, Post(v, 4.6f), 4, "Ждёт работы");
            }
        }

        static ItemId Produce(Job job) => job == Job.Woodcutter ? ItemId.Wood : job == Job.Farmer ? ItemId.Food : job == Job.WaterCarrier ? ItemId.Water : ItemId.None;

        Errand Woodcutter(Villager v)
        {
            if (v.Carried.Count >= WoodLoad) return Bring(v);
            Pile pile = null;
            float best = PileRadius;
            foreach (var p in _s.Piles)
            {
                // Куча у сердца уже дома.
                if (Vec2.Distance(p.Position, Yard) < 3f || Vec2.Distance(p.Position, _s.Heart.Position) > PileRadius || v.Brain.Refuses(p) || Taken(p, v)) continue;
                bool wood = false;
                foreach (var i in p.Items) wood |= i.Item == ItemId.Wood;
                float d = Vec2.Distance(p.Position, v.Position);
                if (wood && d < best) { best = d; pile = p; }
            }
            if (pile != null) return new TakePile(_s, v, pile, ItemId.Wood, WoodLoad);
            if (!v.Carried.IsEmpty) return Bring(v);
            if (!FindTree(v, out var tree)) return v.Brain.Excuse("Рядом не осталось деревьев");
            return new ChopTree(_s, v, tree, Map.SpeciesOf(tree));
        }

        bool FindTree(Villager v, out VhmpRecord tree)
        {
            tree = default;
            if (Map == null) return false;
            var depot = Depot(v, ItemId.Wood);
            var home = depot != null ? depot.Position : _s.Heart.Position;
            _trees.Clear();
            Map.Nearby(_s.Heart.Position, TreeRadius, _trees, null);
            float best = float.MaxValue;
            foreach (var t in _trees)
            {
                float score = Vec2.Distance(t.Position, v.Position) + Vec2.Distance(t.Position, home) * 0.7f;
                if (score >= best || _s.Harvest.StateOf(t.Id) != HarvestState.Intact || Map.InVillage(t.Position) || Map.WaterDepth(t.Position) > 0f) continue;
                if (v.Brain.Refuses(t.Id) || Taken(t.Id, v)) continue;
                best = score;
                tree = t;
            }
            return best < float.MaxValue;
        }

        Errand Builder(Villager v)
        {
            if (!v.Carried.IsEmpty) return Bring(v);
            var pool = _s.Resources();
            Errand best = null;
            float nearest = float.MaxValue;
            string lacking = null;
            foreach (var p in Plans)
            {
                if (v.Brain.Refuses(p) || Taken(p, v)) continue;
                if (!p.Paid && !pool.Has(p.Site.Def.Cost)) { lacking ??= pool.Missing(p.Site.Def.Cost); continue; }
                float d = p.Site.Footprint.Distance(v.Position);
                if (d < nearest) { nearest = d; best = new RaisePlan(_s, v, p); }
            }
            if (best != null) return best;
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || b.Health > b.Def.MaxHealth * 0.92f || v.Brain.Refuses(b) || Taken(b, v)) continue;
                if (!pool.Has(b.RepairCost)) { lacking ??= pool.Missing(b.RepairCost); continue; }
                float d = b.Footprint.Distance(v.Position);
                if (d < nearest) { nearest = d; best = new Mend(_s, v, b); }
            }
            return best ?? (lacking != null ? v.Brain.Excuse("Не хватает: " + lacking.ToLowerInvariant()) : new Stroll(_s, v, Post(v, 4.6f), 4, "Нечего строить и чинить"));
        }

        Errand Farmer(Villager v)
        {
            if (v.Carried.Count >= TendFarm.Load) return Bring(v);
            Building farm = null;
            float best = float.MaxValue;
            bool any = false;
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || b.Def.Type != BuildingType.Farm) continue;
                any = true;
                float d = Vec2.Distance(b.Position, v.Position);
                if (d < best && !v.Brain.Refuses(b) && !Taken(b, v)) { best = d; farm = b; }
            }
            if (farm != null) return new TendFarm(_s, v, farm);
            return v.Brain.Excuse(any ? "Нужна ещё одна ферма" : "Нужна ферма");
        }

        Errand Water(Villager v)
        {
            if (_springs == null || Vec2.Distance(_springsFor, _s.Heart.Position) > 1f) FindSprings();
            var depot = Depot(v, ItemId.Water);
            var home = depot != null ? depot.Position : _s.Heart.Position;
            Spring spring = null;
            float best = float.MaxValue;
            foreach (var w in _springs)
            {
                float d = Vec2.Distance(w.Bank, home);
                if (d < best && !v.Brain.Refuses(w)) { best = d; spring = w; }
            }
            if (spring == null) return v.Brain.Excuse(_springs.Count == 0 ? "Вода слишком далеко" : "Нет прохода к воде");
            // Туда и обратно с ведром, с запасом на обходы. Не успевает до ночи — ждёт у сердца, а не встречает её в лесу.
            float trip = (Vec2.Distance(v.Position, spring.Bank) + best) * 1.3f / Villager.WalkPace + 12f;
            if (_s.Cycle.Phase == DayPhase.Day && _s.Cycle.TimeToNight < trip) return new Stroll(_s, v, Post(v, 4.6f), 4, "Скоро ночь: за водой утром");
            return new FetchWater(_s, v, spring);
        }

        /// <summary>Настоящие места водозабора карты: колодец, корыта и берег ручья у отмеченных точек.</summary>
        void FindSprings()
        {
            _springs = new List<Spring>();
            _springsFor = _s.Heart.Position;
            if (Map == null) return;
            foreach (var p in Map.Props)
                if (MapData.KindOf(p) == PropKind.Water && Vec2.Distance(p.Position, _springsFor) < WaterRadius)
                    _springs.Add(new Spring(p.Position + (_springsFor - p.Position).Normalized * (MapData.SolidRadius(p.Model) * p.Scale + 0.6f), p.Position));
            foreach (var w in Map.WaterAccess)
            {
                if (Vec2.Distance(w.Position, _springsFor) > WaterRadius) continue;
                Vec2 bank = w.Position, water = w.Position;
                // От сухой точки карты к урезу: ближайшее направление, где начинается вода.
                for (float r = 0.5f; r <= 8f && water.Equals(w.Position); r += 0.5f)
                    for (int a = 0; a < 24; a++)
                    {
                        var p = w.Position + Vec2.FromYaw(a * 15f) * r;
                        if (Map.WaterDepth(p) < 0.08f) continue;
                        water = p + Vec2.FromYaw(a * 15f) * 0.6f;
                        bank = w.Position + Vec2.FromYaw(a * 15f) * MathF.Max(0f, r - 0.7f);
                        break;
                    }
                _springs.Add(new Spring(bank, water));
            }
        }

        Errand Bring(Villager v)
        {
            var depot = Depot(v, v.Carried.Item);
            return depot != null ? new Deliver(_s, v, depot) : v.Brain.Excuse("Нет прохода: поставь ворота");
        }

        /// <summary>Куда нести: ближайшее хранилище со свободным местом, иначе само сердце.</summary>
        Building Depot(Villager v, ItemId item)
        {
            Building best = null;
            float nearest = float.MaxValue;
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || b.Storage == null || v.Brain.Refuses(b) || b.Storage.SpaceFor(item) == 0) continue;
                float d = Vec2.Distance(b.Position, v.Position);
                if (d < nearest) { nearest = d; best = b; }
            }
            return best ?? (v.Brain.Refuses(_s.Heart) ? null : _s.Heart);
        }

        /// <summary>Место у сердца, куда складывают, пока нет сундука или амбара.</summary>
        public Vec2 Yard
        {
            get
            {
                if (_yardFor != _s.BuildingsVersion) { _yardFor = _s.BuildingsVersion; _yard = Open(_s.Heart.Position, 2.9f, 45f); }
                return _yard;
            }
        }
        Vec2 _yard;
        int _yardFor = -1;

        /// <summary>Своё место каждого у сердца: люди не толпятся в одной точке.</summary>
        Vec2 Post(Villager v, float radius) => Open(_s.Heart.Position, radius, v.Def.Id * 137.5f);

        /// <summary>Ближайшая по кругу точка, где не стоит постройка и нет воды.</summary>
        Vec2 Open(Vec2 center, float radius, float yaw)
        {
            for (int i = 0; i < 24; i++)
            {
                var p = center + Vec2.FromYaw(yaw + (i % 2 == 0 ? i : -i) * 7.5f) * radius;
                bool free = !_s.Grid.NearWater(p);
                foreach (var b in _s.Buildings) if (free && b.IsAlive && b.Def.Blocks && b.Footprint.Distance(p) < 0.6f) free = false;
                if (free) return p;
            }
            return center + Vec2.FromYaw(yaw) * radius;
        }

        Errand Hide(Villager v)
        {
            // Пока мертвецов нет, успевает донести груз.
            if (!v.Carried.IsEmpty && _s.Cycle.Phase == DayPhase.Day) return Bring(v);
            Building hut = null;
            float best = float.MaxValue;
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || b.Def.Type != BuildingType.Hut || v.Brain.Refuses(b)) continue;
                int guests = 0;
                foreach (var o in People) if (o != v && (o.Inside == b || o.Brain.Errand is TakeShelter && o.Brain.Errand.Target == b)) guests++;
                float d = Vec2.Distance(b.Position, v.Position);
                if (guests < HutBeds && d < best) { best = d; hut = b; }
            }
            if (hut != null) return new TakeShelter(_s, v, hut);
            return new Stroll(_s, v, Post(v, 2.9f), 4, "Прячется у сердца");
        }

        Errand Guard(Villager v, bool night)
        {
            Enemy enemy = null;
            float best = float.MaxValue;
            foreach (var e in _s.Enemies)
            {
                if (!e.Alive || Vec2.Distance(e.Position, _s.Heart.Position) > Fight.Leash) continue;
                float d = Vec2.Distance(e.Position, v.Position);
                if (d < best) { best = d; enemy = e; }
            }
            if (enemy != null) return new Fight(_s, v, enemy);
            if (!v.Carried.IsEmpty) return Bring(v);
            // Обход: каждый раз следующая точка круга, ночью ближе к сердцу.
            v.Brain.Rounds++;
            return new Stroll(_s, v, Open(_s.Heart.Position, night ? 5f : 8f, v.Def.Id * 137.5f + v.Brain.Rounds * 55f), 2, night ? "Стоит на страже" : "Обходит поселение");
        }

        /// <summary>Занята ли цель другим жителем.</summary>
        bool Taken(object target, Villager except)
        {
            foreach (var v in People) if (v != except && v.Brain.Errand != null && target.Equals(v.Brain.Errand.Target)) return true;
            return false;
        }

        internal void OnTreeStruck(Villager v, VhmpRecord tree, HarvestResult r) => TreeStruck?.Invoke(v, tree, r);
        internal void OnGuardStruck(Villager v, Enemy e, HitReport r) => GuardStruck?.Invoke(v, e, r);

        // ---------------------------------------------------------------- планы построек

        /// <summary>Наметить можно только при строителе: иначе план стоял бы вечно.</summary>
        public bool CanPlan => Workers(Job.Builder) > 0;

        internal void AddPlan(Plan p) { Plans.Add(p); PlansVersion++; }
        internal bool RemovePlan(Plan p) { if (!Plans.Remove(p)) return false; PlansVersion++; return true; }
    }
}
