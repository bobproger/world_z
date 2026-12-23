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
        public readonly World World;
        public readonly GameSession Session;
        public readonly HeroActor Hero;
        public readonly SteedActor Steed;
        public readonly Crowd Crowd;
        public readonly People People;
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

        /// <summary>Нужен экран: хранилище, верстак, сердце, жители.</summary>
        public event Action<Interaction> ScreenWanted;
        public event Action<string> Notice;
        /// <summary>Герой получил удар: сила 0–1, заблокирован ли.</summary>
        public event Action<float, bool> HeroStruck;
        /// <summary>Враг ранен: над ним показывают полоску здоровья.</summary>
        public event Action<ZombieActor> EnemyHurt;
        /// <summary>Герой ударил по дереву или камню: где, камень ли, сколько осталось.</summary>
        public event Action<Vector3, bool, HarvestResult> WorkShown;

        readonly GameObject _root;
        readonly GameSound _sound;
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
            world.Wounds.Bind(session);
            world.Effects.Clear();
            world.Near.Dirty = true;
            _root = world.Root.Child("Партия");
            var root = _root.transform;
            _sound = root.gameObject.AddComponent<GameSound>();
            _sound.Init(session, map);
            Nav = new NavWorld(map, world.Ground, world.Village, session);
            Settlement = new SettlementView(world.Content, map, session, world.Effects, root);
            Steed = new SteedActor(world.Content, map, session, root);
            Hero = new HeroActor(world.Content, map, session, Steed, world.Wounds, root);
            Crowd = new Crowd(world.Content, map, session, Nav, root);
            People = new People(world.Content, map, session, Nav, root);
            Settlement.Passing = b => { int side = People.Passing(b); return side != 0 ? side : Steed.Passing(b); };
            Plans = new PlanView(world.Content, session.Folk, root);
            Build = new BuildMode(world.Content, map, session, world.Camera, root);
            Interactor = new Interactor(map);
            new PileViews(world.Field, map, session, root);
            Wire();
            world.Camera.Snap(session.Hero.Yaw);
        }

        void Wire()
        {
            var fx = World.Effects;
            Hero.Hit += OnHit;
            Session.Steed.Trampled += OnHit;
            Steed.Hoof += at => { fx.Chips(at, Vector3.up * 0.25f, Effects.Dust); _sound.Effect("Hoof_Ground", at, 3, .62f); };
            Hero.Sound += name => _sound.Effect(name, Hero.Transform.position, name == "Sword_Swing" ? 2 : 1, .65f);
            Steed.Refused += text => Notice?.Invoke(text);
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
            Hero.Tired += () => Notice?.Invoke("Нет сил");
            Crowd.BuildingStruck += (actor, building) => Splinters(actor.Enemy, building);
            Session.Battered += (enemy, building) => { if (Guest) Splinters(enemy, building); };
            Session.WorkSeen += (record, rock, r, from) => OnStruck(record, rock, r, from, false);
            Session.HarvestSeen += (id, state) => { World.Stream.OnHarvest(id, state); Near(); Nav.MarkDirty(); };
            Session.WoundSeen += (enemy, r, from) =>
            {
                var actor = Crowd.Find(enemy);
                if (actor == null || !r.Landed) return;
                actor.Flash();
                fx.Hit(actor.Chest, (enemy.Position - from).Normalized.ToWorld(0.2f));
                EnemyHurt?.Invoke(actor);
            };
            Session.PropChanged += id =>
            {
                for (int i = 0; i < World.Stream.PropTable.Count; i++) if (World.Stream.PropTable[i].Id == id) { World.Stream.RefreshProp(i); break; }
                Near();
                Nav.MarkDirty();
            };
            Session.BlowTaken += (enemy, r) => { var actor = Crowd.Find(enemy); if (actor != null) Struck(actor, r); };
            void Struck(ZombieActor actor, HitReport r)
            {
                if (Build.Active) Build.Close();
                Hero.OnStruck(r, actor.Enemy.Position);
                _sound.Effect(r.Blocked ? "Sword_Hit" : "Hero_Hurt", Hero.Chest, 2, .85f);
                if (r.Blocked) fx.Clang(Hero.Chest + Vec2.FromYaw(Session.Hero.Yaw).ToWorld(0f) * 0.45f);
                World.Camera.Shake(r.Blocked ? 0.3f : 0.55f);
                HeroStruck?.Invoke(Mathf.Clamp01(r.Dealt / 30f), r.Blocked);
            }
            Crowd.HeroStruck += Struck;
            Session.StationAccessBlocked = (a, h, b, j) => Physics.Linecast(a.ToWorld(h + .9f), b.ToWorld(j + .9f), Layers.BarrierMask, QueryTriggerInteraction.Ignore);
            Session.ArmoryObstructed = (a, h, b, j) => Physics.Linecast(a.ToWorld(h), b.ToWorld(j), Layers.SolidMask, QueryTriggerInteraction.Ignore);
            Session.ArmoryLaunched += shot => fx.Arrow(shot.From.ToWorld(shot.FromHeight), shot.To.ToWorld(shot.ToHeight), shot.Duration, shot.Weapon, shot.Siege);
            Session.TowerShot += (tower, enemy) =>
            {
                var actor = Crowd.Find(enemy);
                if (actor == null) return;
                fx.Arrow(tower.Position.ToWorld(tower.Elevation + 5.05f), actor.Chest);
                actor.Flash();
                EnemyHurt?.Invoke(actor);
            };
            var folk = Session.Folk;
            folk.TreeStruck += (v, tree, r) => OnStruck(tree, false, r, v.Position, false);
            folk.GuardStruck += (v, enemy, r) =>
            {
                var actor = Crowd.Find(enemy);
                if (actor == null || !r.Landed) return;
                actor.Flash();
                fx.Hit(actor.Chest, (enemy.Position - v.Position).Normalized.ToWorld(0.2f));
                EnemyHurt?.Invoke(actor);
            };
            folk.Hurt += v =>
            {
                var actor = People.Find(v);
                if (actor == null) return;
                actor.Flinch();
                fx.Hit(actor.Chest, Vector3.up * 0.3f);
            };
            People.Worked += (actor, act) =>
            {
                var at = actor.Transform.position + actor.Transform.forward * 0.75f;
                if (act == VillagerAct.Hammer) fx.Chips(at + Vector3.up * 1.0f, actor.Transform.forward * -0.3f, Effects.Wood);
                else if (act == VillagerAct.Dig) fx.Chips(at + Vector3.up * 0.1f, Vector3.up * 0.4f, Effects.Dust);
            };
            Session.BuildingAdded += b => { World.Stream.OnBuildingsChanged(b); Near(); _sound.Effect("Build_Impact", b.Position.ToWorld(b.Elevation), 1, .7f); if(b.Def.Type == BuildingType.Heart) _sound.Narrate("Heart"); };
            Session.BuildingRemoved += b => { World.Stream.OnBuildingsChanged(b); Near(); };
            Session.HeroRespawned += () => { Hero.Place(); World.Camera.Snap(World.Camera.Yaw); };
        }

        void Near() => World.Near.Dirty = true;

        void Splinters(Enemy enemy, Building building)
        {
            var at = building.Footprint.Closest(enemy.Position).ToWorld(building.Elevation + 0.9f);
            _sound.Effect(building.Def.Type == BuildingType.Heart || building.Level >= 4 ? "Stone_Impact" : "Wood_Impact", at, 2, .55f);
            World.Effects.Chips(at, (enemy.Position - building.Position).Normalized.ToWorld(0.3f), building.Def.Type == BuildingType.Heart ? Effects.Rock : Effects.Wood);
        }

        /// <summary>Друг вошёл или ушёл — его герой появляется или исчезает.</summary>
        void Gather(float dt)
        {
            for (int i = Friends.Count - 1; i >= 0; i--) if (!Session.Friends.Contains(Friends[i].Friend)) { Friends[i].Dispose(); Friends.RemoveAt(i); }
            foreach (var f in Session.Friends) { bool known = false; foreach (var a in Friends) known |= a.Friend == f; if (!known) Friends.Add(new FriendActor(World.Content, f, Steed, _root.transform)); }
            foreach (var a in Friends) a.Tick(dt);
        }

        /// <summary>Клинок героя или грудь коня дошли до мертвеца.</summary>
        void OnHit(Enemy enemy, HitReport r)
        {
            var actor = Crowd.Find(enemy);
            if (actor == null || !r.Landed) return;
            actor.Flash();
            _sound.Effect("Sword_Hit", actor.Chest, 2, .75f);
            World.Effects.Hit(actor.Chest, (enemy.Position - Session.Hero.Position).Normalized.ToWorld(0.2f));
            if (enemy.Def.Armor > 0.2f) World.Effects.Clang(actor.Chest);
            World.Camera.Shake(r.Killed ? 0.42f : 0.26f);
            EnemyHurt?.Invoke(actor);
        }

        /// <summary>Топор героя или лесоруба дошёл до дерева, кирка — до камня. from — где стоит тот, кто ударил. Возвращает точку удара.</summary>
        Vector3 OnStruck(VhmpRecord record, bool rock, HarvestResult r, Vec2 from, bool hero)
        {
            var at = World.Wounds.Struck(record, rock, r, from, hero);
            _sound.Effect(rock ? "Stone_Impact" : "Wood_Impact", at, 2, .75f);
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
            Session.Tick(dt);
            _sound.WorldTick(dt, Hero.Footsteps);
            if (!Guest) Nav.Tick(dt);
            Steed.Tick(dt, Nav);
            Gather(dt);
            if (Build.Active) Hero.CancelArmory();
            if (Build.Active) c.AttackCancelled = true;
            Hero.Tick(dt, c, World.Camera.Yaw, -World.Camera.Pitch);
            Crowd.Tick(dt);
            People.Tick(dt);
            World.Near.Tick(Session.Hero.Position, Session);
            if (!Session.Hero.Alive && Build.Active) Build.Close();
            Build.Tick(dt);

            _look -= dt;
            if (_look <= 0f)
            {
                _look = 0.12f;
                Current = Build.Active || Hero.Attacking && Session.HeroStation == null ? default : Interactor.Find(Session, Hero.Sees);
                Damaged = Build.Active || Session.Steed.Ridden ? null : Interactor.FindDamaged(Session);
            }
            _prepare -= dt;
            if (_prepare <= 0f)
            {
                _prepare = 0.8f;
                // Тела ближайшей волны собираются по одному в сумерках, чтобы ночь началась без рывка.
                if (Session.Cycle.Phase == DayPhase.Day && Session.Cycle.TimeToNight < 40f) Crowd.Prepare(Session.Cycle.Day);
            }
            if (c.Interact) Interact();
            if (c.Repair) Repair();
            if (c.Heal) Heal();
            if (c.CallSteed) CallSteed();
        }

        /// <summary>После движения: камера, постройки, дома, лес и свет.</summary>
        public void Show(float dt, Controls c, bool follow)
        {
            // Кости коня уже на местах этого кадра: сперва на них садится всадник, потом повод тянется к его руке.
            Hero.Settle(dt);
            foreach (var a in Friends) a.Settle();
            Steed.Show(Hero.Palm, Hero.Rein);
            var camera = World.Camera;
            var look = c.Look;
            if (Session.HeroStation?.Def.Type == BuildingType.Ballista) look.x = Angles.Delta(camera.Yaw, SiegeRules.Aim(Session.HeroStation, camera.Yaw + look.x));
            camera.Tick(dt, Hero.Position, look, c.Move.x, follow && Session.HeroStation == null && !Hero.Aiming && !Build.Active && Session.Hero.Alive && c.Move.y > -0.6f, Hero.Mounted);
            var eye = camera.Camera.transform.position;
            Steed.Detail(Vector3.Distance(Steed.Transform.position, eye), World.Profile);
            Settlement.Tick(dt, eye, World.Profile, Time.time);
            People.Show(eye, World.Profile, dt);
            Plans.Tick(dt, eye, World.Profile);
            World.Show(dt, Session, Session.Hero.Position, Session.Cycle.Daylight, Session.Cycle.SunProgress);
            World.Light.Fires(Settlement.HeartFire, Session.Heart != null ? Session.Heart.Health / Session.Heart.MaxHealth : 0f, World.Lamp, Session.Cycle.Daylight, Time.time);
        }

        // ---------------------------------------------------------------- действия

        public void Interact()
        {
            var i = Current;
            if (!i.Exists) return;
            if (i.Kind == InteractionKind.Station)
            {
                if (Hero.StationTransition || Session.HeroStation == null && Hero.Busy) return;
                var problem = Session.ToggleStation(Session.HeroStation == null ? i.Building : null);
                if (problem != null) Notice?.Invoke(problem);
                _look = 0f;
                return;
            }
            if (Hero.Busy || Session.HeroStation != null) return;
            if (i.Kind == InteractionKind.Steed) { Hero.StartMount(); return; }
            if (i.Kind == InteractionKind.Storage || i.Kind == InteractionKind.Craft || i.Kind == InteractionKind.Heart || i.Kind == InteractionKind.Villager) { ScreenWanted?.Invoke(i); return; }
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
                _sound.Effect(wasOpen ? "Door_Close" : "Door_Open", i.Position.ToWorld(i.Elevation), 1, .65f);
            }
            else Interactor.Use(Session, i);
            _look = 0f;
            if (i.Kind != InteractionKind.Loot) return;
            int index = World.Stream.PropTable.IndexOf(i.Prop);
            World.Stream.RefreshProp(index);
            if (MapData.KindOf(i.Prop) == PropKind.Container) { if (!opened) World.Field.AnimateLid(FieldStreamer.PropKey(index)); return; }
            if (!Session.Loot.IsEmptied(i.Prop.Id)) return;
            World.Near.Dirty = true;
            if (MapData.SolidRadius(i.Prop.Model) > 0f) Nav.MarkDirty();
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
            if (!Session.Use(item, out string problem) && problem != null) Notice?.Invoke(problem);
        }

        public void CallSteed() { if (!Session.Steed.Call(out string problem)) Notice?.Invoke(problem); }

        /// <summary>Графы анимации и NavMesh сами не освобождаются: Unity держит их, пока их не удалят. При закрытии игры сцены уже может не быть.</summary>
        public void Release()
        {
            Hero.Dispose();
            foreach (var a in Friends) a.Dispose();
            Friends.Clear();
            Steed.Dispose();
            Crowd.Dispose();
            People.Dispose();
            Nav.Dispose();
        }

        public void Dispose()
        {
            if (Build.Active) Build.Close();
            Release();
            World.Effects.Clear();
            World.Effects.TreeLanded = null;
            World.Wounds.Clear();
            World.Light.Extinguish();
            UnityEngine.Object.Destroy(_root);
        }
    }
}
