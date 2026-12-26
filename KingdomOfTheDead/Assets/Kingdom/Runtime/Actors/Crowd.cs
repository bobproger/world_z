using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Все зомби на сцене. Тела берутся из запаса: во время волны ничего не создаётся и не удаляется.</summary>
    public sealed class Crowd
    {
        readonly GameContent _content;
        readonly GameMap _map;
        readonly GameSession _session;
        readonly NavWorld _nav;
        readonly Transform _root;
        readonly Dictionary<Enemy, ZombieActor> _active = new Dictionary<Enemy, ZombieActor>();
        readonly Dictionary<ZombieType, Stack<ZombieActor>> _spare = new Dictionary<ZombieType, Stack<ZombieActor>>();
        readonly List<Enemy> _order = new List<Enemy>();
        /// <summary>Удар дошёл до героя.</summary>
        public event Action<ZombieActor, HitReport> HeroStruck;
        /// <summary>Мертвец рычит, замахнувшись, хрипит, умирая, или рухнул на землю.</summary>
        public Action<ZombieActor, string> Cry;
        public Action<ZombieActor, UnityEngine.Vector3> Stepped;
        /// <summary>Мертвец горит: вызывается каждый кадр, пока пламя на нём.</summary>
        public Action<ZombieActor, float> Blazing;
        /// <summary>Удар дошёл до постройки или двери.</summary>
        public event Action<ZombieActor, Building> BuildingStruck;

        public Crowd(GameContent content, GameMap map, GameSession session, NavWorld nav, Transform parent)
        {
            _content = content; _map = map; _session = session; _nav = nav;
            _root = parent.Child("Зомби").transform;
            foreach (var e in session.Enemies) Spawn(e);
            session.EnemySpawned += Spawn;
            session.EnemyGone += Withdraw;
        }

        void Spawn(Enemy e)
        {
            var actor = _spare.TryGetValue(e.Def.Type, out var pool) && pool.Count > 0 ? pool.Pop() : new ZombieActor(_content.Zombie(e.Def.Type), e.Def, _map, _root);
            actor.Cry = (a, name) => Cry?.Invoke(a, name);
            actor.Stepped = (a, at) => Stepped?.Invoke(a, at);
            actor.Bind(e);
            _active[e] = actor;
        }

        /// <summary>Тело далёкого места убрано: никто этого не видит, и это не смерть.</summary>
        void Withdraw(Enemy e)
        {
            if (!_active.TryGetValue(e, out var actor)) return;
            _active.Remove(e);
            actor.Release();
            if (!_spare.TryGetValue(e.Def.Type, out var pool)) _spare[e.Def.Type] = pool = new Stack<ZombieActor>();
            pool.Push(actor);
        }

        /// <summary>Заранее готовит тела ближайшей ночи: первый зомби не вызывает рывка.</summary>
        public void Prepare(in Raid raid)
        {
            var need = new Dictionary<ZombieType, int>();
            foreach (var t in WaveTable.Compose(raid, _session.Seed)) { need.TryGetValue(t, out int n); need[t] = n + 1; }
            foreach (var kv in need)
            {
                if (!_spare.TryGetValue(kv.Key, out var pool)) _spare[kv.Key] = pool = new Stack<ZombieActor>();
                if (pool.Count >= Mathf.Min(kv.Value, 5)) continue;
                var actor = new ZombieActor(_content.Zombie(kv.Key), ZombieDef.Get(kv.Key), _map, _root);
                actor.Release();
                pool.Push(actor);
                return; // не больше одного тела за вызов
            }
        }

        public ZombieActor Find(Enemy e) => _active.TryGetValue(e, out var a) ? a : null;

        /// <summary>Картинка: кому из мертвецов отбрасывать тень на этом качестве.</summary>
        public void Shade(UnityEngine.Vector3 eye, LodProfile profile) { foreach (var a in _active.Values) a.Shade(eye, a.Def.Radius >= 0.6f ? profile.ShadowDistance : profile.BodyShadow); }

        public void Tick(float dt)
        {
            _order.Clear();
            _order.AddRange(_session.Enemies);
            foreach (var e in _order)
            {
                if (!_active.TryGetValue(e, out var actor)) continue;
                bool gone = actor.Tick(dt, _session, _nav, out var intent);
                if (intent.Contact && _session.Owner == null)
                {
                    var kind = e.Brain.Target;
                    var building = e.Brain.TargetBuilding;
                    var report = _session.ResolveEnemyContact(e);
                    // О раненом жителе партия сообщает сама: там его бьют и показывают в одном месте.
                    if (report.Landed && kind == TargetKind.Hero) HeroStruck?.Invoke(actor, report);
                    else if (report.Landed && building != null && kind != TargetKind.Villager) BuildingStruck?.Invoke(actor, building);
                }
                if (e.Burning > 0f) Blazing?.Invoke(actor, dt);
                if (!gone) continue;
                _active.Remove(e);
                _session.Forget(e);
                actor.Release();
                if (!_spare.TryGetValue(e.Def.Type, out var pool)) _spare[e.Def.Type] = pool = new Stack<ZombieActor>();
                pool.Push(actor);
            }
        }

        public void Dispose()
        {
            foreach (var a in _active.Values) a.Dispose();
            foreach (var pool in _spare.Values) foreach (var a in pool) a.Dispose();
            _active.Clear();
            _spare.Clear();
        }
    }
}
