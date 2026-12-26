using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Место, где на самом деле набирают воду: сухая точка на берегу или у колодца и сама вода перед ней.</summary>
    public sealed class Spring
    {
        public readonly Vec2 Bank, Water;
        public readonly Building Well;
        public Spring(Vec2 bank, Vec2 water, Building well = null) { Bank = bank; Water = water; Well = well; }
    }

    /// <summary>
    /// Жители и поселение: кто найден и чем занят, где жить, что есть, куда носить, что строить. Меняет только состояние партии;
    /// ходят жители снаружи, как и зомби.
    /// </summary>
    public sealed partial class Settlement
    {
        /// <summary>За столько секунд до ночи мирные жители бросают работу.</summary>
        public const float HideBefore = 50f;
        /// <summary>Ближе этого к сердцу пришедший считается дошедшим.</summary>
        public const float ArriveDistance = 12f;
        /// <summary>Моложе этой доли дерево не рубят: пусть подрастёт.</summary>
        public const float Grown = 0.72f;
        public const float WaterRadius = 400f, PileRadius = 60f;
        /// <summary>Дерево и камень ищут кругами: сначала рядом, потом всё дальше, и не дальше последнего круга, м.</summary>
        public static readonly float[] Rings = { 55f, 90f, 140f, 200f, 280f };
        public const float SearchMost = 280f;
        public const int HeartBeds = 2, HutBeds = 3, WoodLoad = 12, StoneLoad = 8, MaxPlans = 24;
        /// <summary>Мертвец ближе этого — мирный бросает всё и бежит.</summary>
        public const float Danger = 6f;
        /// <summary>Столько дров поселение держит про запас. Еды и воды — на два дня вперёд.</summary>
        const int WoodStock = 40, StoneStock = 20;
        /// <summary>Отдыхая, дольше стольких секунд на одном месте не задерживается.</summary>
        const float Linger = 20f;

        readonly GameSession _s;
        public readonly List<Villager> People = new List<Villager>();
        public readonly List<Plan> Plans = new List<Plan>();
        /// <summary>Растёт при каждом изменении планов: по нему обновляются призраки построек.</summary>
        public int PlansVersion { get; private set; }
        /// <summary>Карта нужна для деревьев и воды. Подключается вместе с партией.</summary>
        public MapData Map { get; private set; }

        public event Action<Villager> Called, Arrived, Hurt, Fell;
        /// <summary>Удар топора: для щепок, звука и падения дерева.</summary>
        public event Action<Villager, VhmpRecord, HarvestResult> TreeStruck, RockStruck;
        public event Action<Villager, Enemy, HitReport> GuardStruck;

        /// <summary>Всё, до чего ходят, по кругам. Собирается один раз на место сердца: перебирать пол-острова на каждый шаг нельзя.</summary>
        readonly List<VhmpRecord>[] _trees = Circles(), _rocks = Circles();
        static List<VhmpRecord>[] Circles() { var all = new List<VhmpRecord>[Rings.Length]; for (int i = 0; i < all.Length; i++) all[i] = new List<VhmpRecord>(); return all; }
        Vec2 _surveyed; bool _surveyedAny;
        List<Spring> _springs;
        Vec2 _springsFor;

        public Settlement(GameSession s) { _s = s; foreach (var d in VillagerDef.All) People.Add(new Villager(d)); }

        public void Enter(MapData map) { Map = map; _springs = null; _surveyedAny = false; _s.Wild.Enter(map); _s.Stud.Enter(map); _s.Lairs.Enter(map); _s.Realms.Enter(map); }

        // ---------------------------------------------------------------- люди

        public Villager Get(int id) { foreach (var v in People) if (v.Def.Id == id) return v; return null; }

        /// <summary>Тот же человек, а нового беженца с таким номером впускает в список. null — такого номера не бывает.</summary>
        internal Villager Admit(int id)
        {
            var v = Get(id);
            if (v != null || !(VillagerDef.Get(id) is VillagerDef def)) return v;
            People.Add(v = new Villager(def));
            return v;
        }

        /// <summary>Сколько людей поселение держит: два места у сердца и в каждой хижине. Уровень сердца здесь ничего не решает — только жильё.</summary>
        public int Beds
        {
            get
            {
                int n = _s.Heart != null ? HeartBeds : 0;
                foreach (var b in _s.Buildings) if (b.IsAlive && b.Def.Type == BuildingType.Hut) n += Levels.Beds(b.Level);
                return n;
            }
        }

        /// <summary>Пришли или уже идут.</summary>
        public int Count { get { int n = 0; foreach (var v in People) if (v.Ours) n++; return n; } }
        public int HiddenCount { get { int n = 0; foreach (var v in People) if (v.Stage == VillagerStage.Hidden) n++; return n; } }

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

        public int Settled { get { int n = 0; foreach (var v in People) if (v.Settled) n++; return n; } }
        public int Workers(Job job) { int n = 0; foreach (var v in People) if (v.Settled && v.Job == job) n++; return n; }

        /// <summary>Позвать выжившего из укрытия. Сам идёт к сердцу пешком, поэтому дорога для него настоящая.</summary>
        public bool Call(Villager v, out string problem)
        {
            problem = null;
            if (v.Stage != VillagerStage.Hidden) { problem = v.Name + " уже с тобой"; return false; }
            if (_s.Heart == null) { problem = "Сначала поставь сердце поселения"; return false; }
            if (_s.Cycle.Phase != DayPhase.Day) { problem = "Ночью не пойдёт: приходи днём"; return false; }
            if (Count >= Beds) { problem = "Негде поселить: построй хижину"; return false; }
            if (_s.Owner != null) { _s.Owner.Call(v); return true; }
            v.Stage = VillagerStage.Travelling;
            v.Brain.Leave(v.Hideout);
            _s.Opened.Add(v.Def.House);
            _s.Tell(v.Def.Woman ? $"{v.Name} пошла к твоему сердцу" : $"{v.Name} пошёл к твоему сердцу");
            Called?.Invoke(v);
            return true;
        }

        internal void Arrive(Villager v)
        {
            v.Stage = VillagerStage.Settled;
            v.Brain.Reconsider();
            _s.Tell(v.Def.Woman ? $"{v.Name} пришла и возьмётся за дело сама" : $"{v.Name} пришёл и возьмётся за дело сам");
            Arrived?.Invoke(v);
        }

        public void Assign(Villager v, Job job)
        {
            // Бойцом становятся только в лагере, и это навсегда. Ученик сначала отменяет обучение.
            if (!v.Ours || v.Job == job || v.Soldier || v.Training || CampRules.Teaches(job)) return;
            _s.Owner?.Assign(v, job);
            float share = v.Health / v.MaxHealth;
            v.Job = job;
            v.Health = share * v.MaxHealth;
            v.Brain.Reconsider();
        }

        /// <summary>Удар мертвеца. Насмерть жителей не убивают: упавший лежит раненым до утра.</summary>
        public float Wound(Villager v, float damage)
        {
            if (!v.Exposed) return 0f;
            float dealt = MathF.Min(v.Health, damage * v.Taken);
            v.Health -= dealt;
            Hurt?.Invoke(v);
            if (v.Health > 0.01f) return dealt;
            v.Health = 0f;
            if (!v.Carried.IsEmpty) { _s.Drop(v.Carried, v.Position, v.Elevation); v.Carried = default; }
            _s.Tell(v.Def.Woman ? $"{v.Name} ранена" : $"{v.Name} ранен");
            Fell?.Invoke(v);
            return dealt;
        }

        internal void Tick(float dt)
        {
            Arrivals(dt);
            Lodge();
            if (_s.Cycle.Phase != DayPhase.Day) return;
            foreach (var v in People) if (v.Settled && !v.Wounded && v.Health < v.MaxHealth) v.Health = MathF.Min(v.MaxHealth, v.Health + dt * 0.4f);
        }

        static readonly Job[] Trades = { Job.Builder, Job.Farmer, Job.Woodcutter, Job.WaterCarrier };

        /// <summary>Утро: раненые встают, каждый съедает порцию еды и выпивает порцию воды.</summary>
        public void Morning()
        {
            int food = 0, water = 0;
            Villager warned = null;
            List<Villager> leaving = null;
            foreach (var v in People)
            {
                if (!v.Ours || v.Riding) continue;
                if (v.Wounded) v.Health = v.MaxHealth * 0.5f;
                v.Brain.Reconsider();
                if (!v.Settled) continue;
                bool ate = Consume(ItemId.Food), drank = Consume(ItemId.Water);
                if (!ate) food++;
                if (!drank) water++;
                v.Hungry = !ate || !drank;
                v.Starved = v.Hungry ? v.Starved + 1 : 0;
                if (v.Starved >= Patience) (leaving ??= new List<Villager>()).Add(v);
                else if (v.Starved == Patience - 1) warned ??= v;
            }
            Part(leaving, warned);
            if (food + water == 0) return;
            _s.Tell(food == 0 ? $"Жителям не хватило воды: {water}" : water == 0 ? $"Жителям не хватило еды: {food}" : $"Жителям не хватило еды: {food} и воды: {water}");
        }

        /// <summary>На какое голодное утро подряд человек уходит, и сколько их уходит за одно утро.</summary>
        public const int Patience = 3, PartAtOnce = 2;

        /// <summary>Голодные уходят: сперва предупреждают, потом собирают вещи — по двое за утро.</summary>
        void Part(List<Villager> leaving, Villager warned)
        {
            if (leaving != null)
            {
                for (int i = 0; i < leaving.Count && i < PartAtOnce; i++)
                {
                    var v = leaving[i];
                    if (!v.Carried.IsEmpty) { _s.Drop(v.Carried, v.Position, v.Elevation); v.Carried = default; }
                    v.Leaving = true;
                    v.Brain.Reconsider();
                    _s.Tell(v.Def.Woman ? $"{v.Name} уходит: здесь голодно. Ещё можно накормить" : $"{v.Name} уходит: здесь голодно. Ещё можно накормить");
                }
            }
            else if (warned != null) _s.Tell($"{warned.Name}: ещё один голодный день, и мы уйдём");
        }

        /// <summary>Дошёл до дороги: теперь живёт в другом месте, и его койка свободна.</summary>
        internal void Gone(Villager v)
        {
            v.Leaving = false;
            v.Starved = 0;
            v.Stage = VillagerStage.Gone;
            v.Camp = null;
            v.Trade = Job.None;
            _s.Tell(v.Def.Woman ? $"{v.Name} ушла" : $"{v.Name} ушёл");
        }

        /// <summary>Одна порция из запасов: сначала хранилища, потом куча у сердца, и только потом сумка героя.</summary>
        internal bool Consume(ItemId item)
        {
            if (_s.Config.Endless) return true;
            foreach (var b in _s.Buildings) if (b.IsAlive && b.Storage != null && !ResearchDef.ReservedStorage(b.Def.Type) && b.Storage.Remove(item, 1)) return true;
            if (_s.Heart != null)
                foreach (var p in _s.Piles) if (Vec2.Distance(p.Position, _s.Heart.Position) < 6f && _s.TakeFromPile(p, item, 1) > 0) return true;
            return _s.Bag.Remove(item, 1);
        }

        // Догнать пропущенное утреннее кормление можно только полной порцией.
        // Проверяем те же хранилища, что Consume, до любого списания.
        bool HasPortion(ItemId item)
        {
            if (_s.Config.Endless || _s.Bag.Count(item) > 0 || _s.Loose(item) > 0) return true;
            foreach (var b in _s.Buildings)
                if (b.IsAlive && b.Storage != null && !ResearchDef.ReservedStorage(b.Def.Type) && b.Storage.Count(item) > 0)
                    return true;
            return false;
        }

        bool CatchUpMeal()
        {
            if (!HasPortion(ItemId.Food) || !HasPortion(ItemId.Water)) return false;
            return Consume(ItemId.Food) && Consume(ItemId.Water);
        }

        // ---------------------------------------------------------------- поручения

        /// <summary>Следующее дело жителя. null — дела нет, причина записана в его состоянии.</summary>
        internal Errand Choose(Villager v, bool night)
        {
            if (_s.Heart == null) return v.Brain.Excuse("Ждёт: сердца больше нет");
            if (v.Fighter && !night && v.Leaving && Choice(v) is Errand far) return far;
            if (v.Soldier) return Serve(v, night);
            if (v.Job == Job.Guard) return Guard(v, night);
            if (Threatened(v)) return Escape(v);
            if (night) return Hide(v);
            if (Choice(v) is Errand road) return road;
            // Груз от прежней работы сначала относит.
            if (!v.Carried.IsEmpty && v.Carried.Item != Produce(v.Job)) return Bring(v) ?? Walk(v);
            if (v.Training) return Study(v);
            var home = Homely(v);
            if (home != null) return home;
            // Освободился у складов, а в сундуке лежит чужое — сперва переложит на место. Иначе бардак так и остался бы: у каждого всегда есть своя работа.
            if (v.Job != Job.Guard && Vec2.Distance(v.Position, _s.Heart.Position) < 20f)
            {
                var order = Sort(v, false, true);
                if (order != null) return order;
            }
            var own = Own(v);
            if (own != null) return own;
            // Своего дела сейчас нет. Причину видит игрок, а человек пока помогает там, где нужнее.
            if (v.Job != Job.None) v.Brain.Reason = v.Brain.TakeExcuse();
            return Help(v) ?? Relax(v);
        }

        /// <summary>Голодный сперва поест, если появилось что. Не дождался — уходит.</summary>
        Errand Choice(Villager v)
        {
            if (v.Hungry && CatchUpMeal()) { v.Hungry = v.Leaving = false; v.Starved = 0; }
            return v.Leaving && Wayside(ArrivalFrom, v.Def.Id, out var road) ? new Depart(_s, v, road) : null;
        }

        /// <summary>Дело по его работе. null — сейчас нет, причина записана.</summary>
        Errand Own(Villager v)
        {
            switch (v.Job)
            {
                case Job.Woodcutter: return Woodcutter(v);
                case Job.Builder: return Builder(v);
                case Job.Farmer: return Farmer(v);
                case Job.Miner: return Miner(v);
                case Job.WaterCarrier: return v.Carried.IsEmpty ? Water(v) : Bring(v);
                default: return null;
            }
        }

        /// <summary>Появилось ли у того, кто пока помогает другим, дело по его собственной работе.</summary>
        internal bool Wanted(Villager v) => v.Carried.IsEmpty && Own(v) != null;

        // ---------------------------------------------------------------- помощь и досуг

        /// <summary>Что поселению нужнее всего прямо сейчас: намеченное и сломанное, потом запасы, потом вещи на земле. null — всё есть.</summary>
        Errand Help(Villager v)
        {
            if (!v.Carried.IsEmpty) return Bring(v);
            Errand found = v.Job != Job.Builder ? Builder(v) : null;
            int people = Settled;
            var need = new[] { (share: Share(v, ItemId.Water, people * 2 + 2), item: ItemId.Water), (share: Share(v, ItemId.Food, people * 2 + 2), item: ItemId.Food), (share: Share(v, ItemId.Wood, WoodStock), item: ItemId.Wood), (share: Share(v, ItemId.Stone, StoneStock), item: ItemId.Stone) };
            Array.Sort(need, (a, b) => a.share.CompareTo(b.share));
            foreach (var n in need)
            {
                if (found != null || n.share >= 1f) break;
                found = n.item == ItemId.Water ? Water(v) : n.item == ItemId.Food ? Farmer(v) : n.item == ItemId.Wood ? Woodcutter(v) : Quarry(v);
            }
            found ??= Tidy(v) ?? Sort(v, false);
            v.Brain.TakeExcuse();
            return found;
        }

        /// <summary>Какая доля нужного запаса уже есть, вместе с тем, что сейчас несут и добывают другие.</summary>
        float Share(Villager v, ItemId item, int need)
        {
            int have = _s.Resources().Count(item);
            foreach (var o in People)
            {
                if (o == v || !o.Settled) continue;
                if (o.Carried.Item == item) have += o.Carried.Count;
                else if (item == ItemId.Water && o.Brain.Errand is FetchWater) have += FetchWater.Load;
                else if (item == ItemId.Food && o.Brain.Errand is TendFarm) have += TendFarm.Load;
                else if (item == ItemId.Stone && o.Brain.Errand is BreakRock) have += StoneLoad;
                else if (item == ItemId.Wood && (o.Brain.Errand is ChopTree || o.Brain.Errand is TakePile)) have += WoodLoad;
            }
            return have / (float)need;
        }

        /// <summary>Отнести домой то, что лежит вокруг поселения.</summary>
        Errand Tidy(Villager v)
        {
            Pile best = null;
            float nearest = float.MaxValue;
            foreach (var p in _s.Piles)
            {
                float home = Vec2.Distance(p.Position, _s.Heart.Position), d = Vec2.Distance(p.Position, v.Position);
                if (home < GameSession.YardRadius || home > PileRadius || d >= nearest || v.Brain.Refuses(p) || Taken(p, v)) continue;
                nearest = d;
                best = p;
            }
            return best != null ? new TakePile(_s, v, best, best.Items[0].Item, WoodLoad) : null;
        }

        /// <summary>Дел нет: посидеть у сердца, погреться, поговорить, пройтись. Каждый раз другое и в другом месте.</summary>
        Errand Relax(Villager v)
        {
            var rng = Rng.For(_s.Seed, "relax", v.Def.Id * 4096 + v.Brain.Rounds);
            float roll = rng.NextFloat();
            // Уже отдохнул здесь: пора пройтись, иначе посиделки подряд выглядят как столб.
            if (v.Brain.Still > Linger) return Walk(v);
            if (roll < 0.45f)
            {
                Villager with = null;
                float near = 16f;
                foreach (var o in People)
                {
                    float d = Vec2.Distance(o.Position, v.Position);
                    if (o == v || !o.Free || o.Brain.Still > Linger || o.Brain.Errand is Chat || d >= near || Walled(o.Position, v.Position)) continue;
                    near = d;
                    with = o;
                }
                if (with != null)
                {
                    v.Brain.Rounds++;
                    with.Brain.Take(new Chat(_s, with, v, false));
                    return new Chat(_s, v, with, true);
                }
            }
            if (roll > 0.8f) return Walk(v);
            v.Brain.Rounds++;
            bool sit = roll < 0.55f;
            return new Rest(_s, v, Within(sit ? 3.3f : 2.7f, rng.Range(0f, 360f)), sit, rng.RangeInclusive(3, 6));
        }

        /// <summary>Пройтись по поселению, не вылезая за стену.</summary>
        Errand Walk(Villager v)
        {
            var rng = Rng.For(_s.Seed, "walk", v.Def.Id * 4096 + v.Brain.Rounds++);
            Vec2 spot = v.Position;
            for (int i = 0; i < 6 && Vec2.SqrDistance(spot, v.Position) < 9f; i++) spot = Within(rng.Range(4f, 13f), rng.Range(0f, 360f));
            return new Stroll(_s, v, spot, rng.RangeInclusive(2, 4), "Прогуливается", true);
        }

        /// <summary>Есть ли мертвец так близко, что пора бежать.</summary>
        internal bool Threatened(Villager v)
        {
            foreach (var e in _s.Enemies) if (e.Alive && e.Brain.State != ZombieState.Asleep && Vec2.SqrDistance(e.Position, v.Position) < Danger * Danger) return true;
            return false;
        }

        /// <summary>В хижину, если мертвец не ближе к двери, чем он сам, иначе туда у сердца, где мертвецы дальше всего.</summary>
        Errand Escape(Villager v)
        {
            var hut = Shelter(v);
            if (hut != null && Peril(hut.Door) > Vec2.Distance(v.Position, hut.Door)) return new TakeShelter(_s, v, hut);
            Vec2 best = v.Position;
            float most = float.MinValue;
            for (int i = 0; i < 16; i++)
            {
                var p = Within(i % 2 == 0 ? 3.2f : 8f, i * 22.5f + v.Def.Id * 7f);
                float score = MathF.Min(18f, Peril(p)) - Vec2.Distance(v.Position, p) * 0.35f;
                if (score > most) { most = score; best = p; }
            }
            // Загнали в угол: мертвец вплотную, и везде рядом другие. Отбивается, пока есть силы.
            var near = Closest(v.Position, 1.9f);
            if (near != null && v.Health > v.MaxHealth * 0.3f && Peril(best) < 3.2f) return new Fight(_s, v, near);
            return new Flee(_s, v, best);
        }

        /// <summary>Ближайший мертвец не дальше range или null.</summary>
        internal Enemy Closest(Vec2 p, float range)
        {
            Enemy best = null;
            foreach (var e in _s.Enemies)
            {
                float d = e.Alive && e.Brain.State != ZombieState.Asleep ? Vec2.Distance(e.Position, p) : float.MaxValue;
                if (d < range) { range = d; best = e; }
            }
            return best;
        }

        /// <summary>Сколько метров отсюда до ближайшего мертвеца.</summary>
        float Peril(Vec2 p)
        {
            float best = float.MaxValue;
            foreach (var e in _s.Enemies) if (e.Alive && e.Brain.State != ZombieState.Asleep) best = MathF.Min(best, Vec2.Distance(e.Position, p));
            return best;
        }

        /// <summary>Место у сердца в стороне yaw: не дальше radius и не за стеной.</summary>
        Vec2 Within(float radius, float yaw)
        {
            for (; radius > 3.4f; radius -= 1f)
            {
                var p = Open(_s.Heart.Position, radius, yaw);
                if (!Walled(_s.Heart.Position, p)) return p;
            }
            return Open(_s.Heart.Position, radius, yaw);
        }

        bool Walled(Vec2 a, Vec2 b)
        {
            foreach (var w in _s.Buildings) if (w.IsAlive && w.Def.IsWall && w.Footprint.Grow(0.5f).Raycast(a, b, out _)) return true;
            return false;
        }

        /// <summary>Просит людей выйти с места, где сейчас встанет постройка.</summary>
        internal void MakeWay(in Obb foot)
        {
            foreach (var v in People)
                if (v.Settled && v.Exposed && v.Landing == null && foot.Distance(v.Position) < Villager.Radius + 0.05f && !(v.Brain.Errand is Flee))
                    v.Brain.Take(new Stroll(_s, v, Errand.Edge(foot, v.Position, 1.2f), 1, "Отходит в сторону"));
        }

        static ItemId Produce(Job job) => job == Job.Woodcutter ? ItemId.Wood : job == Job.Farmer ? ItemId.Food : job == Job.WaterCarrier ? ItemId.Water : job == Job.Miner ? ItemId.Stone : ItemId.None;

        Errand Woodcutter(Villager v)
        {
            if (v.Carried.Count >= WoodLoad) return Bring(v);
            var pile = FindPile(v, ItemId.Wood);
            if (pile != null) return new TakePile(_s, v, pile, ItemId.Wood, WoodLoad);
            if (!v.Carried.IsEmpty) return Bring(v);
            if (!Seek(v, false, out var tree, out bool late)) return v.Brain.Excuse(late ? "Скоро ночь: за деревом утром" : "В округе не осталось деревьев");
            return new ChopTree(_s, v, tree, Map.SpeciesOf(tree));
        }

        /// <summary>Камень и руда с валунов: пока нет рудника или пока вагонетка полна.</summary>
        Errand Quarry(Villager v)
        {
            if (v.Carried.Count >= StoneLoad) return Bring(v);
            foreach (var item in new[] { ItemId.Iron, ItemId.Stone })
            {
                if (!v.Carried.IsEmpty && v.Carried.Item != item) continue;
                var pile = FindPile(v, item);
                if (pile != null) return new TakePile(_s, v, pile, item, StoneLoad);
            }
            if (!v.Carried.IsEmpty) return Bring(v);
            if (!Seek(v, true, out var rock, out bool late)) return v.Brain.Excuse(late ? "Скоро ночь: за камнем утром" : "В округе не осталось камней");
            return new BreakRock(_s, v, rock, MapData.RockRadius(Map.NameOf(rock)) * rock.Scale);
        }

        /// <summary>Ближайшая куча с такой вещью, которую ещё никто не несёт. Куча у сердца уже дома.</summary>
        Pile FindPile(Villager v, ItemId item)
        {
            Pile pile = null;
            float best = SearchMost;
            foreach (var p in _s.Piles)
            {
                float home = Vec2.Distance(p.Position, _s.Heart.Position), d = Vec2.Distance(p.Position, v.Position);
                if (d >= best || Vec2.Distance(p.Position, Yard) < 3f || home > SearchMost + 5f || v.Brain.Refuses(p) || Taken(p, v)) continue;
                bool has = false;
                foreach (var i in p.Items) has |= i.Item == item;
                if (!has || home > PileRadius && !InTime(d + home, 4f)) continue;
                best = d;
                pile = p;
            }
            return pile;
        }

        /// <summary>Успеет ли пройти столько метров и поработать до того, как пора прятаться.</summary>
        bool InTime(float way, float work) => _s.Cycle.Phase != DayPhase.Day || way * 1.25f / Villager.WalkPace + work + HideBefore < _s.Cycle.TimeToNight;

        /// <summary>
        /// Дерево или валун для работы: ближний круг, а когда в нём пусто — следующий. В круге берёт то, что ближе ему и складу.
        /// late — подходящее есть, но до ночи не успеть.
        /// </summary>
        bool Seek(Villager v, bool rocks, out VhmpRecord found, out bool late)
        {
            found = default;
            late = false;
            if (Map == null) return false;
            Survey();
            var depot = Depot(v, rocks ? ItemId.Stone : ItemId.Wood);
            var home = depot != null ? depot.Position : _s.Heart.Position;
            for (int ring = 0; ring < Rings.Length; ring++)
            {
                float best = float.MaxValue;
                foreach (var t in (rocks ? _rocks : _trees)[ring])
                {
                    float there = Vec2.Distance(t.Position, v.Position), back = Vec2.Distance(t.Position, home), score = there + back * 0.7f;
                    if (score >= best || _s.Harvest.StateOf(t.Id) != HarvestState.Intact || _s.Harvest.SizeOf(t.Id) < Grown || v.Brain.Refuses(t.Id) || Taken(t.Id, v)) continue;
                    if (ring > 0 && !InTime(there + back, 30f)) { late = true; continue; }
                    best = score;
                    found = t;
                }
                if (best < float.MaxValue) return true;
            }
            return false;
        }

        void Survey()
        {
            if (_surveyedAny && Vec2.Distance(_surveyed, _s.Heart.Position) < 1f) return;
            _surveyedAny = true;
            _surveyed = _s.Heart.Position;
            var trees = new List<VhmpRecord>();
            var rocks = new List<VhmpRecord>();
            Map.Nearby(_surveyed, SearchMost, trees, rocks);
            void Sort(List<VhmpRecord> from, List<VhmpRecord>[] to)
            {
                foreach (var ring in to) ring.Clear();
                foreach (var t in from)
                {
                    if (Map.InVillage(t.Position) || Map.WaterDepth(t.Position) > 0f) continue;
                    float d = Vec2.Distance(t.Position, _surveyed);
                    int i = 0;
                    while (i < Rings.Length - 1 && d > Rings[i]) i++;
                    to[i].Add(t);
                }
            }
            Sort(trees, _trees);
            // Мелочь не стоит похода, а в валун выше роста киркой не достать до макушки: его не бросают, просто бьют дольше.
            rocks.RemoveAll(r => MapData.RockRadius(Map.NameOf(r)) * r.Scale < 0.3f);
            Sort(rocks, _rocks);
        }

        Errand Builder(Villager v)
        {
            if (!v.Carried.IsEmpty) return Bring(v);
            var pool = _s.Resources();
            Errand best = null;
            float nearest = float.MaxValue;
            string lacking = null;
            bool far = false;
            // Строить можно где угодно, но идти туда, откуда до ночи не вернуться, люди не станут.
            bool Beyond(Vec2 at) { float d = Vec2.Distance(at, _s.Heart.Position); if (d < PileRadius || InTime(Vec2.Distance(at, v.Position) + d, 20f)) return false; far = true; return true; }
            foreach (var p in Plans)
            {
                if (v.Brain.Refuses(p) || Taken(p, v) || Beyond(p.Site.Position)) continue;
                if (!p.Paid && !pool.Has(p.Site.Def.Cost)) { lacking ??= pool.Missing(p.Site.Def.Cost); continue; }
                float d = p.Site.Footprint.Distance(v.Position);
                if (d < nearest) { nearest = d; best = new RaisePlan(_s, v, p); }
            }
            if (best != null) return best;
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || b.Health > b.MaxHealth * 0.92f || v.Brain.Refuses(b) || Taken(b, v) || Beyond(b.Position)) continue;
                if (!pool.Has(b.RepairCost)) { lacking ??= pool.Missing(b.RepairCost); continue; }
                float d = b.Footprint.Distance(v.Position);
                if (d < nearest) { nearest = d; best = new Mend(_s, v, b); }
            }
            return best ?? v.Brain.Excuse(lacking != null ? "Не хватает: " + lacking.ToLowerInvariant() : far ? "Далеко: до ночи не вернуться" : "Нечего строить и чинить");
        }

        Errand Farmer(Villager v)
        {
            if (v.Carried.Count >= TendFarm.Load) return Bring(v);
            Building farm = null;
            float best = float.MaxValue;
            // Полная верша ждать не должна: рыба в неё больше не идёт.
            foreach (var b in _s.Buildings)
                if (b.IsAlive && b.Def.Type == BuildingType.FishTrap && b.Storage.Count(ItemId.Food) >= EmptyTrap.Load && !v.Brain.Refuses(b) && !Taken(b, v)) return new EmptyTrap(_s, v, b);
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

        Errand Miner(Villager v)
        {
            Building mine = null;
            float best = float.MaxValue;
            foreach (var b in _s.Buildings)
            {
                if (!_s.MineHasRoom(b) || Taken(b, v) || v.Brain.Refuses(b)) continue;
                float d = Vec2.Distance(v.Position, b.Position);
                if (d < best) { best = d; mine = b; }
            }
            if (mine != null && v.Carried.IsEmpty) return new DigMine(_s, v, mine);
            // Вагонетка полна: шахтёр сам относит руду на склад, а не ждёт героя.
            return Sort(v, true) ?? Quarry(v);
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
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || b.Def.Type != BuildingType.Well) continue;
                var direction = (home - b.Position).Normalized;
                if (direction.Length < 0.01f) direction = Vec2.FromYaw(b.Yaw);
                var bank = b.Position + direction * 1.9f;
                float d = Vec2.Distance(bank, home);
                if (d < best && !v.Brain.Refuses(b)) { best = d; spring = new Spring(bank, b.Position, b); }
            }
            if (spring == null) return v.Brain.Excuse(_springs.Count == 0 ? "Вода слишком далеко" : "Нет прохода к воде");
            // Туда и обратно с ведром, с запасом на обходы. Не успевает до ночи — ждёт у сердца, а не встречает её в лесу.
            float trip = (Vec2.Distance(v.Position, spring.Bank) + best) * 1.3f / Villager.WalkPace + 12f;
            if (_s.Cycle.Phase == DayPhase.Day && _s.Cycle.TimeToNight < trip) return v.Brain.Excuse("Скоро ночь: за водой утром");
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
            return depot != null ? new Deliver(_s, v, depot) : v.Brain.Excuse("Не подойти ни к сердцу, ни к складу");
        }

        /// <summary>Навести порядок в хранилищах: руду из рудника и раскиданные запасы — в амбар или в свой сундук.</summary>
        Errand Sort(Villager v, bool minesOnly, bool chestsOnly = false)
        {
            if (!v.Carried.IsEmpty) return null;
            if (!Stores.Misplaced(_s.Buildings, b => v.Brain.Refuses(b) || Taken(Carry.Key(b), v), out var from, out var item, minesOnly, chestsOnly)) return null;
            return new Carry(_s, v, from, item, item == ItemId.Wood ? WoodLoad : StoneLoad);
        }

        /// <summary>Куда нести: место для этой вещи, одно на всех носильщиков, иначе само сердце.</summary>
        Building Depot(Villager v, ItemId item)
        {
            // Сундук и полка внутри хижины — домашние: снаружи до них только сквозь стену.
            return Stores.Best(_s.Buildings, item, _s.Heart.Position, b => v.Brain.Refuses(b)) ?? (v.Brain.Refuses(_s.Heart) ? null : _s.Heart);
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

        /// <summary>Ближайшая по кругу точка, где нет воды и ничего не стоит и не намечено.</summary>
        Vec2 Open(Vec2 center, float radius, float yaw)
        {
            for (int i = 0; i < 24; i++)
            {
                var p = center + Vec2.FromYaw(yaw + (i % 2 == 0 ? i : -i) * 7.5f) * radius;
                bool free = !_s.Grid.NearWater(p);
                foreach (var b in _s.Buildings) if (free && b.IsAlive && b.Def.Blocks && b.Footprint.Distance(p) < 0.6f) free = false;
                foreach (var plan in Plans) if (free && plan.Site.Def.Blocks && plan.Site.Footprint.Distance(p) < 0.6f) free = false;
                if (free) return p;
            }
            return center + Vec2.FromYaw(yaw) * radius;
        }

        Errand Hide(Villager v)
        {
            // Пока мертвецов нет, успевает донести груз.
            if (!v.Carried.IsEmpty && _s.Cycle.Phase == DayPhase.Day && Bring(v) is Errand bring) return bring;
            var hut = Shelter(v);
            if (hut != null) return new TakeShelter(_s, v, hut);
            return new Rest(_s, v, Within(2.9f, v.Def.Id * 137.5f), true, 2);
        }

        /// <summary>Не чаще одной вещи на дом за столько секунд: иначе дом обставился бы за одно утро.</summary>
        const float HomelyEvery = 75f;
        readonly Dictionary<Building, double> _furnished = new Dictionary<Building, double>();

        /// <summary>Днём между делами люди обставляют свои хижины: кровати, стол, полка, ковёр.</summary>
        Errand Homely(Villager v)
        {
            if (!v.Carried.IsEmpty || _s.Cycle.Phase != DayPhase.Day || _s.Cycle.Evening(HideBefore + 40f)) return null;
            int huts = 0, people = 0;
            foreach (var b in _s.Buildings) if (b.IsAlive && b.Def.Type == BuildingType.Hut) huts++;
            if (huts == 0) return null;
            foreach (var o in People) if (o.Settled && !o.Fighter) people++;
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || b.Def.Type != BuildingType.Hut || v.Brain.Refuses(b) || Vec2.Distance(b.Position, v.Position) > 30f) continue;
                if (_furnished.TryGetValue(b, out double last) && _s.PlayTime - last < HomelyEvery * _s.Config.Haste) continue;
                int living = Math.Min(Levels.Beds(b.Level), Math.Max(1, (people + huts - 1) / huts));
                if (!HutRoom.Next(b, living, _s.Buildings, out var def, out var at, out float yaw)) continue;
                _furnished[b] = _s.PlayTime;
                return new FurnishHome(_s, v, b, def, at, yaw);
            }
            return null;
        }

        /// <summary>Ближайшая хижина, где ещё есть место.</summary>
        Building Shelter(Villager v)
        {
            Building hut = null;
            float best = float.MaxValue;
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || b.Def.Type != BuildingType.Hut || v.Brain.Refuses(b)) continue;
                int guests = 0;
                foreach (var o in People) if (o != v && (o.Inside == b || o.Brain.Errand is TakeShelter && o.Brain.Errand.Target == b)) guests++;
                float d = Vec2.Distance(b.Position, v.Position);
                if (guests < Levels.Beds(b.Level) && d < best) { best = d; hut = b; }
            }
            return hut;
        }

        /// <summary>Ближайший мертвец в пределах поселения, до которого стражник может дойти.</summary>
        Enemy Intruder(Villager v)
        {
            Enemy enemy = null;
            float best = float.MaxValue;
            foreach (var e in _s.Enemies)
            {
                if (!e.Alive || Vec2.Distance(e.Position, _s.Heart.Position) > Fight.Leash || v.Brain.Refuses(e)) continue;
                float d = Vec2.Distance(e.Position, v.Position);
                if (d < best) { best = d; enemy = e; }
            }
            return enemy;
        }

        Errand Guard(Villager v, bool night)
        {
            var enemy = Intruder(v);
            if (enemy != null) return new Fight(_s, v, enemy);
            if (!v.Carried.IsEmpty && Bring(v) is Errand bring) return bring;
            // Обход: каждый раз следующая точка круга, ночью ближе к сердцу.
            v.Brain.Rounds++;
            return new Stroll(_s, v, Within(night ? 5f : 8f, v.Def.Id * 137.5f + v.Brain.Rounds * 55f), 2, night ? "Стоит на страже" : "Обходит поселение");
        }

        /// <summary>Занята ли цель другим жителем.</summary>
        bool Taken(object target, Villager except)
        {
            foreach (var v in People) if (v != except && v.Brain.Errand != null && target.Equals(v.Brain.Errand.Target)) return true;
            return false;
        }

        internal void OnRockStruck(Villager v, VhmpRecord rock, HarvestResult r, float damage) { RockStruck?.Invoke(v, rock, r); _s.OnWorked(rock, true, damage, v.Position); }
        internal void OnTreeStruck(Villager v, VhmpRecord tree, HarvestResult r, float damage) { TreeStruck?.Invoke(v, tree, r); _s.OnWorked(tree, false, damage, v.Position); }
        internal void MirrorHurt(Villager v) => Hurt?.Invoke(v);
        internal void OnGuardStruck(Villager v, Enemy e, HitReport r) => GuardStruck?.Invoke(v, e, r);

        // ---------------------------------------------------------------- планы построек

        /// <summary>Наметить можно, если есть кому построить: иначе план стоял бы вечно.</summary>
        public bool CanPlan => Workers(Job.Builder) + Workers(Job.None) > 0;

        /// <summary>Новый план: кто отдыхал, берётся за него сразу.</summary>
        internal void AddPlan(Plan p)
        {
            Plans.Add(p);
            PlansVersion++;
            foreach (var v in People) if (v.Free) v.Brain.Reconsider();
        }
        internal bool RemovePlan(Plan p) { if (!Plans.Remove(p)) return false; PlansVersion++; return true; }
    }
}
