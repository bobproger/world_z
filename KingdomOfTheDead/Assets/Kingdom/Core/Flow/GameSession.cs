using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum SessionStatus { Playing = 0, Defeat = 1, Victory = 2 }

    public sealed class Enemy
    {
        public int Id;
        public ZombieDef Def;
        public float Health;
        /// <summary>Сколько было вначале: в поздние ночи больше обычного.</summary>
        public float MaxHealth { get => _most > 0f ? _most : Def.Health; set => _most = value; }
        float _most;
        public Vec2 Position;
        public float Elevation, Yaw;
        public ZombieBrain Brain;
        /// <summary>Скорость тела на экране, м/с.</summary>
        public float Speed;
        /// <summary>За кем он идёт, если ближайший герой — друг. null — герой этого телефона.</summary>
        public Companion Quarry;
        /// <summary>Поза, присланная хозяином мира.</summary>
        public Snap Shown;
        /// <summary>Сколько ещё верить своему удару, а не присланному здоровью, с.</summary>
        internal float Struck;
        /// <summary>Место в кольце вокруг героя: туда он идёт, пока не подойдёт на удар. Раздаёт места стая.</summary>
        public Vec2? Post;
        /// <summary>Его место за щитом героя: сначала обходит, потом бьёт.</summary>
        public bool Around;
        /// <summary>Кто его ранил.</summary>
        public Grudge Grudge;
        /// <summary>Сколько ещё горит, с.</summary>
        public float Burning;
        /// <summary>Сколько прошло с последней раны, с: раны тролля затягиваются не сразу.</summary>
        internal float Unhurt;
        internal float Scorched;
        /// <summary>Место, которое он держит, и где он там лежал. null — мертвец ночной волны.</summary>
        public Lair Lair;
        public Vec2 Bed;
        public bool Alive => Health > 0f;
    }

    public sealed class Pile
    {
        public readonly int Id;
        public readonly Vec2 Position;
        public readonly float Elevation;
        public readonly List<ItemStack> Items = new List<ItemStack>();
        public Pile(int id, Vec2 position, float elevation) { Id = id; Position = position; Elevation = elevation; }

        public void Add(ItemStack s)
        {
            for (int i = 0; i < Items.Count; i++)
                if (Items[i].Item == s.Item) { Items[i] = new ItemStack(s.Item, Items[i].Count + s.Count); return; }
            Items.Add(s);
        }
    }

    public readonly struct HitReport
    {
        /// <summary>Фактически снятое здоровье.</summary>
        public readonly float Dealt;
        public readonly bool Killed, Staggered, Blocked;
        public readonly ShieldSide Side;
        public readonly bool Landed;
        public HitReport(bool landed, float dealt, bool killed, bool staggered, bool blocked = false, ShieldSide side = ShieldSide.Front)
        { Landed = landed; Dealt = dealt; Killed = killed; Staggered = staggered; Blocked = blocked; Side = side; }
    }

    /// <summary>
    /// Вся партия без движка: время, волны, герой, постройки, добыча, лут, победа и поражение.
    /// Unity-слой только показывает это состояние и передаёт сюда действия, поэтому правила проверяются тестами.
    /// </summary>
    public sealed partial class GameSession
    {
        public readonly GameConfig Config;
        public readonly int Seed;
        public readonly PlanningGrid Grid;
        public readonly DayCycle Cycle;
        public readonly WaveDirector Wave = new WaveDirector();
        public readonly HeroState Hero = new HeroState();
        public readonly Inventory Bag;
        public readonly List<Building> Buildings = new List<Building>();
        public readonly List<Enemy> Enemies = new List<Enemy>();
        /// <summary>Вещи на земле: то, что не влезло в сумку или выброшено. Не пропадают и сохраняются.</summary>
        public readonly List<Pile> Piles = new List<Pile>();
        public readonly HarvestLedger Harvest = new HarvestLedger();
        public readonly LootLedger Loot;
        public readonly ExplorationMap Explored = new ExplorationMap();
        /// <summary>Жители и планы построек.</summary>
        public readonly Settlement Folk;
        /// <summary>Лошади острова: своя, приручённые и дикие.</summary>
        public readonly Stud Stud;
        /// <summary>Конь героя этого телефона.</summary>
        public Steed Steed => Stud.Mine;
        /// <summary>Олени, кабаны, зайцы и куры.</summary>
        public readonly Wildlife Wild;
        /// <summary>Открытые двери домов и крышки на карте, по ID.</summary>
        public readonly HashSet<string> Opened = new HashSet<string>();

        public SessionStatus Status { get; private set; } = SessionStatus.Playing;
        public Building Heart { get; private set; }
        public int Kills { get; private set; }
        public double PlayTime { get; private set; }
        /// <summary>Растёт при каждом изменении построек: по нему перестраивается навигация.</summary>
        public int BuildingsVersion { get; private set; }
        public Vec2 StartPosition;

        int _nextBuilding = 1, _nextEnemy = 1, _nextPile = 1, _spawnRetry;
        readonly Dictionary<string, Building> _houseDoors = new Dictionary<string, Building>();
        readonly List<Obstacle> _scratch = new List<Obstacle>();
        readonly Pack _pack = new Pack();

        public event Action<string> Message;
        public event Action<SessionStatus> StatusChanged;
        public event Action<Building> BuildingAdded, BuildingHurt, BuildingRemoved;
        /// <summary>Постройку переставили; второе — где она стояла.</summary>
        public event Action<Building, Obb> BuildingMoved;
        public event Action<Enemy> EnemySpawned, EnemyDied;
        public event Action<ItemStack> ItemGained;
        public event Action<Pile> PileAdded, PileRemoved;
        public event Action HeroDied, HeroRespawned;
        /// <summary>Пень истлел: место свободно.</summary>
        public event Action<EntityId> StumpGone;

        public GameSession(GameConfig config, int seed, PlanningGrid grid)
        {
            Config = config; Seed = seed; Grid = grid;
            Cycle = new DayCycle(config);
            Bag = new Inventory(config.BagSlots);
            Loot = new LootLedger(seed);
            Folk = new Settlement(this);
            Stud = new Stud(this);
            Wild = new Wildlife(this);
            Sky = new Skies(this);
            Lairs = new Lairs(this);
            Raids = new RaidCalendar(this);
            Carts = new Carts(this);
            Realms = new Realms(this);
            Cycle.PhaseChanged += OnPhase;
        }

        /// <summary>Новая партия: герой с мечом просыпается в лесу лицом к ближайшему месту для лагеря.</summary>
        public static GameSession Begin(GameConfig config, int seed, MapData map, bool hard = false)
        {
            var s = new GameSession(config, seed, map.Grid) { StartPosition = map.Start.Position };
            if (hard) s.Raids.Harden();
            s.Hero.Position = map.Start.Position;
            s.Hero.Elevation = map.Start.Elevation;
            s.Hero.Yaw = (map.StartLook - map.Start.Position).Yaw;
            s.Folk.Enter(map);
            if (config.Endless) foreach (var item in new[] { ItemId.Axe, ItemId.Pickaxe, ItemId.Bow, ItemId.Crossbow }) s.Bag.Add(item, 1);
            if (config.Endless) s.Replenish();
            return s;
        }

        float _replenish = 1f;
        static readonly (ItemId Item, int Count)[] Supplies =
        {
            (ItemId.Wood, 50), (ItemId.Stone, 50), (ItemId.Iron, 30), (ItemId.Cloth, 30), (ItemId.Gold, 20), (ItemId.Crystal, 10),
            (ItemId.Food, 10), (ItemId.Water, 10), (ItemId.Bandage, 5), (ItemId.HealPotion, 3), (ItemId.Arrow, 30), (ItemId.Bolt, 30)
        };
        /// <summary>Проба: истраченное тут же возвращается в сумку.</summary>
        void Replenish()
        {
            foreach (var (item, count) in Supplies)
            {
                int lack = count - Bag.Count(item);
                if (lack > 0) Bag.Add(item, lack);
            }
        }

        // ---------------------------------------------------------------- время

        public void Tick(float dt)
        {
            if (Status == SessionStatus.Defeat || dt <= 0f) return;
            if (Owner != null) { GuestTick(dt); return; }
            PlayTime += dt;
            Hero.Tick(dt);
            Cycle.Tick(dt, NightOver);
            HowlTick();
            if (Config.Endless && (_replenish -= dt) <= 0f) { _replenish = 1f; Replenish(); }
            TickArmory(dt);
            MealTick();
            ColdTick(dt);
            HuntTick(dt);
            Reveal();
            SpawnTick(dt);
            BallistaTick(dt);
            HutTick(dt);
            _pack.Tick(dt, this);
            Smoulder(dt);
            Folk.Tick(dt);
            MineTick(dt);
            WorkshopTick(dt);
            HearthTick(dt);
            Wild.Tick(dt);
            Sky.Tick(dt);
            Lairs.Tick(dt);
            GardenTick(dt);
            Stud.Tick(dt);
            Steed.Charge(dt);
            Carts.Tick(dt);
            Realms.Tick(dt);
            AuditTick(dt);
            RespawnTick(dt);
            StumpTick(dt);
        }

        /// <summary>Пни истлевают сами: вырубленное место со временем снова свободно.</summary>
        void StumpTick(float dt)
        {
            _stumpWait += dt;
            if (_stumpWait < 1f) return;
            float step = _stumpWait;
            _stumpWait = 0f;
            Forest(step);
        }

        /// <summary>Шаг леса: пни истлевают, на их месте поднимаются новые деревья.</summary>
        internal void Forest(float dt)
        {
            _rotten.Clear();
            _grown.Clear();
            // У гостя деревья не растут сами: их растит хозяин.
            Harvest.Tick(dt, _rotten, Owner == null ? _grown : null, _rooted ??= Rooted, _someone ??= p => Someone(p, 1.6f));
            foreach (var id in _rotten) StumpGone?.Invoke(id);
            foreach (var id in _grown) TreeGrown?.Invoke(id);
        }
        readonly List<EntityId> _rotten = new List<EntityId>(), _grown = new List<EntityId>();
        Func<Vec2, bool> _rooted, _someone;
        /// <summary>Дерево подросло на ступеньку: росток, молодое, взрослое.</summary>
        public event Action<EntityId> TreeGrown;
        internal void OnTreeGrown(EntityId id) => TreeGrown?.Invoke(id);
        /// <summary>Стоит ли здесь кто-нибудь живой: герой, друг или житель.</summary>
        bool Someone(Vec2 p, float near)
        {
            if (Vec2.Distance(Hero.Position, p) < near) return true;
            foreach (var f in Friends) if (Vec2.Distance(f.Position, p) < near) return true;
            if (Folk != null) foreach (var v in Folk.People) if (Vec2.Distance(v.Position, p) < near) return true;
            return false;
        }
        /// <summary>Лес не возвращается на обжитое место: ни под стены, ни во двор у сердца.</summary>
        bool Rooted(Vec2 p)
        {
            foreach (var b in Buildings) if (b.IsAlive && b.Host == null && b.Footprint.Distance(p) < (b.Def.Type == BuildingType.Heart ? 11f : 3.5f)) return true;
            if (Folk != null) foreach (var plan in Folk.Plans) if (plan.Site.Footprint.Distance(p) < 2f) return true;
            return false;
        }
        float _stumpWait;

        /// <summary>За столько до ночи её можно позвать самому, с.</summary>
        public const float CallAhead = 30f;
        public bool CanCallNight => Owner == null && Status != SessionStatus.Defeat && Heart != null && Cycle.Phase == DayPhase.Day && Cycle.TimeToNight > CallAhead * Config.Haste + 5f;
        /// <summary>К бою готовы раньше заката: не ждать, а позвать ночь. Закат проходит как обычно, просто скорее.</summary>
        public bool CallNight()
        {
            if (!CanCallNight) return false;
            Cycle.SkipTo(CallAhead * Config.Haste);
            return true;
        }

        void OnPhase(DayPhase phase)
        {
            switch (phase)
            {
                case DayPhase.Night:
                    var raid = Coming.GetValueOrDefault();
                    if (Coming.HasValue) Wave.Begin(raid, Seed);
                    Sky.Begin(Cycle.Day);
                    Tell(!Wave.Active ? Sky.Due > 0 ? "Летит дракон!" : "Тихая ночь" : raid.Kind == RaidKind.Hunt ? "Охота мёртвых: сердца нет, и они идут за тобой" : $"{raid.Title}! Отбито: {Raids.Repelled} из {WaveTable.Goal}");
                    break;
                case DayPhase.Aftermath:
                    if (!Wave.Active) break;
                    Wave.End();
                    // Без сердца защищать было нечего: в счёт побед такая ночь не идёт.
                    if (Wave.Raid.Kind == RaidKind.Hunt) { HomelessNights++; Tell(Heart == null ? "Ты пережил охоту. Без сердца они придут снова" : "Охота окончена"); break; }
                    Raids.Repel();
                    Tell("Нападение отбито");
                    _won = Raids.Repelled == WaveTable.Goal;
                    break;
                case DayPhase.Dawn:
                    Tell("Рассвет");
                    // Ровно на цели: после победы можно играть дальше, и она не повторяется каждое утро.
                    if (_won && Status == SessionStatus.Playing) SetStatus(SessionStatus.Victory);
                    _won = false;
                    break;
                case DayPhase.Day:
                    _falls = 0;
                    HarvestFarms();
                    if (Climate.Of(Cycle.Day) != Climate.Of(Cycle.Day - 1)) Tell(Climate.Name(Climate.Of(Cycle.Day)));
                    Folk.Morning();
                    Sky.Morning(Cycle.Day);
                    Lairs.Morning(Cycle.Day);
                    Realms.Morning(Cycle.Day);
                    break;
            }
        }

        bool _won;

        void SpawnTick(float dt)
        {
            if (Cycle.Phase != DayPhase.Night || !Wave.TryNext(dt, out var type)) return;
            var center = Heart != null ? Heart.Position : Hero.Position;
            if (!SpawnPlanner.TryPick(Seed, Wave.Level, Wave.Spawned, _spawnRetry, center, Hero.Position, Grid, Buildings, out var p, Friends)) { _spawnRetry++; Wave.Postpone(); return; }
            _spawnRetry = 0;
            AddEnemy(type, p, Grid.Elevation(p), (center - p).Yaw, ZombieDef.Get(type).Health * Wave.Raid.Toughness, _nextEnemy++);
        }

        /// <summary>Мертвец на указанном месте вне волны: для показа и проверки на настоящей сборке.</summary>
        public Enemy Summon(ZombieType type, Vec2 at, float yaw) => AddEnemy(type, at, Grid.Elevation(at), yaw, ZombieDef.Get(type).Health, _nextEnemy++);

        Enemy AddEnemy(ZombieType type, Vec2 position, float elevation, float yaw, float health, int id, Lair lair = null)
        {
            var def = ZombieDef.Get(type);
            var e = new Enemy
            {
                Id = id, Def = def, Health = health, MaxHealth = MathF.Max(health, def.Health * (lair == null ? Wave.Raid.Toughness : 1f)), Position = position, Elevation = elevation, Yaw = yaw,
                Brain = new ZombieBrain(def, Rng.For(Seed, "brain", id).NextULong()), Lair = lair, Bed = position
            };
            if (lair != null) e.Brain.Lie();
            Enemies.Add(e);
            EnemySpawned?.Invoke(e);
            return e;
        }

        void RespawnTick(float dt)
        {
            if (Hero.Alive) return;
            var friend = Heart == null ? AliveFriend : null;
            // Без сердца встать можно только рядом с живым другом. Проиграна ли партия, решает хозяин мира.
            if (Heart == null && friend == null) { if (Owner == null) SetStatus(SessionStatus.Defeat); return; }
            Hero.RespawnTimer -= dt;
            if (Hero.RespawnTimer > 0f) return;
            // Встаёт у сердца с той стороны, где дальше до ближайшего врага.
            var home = friend != null ? friend.Position : Heart.Position;
            Vec2 best = home; float bestScore = -1f;
            for (int i = 0; i < 12; i++)
            {
                var p = home + Vec2.FromYaw(i * 30f) * (friend != null ? 1.6f : 3.2f);
                if (Grid.NearWater(p)) continue;
                bool inside = false;
                foreach (var b in Buildings) if (b.IsAlive && b.Def.Blocks && b.Footprint.Distance(p) < 0.6f) { inside = true; break; }
                if (inside) continue;
                float score = 100f;
                foreach (var e in Enemies) if (e.Alive) score = MathF.Min(score, Vec2.Distance(e.Position, p));
                if (score > bestScore) { bestScore = score; best = p; }
            }
            Hero.Position = best;
            Hero.Elevation = Grid.Elevation(best);
            Hero.Revive(Config.RespawnHealth);
            HeroRespawned?.Invoke();
        }

        // ---------------------------------------------------------------- бой

        /// <summary>Удар героя по врагу в момент контакта. Дальность и сектор уже проверены вызывающим кодом через CanStrike.</summary>
        /// <summary>by — кто бил: герой, друг, житель или башня. Мертвец это запомнит.</summary>
        public HitReport StrikeEnemy(Enemy enemy, float damage, Vec2 from, object by = null, bool fire = false)
        {
            if (enemy == null || !enemy.Alive) return default;
            // Доспех защищает только спереди: заход со спины вознаграждается.
            float side = MathF.Abs(Angles.Delta(enemy.Yaw, (from - enemy.Position).Yaw));
            float armor = side < 80f ? enemy.Def.Armor : enemy.Def.Armor * 0.35f;
            bool asleep = enemy.Brain.State == ZombieState.Asleep;
            // Лежащий не закрывается: подкрался — бей насмерть.
            float dealt = MathF.Min(enemy.Health, asleep ? damage * 2f : damage * (1f - armor));
            if (Owner != null) return GuestStrike(enemy, dealt, damage, from, fire);
            enemy.Health -= dealt;
            enemy.Unhurt = 0f;
            if (enemy.Health <= 0.01f)
            {
                enemy.Health = 0f;
                enemy.Brain.Kill();
                if (enemy.Lair == null) Wave.OnKilled();
                Kills++;
                EnemyDied?.Invoke(enemy);
                if (enemy.Lair != null) Lairs.OnKilled(enemy);
                return new HitReport(true, dealt, true, false);
            }
            if (fire) Ignite(enemy);
            if (by != null) Provoke(enemy, by);
            if (asleep && enemy.Lair != null) Lairs.OnHurt(enemy);
            return new HitReport(true, dealt, false, enemy.Brain.OnHurt(dealt));
        }

        /// <summary>Достаёт ли удар: дистанция до тела и сектор перед героем.</summary>
        public static bool CanStrike(Vec2 hero, float yaw, Vec2 target, float targetRadius, float reach, float halfArc = HeroAttack.HalfArc)
        {
            var d = target - hero;
            float distance = d.Length;
            if (distance > reach + targetRadius) return false;
            return distance < targetRadius + 0.25f || MathF.Abs(Angles.Delta(yaw, d.Yaw)) <= halfArc;
        }

        /// <summary>Куда бить героя: в седле его закрывает тело коня, и мертвец достаёт до ближайшей к нему точки этого тела.</summary>
        public Vec2 HeroSpot(Vec2 from)
        {
            return Steed.Ridden ? RiderSpot(Steed.Position, Steed.Yaw, from) : Hero.Position;
        }

        /// <summary>Контактная фаза удара зомби: промах, блок щитом, урон герою или постройке.</summary>
        public HitReport ResolveEnemyContact(Enemy enemy)
        {
            // Створка могла открыться после вычисления контакта, до применения урона.
            if (enemy == null || !enemy.Alive || enemy.Brain.AttackIndex < 0 || enemy.Brain.TargetGateOpen) return default;
            var attack = enemy.Def.Attacks[enemy.Brain.AttackIndex];
            if (enemy.Def.Quake > 0f) Quake(enemy, attack);
            if (enemy.Brain.Target == TargetKind.Hero)
            {
                if (enemy.Quarry == null) return Suffer(enemy, attack, 0.15f);
                BlowAtFriend?.Invoke(enemy, enemy.Quarry, enemy.Brain.AttackIndex);
                return default;
            }
            if (enemy.Brain.Target == TargetKind.Villager)
            {
                var prey = enemy.Brain.Prey;
                if (prey == null || !prey.Exposed || !CanStrike(enemy.Position, enemy.Yaw, prey.Position, Villager.Radius, attack.Reach + 0.15f, 55f)) return default;
                float wound = Folk.Wound(prey, attack.Damage * Fury(enemy));
                return new HitReport(true, wound, prey.Wounded, true);
            }
            var building = enemy.Brain.TargetBuilding;
            if (building == null || !building.IsAlive || building.Footprint.Distance(enemy.Position) > attack.Reach + 0.35f) return default;
            float hit = DamageBuilding(building, attack.Damage * enemy.Def.BuildingDamage * Fury(enemy));
            Battered?.Invoke(enemy, building);
            return new HitReport(true, hit, !building.IsAlive, false);
        }

        /// <summary>Удар по герою этого телефона: достал ли, закрылся ли щитом.</summary>
        HitReport Suffer(Enemy enemy, ZombieAttack attack, float slack) => Suffer(enemy.Position, enemy.Yaw, attack.Damage * Fury(enemy), attack.Reach + slack);

        /// <summary>В поздних нападениях бьют сильнее; обитатели лежбищ — всегда одинаково.</summary>
        float Fury(Enemy enemy) => enemy.Lair == null ? Wave.Raid.Fury : 1f;

        HitReport Suffer(Vec2 from, float yaw, float damage, float reach)
        {
            if (!Hero.Alive || !CanStrike(from, yaw, HeroSpot(from), HeroState.Radius, reach, 55f)) return default;
            return Endure(from, damage, true);
        }

        /// <summary>Удар до героя уже дошёл. shield — может ли он закрыться щитом.</summary>
        internal HitReport Endure(Vec2 from, float damage, bool shield)
        {
            if (!Hero.Alive) return default;
            var side = Shield.SideOf(Hero.Yaw, Hero.Position, from);
            bool blocked = false;
            if (shield && Hero.Blocking && side != ShieldSide.Back)
            {
                bool iron = Gear.Shield(Bag);
                float need = damage * (iron ? 0.45f : 0.9f);
                blocked = Hero.TrySpend(need);
                // Сил не хватило: щит гасит только часть удара.
                float through = 1f - (blocked ? Shield.Absorb(side) : Shield.Absorb(side) * 0.4f);
                damage *= iron ? through * 0.25f : through;
                if (!blocked) Hero.Drain(1000f, 1f);
            }
            float dealt = Hero.Hurt(damage * (1f - Ward));
            if (dealt <= 0f && !blocked) return default;
            if (!Hero.Alive)
            {
                Hero.Blocking = false;
                Spill();
                if (Steed.Ridden) Steed.Dismount();
                if (HeroStation != null) ClearBrokenStation(HeroStation);
                HeroDied?.Invoke();
            }
            return new HitReport(true, dealt, !Hero.Alive, !blocked, blocked, side);
        }

        public float DamageBuilding(Building b, float amount)
        {
            if (!b.IsAlive) return 0f;
            if (b == Heart && amount > 0 && WardActive(b.Position)) amount *= .75f;
            float dealt = MathF.Min(b.Health, amount);
            b.Health -= dealt;
            if (b.IsAlive) { BuildingHurt?.Invoke(b); return dealt; }
            if (b.HouseId != null)
            {
                Opened.Add(b.HouseId);
                Tell("Дверь выбита");
                return dealt;
            }
            foreach (var item in Inner(b))
            {
                Remove(item);
                if (item.Storage != null) foreach (var s in item.Storage.Snapshot()) if (!s.IsEmpty) Drop(s, item.Position, item.Elevation);
            }
            Remove(b);
            // Содержимое разбитого хранилища высыпается, а не исчезает.
            if (b.Storage != null)
                foreach (var s in b.Storage.Snapshot()) if (!s.IsEmpty) Drop(s, b.Position, b.Elevation);
            // Разрушенное строители отстроят сами на том же месте.
            if (b != Heart && Folk.CanPlan && Folk.Plans.Count < Settlement.MaxPlans)
                Folk.AddPlan(new Plan(new Building(_nextBuilding++, b.Def, b.Position, b.Elevation, b.Yaw)));
            if (b == Heart)
            {
                Heart = null;
                Tell("Сердце поселения разрушено");
                SetStatus(SessionStatus.Defeat);
            }
            else Tell(b.Def.Name + ": разрушено");
            return dealt;
        }

        /// <summary>
        /// Закрытая дверь дома, в котором укрылся герой: преграда для тех, кто пришёл за ним. Дом даёт передышку, а не вечное убежище,
        /// иначе ночь, которая длится до последнего мертвеца, не закончилась бы никогда. Выбитую и закрытую снова дверь выбивают вдвое быстрее.
        /// </summary>
        public Building ShelterDoor(IReadOnlyList<SettlementBuilding> village, Companion who = null)
        {
            if (who == null ? !Hero.Alive : !who.Alive) return null;
            var seat = who != null ? StationFor(who.Device) : HeroStation;
            if (seat != null && seat.IsAlive) return seat;
            var hero = who != null ? who.Position : Hero.Position;
            foreach (var h in village)
            {
                if (!Interactor.HasDoor(h.Model) || Opened.Contains(h.Id) || !h.Footprint.Contains(hero)) continue;
                bool known = _houseDoors.TryGetValue(h.Id, out var door);
                if (known && door.IsAlive) return door;
                var def = BuildingDef.HouseDoor;
                return _houseDoors[h.Id] = new Building(0, def, h.Door, h.Elevation, h.Outward.Yaw) { HouseId = h.Id, Health = known ? def.MaxHealth * 0.5f : def.MaxHealth };
            }
            return null;
        }

        void HutTick(float dt)
        {
            if (!Hero.CanRest) { _resting = 0f; return; }
            foreach (var e in Enemies) if (e.Alive && e.Brain.State != ZombieState.Asleep && Vec2.SqrDistance(e.Position, Hero.Position) < 64f) return;
            foreach (var b in Buildings)
                if (b.Def.Type == BuildingType.Hut && b.IsAlive && b.Footprint.Distance(Hero.Position) < Config.HutDistance)
                {
                    int comfort = HutRoom.Comfort(b, Buildings);
                    Hero.Heal(Config.HutHealPerSecond * (1f + 0.15f * comfort) * dt);
                    Rest(comfort, dt);
                    return;
                }
            _resting = 0f;
        }

        /// <summary>Убирает из списка тело, которое уже доиграло клип смерти.</summary>
        public void Forget(Enemy enemy) { if (!enemy.Alive) Enemies.Remove(enemy); }

        // ---------------------------------------------------------------- стройка

        public ResourcePool Resources()
        {
            var list = new List<Inventory> { Bag };
            foreach (var b in Buildings) if (b.IsAlive && b.Storage != null && Spent(b)) list.Add(b.Storage);
            return new ResourcePool(list, Loose, TakeLoose, Config.Endless);
        }

        /// <summary>Идёт ли содержимое на стройку и ремесло. Золото из казны — тоже.</summary>
        static bool Spent(Building b) => b.Def.Type == BuildingType.Treasury || !ResearchDef.ReservedStorage(b.Def.Type);

        /// <summary>Кучи у самого сердца — общий запас, хотя сундука ещё нет: жители складывают туда дрова и воду.</summary>
        public const float YardRadius = 6f;
        bool InYard(Pile p) => Heart != null && Vec2.Distance(p.Position, Heart.Position) < YardRadius;
        internal int Loose(ItemId item)
        {
            int n = 0;
            foreach (var p in Piles) if (InYard(p)) foreach (var i in p.Items) if (i.Item == item) n += i.Count;
            return n;
        }
        internal void TakeLoose(ItemId item, int count)
        {
            for (int i = Piles.Count - 1; i >= 0 && count > 0; i--) if (InYard(Piles[i])) count -= TakeFromPile(Piles[i], item, count);
        }

        public bool HasNear(BuildingType type, float distance)
        {
            foreach (var b in Buildings) if (b.IsAlive && b.Def.Type == type && b.Footprint.Distance(Hero.Position) <= distance) return true;
            return false;
        }

        /// <summary>Проверка превью: ничего не тратит и не меняет.</summary>
        public PlacementResult CheckPlacement(BuildingDef def, Vec2 position, float yaw, IPlacementWorld world)
        {
            var result = CheckSite(def, position, yaw, world);
            if (!result.Ok) return result;
            if (Occupied(def, position, yaw)) return new PlacementResult(PlacementError.Creature, result.Elevation);
            return Resources().Has(def.Cost) ? result : new PlacementResult(PlacementError.NoResources, result.Elevation);
        }

        /// <summary>Дом изнутри обустраивают сами жители: герой туда ничего не ставит, а мебель — только их дело.</summary>
        string Homemade(BuildingDef def, Vec2 position) =>
            def.Furniture || def.FitsIndoors && HutRoom.Around(position, Buildings) != null ? "Дом внутри обустраивают сами жители" : null;

        /// <summary>Намеченный фундамент занимает место, но пока не является физической опорой.</summary>
        bool NeedsBuiltFoundation(BuildingDef def, Vec2 position, float yaw)
        {
            if (def.Type == BuildingType.Foundation || Folk.Plans.Count == 0) return false;
            var foot = new Obb(position, def.Width, def.Depth, yaw);
            foreach (var plan in Folk.Plans)
                if (plan.Site.Def.Type == BuildingType.Foundation && plan.Site.Footprint.Grow(0.05f).ContainsFully(foot)) return true;
            return false;
        }

        /// <summary>Годится ли место само по себе: рельеф, вода, деревья, постройки и уже намеченные планы.</summary>
        PlacementResult CheckSite(BuildingDef def, Vec2 position, float yaw, IPlacementWorld world, bool planning = false)
        {
            if (!planning && NeedsBuiltFoundation(def, position, yaw)) return new PlacementResult(PlacementError.Locked, world.Elevation(position), "Сначала дострой фундамент");
            string why=Homemade(def, position) ?? ResearchProblem(def.Type);
            if(why==null && def.Type==BuildingType.FishRack && !NearFishingWater(position))why="Нужна пресная вода в 120 м";
            if (why == null && def.Shore && !AtShore(position)) why = "Ставь у самой воды: ручей, река или море";
            if (why == null && def.Type == BuildingType.Camp) why = Folk.CampProblem();
            if(why!=null)return new PlacementResult(PlacementError.Locked,world.Elevation(position),why);
            if (Folk.Plans.Count == 0) return PlacementRules.Check(def, position, yaw, world, Buildings, _scratch);
            _taken.Clear();
            _taken.AddRange(Buildings);
            foreach (var p in Folk.Plans) _taken.Add(p.Site);
            return PlacementRules.Check(def, position, yaw, world, _taken, _scratch);
        }
        readonly List<Building> _taken = new List<Building>();

        /// <summary>Стоит ли кто-нибудь внутри пятна. Сквозной постройке, вроде фермы, это не мешает.</summary>
        bool Occupied(BuildingDef def, Vec2 position, float yaw)
        {
            var foot = new Obb(position, def.Width, def.Depth, yaw);
            if (def.Blocks && (foot.Distance(Hero.Position) < HeroState.Radius || FriendWithin(foot))) return true;
            foreach (var e in Enemies) if (e.Alive && foot.Distance(e.Position) < e.Def.Radius) return true;
            if (def.Blocks) foreach (var v in Folk.People) if (v.Settled && v.Inside == null && v.Perch == null && foot.Distance(v.Position) < Villager.Radius) return true;
            return false;
        }

        // ---------------------------------------------------------------- планы для строителей

        /// <summary>Можно ли наметить постройку здесь: материалы пока не нужны, они понадобятся строителю.</summary>
        public PlacementResult CheckPlan(BuildingDef def, Vec2 position, float yaw, IPlacementWorld world)
        {
            var result = CheckSite(def, position, yaw, world, planning: true);
            return result;
        }

        public Plan Mark(BuildingDef def, Vec2 position, float yaw, IPlacementWorld world, out PlacementResult result)
        {
            result = Status == SessionStatus.Defeat || !Folk.CanPlan ? new PlacementResult(PlacementError.Locked, 0f) : CheckPlan(def, position, yaw, world);
            if (!result.Ok) return null;
            if (Folk.Plans.Count >= Settlement.MaxPlans) { Say("Планов слишком много: строители не успевают"); return null; }
            if (Owner != null) { Owner.Mark(def, position, yaw); return null; }
            var plan = new Plan(new Building(_nextBuilding++, def, position, result.Elevation, yaw));
            Folk.AddPlan(plan);
            return plan;
        }

        /// <summary>Отменить план. Уже потраченное возвращается целиком: работа не начиналась заново, а материалы целы.</summary>
        public void Cancel(Plan plan)
        {
            if (!Folk.RemovePlan(plan)) return;
            if (Owner != null) { Owner.Cancel(plan); return; }
            if (plan.Paid) foreach (var p in plan.Site.Def.Cost.Parts) Gain(p);
        }

        /// <summary>Строитель закончил. false — внутри пятна кто-то стоит, ставить нельзя.</summary>
        internal bool FinishPlan(Plan plan)
        {
            var site = plan.Site;
            if (Occupied(site.Def, site.Position, site.Yaw)) { Folk.MakeWay(site.Footprint); return false; }
            Folk.RemovePlan(plan);
            Add(site);
            Built(site);
            return true;
        }

        internal void RestorePlan(Plan plan) => Folk.AddPlan(plan);

        /// <summary>Подтверждение игрока: повторная проверка, списание ресурсов и постройка — одним действием.</summary>
        public Building Build(BuildingDef def, Vec2 position, float yaw, IPlacementWorld world, out PlacementResult result)
        {
            result = Status == SessionStatus.Defeat ? new PlacementResult(PlacementError.Locked, 0f) : CheckPlacement(def, position, yaw, world);
            if (result.Error == PlacementError.Creature) Folk.MakeWay(new Obb(position, def.Width, def.Depth, yaw));
            if (!result.Ok || !Resources().Spend(def.Cost)) return null;
            // Гость платит сам, а постройка появится, когда её поставит хозяин.
            if (Owner != null) { Owner.Build(def, position, yaw); return new Building(0, def, position, result.Elevation, yaw); }
            var b = new Building(_nextBuilding++, def, position, result.Elevation, yaw);
            Add(b);
            Built(b);
            return b;
        }

        /// <summary>Вещи, которые стоят в этой хижине.</summary>
        public List<Building> Inner(Building hut)
        {
            var found = new List<Building>();
            if (hut.Def.Type == BuildingType.Hut) foreach (var b in Buildings) if (b.Host == hut) found.Add(b);
            return found;
        }

        /// <summary>Кто в чьём доме: считается заново при каждом изменении построек.</summary>
        void Rehouse() { foreach (var b in Buildings) b.Host = b.Def.FitsIndoors ? HutRoom.Around(b.Position, Buildings) : null; }

        /// <summary>Житель смастерил вещь для своего дома.</summary>
        internal Building Furnish(Building hut, BuildingDef def, Vec2 at, float yaw)
        {
            var place = HutRoom.Check(def, at, yaw, hut, Buildings);
            if (!hut.IsAlive || !place.Ok || Occupied(def, at, yaw)) return null;
            var b = new Building(_nextBuilding++, def, at, place.Elevation, yaw);
            Add(b);
            return b;
        }

        void Built(Building b)
        {
            if (b == Heart) Raids.Settle();
            // Новый костёр сразу горит: первое полено уже в нём.
            if (Hearth.Is(b)) b.Burn = Hearth.LogTime;
            if (b.Def.Type == BuildingType.Stable) foreach (var h in Stud.All) if (h.Stable == b) h.OnStableBuilt();
        }

        void Add(Building b)
        {
            Buildings.Add(b);
            if (b.Def.Type == BuildingType.Heart) Heart = b;
            Rehouse();
            BuildingsVersion++;
            BuildingAdded?.Invoke(b);
        }

        void Remove(Building b)
        {
            b.Health = 0f;
            Buildings.Remove(b);
            _loading.Remove(b.Id);
            Rehouse();
            BuildingsVersion++;
            ClearBrokenStation(b);
            Folk.OnRemoved(b);
            BuildingRemoved?.Invoke(b);
        }

        /// <summary>С какого расстояния управляют постройкой: видно её целиком, а бегать к каждой стене не надо.</summary>
        public const float ManageRange = 14f;

        public ResourcePool UpgradeResources(bool includeBag = true)
        {
            var stores = new List<Inventory>();
            if (includeBag) stores.Add(Bag);
            foreach (var b in Buildings) if (b.IsAlive && b.Storage != null && Spent(b)) stores.Add(b.Storage);
            return new ResourcePool(stores, Loose, TakeLoose, Config.Endless);
        }

        // Отдельно проверяем право улучшить постройку — закупка не обходит чертёж или предел сердца.
        string UpgradeAccessProblem(Building b, Vec2 at)
        {
            if (b == null || !b.IsAlive || !Buildings.Contains(b) || Status == SessionStatus.Defeat) return "Постройки больше нет";
            if (b.Footprint.Distance(at) > ManageRange) return "Подойди ближе";
            if (b.NextTier == null) return "Максимальный уровень";
            string research=ResearchProblem(b.Def.Type,b.Level+1);if(research!=null)return research;
            if (b != Heart && b.Level >= Levels.Cap(Heart)) return Heart == null ? "Сначала поставь сердце" : $"Сердце держит до уровня {Levels.Cap(Heart)}: улучши его";
            return null;
        }

        public string UpgradeProblem(Building b, Vec2 at, bool includeBag = true)
        {
            string why = UpgradeAccessProblem(b, at);
            if (why != null) return why;
            var cost = b.NextTier.Cost;
            var pool = UpgradeResources(includeBag);
            return pool.Has(cost) ? null : "Не хватает: " + pool.Missing(cost);
        }

        public bool Upgrade(Building b, out string problem)
        {
            problem = Hero.Alive ? UpgradeProblem(b, Hero.Position, Owner == null) : "Герой не может строить";
            if (problem != null) return false;
            if (Owner != null) { Owner.Upgrade(b, b.Level); return true; }
            return UpgradeFor(b, b.Level, Hero.Position, true, out problem);
        }

        /// <summary>Такие же постройки того же уровня рядом, вместе с самой b: стену улучшают целиком, а не по бревну.</summary>
        public List<Building> Twins(Building b)
        {
            var found = new List<Building>();
            foreach (var o in Buildings) if (o.IsAlive && o.Def == b.Def && o.Level == b.Level && o.Footprint.Distance(Hero.Position) <= ManageRange) found.Add(o);
            found.Sort((x, y) => Vec2.SqrDistance(x.Position, b.Position).CompareTo(Vec2.SqrDistance(y.Position, b.Position)));
            return found;
        }

        /// <summary>Улучшить всех таких же, на сколько хватит материала. Возвращает, сколько получилось.</summary>
        public int UpgradeTwins(Building b, out string problem)
        {
            problem = null;
            int done = 0;
            foreach (var o in Twins(b)) { if (!Upgrade(o, out problem)) break; done++; }
            return done;
        }

        internal bool UpgradeFor(Building b, int expected, Vec2 at, bool includeBag, out string problem)
        {
            problem = UpgradeProblem(b, at, includeBag);
            if (problem != null) return false;
            if (b.Level != expected) { problem = "Уровень уже изменился"; return false; }
            if (!UpgradeResources(includeBag).Spend(b.NextTier.Cost)) { problem = "Не хватает материала"; return false; }
            b.SetLevel(b.Level + 1, true);
            // У хижины выше первого уровня пол другой: мебель поднимается вместе с ним.
            foreach (var item in Inner(b)) Shift(item, item.Position, HutRoom.Floor(b), item.Yaw);
            BuildingsVersion++;
            BuildingHurt?.Invoke(b);
            Tell(b.Name + ": улучшено до уровня " + b.Level);
            return true;
        }

        internal bool MineHasRoom(Building b)
        {
            if (!b.IsAlive || b.Def.Type != BuildingType.Mine || b.Storage == null) return false;
            int iron = Levels.MineIron(b.Level), stone = Levels.MineStone(b.Level);
            if (b.Storage.Count(ItemId.Iron) + iron > Levels.IronRoom(b.Level) || b.Storage.Count(ItemId.Stone) + stone > Levels.StoneRoom(b.Level)) return false;
            // Sum space in individual stacks plus empty slots, don't count one empty slot twice.
            int empty = 0, ironRoom = 0, stoneRoom = 0;
            for (int i = 0; i < b.Storage.SlotCount; i++)
            {
                var s = b.Storage[i];
                if (s.IsEmpty) empty++;
                else if (s.Item == ItemId.Iron) ironRoom += Items.MaxStack(ItemId.Iron) - s.Count;
                else if (s.Item == ItemId.Stone) stoneRoom += Items.MaxStack(ItemId.Stone) - s.Count;
            }
            int needed = (Math.Max(0, iron - ironRoom) + Items.MaxStack(ItemId.Iron) - 1) / Items.MaxStack(ItemId.Iron)
                + (Math.Max(0, stone - stoneRoom) + Items.MaxStack(ItemId.Stone) - 1) / Items.MaxStack(ItemId.Stone);
            return empty >= needed;
        }

        void MineTick(float dt)
        {
            if (Cycle.Phase != DayPhase.Day) return;
            foreach (var b in Buildings)
                if (b.Def.Type == BuildingType.Mine) AdvanceMine(b, dt);
        }

        internal bool AdvanceMine(Building b, float effort)
        {
            if (Cycle.Phase != DayPhase.Day || !MineHasRoom(b)) return false;
            float duration = Levels.MineCycle(b.Level);
            b.MineProgress = MathF.Min(duration, b.MineProgress + effort);
            if (b.MineProgress < duration) return true;
            int iron = Levels.MineIron(b.Level), stone = Levels.MineStone(b.Level);
            b.Storage.Add(ItemId.Iron, iron);
            b.Storage.Add(ItemId.Stone, stone);
            b.MineCycles++;
            if (b.Level >= 3)
            {
                var rng = Rng.For(Seed, "mine", b.Id * 100003 + b.MineCycles);
                if (rng.Chance(0.14f) && b.Storage.Count(ItemId.Gold) < 20) b.Storage.Add(ItemId.Gold, 1);
                if (rng.Chance(0.04f) && b.Storage.Count(ItemId.Crystal) < 4) b.Storage.Add(ItemId.Crystal, 1);
            }
            b.MineProgress = 0f;
            return true;
        }

        /// <summary>Ремонт порциями по четверти прочности; цена пропорциональна восстановленному.</summary>
        public bool Repair(Building b, out string problem)
        {
            problem = null;
            if (!b.IsAlive || b.Health >= b.MaxHealth) { problem = "Ремонт не нужен"; return false; }
            float add = b.RepairStep;
            var cost = b.RepairCost;
            var pool = Resources();
            if (!pool.Spend(cost)) { problem = "Не хватает: " + pool.Missing(cost); return false; }
            b.Health += add;
            Owner?.Repaired(b, add);
            BuildingHurt?.Invoke(b);
            return true;
        }

        /// <summary>Снос возвращает половину материалов и содержимое; сердце снести нельзя.</summary>
        public bool Demolish(Building b, out string problem)
        {
            problem = null;
            if (b.Def.Type == BuildingType.Heart) { problem = "Сердце нельзя снести"; return false; }
            if (!b.IsAlive || !Buildings.Contains(b)) { problem = "Постройки больше нет"; return false; }
            if (Topped(b)) { problem = "Сначала убери постройки или отмени планы сверху"; return false; }
            if (Owner != null) { Owner.Demolish(b); return true; }
            foreach (var item in Inner(b)) Demolish(item, out _);
            var refund = Refund(b);
            var kept = b.Storage?.Snapshot();
            Remove(b);
            foreach (var p in refund.Parts) Gain(p);
            // Вещи из сундука не пропадают: в сумку, в другие хранилища, остальное на землю.
            if (kept != null) foreach (var s in kept) if (!s.IsEmpty) Gain(s);
            return true;
        }

        /// <summary>Сколько вернёт снос прямо сейчас.</summary>
        public static Cost Refund(Building b) => b.Invested.Scaled(0.5f * b.Health / b.MaxHealth, false);

        /// <summary>На фундаменте что-то стоит: убрать его значило бы оставить постройку в воздухе.</summary>
        bool Topped(Building b)
        {
            if (b.Def.Type != BuildingType.Foundation) return false;
            bool RestsOn(Building o) => o != b && o.IsAlive && o.Def.Type != BuildingType.Foundation && o.Elevation > b.Elevation + 0.1f && b.Footprint.Grow(0.05f).Contains(o.Position);
            foreach (var o in Buildings) if (RestsOn(o)) return true;
            // План уже занял место и сохранил высоту площадки, в том числе до первого удара строителя.
            foreach (var plan in Folk.Plans) if (RestsOn(plan.Site)) return true;
            return false;
        }

        /// <summary>Можно ли переставить постройку сюда. Сама себе она не мешает, платить второй раз не нужно.</summary>
        public PlacementResult CheckMove(Building b, Vec2 position, float yaw, IPlacementWorld world)
        {
            if (b == null || !b.IsAlive || !Buildings.Contains(b)) return new PlacementResult(PlacementError.Locked, world.Elevation(position), "Постройки больше нет");
            if (b == Heart) return new PlacementResult(PlacementError.Locked, b.Elevation, "Сердце нельзя переставить");
            // Иначе стену можно было бы переставлять прямо перед мертвецами.
            if (Cycle.Phase == DayPhase.Night) return new PlacementResult(PlacementError.Locked, b.Elevation, "Ночью не переставить: дождись утра");
            if (Topped(b)) return new PlacementResult(PlacementError.Locked, b.Elevation, "Сначала убери постройки или отмени планы сверху");
            foreach (var v in Folk.People) if (v.Inside == b) return new PlacementResult(PlacementError.Locked, b.Elevation, "Внутри люди: подожди, пока выйдут");
            foreach (var v in Folk.People) if (v.Bunk == b && v.Inside != null) return new PlacementResult(PlacementError.Locked, b.Elevation, "Здесь спят");
            if (Homemade(b.Def, position) is string home) return new PlacementResult(PlacementError.Locked, b.Elevation, home);
            if (b.Def.Type == BuildingType.FishRack && !NearFishingWater(position)) return new PlacementResult(PlacementError.Locked, world.Elevation(position), "Нужна пресная вода в 120 м");
            if (b.Def.Shore && !AtShore(position)) return new PlacementResult(PlacementError.Locked, world.Elevation(position), "Ставь у самой воды: ручей, река или море");
            if (NeedsBuiltFoundation(b.Def, position, yaw)) return new PlacementResult(PlacementError.Locked, world.Elevation(position), "Сначала дострой фундамент");
            _taken.Clear();
            foreach (var o in Buildings) if (o != b) _taken.Add(o);
            foreach (var p in Folk.Plans) _taken.Add(p.Site);
            var result = PlacementRules.Check(b.Def, position, yaw, world, _taken, _scratch);
            return result.Ok && Occupied(b.Def, position, yaw) ? new PlacementResult(PlacementError.Creature, result.Elevation) : result;
        }

        /// <summary>Переставить постройку бесплатно, со всем, что в ней есть.</summary>
        public bool Move(Building b, Vec2 position, float yaw, IPlacementWorld world, out PlacementResult result)
        {
            result = Status == SessionStatus.Defeat ? new PlacementResult(PlacementError.Locked, 0f) : CheckMove(b, position, yaw, world);
            if (result.Error == PlacementError.Creature) Folk.MakeWay(new Obb(position, b.Def.Width, b.Def.Depth, yaw));
            if (!result.Ok) return false;
            if (Owner != null) { Owner.Move(b, position, yaw); return true; }
            Shift(b, position, result.Elevation, yaw);
            return true;
        }

        internal void Shift(Building b, Vec2 position, float elevation, float yaw)
        {
            var was = b.Footprint;
            var inner = Inner(b);
            b.Shift(position, elevation, yaw);
            // Мебель едет вместе с домом и остаётся на своих местах.
            foreach (var item in inner)
            {
                var d = item.Position - was.Center;
                var at = b.Position + b.Footprint.Right * Vec2.Dot(d, was.Right) + b.Footprint.Forward * Vec2.Dot(d, was.Forward);
                var from = item.Footprint;
                item.Shift(at, HutRoom.Floor(b), item.Yaw + yaw - was.Yaw);
                BuildingMoved?.Invoke(item, from);
            }
            Rehouse();
            Folk.OnMoved(b);
            BuildingsVersion++;
            BuildingMoved?.Invoke(b, was);
        }

        public void ToggleDoor(Building b)
        {
            if (!b.Def.HasDoor || !b.IsAlive) return;
            b.DoorOpen = !b.DoorOpen;
            // Створка всегда идёт от того, кто открывает: иначе она упёрлась бы во всадника.
            if (b.DoorOpen) b.DoorBack = b.SideOf(Hero.Position) > 0;
            BuildingsVersion++;
            Owner?.Door(b);
        }

        // ---------------------------------------------------------------- добыча и предметы

        /// <summary>Лучший инструмент из сумки для цели: отдельной кнопки смены оружия на экране нет.</summary>
        public void EquipFor(bool rock)
        {
            var best = ItemId.None;
            float damage = HarvestLedger.DamageTo(rock, ItemId.None);
            foreach (var item in Items.All)
            {
                if (!Items.IsTool(item) || HarvestLedger.DamageTo(rock, item) <= damage || Bag.Count(item) == 0) continue;
                best = item;
                damage = HarvestLedger.DamageTo(rock, item);
            }
            Hero.Tool = best;
        }

        static readonly (ItemId Item, float Health)[] Cures = { (ItemId.Food, 22f), (ItemId.Ration, 35f), (ItemId.Bandage, 45f), (ItemId.Stew, 55f), (ItemId.HealPotion, 85f), (ItemId.LifePotion, 100f) };
        /// <summary>Что съесть или приложить прямо сейчас.</summary>
        public ItemId BestHeal()
        {
            if (!Hero.Alive) return ItemId.None;
            if (Hero.Hunger > 0) foreach (var meal in Meals) if (Bag.Count(meal) > 0) return meal;
            if (Hero.Health >= HeroState.MaxHealth - 1f) return ItemId.None;
            // Самое слабое из того, чего хватит: крепкий отвар бережётся на тяжёлую рану.
            float lack = HeroState.MaxHealth - Hero.Health;
            var strongest = ItemId.None;
            foreach (var (item, gives) in Cures)
            {
                if (Bag.Count(item) == 0) continue;
                strongest = item;
                if (gives >= lack * 0.8f) return item;
            }
            return strongest;
        }

        /// <summary>Удар героя по дереву или камню: добыча ему, а увидят его все.</summary>
        public HarvestResult Strike(in VhmpRecord r, bool rock, string name)
        {
            float damage = HarvestLedger.DamageTo(rock, Hero.Tool);
            var result = rock ? HitRock(r.Id, name, r.Scale) : HitTree(r.Id, name, r.Scale);
            if (!result.Hit) return result;
            if (!rock && result.Finished) Harvest.Root(r.Id, r.Position);
            var extra = default(ItemStack);
            if (!rock && result.Finished && result.State == HarvestState.Felled && HasOperatingNear(BuildingType.LumberCamp, r.Position, 35f))
            {
                extra = new ItemStack(ItemId.Wood, Levels.LumberBonus(BestNear(BuildingType.LumberCamp, r.Position, 35f)));
                Gain(extra);
            }
            // Железо уже легло в сумку внутри HitRock: здесь только называем его хозяину.
            if (rock && result.Finished) extra = new ItemStack(ItemId.Iron, HarvestLedger.RockIron(Seed, r.Id, Hero.ActiveTool));
            if (Owner != null) Owner.Worked(r, rock, damage, Hero.Position, result.Yield, extra); else OnWorked(r, rock, damage, Hero.Position);
            return result;
        }

        public HarvestResult HitTree(EntityId id, string species, float scale)
        {
            var r = Harvest.HitTree(id, Species.Get(species).Trunk * scale, HarvestLedger.DamageTo(false, Hero.Tool));
            if (!r.Yield.IsEmpty) Gain(r.Yield);
            return r;
        }

        public HarvestResult HitRock(EntityId id, string model, float scale)
        {
            var r = Harvest.HitRock(id, MapData.RockRadius(model) * scale, HarvestLedger.DamageTo(true, Hero.Tool));
            if (!r.Yield.IsEmpty) Gain(r.Yield);
            if (!r.Finished) return r;
            int iron = HarvestLedger.RockIron(Seed, id, Hero.ActiveTool);
            if (iron > 0) Gain(new ItemStack(ItemId.Iron, iron));
            return r;
        }

        public List<ItemStack> TakeLoot(string id, string table)
        {
            var taken = Loot.Take(id, table, Bag, out bool leftover);
            foreach (var t in taken) ItemGained?.Invoke(t);
            Owner?.Looted(id, Loot.Left(id));
            if (leftover) Say("Сумка полна");
            else if (taken.Count == 0) Say("Пусто");
            return taken;
        }

        /// <summary>Набрать воды у берега или колодца.</summary>
        public bool DrawWater()
        {
            if (Bag.SpaceFor(ItemId.Water) == 0) { Say("Сумка полна"); return false; }
            Gain(new ItemStack(ItemId.Water, 1));
            return true;
        }

        internal void Gain(ItemStack s)
        {
            if (Receiver != null) { Receiver(s); return; }
            int left = Bag.Add(s.Item, s.Count);
            // То, что не влезло в сумку, уходит в хранилища поселения.
            left = Stores.Stow(Buildings, s.Item, left, Hero.Position);
            if (s.Count - left > 0) ItemGained?.Invoke(new ItemStack(s.Item, s.Count - left));
            if (left <= 0) return;
            Drop(new ItemStack(s.Item, left), Hero.Position, Hero.Elevation);
            Say($"Сумка полна: {Items.Name(s.Item)} {left} на земле");
        }

        /// <summary>Забирает из кучи не больше count предметов; пустая куча исчезает. Возвращает, сколько взято.</summary>
        internal int TakeFromPile(Pile pile, ItemId item, int count)
        {
            for (int i = 0; i < pile.Items.Count; i++)
            {
                var s = pile.Items[i];
                if (s.Item != item) continue;
                int took = Math.Min(count, s.Count);
                if (took <= 0) return 0;
                Owner?.TookFromPile(pile, item, took);
                if (took == s.Count) pile.Items.RemoveAt(i);
                else pile.Items[i] = new ItemStack(item, s.Count - took);
                if (pile.Items.Count == 0) { Piles.Remove(pile); PileRemoved?.Invoke(pile); }
                return took;
            }
            return 0;
        }

        /// <summary>Кладёт вещи на землю: в кучку рядом, если она есть, иначе в новую.</summary>
        internal void Drop(ItemStack s, Vec2 position, float elevation)
        {
            if (Owner != null) { Owner.Dropped(s, position, elevation); return; }
            foreach (var p in Piles)
            {
                if (Vec2.Distance(p.Position, position) > 1.6f) continue;
                p.Add(s);
                return;
            }
            var pile = new Pile(_nextPile++, position, elevation);
            pile.Add(s);
            Piles.Add(pile);
            PileAdded?.Invoke(pile);
        }

        /// <summary>Выбросить ячейку сумки под ноги.</summary>
        public void DropSlot(int slot)
        {
            var s = Bag[slot];
            if (s.IsEmpty || !Hero.Alive) return;
            Bag.ClearSlot(slot);
            if (Hero.Tool == s.Item && Bag.Count(s.Item) == 0) Hero.Tool = ItemId.None;
            Drop(s, Hero.Position, Hero.Elevation);
        }

        public bool PickUp(Pile pile)
        {
            if (!Hero.Alive || !Piles.Contains(pile)) return false;
            bool any = false;
            for (int i = pile.Items.Count - 1; i >= 0; i--)
            {
                var s = pile.Items[i];
                int left = Bag.Add(s.Item, s.Count);
                if (left == s.Count) continue;
                any = true;
                Owner?.TookFromPile(pile, s.Item, s.Count - left);
                ItemGained?.Invoke(new ItemStack(s.Item, s.Count - left));
                if (left == 0) pile.Items.RemoveAt(i);
                else pile.Items[i] = new ItemStack(s.Item, left);
            }
            if (pile.Items.Count == 0) { Piles.Remove(pile); PileRemoved?.Invoke(pile); }
            else Say("Сумка полна");
            return any;
        }

        public bool Use(ItemId item, out string problem)
        {
            problem = null;
            if (!Hero.Alive || Bag.Count(item) == 0) return false;
            switch (item)
            {
                case ItemId.Axe:
                case ItemId.Pickaxe:
                case ItemId.StoneAxe:
                case ItemId.StonePickaxe:
                case ItemId.Bow:
                case ItemId.Crossbow:
                    Hero.Tool = Hero.Tool == item ? ItemId.None : item;
                    return true;
                case ItemId.Food:
                case ItemId.Bandage:
                    if (Hero.Health >= HeroState.MaxHealth && !(item == ItemId.Food && Hero.Hunger > 0)) { problem = "Здоровье полное"; return false; }
                    Bag.Remove(item, 1);
                    if (item == ItemId.Food) Hero.Hunger = 0;
                    Hero.Heal(item == ItemId.Food ? 22f : 45f);
                    return true;
                case ItemId.Water:
                    if (Hero.Stamina >= HeroState.MaxStamina && Hero.Health >= HeroState.MaxHealth) { problem = "Пить не хочется"; return false; }
                    Bag.Remove(item, 1);
                    Hero.Stamina = HeroState.MaxStamina;
                    Hero.Heal(6f);
                    return true;
                case ItemId.RawMeat: problem = "Сырое не съесть: зажарь на костре"; return false;
                case ItemId.RepairKit: return Patch(out problem);
                default:
                    var provision = Provision.Of(item);
                    return provision != null && Consume(provision, out problem);
            }
        }

        public bool Craft(Recipe recipe, out string problem)
        {
            problem = null;
            if (ArmoryRules.IsAmmo(recipe.Result.Item) && Owner is GuestSide guest)
            {
                guest.Armory(ArmoryAction.Craft, recipe.Result.Item, 0, 0f, 0f);
                problem = "Запрошено из общих припасов";
                return false;
            }
            if (recipe.NeedsWorkbench && !HasNear(BuildingType.Workbench, 4f)) { problem = "Нужен верстак рядом"; return false; }
            var pool = Resources();
            if (!pool.Has(recipe.Cost)) { problem = "Не хватает: " + pool.Missing(recipe.Cost); return false; }
            if (Bag.SpaceFor(recipe.Result.Item) < recipe.Result.Count) { problem = "Сумка полна"; return false; }
            pool.Spend(recipe.Cost);
            Gain(recipe.Result);
            return true;
        }

        // ---------------------------------------------------------------- задания и статус

        /// <summary>Текущая подсказка игроку: ведёт по первому игровому циклу.</summary>
        public string Objective
        {
            get
            {
                if (!Hero.Alive) return Heart != null ? $"Ты пал. Возвращение через {MathF.Ceiling(MathF.Max(0f, Hero.RespawnTimer)):0}" : "Ты пал";
                if (Cycle.Phase == DayPhase.Night && !Wave.Active && Sky.Quiet) return "Тихая ночь";
                if (Cycle.Phase == DayPhase.Night && Heart == null) return Freezing ? "Холодно: к костру или под крышу" : $"Охота мёртвых. Врагов: {Wave.Remaining + Sky.Left}";
                if (Cycle.Phase == DayPhase.Night) return Heart != null ? $"Защити сердце. Врагов: {Wave.Remaining + Sky.Left}" : $"Выживи. Врагов: {Wave.Remaining + Sky.Left}";
                if (Cycle.Phase != DayPhase.Day) return "Ночь отступает";
                var lair = Lairs.Fight(Hero.Position, out int foes);
                if (lair != null) return $"{lair.Site.Name}. Мертвецов: {foes}";
                if (Heart == null)
                {
                    if (Cycle.IsDusk) return "Без сердца ночью мёртвые придут за тобой";
                    var cost = BuildingDef.Get(BuildingType.Heart).Cost;
                    foreach (var p in cost.Parts)
                    {
                        int have = Resources().Count(p.Item);
                        if (have < p.Count) return p.Item == ItemId.Wood ? $"Сруби дерево: {have}/{p.Count}" : $"Добудь камень: {have}/{p.Count}";
                    }
                    return "Выбери место и поставь сердце";
                }
                // Предупреждение, уже известное игроку, важнее местной подсказки.
                var omen = Sky.Advice;
                if (omen != null) return omen;
                if (Hero.Hunger > 0) return Bag.Count(ItemId.Food) > 0 ? "Ты голоден: поешь" : "Ты голоден: добудь еду";
                if (Cycle.IsDusk) return Raids.Warned ? "Ночью нападут: вернись к сердцу" : "Скоро ночь";
                if (Raids.Warned) return "Сегодня нападение: подготовь оборону";
                // Показываем контекст посещения, не раскрываем места за туманом и не меняем задания.
                // У ворот снаружи прежняя подсказка о поселении остаётся, внутри город имеет свой смысл.
                var realm = Realms.At(Hero.Position, Town.Radius - 5f);
                if (realm != null) return $"{realm.Name}: рынок и замок";
                int walls = 0;
                foreach (var b in Buildings) if (b.IsAlive && b.Def.IsWall) walls++;
                if (walls == 0) return "Огороди сердце частоколом";
                if (Bag.Count(ItemId.Axe) == 0) return HasBuilding(BuildingType.Workbench) ? "Сделай железный топор на верстаке" : "Построй верстак";
                if (Folk.Workers(Job.None) > 0 && Folk.Workers(Job.None) == Folk.Settled) return "Назначь работы жителям: осмотри сердце";
                if (Folk.Count < Folk.Beds && Folk.HiddenCount > 0) return $"Найди выживших в домах Старого Брода: {Folk.Count} из {Folk.Beds}";
                if (!Steed.Owned) return "В Старом Броде за кузницей ждёт конь";
                if (Steed.Stable == null) return "Построй конюшню: конь придёт на зов отовсюду";
                return $"Отбито нападений: {Raids.Repelled} из {WaveTable.Goal}";
            }
        }

        /// <summary>Чего не хватает на первое сердце: этим занят новичок. None — сердце стоит или на него уже всё есть.</summary>
        public ItemId FirstNeed
        {
            get
            {
                if (Heart != null || Cycle.Phase != DayPhase.Day || !Hero.Alive) return ItemId.None;
                foreach (var p in BuildingDef.Get(BuildingType.Heart).Cost.Parts) if (Resources().Count(p.Item) < p.Count) return p.Item;
                return ItemId.None;
            }
        }

        internal bool HasBuilding(BuildingType type) { foreach (var b in Buildings) if (b.IsAlive && b.Def.Type == type) return true; return false; }
        internal void Say(string text) => Message?.Invoke(text);
        void SetStatus(SessionStatus status) { if (Status == status) return; Status = status; StatusChanged?.Invoke(status); }
        /// <summary>После победы можно играть дальше: ночи продолжаются.</summary>
        public void ContinueAfterVictory() { if (Status == SessionStatus.Victory) SetStatus(SessionStatus.Playing); }

        // ---------------------------------------------------------------- восстановление

        internal void RestoreCore(SessionStatus status, int kills, double playTime, int nextBuilding, int nextEnemy, int nextPile)
        { Status = status; Kills = kills; PlayTime = playTime; _nextBuilding = nextBuilding; _nextEnemy = nextEnemy; _nextPile = nextPile; }
        internal void RestoreBuilding(Building b) => Add(b);
        internal Enemy RestoreEnemy(ZombieType type, Vec2 position, float elevation, float yaw, float health, int id) => AddEnemy(type, position, elevation, yaw, health, id);
        internal int NextBuilding => _nextBuilding;
        internal int NextEnemy => _nextEnemy;
        internal int NextPile => _nextPile;
    }
}
