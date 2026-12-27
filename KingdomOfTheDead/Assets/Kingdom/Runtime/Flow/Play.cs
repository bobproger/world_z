using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Идущая партия на сцене: связывает состояние из ядра с героем, зомби, стройкой и миром.
    /// Правил здесь нет — только показ и передача действий.
    /// </summary>
    public sealed class Play
    {
        readonly PileViews _piles;
        public readonly World World;
        public readonly GameSession Session;
        public readonly LocalSiteRoute SiteRoute = new LocalSiteRoute();
        public readonly HeroActor Hero;
        public readonly Horses Horses;
        /// <summary>Конь героя.</summary>
        public SteedActor Steed => Horses.Mine;
        public readonly Wagons Wagons;
        /// <summary>Люди соседних городов.</summary>
        public readonly Townsfolk Folk;
        public readonly Crowd Crowd;
        public readonly People People;
        /// <summary>Дикие звери рядом с героем.</summary>
        public readonly Herd Herd;
        public readonly Flock Flock;
        public readonly PlanView Plans;
        /// <summary>Герои других игроков.</summary>
        public readonly List<FriendActor> Friends = new List<FriendActor>();
        public readonly NavWorld Nav;
        public readonly SettlementView Settlement;
        public readonly BuildMode Build;
        public readonly Interactor Interactor;
        /// <summary>Что сделает кнопка взаимодействия сейчас.</summary>
        public Interaction Current { get; private set; }
        public Building Damaged { get; private set; }
        /// <summary>Своя постройка рядом: её можно улучшить, переставить или снести.</summary>
        public Building Own { get; private set; }
        /// <summary>Просят карточку постройки.</summary>
        public event Action<Building> CardWanted;

        /// <summary>Нужен экран: хранилище, верстак, сердце, жители.</summary>
        public event Action<Interaction> ScreenWanted;
        public event Action<string, string> HallReading;
        readonly DistrictLedger _districtLedger;
        readonly Func<Vec2,float,bool> _districtSight;
        DistrictLedger.Desk _districtDesk;
        HallAnchor _hallPoint;
        CastleHallLayer _hallLayer;
        public event Action<string> Notice;
        /// <summary>Герой получил удар: сила 0–1, заблокирован ли.</summary>
        public event Action<float, bool> HeroStruck;
        /// <summary>Враг ранен: над ним показывают полоску здоровья.</summary>
        public event Action<ZombieActor> EnemyHurt;
        public event Action<DragonActor> DragonHurt;
        /// <summary>Герой ударил по дереву или камню: где, камень ли, сколько осталось.</summary>
        public event Action<Vector3, bool, HarvestResult> WorkShown;

        readonly GameObject _root;
        readonly GameSound _sound;
        readonly GameMap _map;
        public void OrderSpoken(Villager v, Job job) => _sound.Order(v, job);
        float _look, _prepare;
        /// <summary>Мир друга: решает его телефон, а этот показывает.</summary>
        bool Guest => Session.Owner != null;

        public Play(World world, GameSession session)
        {
            World = world;
            Session = session;
            var map = world.Map;
            map.Bind(session);
            session.StationGround = map.Elevation;
            session.StationGroundBlocked = (p, y) => Physics.CheckCapsule(p.ToWorld(y + .4f), p.ToWorld(y + 1.45f), .31f,
                Layers.BarrierMask, QueryTriggerInteraction.Ignore);
            session.Folk.Enter(map);
            world.Stream.Bind(session);
            world.Meadow.Bind(session);
            world.Yard.Bind(session);
            world.Wounds.Bind(session);
            world.Effects.Clear();
            world.Near.Dirty = true;
            _root = world.Root.Child("Партия");
            var root = _root.transform;
            _sound = root.gameObject.AddComponent<GameSound>();
            _map = map;
            _sound.Init(session, map);
            Nav = new NavWorld(map, world.Ground, world.Village, session);
            Settlement = new SettlementView(world.Content, map, session, world.Effects, root);
            Horses = new Horses(world.Content, map, session, root);
            Hero = new HeroActor(world.Content, map, session, Horses, world.Wounds, root);
            Crowd = new Crowd(world.Content, map, session, Nav, root);
            People = new People(world.Content, map, session, Nav, root);
            People.Wagons = Wagons = new Wagons(world.Content, map, session, Horses, root) { Heard = (name, at, volume) => { if (Near(at, 26f)) _sound.Effect(name, at, volume); } };
            Folk = new Townsfolk(world.Content, session, root);
            Settlement.Passing = b => { int side = People.Passing(b); return side != 0 ? side : Horses.Passing(b); };
            Plans = new PlanView(world.Content, session.Folk, root);
            Build = new BuildMode(world.Content, map, session, world.Camera, root);
            Interactor = new Interactor(map);
            _districtLedger = new DistrictLedger(world.Village.Towns.Living);
            _districtSight = Hero.Sees;
            _piles = new PileViews(world.Content, world.Field, map, session, root);
            Herd = new Herd(world.Content, map, session, root);
            Flock = new Flock(world.Content, map, session, world.Effects, root);
            Wire();
            world.Camera.Snap(session.Hero.Yaw);
        }

        void Wire()
        {
            var fx = World.Effects;
            Hero.Hit += OnHit;
            foreach (var h in Horses.All)
            {
                h.Steed.Trampled += OnHit;
                h.Hoof += at => { if (Near(at, 40f)) Turf(at, h); };
                h.Stepped += (at, gallop) => { if (!Near(at, 32f)) return; Hoofbeat(at, gallop); Trace(at, h.Transform.forward, gallop ? 1f : 0.45f, true); };
                h.Steed.Startled += x => { if (Near(x.Position.ToWorld(0f), 40f)) _sound.Effect("Horse_Neigh", x.Position.ToWorld(x.Elevation + 1.4f), .8f); if (!_shied) { _shied = true; Notice?.Invoke("Дикая лошадь пугается бега. Подойди шагом"); } };
            }
            Hero.Stepped += (at, speed) => { Footstep(at, speed, .5f); Trace(at, Hero.Transform.forward, Mathf.Clamp01((speed - 1f) / 6f), false); };
            People.Stepped = (actor, at) => { if (Near(at, 13f)) _sound.Effect(Underfoot(at), at, .3f, actor.Villager.Def.Woman ? 1.12f : 1f, 8); };
            Crowd.Stepped = Tread;
            fx.Heard = (name, at, volume) => _sound.Effect(name, at, volume);
            World.Small.Flushed = at => { _sound.Effect("Wild_Crow", at + Vector3.up * 2f, 0.7f); };
            World.Village.Towns.Heard = (name, at, volume) => _sound.Effect(name, at, volume);
            Crowd.Cry = (actor, name) =>
            {
                if (name == "Slam")
                {
                    // Огр бьёт так, что земля вздрагивает: это видно, слышно и чувствуется рядом.
                    var ground = actor.Transform.position + actor.Transform.forward * 1.3f;
                    _sound.Effect(name, ground, 1f);
                    fx.Mist(ground, 1.6f, 7);
                    fx.Chips(ground + Vector3.up * 0.15f, Vector3.up * 1.4f, Effects.Dust);
                    float near = Vec2.Distance(ground.ToMap(), Session.Hero.Position);
                    if (near < 14f) World.Camera.Shake(Mathf.Lerp(0.6f, 0.1f, near / 14f));
                    return;
                }
                if (name == "Rise")
                {
                    // Встаёт из земли: сыплется грунт и слышен хрип.
                    var ground = actor.Transform.position;
                    _sound.Effect("Zombie_Grunt", ground + Vector3.up * 0.4f, 1f, GameSound.Throat(actor.Def));
                    _sound.Effect("Dig", ground, .7f);
                    fx.Mist(ground, 0.9f, 4);
                    fx.Chips(ground + Vector3.up * 0.1f, Vector3.up * 1.1f, Effects.Dust);
                    return;
                }
                bool falls = name == "Body_Fall";
                _sound.Effect(name, falls ? actor.Trunk : actor.Head, falls ? .6f : .85f, GameSound.Throat(actor.Def));
                if (!falls) return;
                fx.Pool(actor.Trunk, Effects.Rotten, actor.Def.Height * 0.36f);
                fx.Mist(actor.Trunk + Vector3.down * 0.2f, 0.7f, 2);
            };
            Hero.Sound += name => { _sound.Effect(name, Hero.Transform.position, .65f); if (name == "Splash") { World.Treads.Ring(Hero.Transform.position, 1f); fx.Splash(Hero.Transform.position + Vector3.up * 0.9f, Vector3.zero, 1f, Effects.Water, Mathf.Lerp(0.3f, 1f, Session.Cycle.Daylight)); } if (name == "Land") fx.Mist(Hero.Transform.position, 0.6f, 3); if (name == "Body_Fall") { fx.Pool(Hero.Trunk, Effects.Blood, 0.62f); fx.Mist(Hero.Trunk, 0.6f, 2); } };
            foreach (var h in Horses.All) h.Refused += text => Notice?.Invoke(text);
            Hero.Refused += text => Notice?.Invoke(text);
            Hero.Chopped += (record, rock, r) =>
            {
                WorkShown?.Invoke(OnStruck(record, rock, r, Session.Hero.Position, true), rock, r);
                World.Camera.Shake(r.Finished ? 0.34f : 0.16f);
            };
            fx.TreeLanded = Crush;
            Session.StumpGone += id =>
            {
                World.Wounds.Rot(id);
                World.Stream.OnHarvest(id, HarvestState.Removed);
                World.Near.Dirty = true;
                Nav.MarkDirty();
            };
            Session.TreeGrown += id =>
            {
                World.Stream.OnHarvest(id, Session.Harvest.StateOf(id));
                // Ростку столкновения не нужны; ствол появляется, когда дерево окрепло, и уточняется у взрослого.
                float size = Session.Harvest.SizeOf(id);
                if (size < HarvestLedger.Firm || size > HarvestLedger.Firm + 0.05f && size < 1f) return;
                World.Near.Dirty = true;
                Nav.MarkDirty();
            };
            Hero.Tired += () => Weary?.Invoke();
            Crowd.BuildingStruck += (actor, building) => Splinters(actor.Enemy, building);
            Session.Battered += (enemy, building) => { if (Guest) Splinters(enemy, building); };
            Session.WorkSeen += (record, rock, r, from) => OnStruck(record, rock, r, from, false);
            Session.HarvestSeen += (id, state) => { World.Stream.OnHarvest(id, state); Near(); Nav.MarkDirty(); };
            Session.WoundSeen += (enemy, r, from) =>
            {
                var actor = Crowd.Find(enemy);
                if (actor == null || !r.Landed) return;
                actor.Flash();
                actor.Shove((enemy.Position - from).Normalized, r);
                fx.Hit(actor.Chest, (enemy.Position - from).Normalized.ToWorld(0.2f));
                EnemyHurt?.Invoke(actor);
                _sound.Effect("Arrow_Hit", actor.Chest, .7f);
                if (enemy.Id == _loosed && _loosedFor > 0f) Marked(!enemy.Alive || r.Killed);
            };
            Session.PropChanged += id =>
            {
                for (int i = 0; i < World.Stream.PropTable.Count; i++) if (World.Stream.PropTable[i].Id == id) { World.Stream.RefreshProp(i); break; }
                Near();
                Nav.MarkDirty();
            };
            Session.BlowTaken += (enemy, r) => { var actor = Crowd.Find(enemy); if (actor != null) Struck(actor, r); };
            Session.Gored += (beast, r) => Taken(beast.Position, r);
            Flock.Heard = (name, at, volume) => _sound.Effect(name, at, volume);
            Session.Sky.Came += d => _sound.Effect("Dragon_Roar", Skyward(d), 1f, .9f);
            Session.Sky.Swooped += d => { Flock.Find(d)?.Roar(); _sound.Effect("Dragon_Roar", Skyward(d), 1f); };
            Session.Sky.Wounded += (d, r, from) =>
            {
                var actor = Flock.Find(d);
                if (actor == null) return;
                actor.Flash();
                fx.Bleed(actor.Body, (d.Position - from).Normalized.ToWorld(-0.2f), Effects.Blood, r.Killed ? 1f : 0.6f);
                _sound.Effect("Flesh_Hit", actor.Body, 1f);
                if (r.Killed || r.Staggered) { actor.Flinch(); _sound.Effect("Dragon_Hurt", actor.Body, 1f); }
                DragonHurt?.Invoke(actor);
                if (d.AimId == _loosed && _loosedFor > 0f) Marked(r.Killed);
            };
            Session.Sky.Enraged += d =>
            {
                var at = Skyward(d);
                var actor = Flock.Find(d);
                if (actor != null) { actor.Flash(); actor.Rage(); }
                _sound.Effect("Dragon_Hurt", at, 1f, .85f);
                _sound.Effect("Dragon_Roar", at, 1f, d.Great ? .74f : .86f);
                float near = Vec2.Distance(d.Position, Session.Hero.Position);
                if (near < 60f) World.Camera.Shake(Mathf.Lerp(0.55f, 0.1f, near / 60f));
            };
            Session.Sky.Crashed += d =>
            {
                var at = d.Position.ToWorld(d.Elevation - 0.8f);
                _sound.Effect("Tree_Land", at, 1f, .8f);
                _sound.Effect("Slam", at, 1f, .8f);
                fx.Mist(at, 3.2f, 16);
                fx.Pool(at + Vector3.up * 0.6f, Effects.Blood, 0.95f);
                float near = Vec2.Distance(d.Position, Session.Hero.Position);
                if (near < 40f) World.Camera.Shake(Mathf.Lerp(0.8f, 0.15f, near / 40f));
            };
            Session.Sky.Singed += (d, r) => Taken(d.Position, r);
            Session.Ignited += enemy => { var actor = Crowd.Find(enemy); if (actor != null) { _sound.Effect("Fire_Light", actor.Chest, .8f); _sound.Effect("Zombie_Grunt", actor.Chest, .8f); } };
            Crowd.Blazing = (actor, dt) =>
            {
                float far = (actor.Transform.position - World.Camera.Camera.transform.position).sqrMagnitude;
                if (far > 50f * 50f) return;
                // Пламя бежит по всему телу и гаснет вместе с памятью об огне.
                float left = Mathf.Clamp01(actor.Enemy.Burning / 1.5f);
                for (actor.Blaze += dt * (far < 18f * 18f ? 20f : 9f) * left; actor.Blaze >= 1f; actor.Blaze--)
                {
                    fx.Flame(actor.Transform.position + Vector3.up * UnityEngine.Random.Range(0.35f, actor.Def.Height * 0.85f), 0.8f, 0.62f);
                    if (UnityEngine.Random.value < 0.14f) fx.Smoke(actor.Head);
                    if (UnityEngine.Random.value < 0.08f) fx.Spark(actor.Chest);
                }
            };
            void Fallen(BeastActor actor)
            {
                float small = Mathf.Clamp(actor.Beast.Def.Aim, 0.35f, 1f);
                fx.Pool(actor.Lies, Effects.Blood, 0.7f * small);
                if (small > 0.5f) fx.Mist(actor.Lies + Vector3.down * 0.2f, 0.6f, 2);
                _sound.Effect("Body_Fall", actor.Lies, .45f * small);
            }
            Herd.Fallen = Fallen;
            Herd.Heard = (name, at, volume) => _sound.Effect(name, at, volume);
            Session.Wild.Startled += beast =>
            {
                if (!Near(beast.Position.ToWorld(beast.Elevation), 26f)) return;
                string cry = beast.Def.Fierce ? (beast.State == BeastState.Charge ? "Boar_Charge" : "Boar_Grunt") : beast.Def.Kind == BeastKind.Hen ? "Hen_Alarm" : beast.Def.Kind == BeastKind.Hare ? "Hare_Thump" : null;
                if (cry != null) _sound.Effect(cry, beast.Position.ToWorld(beast.Elevation + beast.Def.Aim), .8f);
            };
            Session.Wild.Wounded += (beast, r, from) =>
            {
                var actor = Herd.Find(beast);
                if (actor == null || !r.Landed) return;
                actor.Flash();
                actor.Shove((beast.Position - from).Normalized);
                _sound.Effect("Flesh_Hit", actor.Chest, .8f);
                if (beast.Def.Fierce) _sound.Effect(r.Killed ? "Boar_Death" : "Boar_Hurt", actor.Chest, .85f);
                if (beast.Def.Kind == BeastKind.Hen) _sound.Effect("Hen_Alarm", actor.Chest, .8f);
                float small = Mathf.Clamp(beast.Def.Aim, 0.35f, 1f);
                fx.Bleed(actor.Chest, (beast.Position - from).Normalized.ToWorld(0.2f), Effects.Blood, (r.Killed ? 0.8f : 0.45f) * small);
                if (r.Killed && !actor.Topples) Fallen(actor);
                if (beast.AimId == _loosed && _loosedFor > 0f) Marked(r.Killed);
                if (Vec2.Distance(Session.Hero.Position, from) > 0.6f || Vec2.Distance(beast.Position, from) > 4f) return;
                _stop = r.Killed ? 0.07f : 0.04f;
                Buzz.Tap(r.Killed ? 28 : 14, r.Killed ? .7f : .4f);
                World.Camera.Shake(r.Killed ? 0.34f : 0.22f);
            };
            void Struck(ZombieActor actor, HitReport r) => Taken(actor.Enemy.Position, r);
            void Taken(Vec2 from, HitReport r)
            {
                if (Build.Active) Build.Close();
                Hero.OnStruck(r, from);
                _sound.Effect(r.Blocked ? "Shield_Block" : "Hero_Hurt", Hero.Chest, .85f);
                if (!r.Blocked) fx.Bleed(Hero.Chest, (Session.Hero.Position - from).Normalized.ToWorld(0.2f), Effects.Blood, Mathf.Clamp01(r.Dealt / 40f));
                if (r.Blocked) fx.Clang(Hero.Chest + Vec2.FromYaw(Session.Hero.Yaw).ToWorld(0f) * 0.45f);
                World.Camera.Shake(r.Blocked ? 0.3f : 0.55f);
                HeroStruck?.Invoke(Mathf.Clamp01(r.Dealt / 30f), r.Blocked);
                Buzz.Tap(r.Blocked ? 18 : 45, r.Blocked ? .5f : 1f);
            }
            Crowd.HeroStruck += Struck;
            Session.Shaken += (enemy, r) => { var actor = Crowd.Find(enemy); if (actor != null) Struck(actor, r); };
            Session.StationAccessBlocked = (a, h, b, j) => Physics.Linecast(a.ToWorld(h + .9f), b.ToWorld(j + .9f), Layers.BarrierMask, QueryTriggerInteraction.Ignore);
            Session.ArmoryObstructed = (a, h, b, j) => Physics.Linecast(a.ToWorld(h), b.ToWorld(j), Layers.SolidMask, QueryTriggerInteraction.Ignore);
            Session.ArmoryLaunched += shot =>
            {
                var at = shot.From.ToWorld(shot.FromHeight);
                bool own = Vec2.Distance(shot.From, Session.Hero.Position) < 2.6f;
                // Стрела сходит с тетивы, а не вылетает из груди.
                if (own && !shot.Siege) at = Hero.Muzzle ?? at + Vec2.FromYaw(Session.Hero.Yaw).ToWorld(0f) * .55f + Vector3.up * .12f;
                fx.Arrow(at, shot.To.ToWorld(shot.ToHeight), shot.Duration, shot.Weapon, shot.Siege);
                _sound.Effect("Arrow_Shot", at, own ? .85f : .5f, shot.Siege ? .72f : shot.Weapon == ItemId.Crossbow ? .86f : 1f);
            };
            Hero.Trunks = fx.Trunks = new Trunks(World.Map, Session);
            Session.ArmoryTrunk = fx.Trunks.Free;
            fx.Stuck = at => _sound.Effect("Arrow_Stuck", at, .4f, 1.25f);
            Hero.Eye = () => World.Camera.Sight;
            Hero.Loosed += (id, head) => { _loosed = id; _loosedHead = head; _loosedFor = 1.4f; World.Camera.Shake(.12f); };
            Session.ArrowPractised += shot =>
            {
                fx.Arrow(shot.From.ToWorld(shot.FromHeight), shot.To.ToWorld(shot.ToHeight), shot.Duration, shot.Weapon);
                _sound.Effect("Arrow_Shot", shot.From.ToWorld(shot.FromHeight), .28f);
            };
            var folk = Session.Folk;
            folk.TreeStruck += (v, tree, r) => OnStruck(tree, false, r, v.Position, false);
            folk.RockStruck += (v, rock, r) => OnStruck(rock, true, r, v.Position, false);
            folk.GuardStruck += (v, enemy, r) =>
            {
                var actor = Crowd.Find(enemy);
                if (actor == null || !r.Landed) return;
                actor.Flash();
                actor.Shove((enemy.Position - v.Position).Normalized, r);
                fx.Hit(actor.Chest, (enemy.Position - v.Position).Normalized.ToWorld(0.2f));
                EnemyHurt?.Invoke(actor);
            };
            folk.Hurt += v =>
            {
                var actor = People.Find(v);
                if (actor == null) return;
                actor.Flinch();
                _sound.Effect("Villager_Hurt", actor.Chest, .7f, v.Def.Woman ? 1.3f : 1f);
                fx.Bleed(actor.Chest, Vector3.up * 0.3f, Effects.Blood, 0.4f);
            };
            People.Worked += (actor, act) =>
            {
                var at = actor.Transform.position + actor.Transform.forward * 0.75f;
                if (act == VillagerAct.Hammer || act == VillagerAct.Dig) _sound.Effect(act == VillagerAct.Hammer ? "Hammer" : "Dig", at, .5f);
                if (act == VillagerAct.Hammer) fx.Chips(at + Vector3.up * 1.0f, actor.Transform.forward * -0.3f, Effects.Wood);
                else if (act == VillagerAct.Dig) fx.Chips(at + Vector3.up * 0.1f, Vector3.up * 0.4f, Effects.Dust);
            };
            Session.BuildingAdded += b => { World.Stream.OnBuildingsChanged(b); Near(); _sound.Effect("Build_Impact", b.Position.ToWorld(b.Elevation), .7f); fx.Mist(b.Position.ToWorld(b.Elevation), 0.8f + b.Footprint.Radius * 0.5f, 4); };
            Session.BuildingRemoved += b =>
            {
                World.Stream.OnBuildingsChanged(b);
                Near();
                _sound.Effect("Building_Collapse", b.Position.ToWorld(b.Elevation), .95f);
                fx.Mist(b.Position.ToWorld(b.Elevation), 1.2f + b.Footprint.Radius * 0.6f, 9);
            };
            Session.BuildingMoved += (b, was) =>
            {
                World.Stream.OnBuildingsChanged(was);
                World.Stream.OnBuildingsChanged(b);
                Near();
                _sound.Effect("Build_Impact", b.Position.ToWorld(b.Elevation), .7f);
                fx.Mist(b.Position.ToWorld(b.Elevation), 0.8f + b.Footprint.Radius * 0.5f, 4);
            };
            Session.Cycle.PhaseChanged += phase => { if (phase == DayPhase.Dawn) _slow = 0.9f; };
            Session.HeroRespawned += () => { Hero.Place(); World.Camera.Snap(World.Camera.Yaw); };
        }

        void Near() => World.Near.Dirty = true;

        int _loosed;
        bool _loosedHead;
        float _loosedFor, _blaze;
        /// <summary>Своя стрела попала: добит ли враг, в голову ли.</summary>
        public event Action<bool, bool> ArrowLanded;
        /// <summary>Силы кончились: полоска мигает, слов не нужно.</summary>
        public event Action Weary;
        void Marked(bool killed) { _loosedFor = 0f; ArrowLanded?.Invoke(killed, _loosedHead); if (_loosedHead) _sound.Effect("Sword_Hit", Hero.Chest, .35f, 1.3f); }

        void Splinters(Enemy enemy, Building building)
        {
            var at = building.Footprint.Closest(enemy.Position).ToWorld(building.Elevation + 0.9f);
            _sound.Effect(building.Def.Type == BuildingType.Heart || building.Level >= 4 ? "Stone_Impact" : "Wood_Impact", at, .55f);
            World.Effects.Chips(at, (enemy.Position - building.Position).Normalized.ToWorld(0.3f), building.Def.Type == BuildingType.Heart ? Effects.Rock : Effects.Wood);
        }

        /// <summary>Друг вошёл или ушёл — его герой появляется или исчезает.</summary>
        void Gather(float dt)
        {
            for (int i = Friends.Count - 1; i >= 0; i--) if (!Session.Friends.Contains(Friends[i].Friend)) { Friends[i].Dispose(); Friends.RemoveAt(i); }
            foreach (var f in Session.Friends) { bool known = false; foreach (var a in Friends) known |= a.Friend == f; if (!known) Friends.Add(new FriendActor(World.Content, f, Horses, _root.transform, World.Map) { Stepped = (at, speed) => Footstep(at, speed, .42f) }); }
            foreach (var a in Friends) a.Tick(dt);
        }

        static Vector3 Skyward(Dragon d) => d.Position.ToWorld(d.Elevation);

        /// <summary>Клинок героя или грудь коня дошли до мертвеца.</summary>
        void OnHit(Enemy enemy, HitReport r)
        {
            var actor = Crowd.Find(enemy);
            if (actor == null || !r.Landed) return;
            actor.Flash();
            actor.Shove((enemy.Position - Session.Hero.Position).Normalized, r);
            _sound.Effect(enemy.Def.Armor > 0.2f ? "Sword_Hit" : "Flesh_Hit", actor.Chest, .8f);
            World.Effects.Bleed(actor.Chest, (enemy.Position - Session.Hero.Position).Normalized.ToWorld(0.2f), Effects.Rotten, r.Killed ? 1f : 0.5f);
            // Удар на миг «вязнет» в теле.
            _stop = r.Killed ? 0.09f : 0.045f;
            Buzz.Tap(r.Killed ? 30 : 15, r.Killed ? .75f : .45f);
            if (enemy.Def.Armor > 0.2f) World.Effects.Clang(actor.Chest);
            World.Camera.Shake(r.Killed ? 0.42f : 0.26f);
            EnemyHurt?.Invoke(actor);
        }

        /// <summary>Топор героя или лесоруба дошёл до дерева, кирка — до камня. from — где стоит тот, кто ударил. Возвращает точку удара.</summary>
        Vector3 OnStruck(VhmpRecord record, bool rock, HarvestResult r, Vec2 from, bool hero)
        {
            var at = World.Wounds.Struck(record, rock, r, from, hero);
            _sound.Effect(rock ? "Stone_Impact" : "Wood_Impact", at, .75f);
            if (rock && r.Finished) { _sound.Effect("Rock_Break", at, .9f); World.Effects.Mist(record.Position.ToWorld(record.Elevation), 1.1f, 5); }
            // Камень стал меньше — и упереться в него можно только там, где он ещё есть.
            if (r.Finished || rock) World.Near.Dirty = true;
            if (!r.Finished) return at;
            World.Stream.OnHarvest(record.Id, r.State);
            Nav.MarkDirty();
            return at;
        }

        /// <summary>Дерево легло на мертвецов: кого накрыл ствол, того придавило.</summary>
        void Crush(Vector3 from, Vector3 dir, float length)
        {
            // То же дерево падает и у хозяина мира: считает он.
            if (Guest) return;
            var start = from.ToMap();
            var along = dir.ToMap();
            foreach (var e in Session.Enemies.ToArray())
            {
                var to = e.Position - start;
                float k = Vec2.Dot(to, along), side = Mathf.Abs(to.X * along.Z - to.Z * along.X);
                if (!e.Alive || k < 0.3f || k > length * 0.95f || side > e.Def.Radius + 0.55f || Mathf.Abs(e.Elevation - from.y) > 2.5f) continue;
                OnHit(e, Session.StrikeEnemy(e, 85f, start));
            }
        }

        // ---------------------------------------------------------------- кадр

        public void Tick(float dt, Controls c)
        {
            if (dt <= 0f) return;
            Meter.Start();
            Session.Tick(dt);
            Meter.Lap("правила");
            _sound.WorldTick(dt);
            Meter.Lap("звук");
            if (Session.Hero.Tool != _held) { _held = Session.Hero.Tool; _sound.Effect(_held == ItemId.None ? "Sword_Draw" : "Equip", Hero.Chest, .45f); }
            if (!Guest) Nav.Tick(dt);
            Meter.Lap("дороги");
            Horses.Tick(dt, Nav);
            _snort -= dt;
            if (_snort <= 0f) HorseBreath();
            Gather(dt);
            if (Build.Active) Hero.CancelArmory();
            if (Build.Active) c.AttackCancelled = true;
            Hero.Tick(dt, c, World.Camera.Yaw, -World.Camera.Pitch);
            Meter.Lap("герой");
            Crowd.Tick(dt);
            Crowd.Shade(World.Camera.Camera.transform.position, World.Profile);
            Meter.Lap("мертвецы");
            Flock.Tick(dt);
            People.Tick(dt);
            Folk.Tick(dt, Session.Hero.Position, World.Profile);
            Wagons.Tick(dt);
            Meter.Lap("люди");
            World.Near.Tick(Session.Hero.Position, Session);
            Meter.Lap("преграды рядом");
            if (!Session.Hero.Alive && Build.Active) Build.Close();
            Build.Tick(dt);

            _look -= dt;
            if (_look <= 0f)
            {
                _look = 0.12f;
                Current = Build.Active || Hero.Attacking && Session.HeroStation == null ? default : Interactor.Find(Session, Hero.Sees);
                _hallPoint = null; _hallLayer = null;
                // A courtier, merchant, dropped item or other real action always has precedence.
                if (!Current.Exists && !Build.Active && !Hero.Attacking && !Hero.Busy && Session.Hero.Alive && !Session.Steed.Ridden && Session.HeroStation == null)
                    Current = FindHallObject();
                if (!Current.Exists) Current = FindDistrictDesk();
                Damaged = Build.Active || Session.Steed.Ridden ? null : Interactor.FindDamaged(Session);
                Own = Build.Active || Hero.InFight ? null : Interactor.FindOwn(Session);
            }
            _prepare -= dt;
            if (_prepare <= 0f)
            {
                _prepare = 0.8f;
                // Тела ближайшей волны собираются по одному в сумерках, чтобы ночь началась без рывка.
                if (Session.Cycle.Phase == DayPhase.Day && Session.Cycle.TimeToNight < 40f) { if (Session.Coming is Raid raid) Crowd.Prepare(raid); if (Session.Sky.Tonight) Flock.Prepare(1); }
            }
            Meter.Lap("что рядом");
            if (c.Interact) Interact();
            if (c.Repair) Repair();
            if (c.Heal) Heal();
            if (c.CallSteed) CallSteed();
        }

        /// <summary>Рядом с героем двое и больше: близкой камере нужен шаг назад.</summary>
        bool Surrounded()
        {
            int near = 0;
            foreach (var e in Session.Enemies) if (e.Alive && Vec2.SqrDistance(e.Position, Session.Hero.Position) < 25f && ++near > 1) return true;
            return false;
        }

        /// <summary>После движения: камера, постройки, дома, лес и свет.</summary>
        public void Show(float dt, Controls c, bool follow)
        {
            // Кости коня уже на местах этого кадра: сперва на них садится всадник, потом повод тянется к его руке.
            Meter.Start();
            Hero.Settle(dt);
            foreach (var a in Friends) a.Settle(dt);
            Horses.Show(Hero.Palm, Hero.Rein);
            var camera = World.Camera;
            var look = c.Look;
            if (Session.HeroStation?.Def.Type == BuildingType.Ballista) look.x = Angles.Delta(camera.Yaw, SiegeRules.Aim(Session.HeroStation, camera.Yaw + look.x));
            camera.Aiming = Hero.Bowing;
            camera.Draw = Hero.AimCharge;
            camera.Roomy = Session.HeroStation != null;
            camera.Above = Hero.AtBallista;
            camera.Down = !Session.Hero.Alive;
            camera.Crowded = Surrounded();
            if (!Build.Active && !camera.Roomy && !camera.Aiming && Hero.Mounted < .01f && Session.Hero.Alive && c.ZoomDelta != 0f)
                camera.ZoomOnFoot(c.ZoomDelta);
            _loosedFor -= dt;
            // Прицел ведут точнее, чем просто смотрят.
            if (Hero.Bowing) look *= .7f;
            camera.Tick(dt, Hero.Position, look, c.Move.x, follow && Session.HeroStation == null && !Hero.Bowing && !Build.Active && Session.Hero.Alive && c.Move.y > -0.6f, Hero.Mounted);
            var eye = camera.Camera.transform.position;
            Horses.Detail(eye, World.Profile);
            Meter.Lap("камера");
            Settlement.Tick(dt, eye, World.Profile, Time.time);
            Meter.Lap("постройки");
            Wagons.Show(dt, eye, World.Profile);
            People.Show(eye, World.Profile, dt);
            Folk.Show(eye, World.Profile);
            Herd.Tick(dt, eye);
            _piles.Tick();
            Meter.Lap("вид людей");
            Flock.Blaze(dt);
            Plans.Tick(dt, eye, World.Profile);
            World.Indoors = Session.Sky.Covered(Session.Hero.Position);
            Trample();
            World.Show(dt, Session, Session.Hero.Position, Session.Cycle.Daylight, Session.Cycle.SunProgress);
            // Точечный свет один: он достаётся тому огню, что ближе к герою, — фонарю на дороге или факелу на стене.
            Vector3? lamp = World.Lamp, fire = Settlement.Torch;
            bool torch = fire.HasValue && (!lamp.HasValue || (fire.Value - Hero.Position).sqrMagnitude < (lamp.Value - Hero.Position).sqrMagnitude);
            if (torch) lamp = fire;
            var bonfire = Settlement.Bonfire(Hero.Position);
            // Факел или фонарь у самого героя важнее дальнего костра.
            if (bonfire.Power > 0f && lamp.HasValue && (lamp.Value - Hero.Position).sqrMagnitude < 0.4f * (bonfire.At - Hero.Position).sqrMagnitude) bonfire = default;
            World.Light.Fires(Settlement.HeartFire, Session.Heart != null ? Session.Heart.Health / Session.Heart.MaxHealth : 0f, lamp, torch, Session.Cycle.Daylight, Time.time, World.Effects.Blaze, bonfire);
        }

        // ---------------------------------------------------------------- действия

        bool CanRead(HallAnchor a)
        {
            Vector3 at = a.World;
            if (Mathf.Abs(Session.Hero.Elevation - a.FloorY) > .75f || Vec2.SqrDistance(Session.Hero.Position, at.ToMap()) > HallAnchor.Reach * HallAnchor.Reach) return false;
            // The sight line stops just short of the destination so a lid does not hide its own grip.
            Vector3 delta = at - Hero.Chest;
            return delta.sqrMagnitude < .02f || !Physics.Raycast(Hero.Chest, delta.normalized, Mathf.Max(0f, delta.magnitude - .14f), Layers.SolidMask, QueryTriggerInteraction.Ignore);
        }

        Interaction FindHallObject()
        {
            var realm = Session.Realms.At(Session.Hero.Position);
            if (realm == null) return default;
            float best = float.MaxValue;
            var layers = CastleHallLayer.Active;
            for (int h = 0; h < layers.Count; ++h)
            {
                var layer = layers[h];
                if (!layer.IsNearLod || layer.Side != realm.Town.Key) continue;
                var anchors = layer.Anchors;
                for (int j = 0; j < anchors.Count; j++)
                {
                    var a = anchors[j]; var d = a.World.ToMap() - Session.Hero.Position;
                    float turn = Mathf.Abs(Angles.Delta(Session.Hero.Yaw, d.Yaw));
                    if (turn > 80f && d.Length > .4f) continue;
                    float score = d.Length + turn * .009f;
                    if (score >= best || !CanRead(a)) continue;
                    best = score; _hallPoint = a; _hallLayer = layer;
                }
            }
            if (_hallPoint == null) return default;
            var act = _hallPoint.Action;
            string title = act == HallAction.InspectCoffer ? "Сундук" : act == HallAction.Chart ? "Грамота" : "Реестр";
            return new Interaction(InteractionKind.HallProp, title, act == HallAction.InspectCoffer ? "Осмотреть сундук" : "Прочесть: " + title, _hallPoint.World.ToMap(), _hallPoint.FloorY, venue: new Venue(realm));
        }

        void ReadHall(in Interaction i)
        {
            // State can change between the 0.12s scan and the tap.
            if (_hallPoint == null || _hallLayer == null || !_hallLayer.IsNearLod || Hero.Busy || Hero.Attacking || !Session.Hero.Alive ||
                Build.Active || Session.Steed.Ridden || Session.HeroStation != null || !CanRead(_hallPoint)) return;
            var realm = i.Venue.Realm;
            if (realm == null || Session.Realms.At(Session.Hero.Position) != realm) return;
            if (_hallPoint.Action == HallAction.InspectCoffer) { _hallLayer.ToggleInspection(_hallPoint.Id); return; }
            HallReading?.Invoke(i.Title, _hallPoint.Action == HallAction.Chart ? AudienceAdvice.Clue(Session, realm) : AudienceAdvice.Supply(realm));
        }

        Interaction FindDistrictDesk()
        {
            if (Build.Active || Hero.Attacking || Hero.Busy || Hero.InFight || !Session.Hero.Alive ||
                Session.Steed.Ridden || Session.HeroStation != null) return default;
            var h=Session.Hero;var realm=Session.Realms.At(h.Position);
            if (realm==null || !_districtLedger.Find(realm.Town,h.Position,h.Elevation,h.Yaw,_districtSight,out var desk))
                return default;
            _districtDesk=desk;
            return new Interaction(InteractionKind.DistrictReading,desk.Title,desk.Verb,desk.Spot.Approach,realm.Town.Elevation,venue:new Venue(realm));
        }

        void ReadDistrict(in Interaction i)
        {
            if (i.Venue.Realm==null || _districtDesk.Spot.Id==null || Interactor.Find(Session,_districtSight).Exists) return;
            // A cached HUD prompt is not permission: recheck the authoring ID, range, floor, facing, occlusion and present stock.
            var id=_districtDesk.Spot.Id;var fresh=FindDistrictDesk();
            if (!fresh.Exists || fresh.Venue.Realm!=i.Venue.Realm || _districtDesk.Spot.Id!=id) return;
            HallReading?.Invoke(fresh.Title,DistrictLedger.Read(_districtDesk,i.Venue.Realm,Guest,_map,Session.Explored));
        }

        public void Interact()
        {
            var i = Current;
            if (!i.Exists) return;
            if (i.Kind == InteractionKind.HallProp) { ReadHall(i); return; }
            if (i.Kind == InteractionKind.DistrictReading) { ReadDistrict(i); return; }
            if (i.Kind == InteractionKind.Station)
            {
                if (Hero.StationTransition || Session.HeroStation == null && Hero.Busy) return;
                var problem = Session.ToggleStation(Session.HeroStation == null ? i.Building : null);
                if (problem != null) Notice?.Invoke(problem);
                _look = 0f;
                return;
            }
            if (Hero.Busy || Session.HeroStation != null) return;
            if (i.Kind == InteractionKind.Steed)
            {
                if (!i.Horse.Wild) { Session.Stud.Choose(i.Horse); Hero.StartMount(); return; }
                // Рука протянута — лошадь тянется к ней, а не раньше.
                Hero.StartUse(i.Position, false, () => { if (Session.Stud.Treat(i.Horse)) _sound.Effect(i.Horse.Owned ? "Horse_Neigh" : "Horse_Snort", i.Position.ToWorld(i.Elevation + 1.3f), .7f); _look = 0f; });
                return;
            }
            if (i.Kind == InteractionKind.Storage || i.Kind == InteractionKind.Craft || i.Kind == InteractionKind.Heart || i.Kind == InteractionKind.Camp || i.Kind == InteractionKind.Villager || i.Kind == InteractionKind.Audience || i.Kind == InteractionKind.Trade || i.Kind == InteractionKind.Vault || i.Kind == InteractionKind.Yard || i.Kind == InteractionKind.Cargo) { if (i.Kind == InteractionKind.Storage || i.Kind == InteractionKind.Vault || i.Kind == InteractionKind.Cargo) _sound.Effect("Chest_Open", i.Position.ToWorld(i.Elevation), .6f); ScreenWanted?.Invoke(i); return; }
            bool pickUp = i.Kind == InteractionKind.Blueprint || i.Kind == InteractionKind.Pile || i.Kind == InteractionKind.Loot && MapData.KindOf(i.Prop) == PropKind.Pickup;
            Hero.StartUse(i.Position, pickUp, () => Apply(i));
        }

        void Apply(Interaction i)
        {
            bool opened = i.Prop != null && Session.Loot.IsOpened(i.Prop.Id);
            if (i.Kind == InteractionKind.Door)
            {
                bool wasOpen = i.Building != null ? i.Building.DoorOpen : i.House != null && Session.Opened.Contains(i.House.Id);
                Interactor.Use(Session, i);
                _sound.Effect(wasOpen ? "Door_Close" : "Door_Open", i.Position.ToWorld(i.Elevation), .65f);
            }
            else
            {
                var tended = i.Kind == InteractionKind.Hearth ? Session.HearthNext(i.Building) : HearthStep.None;
                Interactor.Use(Session, i);
                bool chest = i.Kind == InteractionKind.Loot && MapData.KindOf(i.Prop) == PropKind.Container;
                string name = tended == HearthStep.Light && Hearth.Lit(i.Building) ? "Fire_Light" : tended >= HearthStep.Light ? "Wood_Impact" : tended == HearthStep.Put && Hearth.Lit(i.Building) ? "Meat_Sizzle" : i.Kind == InteractionKind.Catch ? "Splash" : chest ? "Chest_Open" : i.Kind == InteractionKind.Blueprint ? "Page" : i.Prop != null && MapData.KindOf(i.Prop) == PropKind.Water ? "Bucket" : "Pickup";
                _sound.Effect(name, i.Position.ToWorld(i.Elevation), .6f);
            }
            _look = 0f;
            if (i.Kind != InteractionKind.Loot) return;
            int index = World.Stream.PropTable.IndexOf(i.Prop);
            World.Stream.RefreshProp(index);
            if (MapData.KindOf(i.Prop) == PropKind.Container) { if (!opened) World.Field.AnimateLid(FieldStreamer.PropKey(index)); return; }
            if (!Session.Loot.IsEmptied(i.Prop.Id)) return;
            World.Near.Dirty = true;
            if (MapData.SolidRadius(i.Prop.Model) > 0f) Nav.MarkDirty();
        }

        /// <summary>Костёр и верша из карточки постройки: то же, что кнопкой рядом.</summary>
        public void Tend(Building b)
        {
            if (Hero.Busy || !Session.Hero.Alive) return;
            var i = new Interaction(Hearth.Is(b) ? InteractionKind.Hearth : InteractionKind.Catch, b.Name, "", b.Position, b.Elevation, building: b);
            Hero.StartUse(i.Position, false, () => Apply(i));
        }

        /// <summary>Открыть карточку постройки: рядом стоящей или той, на которую смотрят в стройке.</summary>
        public void Manage()
        {
            var b = Build.Active ? Build.Pointed : Own;
            if (b != null) CardWanted?.Invoke(b);
        }

        /// <summary>Нажали на экран: если под пальцем своя постройка, открывается её карточка.</summary>
        public void Tap(Vector2 screen)
        {
            if (Build.Moving != null || !Session.Hero.Alive || Hero.InFight || Hero.Busy || Session.Steed.Ridden) return;
            var b = BuildingAt(World.Camera.Camera.ScreenPointToRay(screen));
            if (b != null) CardWanted?.Invoke(b);
        }

        Building BuildingAt(Ray ray)
        {
            // Первая преграда на луче: сквозь чужой дом или холм постройку не нажимают. У грядок и фундамента тела нет или оно плоское, их находит точка на земле.
            if (!Physics.Raycast(ray, out var hit, 60f, Layers.SolidMask, QueryTriggerInteraction.Ignore)) return null;
            var at = hit.point.ToMap();
            Building best = null;
            float bestDistance = hit.collider.gameObject.layer == Layers.Buildings ? 0.8f : 0.35f;
            foreach (var b in Session.Buildings)
            {
                if (!b.IsAlive || b.Def.Furniture || b.Footprint.Distance(Session.Hero.Position) > GameSession.ManageRange) continue;
                float d = b.Footprint.Distance(at) + (b.Def.Type == BuildingType.Foundation ? 0.05f : b.Host != null ? -0.05f : 0f);
                if (d < bestDistance) { bestDistance = d; best = b; }
            }
            return best;
        }

        /// <summary>Постройку улучшили или починили через карточку: стук молотка и пыль.</summary>
        public void Built(Building b)
        {
            var at = b.Position.ToWorld(b.Elevation + 1f);
            _sound.Effect("Hammer", at, .8f);
            World.Effects.Mist(at, 0.6f + b.Footprint.Radius * 0.3f, 3);
        }

        public void Repair()
        {
            if (Session.HeroStation != null) return;
            var b = Damaged;
            if (b == null || Hero.Busy) return;
            Hero.StartUse(b.Footprint.Closest(Session.Hero.Position), false, () => { if (!Session.Repair(b, out string problem)) Notice?.Invoke(problem); });
        }

        public void Heal()
        {
            var item = Session.BestHeal();
            if (item == ItemId.None) return;
            if (!Use(item, out string problem) && problem != null) Notice?.Invoke(problem);
        }

        /// <summary>Использовать вещь: еду слышно как еду, повязку как ткань. Смену инструмента слышно и без этого.</summary>
        public bool Use(ItemId item, out string problem)
        {
            if (!Session.Use(item, out problem)) return false;
            if (item == ItemId.Food || item == ItemId.Water) _sound.Effect(item == ItemId.Food ? "Eat" : "Drink", Hero.Chest, .6f);
            else if (item == ItemId.Bandage) _sound.Effect("Heal", Hero.Chest, .6f);
            else if (item == ItemId.RepairKit) _sound.Effect("Hammer", Hero.Chest, .7f);
            else if (Provision.Of(item) is Provision p)
            {
                _sound.Effect(p.Drink ? "Drink" : "Eat", Hero.Chest, .6f);
            }
            return true;
        }

        /// <summary>Взять в руки оружие с пояса. None — меч и щит.</summary>
        public void Arm(ItemId item)
        {
            var h = Session.Hero;
            if (!h.Alive || h.Tool == item || item == ItemId.None && !ArmoryRules.Ranged(h.Tool)) return;
            if (item != ItemId.None && Session.Bag.Count(item) == 0) return;
            Hero.CancelArmory();
            h.Tool = item;
        }

        public bool Craft(Recipe recipe, out string problem)
        {
            if (!Session.Craft(recipe, out problem)) return false;
            // Сделал лук — он сразу в руках.
            if (ArmoryRules.Ranged(recipe.Result.Item)) Arm(recipe.Result.Item);
            _sound.Effect(recipe.Result.Item == ItemId.Bandage ? "Heal" : "Craft", Hero.Chest, .6f);
            return true;
        }

        /// <summary>Сделка: монеты звякнули.</summary>
        public bool Trade(Venue venue, ItemId item, bool buy, out string problem)
        {
            if (!(buy ? Session.Realms.Buy(venue, item, out problem) : Session.Realms.Sell(venue, item, out problem))) return false;
            Coins();
            return true;
        }

        public void Coins() => _sound.Effect("Coins", Hero.Chest, .6f);

        public void CallSteed()
        {
            if (Session.Stud.Call(out string problem)) _sound.Effect("Horse_Neigh", Steed.Transform.position, .9f);
            else Notice?.Invoke(problem);
        }

        // ---------------------------------------------------------------- шаги

        ItemId _held;
        bool Near(Vector3 at, float range) => Vec2.SqrDistance(at.ToMap(), Session.Hero.Position) < range * range;

        /// <summary>Что под ногой: вода, пол и мостки, камень склона, утоптанная земля или лесная подстилка.</summary>
        string Underfoot(Vector3 at)
        {
            var p = at.ToMap();
            if (Footing.Wet(_map, p, at.y) > 0.05f) return "Footstep_Water";
            if (Physics.Raycast(at + Vector3.up * 0.6f, Vector3.down, out var hit, 1.4f, Layers.SolidMask, QueryTriggerInteraction.Ignore) && hit.collider.gameObject.layer != Layers.Ground) return "Footstep_Wood";
            if (_map.Grid.SlopeDegrees(p) > 26f) return "Footstep_Stone";
            if (_map.InVillage(p) || Session.Heart != null && Vec2.Distance(p, Session.Heart.Position) < 16f) return "Footstep_Soil";
            return "Footstep_Ground";
        }

        /// <summary>Шаг рыцаря: чем быстрее, тем громче, на бегу позвякивает броня.</summary>
        void Footstep(Vector3 at, float speed, float volume)
        {
            float pace = Mathf.Clamp01((speed - 1f) / 6f);
            _sound.Effect(Underfoot(at), at, volume * Mathf.Lerp(.6f, 1.15f, pace));
            if (speed > 2.5f) _sound.Effect("Armor", at + Vector3.up, Mathf.Lerp(.1f, .22f, pace), 1f, 6);
        }

        /// <summary>
        /// Что остаётся от шага: в воде круги и брызги, на мокрой земле грязь и отпечаток, в снегу пудра и след, на сухой земле на бегу — пыль.
        /// Только для глаз: по сети не ходит и на правила не влияет.
        /// </summary>
        void Trace(Vector3 at, Vector3 along, float pace, bool hoof)
        {
            var fx = World.Effects;
            float light = Mathf.Lerp(0.3f, 1f, Session.Cycle.Daylight), wet = World.Light.Wet, snow = World.Air.Snow;
            string under = Underfoot(at);
            if (under == "Footstep_Water")
            {
                var p = at.ToMap();
                float top = _map.Elevation(p) + _map.WaterDepth(p);
                var surface = new Vector3(at.x, Mathf.Max(at.y, top) + 0.02f, at.z);
                World.Treads.Ring(surface, hoof ? 0.6f + 0.4f * pace : 0.35f + 0.5f * pace);
                fx.Splash(surface, along, Mathf.Clamp01(pace * (hoof ? 1f : 0.75f)), Effects.Water, light);
                return;
            }
            if (under == "Footstep_Wood") return;
            bool hard = under == "Footstep_Stone", bare = under == "Footstep_Soil";
            if (snow > 0.35f)
            {
                fx.Print(at, along, hoof, new Color(0.30f, 0.36f, 0.46f), 0.42f * snow);
                if (pace > 0.45f) fx.Kick(at, along, 0.28f + 0.2f * pace, Effects.Powder * Mathf.Lerp(0.5f, 1f, light));
                return;
            }
            if (hard) { if (pace > 0.6f && wet < 0.3f) fx.Kick(at, along, 0.22f, new Color(0.62f, 0.6f, 0.56f, 0.16f)); return; }
            if (wet > 0.3f)
            {
                fx.Print(at, along, hoof, new Color(0.07f, 0.055f, 0.04f), (bare ? 0.55f : 0.36f) * wet);
                if (pace > 0.35f) fx.Splash(at, along, 0.45f * pace * wet, Effects.Mud, light);
                return;
            }
            // По сухому: на бегу пылит, в густой траве вдвое реже.
            if (bare) fx.Print(at, along, hoof, new Color(0.12f, 0.09f, 0.06f), 0.16f);
            if (pace > 0.5f && (bare || UnityEngine.Random.value < 0.5f)) { var dust = Effects.Haze; dust.a *= 0.75f * light; fx.Kick(at, along, hoof ? 0.6f : 0.34f, dust); }
        }

        /// <summary>Комья из-под копыт на скаку. В воде и в грязи пыли нет.</summary>
        void Turf(Vector3 at, SteedActor steed)
        {
            if (Underfoot(at) == "Footstep_Water") { World.Effects.Splash(at + Vector3.up * 0.05f, steed.Transform.forward, 1f, Effects.Water, Mathf.Lerp(0.3f, 1f, Session.Cycle.Daylight)); return; }
            World.Effects.Chips(at, Vector3.up * 0.25f, World.Light.Wet > 0.3f ? Effects.Mud : Effects.Dust);
            if (World.Light.Wet < 0.3f && World.Air.Snow < 0.35f) World.Effects.Mist(at, 0.8f, 1);
        }

        /// <summary>Кто мнёт траву в этом кадре: герой или его конь, друзья, ближние мертвецы и звери.</summary>
        void Trample()
        {
            var t = World.Treads;
            t.Begin();
            var me = Hero.Position;
            bool ground = me.y - _map.Elevation(me.ToMap()) < 0.7f;
            if (ground)
            {
                float wide = Hero.Riding ? 1.0f : 0.62f;
                t.Press(me, wide, 0f);
                t.Follow(me, wide * 0.92f);
            }
            foreach (var f in Friends) { var p = f.Friend.Position.ToWorld(f.Friend.Elevation); float d = (p - me).sqrMagnitude; if (d < 900f) t.Press(p, 0.62f, 1f + d); }
            foreach (var h in Horses.All) { var p = h.Transform.position; float d = (p - me).sqrMagnitude; if (d < 400f && d > 1f) t.Press(p, 1.0f, 2f + d); }
            foreach (var e in Session.Enemies)
            {
                if (!e.Alive) continue;
                float d = Vec2.SqrDistance(e.Position, Session.Hero.Position);
                if (d < 260f) t.Press(e.Position.ToWorld(0f), 0.5f + 0.12f * e.Def.Height, 3f + d);
            }
        }

        /// <summary>Мертвец ступает тяжело: крупный глуше и громче, закованный гремит железом.</summary>
        void Tread(ZombieActor actor, Vector3 at)
        {
            if (!Near(at, 15f)) return;
            float throat = GameSound.Throat(actor.Def);
            _sound.Effect(Underfoot(at), at, .42f / throat, .9f * throat, 8);
            if (actor.Def.Armor > 0.2f) _sound.Effect("Armor", at + Vector3.up, .4f, .82f, 8);
        }

        /// <summary>Каждое копыто отдельно: по воде плещет, по доскам и камню стучит, по земле бьёт глухо.</summary>
        void Hoofbeat(Vector3 at, bool gallop)
        {
            string under = Underfoot(at);
            if (under == "Footstep_Water") _sound.Effect(under, at, gallop ? .75f : .5f, .8f);
            else if (under == "Footstep_Wood" || under == "Footstep_Stone") _sound.Effect("Hoof_Hard", at, gallop ? .7f : .5f);
            else _sound.Effect(gallop ? "Hoof_Ground" : "Hoof_Walk", at, gallop ? .7f : .5f);
        }

        /// <summary>Конь живой: на скаку дышит в такт, на месте фыркает и щиплет траву.</summary>
        void HorseBreath()
        {
            _snort = 4f;
            var voice = Session.Steed.Ridden ? Steed : Horses.Near(Session.Hero.Position);
            if (!Near(voice.Transform.position, 40f)) return;
            float pace = Mathf.Abs(voice.Speed);
            if (pace > 5f) { _sound.Effect("Horse_Breath", voice.Transform.position + Vector3.up * 1.4f, .5f); _snort = UnityEngine.Random.Range(3f, 5f); return; }
            _sound.Effect(pace < 0.3f && UnityEngine.Random.value < 0.6f ? "Horse_Eat" : "Horse_Snort", voice.Transform.position + Vector3.up, .55f);
            _snort = UnityEngine.Random.Range(9f, 20f);
        }

        bool _shied;
        float _stop, _slow, _snort = 9f;
        /// <summary>Киношное время одиночной игры: удар на миг застывает, а смерть последнего мертвеца ночи видна замедленно. С другом время общее, его не трогаем.</summary>
        public float Flow(float dt, bool together)
        {
            float real = dt;
            if (together) { _stop = _slow = 0f; return dt; }
            if (_slow > 0f) dt *= 0.35f;
            if (_stop > 0f) dt *= 0.12f;
            _stop -= real;
            _slow -= real;
            return dt;
        }

        /// <summary>Графы анимации и NavMesh сами не освобождаются: Unity держит их, пока их не удалят. При закрытии игры сцены уже может не быть.</summary>
        public void Release()
        {
            Hero.Dispose();
            foreach (var a in Friends) a.Dispose();
            Friends.Clear();
            Horses.Dispose();
            Crowd.Dispose();
            People.Dispose();
            Wagons.Dispose();
            Folk.Dispose();
            Herd.Dispose();
            Flock.Dispose();
            Nav.Dispose();
        }

        public void Dispose()
        {
            if (Build.Active) Build.Close();
            Release();
            World.Effects.Clear();
            World.Treads.Clear();
            World.Atmosphere.Clear();
            World.Effects.TreeLanded = null;
            World.Wounds.Clear();
            World.Meadow.Bind(null);
            World.Yard.Bind(null);
            World.Light.Extinguish();
            UnityEngine.Object.Destroy(_root);
        }
    }
}
