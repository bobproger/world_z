using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Все жители на сцене. Тело есть у каждого, кто идёт или живёт в поселении, а у прячущихся — только пока герой рядом с их домом.
    /// </summary>
    public sealed class People
    {
        /// <summary>Тело спрятавшегося появляется раньше, чем его видно через дверь, и исчезает с запасом, чтобы не мигать.</summary>
        const float Appear = 42f, Vanish = 58f;
        readonly GameContent _content;
        readonly GameMap _map;
        readonly GameSession _session;
        readonly NavWorld _nav;
        readonly Transform _root;
        readonly Dictionary<Villager, VillagerActor> _active = new Dictionary<Villager, VillagerActor>();
        float _wait, _detail;

        /// <summary>Молоток, мотыга или ведро дошли до дела: кто, чем и куда.</summary>
        public event Action<VillagerActor, VillagerAct> Worked;
        public Action<VillagerActor, Vector3> Stepped;
        /// <summary>Телеги: в них сидят те, кого везут.</summary>
        public Wagons Wagons;

        public People(GameContent content, GameMap map, GameSession session, NavWorld nav, Transform parent)
        {
            _content = content; _map = map; _session = session; _nav = nav;
            _root = parent.Child("Жители").transform;
            foreach (var v in session.Folk.People) if (Needed(v, Appear)) Spawn(v);
        }

        public VillagerActor Find(Villager v) => _active.TryGetValue(v, out var a) ? a : null;

        bool Needed(Villager v, float range) => v.Stage != VillagerStage.Gone && (v.Ours || Vec2.Distance(v.Position, _session.Hero.Position) < range);

        VillagerActor Spawn(Villager v) => _active[v] = new VillagerActor(_content.Villager, v, _map, _session, _root, _content.FolkOf(VillagerActor.BodyName(v))) { Stepped = (a, at) => Stepped?.Invoke(a, at) };

        public void Tick(float dt)
        {
            _wait -= dt;
            if (_wait <= 0f)
            {
                _wait = 0.3f;
                foreach (var v in _session.Folk.People)
                {
                    bool here = _active.TryGetValue(v, out var actor);
                    // Не больше одного нового тела за раз: сборка модели — это рывок.
                    if (!here && Needed(v, Appear)) { Spawn(v); break; }
                    if (here && !Needed(v, Vanish)) { actor.Remove(); _active.Remove(v); break; }
                    // Выучился: выходит из лагеря в доспехе.
                    if (here && actor.Uniform != VillagerActor.BodyName(v)) { actor.Remove(); Spawn(v); break; }
                }
            }
            foreach (var v in _session.Folk.People)
            {
                if (!_active.TryGetValue(v, out var actor)) continue;
                var intent = actor.Tick(dt, _session, _nav);
                if (intent.Contact && intent.Act != VillagerAct.Chop && intent.Act != VillagerAct.Strike) Worked?.Invoke(actor, intent.Act);
            }
        }

        /// <summary>Стоит ли кто-нибудь из жителей в этом проходе и с какой стороны: створку он откроет и закроет за собой сам.</summary>
        public int Passing(Building b)
        {
            bool gate = b.Def.Type == BuildingType.Gate;
            if (!gate && b.Def.Type != BuildingType.Hut) return 0;
            foreach (var a in _active.Values)
            {
                var v = a.Villager;
                if (gate ? a.Moving && v.Inside == null && b.Footprint.Distance(v.Position) < 1.2f : Through(a, b) && Vec2.Distance(v.Position, b.Door) < 1.7f) return b.SideOf(v.Position);
            }
            return 0;
        }

        /// <summary>Идёт ли житель сквозь дверь хижины: домой, обставлять её или к полке, которая стоит внутри.</summary>
        static bool Through(VillagerActor a, Building hut)
        {
            var v = a.Villager;
            return v.Brain.InDoorway || a.Moving && (v.Brain.Errand?.Target is Building t && t.Host == hut || hut.Footprint.Contains(v.Position));
        }

        public void Show(Vector3 camera, LodProfile profile, float dt)
        {
            _detail -= dt;
            bool check = _detail <= 0f;
            if (check) _detail = 0.25f;
            foreach (var a in _active.Values)
            {
                if (check) a.Detail(Vector3.Distance(a.Transform.position, camera), profile);
                if (a.Villager.Riding && Wagons?.Of(a.Villager.Cart) is WagonView w) a.Ride(w, a.Villager.Cart.Def);
                a.Show();
            }
        }

        public void Dispose()
        {
            foreach (var a in _active.Values) a.Dispose();
            _active.Clear();
        }
    }
}
