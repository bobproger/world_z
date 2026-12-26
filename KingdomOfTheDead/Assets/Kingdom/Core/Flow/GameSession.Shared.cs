using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Хозяин мира, если мир живёт на другом телефоне. Свой герой и его сумка остаются здесь, а всё, что меняет общий мир, уходит хозяину.
    /// </summary>
    public interface IWorldOwner
    {
        void Struck(Enemy enemy, float damage, Vec2 from, bool fire);
        void Hunted(Beast beast, float damage, Vec2 from);
        void Kindle(Building campfire);
        void Reap(Building farm);
        /// <summary>got и extra — что этот удар уже положил игроку в сумку: хозяин сверит со своим счётом.</summary>
        void Worked(in VhmpRecord record, bool rock, float damage, Vec2 from, ItemStack got, ItemStack extra);
        void Build(BuildingDef def, Vec2 position, float yaw);
        void Mark(BuildingDef def, Vec2 position, float yaw);
        void Cancel(Plan plan);
        void Repaired(Building b, float add);
        void Upgrade(Building b, int expectedLevel);
        void Demolish(Building b);
        void Move(Building b, Vec2 position, float yaw);
        void Door(Building b);
        void Toggled(string id, bool on);
        void Looted(string id, List<ItemStack> left);
        void TookFromPile(Pile pile, ItemId item, int count);
        void Dropped(ItemStack s, Vec2 position, float elevation);
        void Call(Villager v);
        void Assign(Villager v, Job job);
        void Train(Building camp, Villager v, Job trade);
        void CancelTraining(Villager v);
        void Command(Building camp, CampOrder order);
        void Mounted(Steed h, bool on);
        void CallSteed(Steed h);
        void Treated(Steed h, bool fed);
        void Hitched(Steed h, Cart c, bool on);
        void MakeCart(CartKind kind, Building yard);
        void ScrapCart(Cart c);
        void Board(Villager v, Cart c);
        void Alight(Cart c);
        void Trade(Venue v, ItemId item, bool buy, int price);
        void Hire(Realm r);
        void Study(string id);
    }

    /// <summary>Один мир на несколько игроков: кто здесь ещё есть и что из общего меняют они.</summary>
    public sealed partial class GameSession
    {
        /// <summary>null — мир свой. Иначе здесь его копия, и правит им телефон друга.</summary>
        public IWorldOwner Owner;
        /// <summary>Остальные игроки в этом мире.</summary>
        public readonly List<Companion> Friends = new List<Companion>();
        /// <summary>Сумка и здоровье каждого гостя по номеру его телефона: с ними он вернётся в этот мир.</summary>
        public readonly Dictionary<string, string> Guests = new Dictionary<string, string>();
        /// <summary>Добыча гостя, который сейчас действует: она уходит ему, а не в сумку хозяина.</summary>
        internal Action<ItemStack> Receiver;

        /// <summary>Эту новость должны услышать все игроки.</summary>
        public event Action<string> Told;
        /// <summary>Герой или житель ударил по дереву или камню: остальные игроки увидят тот же удар.</summary>
        public event Action<VhmpRecord, bool, float, Vec2> Worked;
        /// <summary>Другой игрок или житель ударил: показать здесь.</summary>
        public event Action<VhmpRecord, bool, HarvestResult, Vec2> WorkSeen;
        /// <summary>Мертвец замахнулся на героя друга: попал ли, решит его телефон.</summary>
        public event Action<Enemy, Companion, int> BlowAtFriend;
        /// <summary>Мертвец друга достал до моего героя.</summary>
        public event Action<Enemy, HitReport> BlowTaken;
        /// <summary>Мертвец ударил по постройке.</summary>
        public event Action<Enemy, Building> Battered;
        /// <summary>Мертвеца ранил другой игрок.</summary>
        public event Action<Enemy, HitReport, Vec2> WoundSeen;
        /// <summary>Дерево упало, пока связи не было: удар по нему не показывался.</summary>
        public event Action<EntityId, HarvestState> HarvestSeen;
        /// <summary>Другой игрок забрал вещи или зажёг лампу.</summary>
        public event Action<string> PropChanged;

        internal void Tell(string text) { Say(text); Told?.Invoke(text); }
        internal void OnWorked(in VhmpRecord r, bool rock, float damage, Vec2 from) => Worked?.Invoke(r, rock, damage, from);
        internal void OnPropChanged(string id) => PropChanged?.Invoke(id);
        internal void OnWoundSeen(Enemy e, HitReport r, Vec2 from) => WoundSeen?.Invoke(e, r, from);
        internal void OnBattered(Enemy e, Building b) => Battered?.Invoke(e, b);

        // ---------------------------------------------------------------- герои

        /// <summary>В седле героя закрывает тело коня: достают до ближайшей к ним точки этого тела.</summary>
        public static Vec2 RiderSpot(Vec2 horse, float yaw, Vec2 from)
        {
            var forward = Vec2.FromYaw(yaw);
            return horse + forward * Num.Clamp(Vec2.Dot(from - horse, forward), -0.6f, 0.65f);
        }

        /// <summary>Ближайший живой герой. who — друг, null — герой этого телефона.</summary>
        public bool NearestHero(Vec2 from, out Vec2 spot, out Companion who)
        {
            who = null;
            spot = HeroSpot(from);
            bool any = Hero.Alive;
            float best = any ? Vec2.SqrDistance(from, spot) : float.MaxValue;
            foreach (var f in Friends)
            {
                if (!f.Alive) continue;
                var p = f.Spot(from);
                float d = Vec2.SqrDistance(from, p);
                if (d >= best) continue;
                best = d;
                spot = p;
                who = f;
                any = true;
            }
            return any;
        }

        /// <summary>За кем из героев идёт этот мертвец. Начав удар, на другого уже не переключается.</summary>
        public bool Hunt(Enemy e, out Vec2 spot)
        {
            if (e.Brain.State == ZombieState.Attack && (e.Quarry != null ? e.Quarry.Alive : Hero.Alive)) { spot = e.Quarry != null ? e.Quarry.Spot(e.Position) : HeroSpot(e.Position); return true; }
            if (!NearestHero(e.Position, out spot, out e.Quarry)) return false;
            // Тот, кто держит своё место, далеко от него не гонится.
            if (e.Lair != null && Vec2.Distance(spot, e.Lair.Site.Position) > Lairs.Leash) return false;
            // Рядом никого, а ранил другой герой: идёт за ним.
            var g = e.Grudge;
            if (g.Left > 0f && g.Kind == TargetKind.Hero && g.Friend != e.Quarry && Vec2.Distance(e.Position, spot) > 3f && (g.Friend != null ? g.Friend.Alive : Hero.Alive))
            {
                e.Quarry = g.Friend;
                spot = g.Friend != null ? g.Friend.Spot(e.Position) : HeroSpot(e.Position);
            }
            return true;
        }

        Companion AliveFriend { get { foreach (var f in Friends) if (f.Alive) return f; return null; } }

        bool FriendWithin(in Obb foot)
        {
            foreach (var f in Friends) if (f.Alive && foot.Distance(f.Position) < HeroState.Radius) return true;
            return false;
        }

        // ---------------------------------------------------------------- копия мира

        /// <summary>Шаг гостя: свой герой живёт здесь, остальное приходит от хозяина.</summary>
        void GuestTick(float dt)
        {
            PlayTime += dt;
            Hero.Tick(dt);
            Cycle.Glide(dt);
            MealTick();
            ColdTick(dt);
            Reveal();
            HutTick(dt);
            Smoulder(dt);
            Sky.Tick(dt);
            Steed.Charge(dt);
            Carts.Tick(dt);
            foreach (var c in Realms.Caravans) c.Pull();
            RespawnTick(dt);
        }

        readonly HashSet<string> _announcedSites = new HashSet<string>();
        bool _siteHistoryReady;
        void Reveal()
        {
            var map=Folk.Map;
            if (!_siteHistoryReady && map!=null)
            {
                _siteHistoryReady=true;
                foreach(var site in map.ExplorationSites)
                    if(Explored.IsSeen(site.Position)) _announcedSites.Add(site.Id);
            }
            bool changed=Explored.Reveal(Hero.Position);
            foreach(var f in Friends) if(f.Here) changed|=Explored.Reveal(f.Position);
            if(!changed || map==null)return;
            foreach(var site in map.ExplorationSites)
                if(Explored.IsSeen(site.Position) && _announcedSites.Add(site.Id)) Say("Открыто место: "+site.Name);
        }

        /// <summary>Удар гостя виден сразу, а жив ли враг, решает хозяин.</summary>
        HitReport GuestStrike(Enemy enemy, float dealt, float damage, Vec2 from, bool fire)
        {
            Owner.Struck(enemy, damage, from, fire);
            if (fire) Ignite(enemy);
            bool last = enemy.Health - dealt <= 0.01f;
            enemy.Health = MathF.Max(0.05f, enemy.Health - dealt);
            enemy.Struck = 0.8f;
            return new HitReport(true, dealt, last, false);
        }

        internal void MirrorCore(SessionStatus status, int kills) { Kills = kills; SetStatus(status); }
        internal void MirrorLevel(Building b, int level) { if (b.Level != level) { b.SetLevel(level, false); BuildingsVersion++; } }
        internal void MirrorHurt(Building b) => BuildingHurt?.Invoke(b);
        internal void MirrorRemove(Building b) { Remove(b); if (b == Heart) Heart = null; }
        internal void MirrorDoors() => BuildingsVersion++;
        internal void MirrorPile(Pile p, bool there) { if (there) { Piles.Add(p); PileAdded?.Invoke(p); } else if (Piles.Remove(p)) PileRemoved?.Invoke(p); }
        internal void MirrorHarvest(EntityId id, HarvestState state) { if (state == HarvestState.Removed) StumpGone?.Invoke(id); else HarvestSeen?.Invoke(id, state); }
        internal void MirrorDeath(Enemy e) { if (!e.Alive) return; e.Health = 0f; e.Brain.Kill(); EnemyDied?.Invoke(e); }

        // ---------------------------------------------------------------- дела друзей

        /// <summary>Удар другого игрока или жителя по дереву и камню. Добыча остаётся тому, кто ударил.</summary>
        internal HarvestResult WorkSeenAt(in VhmpRecord r, bool rock, float size, float damage, Vec2 from)
        {
            var result = rock ? Harvest.HitRock(r.Id, size, damage) : Harvest.HitTree(r.Id, size, damage);
            if (!rock && result.Finished) Harvest.Root(r.Id, r.Position);
            if (result.Hit) WorkSeen?.Invoke(r, rock, result, from);
            return result;
        }

        /// <summary>Друг заплатил за постройку у себя. null — места уже нет, материалы вернутся ему.</summary>
        internal Building BuildFor(BuildingDef def, Vec2 position, float yaw, IPlacementWorld world, out PlacementResult result)
        {
            result = CheckSite(def, position, yaw, world);
            if (result.Ok && Occupied(def, position, yaw)) { Folk.MakeWay(new Obb(position, def.Width, def.Depth, yaw)); result = new PlacementResult(PlacementError.Creature, result.Elevation); }
            if (!result.Ok) return null;
            var b = new Building(_nextBuilding++, def, position, result.Elevation, yaw);
            Add(b);
            Built(b);
            return b;
        }

        internal void Mend(Building b, float add) { if (!b.IsAlive) return; b.Health = MathF.Min(b.MaxHealth, b.Health + add); BuildingHurt?.Invoke(b); }

        /// <summary>Удар дошёл, когда на экране гостя мертвец доставал до него: решает то, что игрок видел сам.</summary>
        internal void TakeBlow(Enemy enemy, int attack)
        {
            if (enemy == null || !enemy.Alive || attack < 0 || attack >= enemy.Def.Attacks.Length) return;
            var r = Suffer(enemy, enemy.Def.Attacks[attack], 0.35f);
            if (r.Landed) BlowTaken?.Invoke(enemy, r);
        }

        /// <summary>Зажечь или погасить лампу, открыть или закрыть дверь дома.</summary>
        internal void Toggle(string id)
        {
            bool on = !Opened.Remove(id);
            if (on) Opened.Add(id);
            Owner?.Toggled(id, on);
        }
    }
}
