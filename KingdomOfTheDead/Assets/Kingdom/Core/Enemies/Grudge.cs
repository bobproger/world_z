using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Кто ранил мертвеца последним. Пока помнит, идёт к обидчику, даже если тот стоит дальше обычного.</summary>
    public struct Grudge
    {
        public const float Memory = 7f, Firm = 2.5f, Reach = 32f, NestReach = 15f;
        /// <summary>Больше мертвецов на одну башню не отвлекается: остальные идут к сердцу.</summary>
        public const int Crew = 5;
        public TargetKind Kind;
        /// <summary>Герой друга. null при Kind = Hero — герой этого телефона.</summary>
        public Companion Friend;
        public Villager Person;
        /// <summary>Башня, с которой стреляли.</summary>
        public Building Nest;
        public float Left;

        public bool Same(in Grudge o) => Kind == o.Kind && Friend == o.Friend && Person == o.Person && Nest == o.Nest;
    }

    public sealed partial class GameSession
    {
        public const float BurnTime = 4f, BurnDamage = 6f;
        const float BurnEvery = 0.5f;
        readonly List<Building> _fires = new List<Building>();

        /// <summary>Мертвец вспыхнул от костра.</summary>
        public event Action<Enemy> Ignited;

        /// <summary>Запоминает обидчика. by — HeroState, Companion, Villager или Building.</summary>
        void Provoke(Enemy e, object by)
        {
            var g = new Grudge { Left = Grudge.Memory };
            Vec2 at;
            switch (by)
            {
                case HeroState _: g.Kind = TargetKind.Hero; at = Hero.Position; break;
                case Companion c: g.Kind = TargetKind.Hero; g.Friend = c; at = c.Position; break;
                case Villager v when v.Perch != null: g.Kind = TargetKind.Building; g.Nest = v.Perch; at = v.Perch.Position; break;
                case Villager v: g.Kind = TargetKind.Villager; g.Person = v; at = v.Position; break;
                case Building b: g.Kind = TargetKind.Building; g.Nest = b; at = b.Position; break;
                default: return;
            }
            float far = Vec2.Distance(at, e.Position);
            if (far > (g.Nest != null ? Grudge.NestReach : Grudge.Reach)) return;
            // Свежую обиду выстрел издалека не перебивает, иначе между двумя стрелками мертвец метался бы на месте.
            if (e.Grudge.Left > Grudge.Memory - Grudge.Firm && !e.Grudge.Same(g) && far > 3f) return;
            if (g.Nest != null && !e.Grudge.Same(g))
            {
                int busy = 0;
                foreach (var o in Enemies) if (o != e && o.Alive && o.Grudge.Nest == g.Nest) busy++;
                if (busy >= Grudge.Crew) return;
            }
            e.Grudge = g;
        }

        /// <summary>Столько тролль терпит без новых ран, прежде чем они начнут затягиваться, с.</summary>
        public const float MendAfter = 4f;

        void Mend(Enemy e, float dt)
        {
            if (e.Def.Mending <= 0f || Owner != null) return;
            e.Unhurt += dt;
            if (e.Burning > 0f || e.Unhurt < MendAfter) return;
            e.Health = MathF.Min(e.MaxHealth, e.Health + e.Def.Mending * dt);
        }

        /// <summary>
        /// Удар огра по земле: кроме того, в кого он метил, достаётся всем рядом с местом удара. Щит от этого не спасает,
        /// но и урон вдвое меньше прямого.
        /// </summary>
        void Quake(Enemy e, ZombieAttack attack)
        {
            var at = e.Position + Vec2.FromYaw(e.Yaw) * (attack.Reach * 0.8f);
            float reach = e.Def.Quake, damage = attack.Damage * Fury(e) * 0.5f;
            foreach (var v in Folk.People)
                if (v != e.Brain.Prey && v.Exposed && Vec2.Distance(v.Position, at) < reach) Folk.Wound(v, damage);
            if (e.Brain.Target != TargetKind.Hero && Hero.Alive && HeroStation == null && Vec2.Distance(HeroSpot(at), at) < reach)
            {
                var r = Endure(e.Position, damage, false);
                if (r.Landed) Shaken?.Invoke(e, r);
            }
            for (int i = Buildings.Count - 1; i >= 0; i--)
            {
                if (i >= Buildings.Count) continue;
                var b = Buildings[i];
                if (b != e.Brain.TargetBuilding && b.IsAlive && b.Def.Blocks && b.Footprint.Distance(at) < reach * 0.5f) DamageBuilding(b, damage * e.Def.BuildingDamage);
            }
        }

        /// <summary>Героя задело ударом огра о землю.</summary>
        public event Action<Enemy, HitReport> Shaken;

        /// <summary>Забывает обиды и ведёт огонь: прошёл вплотную к горящему костру — вспыхнул.</summary>
        void Smoulder(float dt)
        {
            if (Enemies.Count == 0) return;
            _fires.Clear();
            foreach (var b in Buildings) if (Hearth.Is(b) && b.IsAlive && Hearth.Lit(b)) _fires.Add(b);
            for (int i = Enemies.Count - 1; i >= 0; i--)
            {
                var e = Enemies[i];
                if (!e.Alive) continue;
                if (e.Grudge.Left > 0f && (e.Grudge.Left -= dt) <= 0f) e.Grudge = default;
                Mend(e, dt);
                foreach (var f in _fires)
                {
                    if (f.Footprint.Distance(e.Position) > e.Def.Radius + 0.3f) continue;
                    Ignite(e);
                    break;
                }
                if (e.Burning <= 0f) continue;
                e.Burning -= dt;
                e.Scorched += dt;
                if (e.Scorched < BurnEvery) continue;
                e.Scorched -= BurnEvery;
                // Урон считает хозяин мира, у друга то же пламя только видно.
                if (Owner == null) StrikeEnemy(e, BurnDamage * BurnEvery, e.Position - Vec2.FromYaw(e.Yaw));
            }
        }
    }
}
