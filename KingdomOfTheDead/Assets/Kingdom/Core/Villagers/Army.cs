using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Армия поселения. Бойцом становится житель, который прошёл обучение в военном лагере, и назад к мирной работе он уже
    /// не вернётся. Мечники слушают приказ своего лагеря, лучники ночью стоят на башнях.
    /// </summary>
    public sealed partial class Settlement
    {
        const float ArcherRange = 16f, StayLeash = 15f, FollowLeash = 11f;
        /// <summary>Дальше от сердца лучники на башни не ходят.</summary>
        internal const float SeatRange = 45f;

        /// <summary>Бойцы и ученики этого лагеря.</summary>
        public int Enlisted(Building camp) { int n = 0; foreach (var v in People) if (v.Camp == camp && (v.Soldier || v.Training)) n++; return n; }
        public int Soldiers { get { int n = 0; foreach (var v in People) if (v.Soldier) n++; return n; } }

        /// <summary>Больше двух лагерей телефону не прокормить: в каждом до полусотни бойцов.</summary>
        internal string CampProblem()
        {
            int camps = 0;
            foreach (var b in _s.Buildings) if (b.IsAlive && b.Def.Type == BuildingType.Camp) camps++;
            foreach (var p in Plans) if (p.Site.Def.Type == BuildingType.Camp) camps++;
            return camps >= CampRules.MaxCamps ? "Больше двух лагерей не бывает" : null;
        }

        public string TrainProblem(Building camp, Villager v, Job trade, bool includeBag = true)
        {
            if (camp == null || !camp.IsAlive || camp.Def.Type != BuildingType.Camp || !_s.Buildings.Contains(camp)) return "Лагеря больше нет";
            if (!CampRules.Teaches(trade)) return "Этому в лагере не учат";
            if (v == null || !v.Settled) return "Этого человека ещё нет в поселении";
            if (v.Soldier) return v.Name + " уже боец";
            if (v.Training) return v.Name + " уже учится";
            if (v.Wounded) return "Раненых не учат: подожди до утра";
            int room = CampRules.Capacity(camp.Level);
            if (Enlisted(camp) >= room) return $"Лагерь полон: {room} из {room}";
            var pool = _s.UpgradeResources(includeBag);
            var price = CampRules.Price(trade);
            return pool.Has(price) ? null : "Не хватает: " + pool.Missing(price);
        }

        /// <summary>Отдать жителя в обучение. Плата вперёд, при отмене она возвращается целиком.</summary>
        public bool Train(Building camp, Villager v, Job trade, out string problem, bool includeBag = true)
        {
            problem = TrainProblem(camp, v, trade, includeBag && _s.Owner == null);
            if (problem != null) return false;
            if (_s.Owner != null) { _s.Owner.Train(camp, v, trade); return true; }
            if (!_s.UpgradeResources(includeBag).Spend(CampRules.Price(trade))) { problem = "Не хватает материала"; return false; }
            v.Camp = camp;
            v.Trade = trade;
            v.Drill = 0f;
            v.Brain.Reconsider();
            _s.Tell($"{v.Name} учится: {Jobs.Name(trade).ToLowerInvariant()}");
            return true;
        }

        /// <summary>Отменить можно, пока обучение не закончено.</summary>
        public bool CancelTraining(Villager v, out string problem)
        {
            problem = v == null || !v.Training ? "Обучение уже закончено" : null;
            if (problem != null) return false;
            if (_s.Owner != null) { _s.Owner.CancelTraining(v); return true; }
            foreach (var p in CampRules.Price(v.Trade).Parts) _s.Gain(p);
            Release(v);
            return true;
        }

        public void Command(Building camp, CampOrder order)
        {
            if (camp == null || camp.Def.Type != BuildingType.Camp || camp.Order == order) return;
            if (_s.Owner != null) { _s.Owner.Command(camp, order); return; }
            camp.Order = order;
            foreach (var v in People) if (v.Camp == camp && v.Job == Job.Swordsman) v.Brain.Reconsider();
        }

        static void Release(Villager v)
        {
            v.Trade = Job.None;
            v.Drill = 0f;
            if (!v.Soldier) v.Camp = null;
            v.Brain.Reconsider();
        }

        /// <summary>Лагеря больше нет: ученики расходятся по домам, бойцы остаются бойцами и ждут места в другом лагере.</summary>
        internal void OnRemoved(Building b)
        {
            foreach (var v in People)
            {
                if (v.Camp == b) { v.Camp = null; if (v.Training) Release(v); }
                if (v.Perch == b) Descend(v, b);
            }
        }

        /// <summary>Постройку переставили: лучник с башни уже внизу, а занятия в лагере начинаются на новом месте.</summary>
        internal void OnMoved(Building b)
        {
            foreach (var v in People)
            {
                if (v.Perch == b) Descend(v, b);
                else if (v.Camp == b && b.Def.Type == BuildingType.Camp) v.Brain.Reconsider();
            }
        }

        /// <summary>Башню сломали под лучником: он оказывается у её подножия.</summary>
        internal void Descend(Villager v, Building tower)
        {
            var a = _s.EmergencyExit(tower);
            v.Perch = null;
            v.Position = a.Entry;
            v.Elevation = a.Floor;
            v.Moved = true;
            v.Brain.Reconsider();
        }

        void Lodge()
        {
            foreach (var v in People)
            {
                if (!v.Soldier || v.Camp != null) continue;
                foreach (var b in _s.Buildings)
                    if (b.IsAlive && b.Def.Type == BuildingType.Camp && Enlisted(b) < CampRules.Capacity(b.Level)) { v.Camp = b; break; }
            }
        }

        /// <summary>Который он в очереди к снарядам: начавшие раньше заканчивают первыми.</summary>
        internal int Turn(Villager v)
        {
            int before = 0;
            foreach (var o in People)
                if (o != v && o.Training && o.Camp == v.Camp && (o.Drill > v.Drill || o.Drill == v.Drill && o.Def.Id < v.Def.Id)) before++;
            return before;
        }

        /// <summary>Место среди тех, кто сейчас учится тому же.</summary>
        int PostOf(Villager v)
        {
            int n = 0, posts = CampRules.Posts(v.Camp.Level);
            foreach (var o in People) if (o != v && o.Training && o.Camp == v.Camp && o.Trade == v.Trade && o.Def.Id < v.Def.Id && Turn(o) < posts) n++;
            return n;
        }

        Errand Study(Villager v)
        {
            if (!v.Carried.IsEmpty && Bring(v) is Errand bring) return bring;
            if (Turn(v) >= CampRules.Posts(v.Camp.Level)) return new Stroll(_s, v, CampRules.Muster(v.Camp, Turn(v)), 2, "Ждёт очереди в лагере");
            return new Drill(_s, v, v.Camp, PostOf(v));
        }

        /// <summary>Обучение закончено: с этой минуты он боец навсегда.</summary>
        internal void Graduate(Villager v)
        {
            float share = v.Health / v.MaxHealth;
            v.Job = v.Trade;
            v.Trade = Job.None;
            v.Drill = 0f;
            v.Health = share * v.MaxHealth;
            v.Brain.Reconsider();
            _s.Tell($"{v.Name} теперь {(v.Job == Job.Archer ? v.Def.Woman ? "лучница" : "лучник" : v.Def.Woman ? "мечница" : "мечник")}");
        }

        // ---------------------------------------------------------------- служба

        Errand Serve(Villager v, bool night)
        {
            if (!v.Carried.IsEmpty && Bring(v) is Errand bring) return bring;
            return v.Job == Job.Archer ? Shoot(v) : Swing(v, night);
        }

        int Rank(Villager v) { int n = 0; foreach (var o in People) if (o.Soldier && o.Job == v.Job && o.Camp == v.Camp && o.Def.Id < v.Def.Id) n++; return n; }

        CampOrder OrderOf(Villager v)
        {
            var order = v.Camp != null ? v.Camp.Order : CampOrder.Guard;
            return order == CampOrder.Follow && !_s.Hero.Alive ? CampOrder.Guard : order;
        }

        /// <summary>Кого бить мечнику: ближайшего в пределах приказа.</summary>
        Enemy Foe(Villager v, CampOrder order, out float leash, out Func<Vec2> centre)
        {
            centre = order == CampOrder.Follow ? () => _s.Hero.Position : order == CampOrder.Stay ? () => v.Camp != null ? v.Camp.Position : v.Position : (Func<Vec2>)null;
            leash = order == CampOrder.Follow ? FollowLeash : order == CampOrder.Stay ? StayLeash : Fight.Leash;
            var middle = centre != null ? centre() : _s.Heart.Position;
            Enemy enemy = null;
            float best = float.MaxValue;
            foreach (var e in _s.Enemies)
            {
                if (!e.Alive || e.Brain.State == ZombieState.Asleep || Vec2.Distance(e.Position, middle) > leash || v.Brain.Refuses(e)) continue;
                // Каждый выбирает ближайшего, но уже занятого другим оставляет напоследок.
                float d = Vec2.Distance(e.Position, v.Position) + (Taken(e, v) ? 4f : 0f);
                if (d < best) { best = d; enemy = e; }
            }
            return enemy;
        }

        /// <summary>Появилось ли у бойца дело важнее обхода и строя.</summary>
        internal bool Alarmed(Villager v)
        {
            if (v.Brain.Errand is Fight || v.Brain.Errand is ManTower) return false;
            if (v.Job == Job.Guard) return Intruder(v) != null;
            if (v.Job == Job.Swordsman) return !(v.Brain.Errand is Deliver) && Foe(v, OrderOf(v), out _, out _) != null;
            if (v.Brain.Errand is Flee) return false;
            return OnDuty && FreeSeat(v, out _, out _) || !(v.Brain.Errand is Volley) && Aim(v.Position, v.Elevation, ArcherRange, v) != null;
        }

        Errand Swing(Villager v, bool night)
        {
            var order = OrderOf(v);
            var enemy = Foe(v, order, out float leash, out var centre);
            if (enemy != null) return new Fight(_s, v, enemy, leash, centre);
            if (order == CampOrder.Follow) return new Escort(_s, v, Rank(v));
            if (order == CampOrder.Stay) return new Parade(_s, v, v.Camp, Rank(v));
            v.Brain.Rounds++;
            return new Stroll(_s, v, Within(night ? 6f : 9f, v.Def.Id * 137.5f + v.Brain.Rounds * 55f), 2, night ? "Стоит на страже" : "Обходит поселение");
        }

        /// <summary>Пора ли лучникам на башни: вечер, ночь или мертвецы уже здесь.</summary>
        internal bool OnDuty => _s.Cycle.IsNight || _s.Cycle.Evening(HideBefore + 25f) || _s.Wave.Alive > 0;

        Errand Shoot(Villager v)
        {
            if (OnDuty && FreeSeat(v, out var tower, out int seat)) return new ManTower(_s, v, tower, seat);
            float near = Peril(v.Position);
            if (near < 3f) return Escape(v);
            var target = Aim(v.Position, v.Elevation, ArcherRange, v);
            if (target != null) return new Volley(_s, v, target, ArcherRange);
            if (!OnDuty && v.Camp != null) return new Parade(_s, v, v.Camp, 40 + Rank(v));
            v.Brain.Rounds++;
            return new Stroll(_s, v, Within(4.5f, v.Def.Id * 137.5f + v.Brain.Rounds * 40f), 1, "Высматривает мертвецов");
        }

        bool FreeSeat(Villager v, out Building tower, out int seat)
        {
            tower = null; seat = 0;
            float best = float.MaxValue;
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || b.Def.Type != BuildingType.Tower || v.Brain.Refuses(b) || Vec2.Distance(b.Position, _s.Heart.Position) > SeatRange) continue;
                // Сначала пустые башни: пять лучников займут пять башен, а не две.
                float d = Vec2.Distance(b.Position, v.Position) + (Claimed(b, v) ? 60f : 0f);
                if (d >= best || !_s.Anchor(b).Valid) continue;
                for (int i = 0; i < CampRules.Seats(b); i++)
                {
                    if (SeatTaken(b, i, v)) continue;
                    best = d; tower = b; seat = i;
                    break;
                }
            }
            return tower != null;
        }

        /// <summary>На башне уже есть лучник или он туда бежит.</summary>
        bool Claimed(Building tower, Villager except)
        {
            foreach (var o in People) if (o != except && (o.Perch == tower || o.Brain.Errand is ManTower m && m.Target == (object)tower)) return true;
            return false;
        }

        internal bool SeatTaken(Building tower, int seat, Villager except)
        {
            foreach (var o in People)
                if (o != except && (o.Perch == tower && o.Seat == seat || o.Brain.Errand is ManTower m && m.Target == (object)tower && m.Seat == seat)) return true;
            return false;
        }

        /// <summary>На лестнице место одному.</summary>
        internal bool LadderBusy(Building tower, Villager except) { foreach (var o in People) if (o != except && o.Perch == tower && o.Brain.OnLadder) return true; return false; }
        public bool Manned(Building tower) { foreach (var v in People) if (v.Perch == tower) return true; return false; }

        /// <summary>Ближайший мертвец, до которого долетит стрела: не дальше range и не за стеной.</summary>
        internal Enemy Aim(Vec2 from, float floor, float range, Villager v)
        {
            Enemy best = null;
            float first = float.MaxValue;
            // С высокой башни лучник видит, кто опаснее: осадных бьёт раньше рядовых.
            int level = v?.Perch != null && !v.Brain.OnLadder ? v.Perch.Level : 1;
            foreach (var e in _s.Enemies)
            {
                if (!e.Alive || e.Brain.State == ZombieState.Asleep) continue;
                float d = Vec2.SqrDistance(e.Position, from);
                if (d >= range * range) continue;
                float order = WaveTable.TowerPriority(d, e.Def.Type, level);
                if (order < first && _s.Sees(from, floor, e)) { first = order; best = e; }
            }
            return best;
        }

        // ---------------------------------------------------------------- новые люди

        /// <summary>Больше людей на слабом телефоне не удержать.</summary>
        public const int Crowd = 110;
        const float ArrivalEvery = 130f, ArrivalFrom = 60f;
        float _arrival = 45f;

        /// <summary>Днём, когда есть свободное место и еда, к поселению по одному приходят беженцы.</summary>
        void Arrivals(float dt)
        {
            if (!_s.Config.Refugees || _s.Heart == null || Map == null || _s.Cycle.Phase != DayPhase.Day || Count >= Beds || Count >= Crowd) return;
            bool trial = _s.Config.Endless;
            // В пробе вся дорога заняла бы весь день: люди появляются прямо у сердца.
            if (!trial && (_s.Cycle.Evening(HideBefore + 70f) || _s.Resources().Count(ItemId.Food) < Settled + 2)) return;
            if ((_arrival -= dt * (trial ? 40f : 1f)) > 0f) return;
            _arrival = ArrivalEvery;
            var v = Stranger();
            if (v == null || !Wayside(trial ? 9f : ArrivalFrom, v.Def.Id, out var at)) return;
            v.Position = at;
            v.Elevation = Map.Elevation(at);
            v.Yaw = (_s.Heart.Position - at).Yaw;
            if (trial) { v.Job = Trades[Count % Trades.Length]; Arrive(v); return; }
            v.Stage = VillagerStage.Travelling;
            _s.Tell(v.Def.Woman ? $"Беженка {v.Name} идёт к поселению" : $"Беженец {v.Name} идёт к поселению");
            Called?.Invoke(v);
        }

        /// <summary>Новый человек с номером, которого ещё не было.</summary>
        Villager Stranger()
        {
            int id = VillagerDef.FirstStranger;
            foreach (var v in People) id = Math.Max(id, v.Def.Id + 1);
            return Admit(id);
        }

        /// <summary>Переселенец из другого королевства: новый человек, который ещё нигде не живёт.</summary>
        internal Villager Newcomer() => Stranger();

        /// <summary>Сухое место в стороне от поселения, где герой не увидит, как человек появился.</summary>
        bool Wayside(float distance, int turn, out Vec2 at)
        {
            for (int i = 0; i < 36; i++)
            {
                at = _s.Heart.Position + Vec2.FromYaw(turn * 137.5f + i * 47f) * (distance + i * 0.3f);
                if (!PlanningGrid.InBounds(at) || Map.IsWater(at) || Map.InVillage(at) || distance > 20f && Vec2.Distance(at, _s.Hero.Position) < 35f) continue;
                bool free = true;
                foreach (var b in _s.Buildings) if (b.Footprint.Distance(at) < 0.8f) { free = false; break; }
                if (free) return true;
            }
            at = default;
            return false;
        }

        /// <summary>С этой стороны к сердцу не пройти: беженец обходит и появляется с другой.</summary>
        internal void Reroute(Villager v)
        {
            if (Vec2.Distance(v.Position, _s.Hero.Position) < 35f || !Wayside(ArrivalFrom, v.Def.Id + ++v.Brain.Rounds, out var at)) return;
            v.Position = at;
            v.Elevation = Map.Elevation(at);
            v.Moved = true;
        }
    }
}
