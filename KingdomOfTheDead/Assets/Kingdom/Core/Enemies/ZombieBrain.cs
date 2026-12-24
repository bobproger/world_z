using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа идут по сети: не менять. Asleep — лежит как труп, Rise — встаёт.</summary>
    public enum ZombieState { Approach, Attack, Hit, Dead, Asleep, Rise }
    public enum TargetKind { None, Hero, Heart, Building, Villager }

    /// <summary>Что зомби знает о мире в этот момент. Путь считает навигация движка (NavMesh), решение принимает мозг.</summary>
    public struct ZombieSenses
    {
        public Vec2 Self, Hero;
        public float Yaw;
        public bool HeroAlive;
        public Building Heart;
        /// <summary>Ближайший житель на виду или null.</summary>
        public Villager Prey;
        /// <summary>Есть ли полный путь до желаемой цели прошлого шага.</summary>
        public bool PathComplete;
        /// <summary>Постройка, которая перекрывает неполный путь.</summary>
        public Building Barrier;
        /// <summary>Место вокруг героя, которое дала стая, и надо ли сначала обойти щит.</summary>
        public Vec2? Post;
        public bool Around;
        /// <summary>Кто его ранил.</summary>
        public Grudge Grudge;
        /// <summary>Где он лежал: без цели мертвец с места возвращается туда и снова ложится.</summary>
        public Vec2? Bed;
    }

    public struct ZombieIntent
    {
        public bool Move, Run;
        public Vec2 Destination;
        public bool Turn;
        public float FaceYaw;
        /// <summary>Номер начавшегося удара или -1.</summary>
        public int AttackStarted;
        /// <summary>Кулак или меч дошёл до цели именно сейчас.</summary>
        public bool Contact;
    }

    /// <summary>
    /// Поведение зомби без движка: выбор цели, подход, замах, контакт, пауза, реакция, смерть.
    /// Мёртвый мозг не выдаёт ни движения, ни ударов.
    /// </summary>
    public sealed class ZombieBrain
    {
        public readonly ZombieDef Def;
        public ZombieState State { get; private set; } = ZombieState.Approach;
        public TargetKind Desired { get; private set; }
        public TargetKind Target { get; private set; }
        public Building TargetBuilding { get; private set; }
        // Открытая створка уже не перекрывает проход; предыдущая цель/маршрут могут быть устаревшими.
        internal bool TargetGateOpen => Target == TargetKind.Building && TargetBuilding?.Def.Type == BuildingType.Gate && TargetBuilding.DoorOpen;
        public Villager Prey { get; private set; }
        /// <summary>Башня, на которую он зол. Desired в это время Building.</summary>
        public Building Nest { get; private set; }
        public int AttackIndex { get; private set; } = -1;
        public float StateTime { get; private set; }
        float _cooldown;
        bool _contactDone;
        /// <summary>Сколько уже обходит щит: вечно кружить нельзя.</summary>
        float _circling;
        const float Patience = 4.5f;
        /// <summary>Выбранную цель столько не меняет: без этого между двумя людьми он метался бы на месте.</summary>
        const float Loyalty = 2.5f, Touch = 2.2f;
        float _loyal;
        Rng _rng;

        public ZombieBrain(ZombieDef def, ulong seed) { Def = def; _rng = new Rng(seed); _cooldown = 0.2f; }

        public ZombieIntent Tick(float dt, in ZombieSenses s)
        {
            var intent = new ZombieIntent { AttackStarted = -1 };
            if (State == ZombieState.Dead) return intent;
            StateTime += dt;
            if (_cooldown > 0f) _cooldown -= dt;
            _loyal -= dt;

            if (State == ZombieState.Hit)
            {
                if (StateTime < Def.HitLength) return intent;
                Enter(ZombieState.Approach);
            }

            if (State == ZombieState.Asleep) { StateTime = System.MathF.Min(StateTime, Deep); return intent; }
            if (State == ZombieState.Rise)
            {
                if (StateTime < Def.RiseLength) return intent;
                Enter(ZombieState.Approach);
            }

            // Ворота открылись до контакта. Не ударять пустой проём: отменить только незавершённый замах,
            // дождаться обычной паузы перед следующим ударом и идти к прежней желаемой цели.
            if (State == ZombieState.Attack && !_contactDone && TargetGateOpen)
            {
                Enter(ZombieState.Approach);
                AttackIndex = -1;
                _cooldown = System.MathF.Max(_cooldown, Def.Cooldown);
            }
            if (State != ZombieState.Attack) SelectTarget(s);
            if (Target == TargetKind.None) { if (s.Bed.HasValue) Return(dt, s, ref intent); return intent; }
            _idle = 0f;

            var point = TargetPoint(s, out float gap);
            float face = (point - s.Self).Yaw;

            if (State == ZombieState.Attack)
            {
                var a = Def.Attacks[AttackIndex];
                // До контакта зомби доворачивает корпус за целью, после — удар уже не направить.
                if (!_contactDone) { intent.Turn = true; intent.FaceYaw = face; }
                if (!_contactDone && StateTime >= a.Contact) { _contactDone = true; intent.Contact = true; }
                if (StateTime >= a.Length) { Enter(ZombieState.Approach); _cooldown = Def.Cooldown * _rng.Range(0.8f, 1.4f); }
                return intent;
            }

            intent.Turn = true;
            intent.FaceYaw = face;
            // Щит поднят, а место — сбоку: не бьёт в щит, а идёт вокруг. Надоело — бьёт как придётся.
            bool post = Target == TargetKind.Hero && s.Post.HasValue;
            _circling = post && s.Around ? _circling + dt : System.MathF.Max(0f, _circling - dt * 2f);
            bool circle = post && s.Around && _circling < Patience;
            int attack = !circle && _cooldown <= 0f && System.MathF.Abs(Angles.Delta(s.Yaw, face)) < 35f ? PickAttack(gap) : -1;
            if (attack >= 0)
            {
                Enter(ZombieState.Attack);
                AttackIndex = attack;
                _contactDone = false;
                intent.AttackStarted = attack;
                return intent;
            }

            bool ready = gap <= ApproachGap;
            if (circle || !ready)
            {
                intent.Move = true;
                intent.Destination = post ? s.Post.Value : point;
                intent.Run = circle || gap > 2.5f || Def.Type == ZombieType.Fast;
                // Уже на своём месте в заднем ряду: ждёт, а не толкает передних.
                if (post && !circle && Vec2.Distance(s.Self, s.Post.Value) < 0.25f) intent.Move = false;
            }
            return intent;
        }

        void Return(float dt, in ZombieSenses s, ref ZombieIntent intent)
        {
            var way = s.Bed.Value - s.Self;
            _idle += dt;
            // Постоял, потерял след — побрёл назад.
            if (_idle < 1.2f) return;
            // Дойти до самого места могло помешать дерево: тогда ляжет там, где стоит.
            if (way.Length < 0.8f || _idle > 60f) { Enter(ZombieState.Asleep); return; }
            intent.Move = intent.Turn = true;
            intent.Destination = s.Bed.Value;
            intent.FaceYaw = way.Yaw;
        }

        /// <summary>Дольше этого время лежащего не считается: по сети идти уже нечему.</summary>
        const float Deep = 9f;
        float _idle;

        /// <summary>Лежит с самого начала.</summary>
        public void Lie() { Enter(ZombieState.Asleep); StateTime = Deep; }
        public void Wake() { if (State == ZombieState.Asleep) Enter(ZombieState.Rise); }

        /// <summary>Подходить, пока не достаёт хотя бы короткий удар.</summary>
        float ApproachGap { get { float m = float.MaxValue; foreach (var a in Def.Attacks) if (a.Reach < m) m = a.Reach; return m * 0.75f; } }

        int PickAttack(float gap)
        {
            int count = 0, last = -1;
            for (int i = 0; i < Def.Attacks.Length; i++) if (gap <= Def.Attacks[i].Reach * 0.85f) { count++; last = i; }
            return count == 0 ? -1 : count == 1 ? last : _rng.RangeInclusive(0, Def.Attacks.Length - 1);
        }

        void SelectTarget(in ZombieSenses s)
        {
            bool heart = s.Heart != null && s.Heart.IsAlive;
            float reach = Desired == TargetKind.Hero ? Def.Aggro * 1.5f : Def.Aggro;
            float far = s.HeroAlive ? Vec2.Distance(s.Self, s.Hero) : float.MaxValue;
            bool hero = s.HeroAlive && (!heart || far < reach);
            // Житель рядом отвлекает на себя, но далеко за ним от сердца и героя мертвец не уходит.
            float prey = s.Prey != null && s.Prey.Exposed ? Vec2.Distance(s.Self, s.Prey.Position) : float.MaxValue;
            bool villager = prey < (Desired == TargetKind.Villager ? 1f : 0.7f) * Def.Aggro && (!hero || prey < far * 0.8f);
            bool siege = heart && Def.Siege;
            var who = s.Prey;
            Building nest = null;
            if (siege)
            {
                // Осадные мертвецы не бросают поселение ради далёкой приманки.
                // Если герой совсем рядом, он остаётся угрозой. Без сердца обычная логика сохраняется.
                float reachOfAttack = 0f;
                foreach (var a in Def.Attacks) reachOfAttack = System.MathF.Max(reachOfAttack, a.Reach);
                hero = s.HeroAlive && Vec2.SqrDistance(s.Self, s.Hero)
                    < (reachOfAttack + HeroState.Radius + 2.2f) * (reachOfAttack + HeroState.Radius + 2.2f);
                villager = !hero && prey < reachOfAttack + Villager.Radius + 0.35f;
            }
            else if (s.Grudge.Left > 0f && !(hero && far < Touch) && !(villager && prey < Touch))
            {
                // Помнит обидчика. Но того, кто стоит вплотную, ради дальнего стрелка не бросает.
                if (s.Grudge.Kind == TargetKind.Hero && s.HeroAlive) { hero = true; villager = false; }
                else if (s.Grudge.Kind == TargetKind.Villager && s.Grudge.Person.Exposed) { villager = true; who = s.Grudge.Person; prey = Vec2.Distance(s.Self, who.Position); }
                else if (s.Grudge.Kind == TargetKind.Building && s.Grudge.Nest.IsAlive) nest = s.Grudge.Nest;
            }
            var kind = nest != null ? TargetKind.Building : villager ? TargetKind.Villager : hero ? TargetKind.Hero : heart ? TargetKind.Heart : TargetKind.None;
            if (kind != TargetKind.Villager) who = null;
            if (kind != Desired || who != Prey || nest != Nest)
            {
                float held = Desired == TargetKind.Hero && s.HeroAlive ? far : Desired == TargetKind.Villager && Prey.Exposed ? Vec2.Distance(s.Self, Prey.Position)
                    : Desired == TargetKind.Building && Nest.IsAlive ? Nest.Footprint.Distance(s.Self) : float.MaxValue;
                bool close = kind == TargetKind.Hero && far < Touch || kind == TargetKind.Villager && prey < Touch;
                if (!siege && _loyal > 0f && held < Def.Aggro * 2f && (!close || held < Touch)) { kind = Desired; who = Prey; nest = Nest; }
                else _loyal = Loyalty;
            }
            Prey = who;
            Nest = nest;
            Desired = kind;
            if (Desired == TargetKind.None) { Target = TargetKind.None; TargetBuilding = null; return; }
            if (!s.PathComplete && s.Barrier != null && s.Barrier.BlocksPath)
            {
                Target = TargetKind.Building;
                TargetBuilding = s.Barrier;
                return;
            }
            Target = Desired;
            TargetBuilding = Desired == TargetKind.Heart ? s.Heart : Nest;
        }

        /// <summary>Точка цели и расстояние до её поверхности.</summary>
        Vec2 TargetPoint(in ZombieSenses s, out float gap)
        {
            if (Target == TargetKind.Hero) { gap = Vec2.Distance(s.Self, s.Hero) - HeroState.Radius; return s.Hero; }
            if (Target == TargetKind.Villager) { gap = Vec2.Distance(s.Self, Prey.Position) - Villager.Radius; return Prey.Position; }
            var p = TargetBuilding.Footprint.Closest(s.Self);
            gap = Vec2.Distance(s.Self, p);
            return gap < 0.05f ? TargetBuilding.Position : p;
        }

        /// <summary>Реакция на попадание. true, если удар сбил атаку и играет клип Hit.</summary>
        public bool OnHurt(float dealt)
        {
            if (State == ZombieState.Dead || dealt < Def.Poise) return false;
            // Нельзя вечно держать врага в реакции: повторная возможна только после выхода из неё.
            if (State == ZombieState.Hit || State == ZombieState.Asleep || State == ZombieState.Rise) return false;
            Enter(ZombieState.Hit);
            _cooldown = System.MathF.Max(_cooldown, 0.25f);
            return true;
        }

        /// <summary>Копия чужого мертвеца: состояние прислал хозяин мира, своих решений нет.</summary>
        internal void Mirror(ZombieState state, int attack, float time) { if (State == ZombieState.Dead) return; State = state; AttackIndex = attack; StateTime = time; }

        public void Kill() { Enter(ZombieState.Dead); Target = Desired = TargetKind.None; TargetBuilding = Nest = null; Prey = null; }
        void Enter(ZombieState state) { State = state; StateTime = 0f; }
    }

    public static class BarrierPicker
    {
        /// <summary>
        /// Что ломать, когда проход закрыт: первая постройка на прямой к цели, иначе ближайшая к концу пути.
        /// Сердце сюда не входит: оно само цель.
        /// </summary>
        public static Building Pick(Vec2 from, Vec2 to, IReadOnlyList<Building> buildings, float fallbackRadius = 7f)
        {
            Building best = null;
            float bestT = float.MaxValue;
            foreach (var b in buildings)
                if (b.BlocksPath && b.Def.Type != BuildingType.Heart && b.Footprint.Grow(0.1f).Raycast(from, to, out float t) && t < bestT) { bestT = t; best = b; }
            if (best != null) return best;
            float nearest = fallbackRadius;
            foreach (var b in buildings)
            {
                if (!b.BlocksPath || b.Def.Type == BuildingType.Heart) continue;
                float d = b.Footprint.Distance(from);
                if (d < nearest) { nearest = d; best = b; }
            }
            return best;
        }
    }
}
