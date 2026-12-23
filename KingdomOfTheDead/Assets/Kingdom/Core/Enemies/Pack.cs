using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Стая: мертвецы, которые идут за одним героем, расходятся вокруг него, а не лезут друг за другом в лоб.
    /// Если герой закрылся щитом, один держит его спереди, остальные заходят сбоку и сзади.
    /// Кто-то всегда ждёт за спинами первого кольца, пока место освободится.
    /// </summary>
    public sealed class Pack
    {
        const float Every = 0.3f, Near = 9f, Ring = 1.35f, Outer = 3.1f, Step = 50f, Aligned = 20f;
        public const int Front = 7;
        float _wait;
        readonly List<Enemy> _group = new List<Enemy>();
        readonly List<Companion> _hunted = new List<Companion>();
        readonly bool[] _taken = new bool[Front];

        /// <summary>Насколько мертвец сообразителен: простой учится обходить щит только с четвёртой ночи.</summary>
        public static int Wits(ZombieType type, int day)
        {
            int own = type == ZombieType.King ? 3 : type == ZombieType.Knight || type == ZombieType.Fast ? 2 : type == ZombieType.Armored || type == ZombieType.Mutant || type == ZombieType.Troll ? 1 : 0;
            return own + (day - 1) / 3;
        }

        public void Tick(float dt, GameSession s)
        {
            _wait -= dt;
            if (_wait > 0f) return;
            _wait = Every;
            _hunted.Clear();
            _hunted.Add(null);
            foreach (var f in s.Friends) if (f.Alive) _hunted.Add(f);
            foreach (var e in s.Enemies) { e.Post = null; e.Around = false; }
            foreach (var hero in _hunted) Surround(s, hero);
        }

        void Surround(GameSession s, Companion hero)
        {
            if (hero == null ? !s.Hero.Alive || s.Steed.Ridden || s.HeroStation != null : hero.Riding) return;
            Vec2 at = hero == null ? s.Hero.Position : hero.Position;
            float yaw = hero == null ? s.Hero.Yaw : hero.Shown.Yaw;
            bool shield = hero == null ? s.Hero.Blocking : hero.Shown.Has(Snap.Block);
            _group.Clear();
            foreach (var e in s.Enemies)
                if (e.Alive && e.Quarry == hero && e.Brain.Target == TargetKind.Hero && Vec2.SqrDistance(e.Position, at) < Near * Near) _group.Add(e);
            // Одному окружать некого.
            if (_group.Count < 2) return;
            _group.Sort((a, b) => Vec2.SqrDistance(a.Position, at).CompareTo(Vec2.SqrDistance(b.Position, at)));

            // Кольцо из семи мест. При поднятом щите первое место — прямо перед ним, остальные считаются от него.
            Array.Clear(_taken, 0, Front);
            float zero = shield ? yaw : (_group[0].Position - at).Yaw;
            const float Sector = 360f / Front;
            bool pressed = false;
            foreach (var e in _group)
            {
                float bearing = (e.Position - at).Yaw;
                bool clever = shield && Wits(e.Def.Type, s.Cycle.Day) >= 1;
                // Спереди остаётся тот, кто и так ближе всех; сообразительные ищут открытый бок.
                if (clever && !pressed && MathF.Abs(Angles.Delta(yaw, bearing)) < 60f && _group.Count < 4) clever = false;
                int best = -1;
                float turn = float.MaxValue;
                for (int i = 0; i < Front; i++)
                {
                    if (_taken[i]) continue;
                    float slot = zero + i * Sector, away = MathF.Abs(Angles.Delta(slot, bearing));
                    if (clever && MathF.Abs(Angles.Delta(yaw, slot)) < 75f) away += 400f;
                    if (away < turn) { turn = away; best = i; }
                }
                if (best < 0) { e.Post = at + Vec2.FromYaw(bearing) * (Outer + e.Def.Radius); continue; }
                _taken[best] = true;
                if (best == 0) pressed = true;
                float target = zero + best * Sector, left = Angles.Delta(bearing, target);
                float reach = Ring + e.Def.Radius;
                // Уже на своей стороне: дальше идёт прямо на героя и бьёт.
                if (MathF.Abs(left) < Aligned) continue;
                e.Around = clever && MathF.Abs(Angles.Delta(yaw, bearing)) < 75f;
                // Идёт по дуге: прямой путь к месту за спиной прошёл бы сквозь героя.
                bool far = MathF.Abs(left) > Step;
                e.Post = at + Vec2.FromYaw(bearing + Num.Clamp(left, -Step, Step)) * (far ? reach + 0.55f : reach);
            }
        }
    }

    /// <summary>
    /// Слабое место в стене: не первая секция на пути, а та, за которой быстрее всего окажешься у цели.
    /// Считает дорогу до неё, прочность, вторую стену за ней и тех, кто её уже ломает.
    /// </summary>
    public static class WeakSpot
    {
        const int Shortlist = 8;
        [ThreadStatic] static List<(float Time, Building Wall)> _found;

        /// <summary>
        /// Обход есть, но длинный. Если вместе с теми, кто идёт рядом, проломить стену быстрее, вернёт её секцию, иначе null.
        /// Поэтому толпа не тянется вся к одному проходу. way — длина обхода.
        /// </summary>
        public static Building Shortcut(Enemy e, Vec2 to, float way, GameSession s, Building current)
        {
            float direct = Vec2.Distance(e.Position, to);
            if (way < direct + 10f || way < direct * 1.6f) return null;
            int crew = 0;
            foreach (var o in s.Enemies) if (o != e && o.Alive && Vec2.SqrDistance(o.Position, e.Position) < 49f) crew++;
            var wall = Pick(e, to, s, current, crew, out float time);
            if (wall == null || !wall.Def.IsWall) return null;
            // Начатое не бросает из-за пары секунд разницы.
            return time < way / MathF.Max(0.4f, e.Def.RunPace) * (wall == current ? 1.3f : 0.9f) ? wall : null;
        }

        public static Building Pick(Enemy e, Vec2 to, GameSession s, Building current) => Pick(e, to, s, current, 0, out _);

        /// <summary>crew — сколько мертвецов рядом поможет ломать.</summary>
        static Building Pick(Enemy e, Vec2 to, GameSession s, Building current, int crew, out float least)
        {
            least = float.MaxValue;
            var from = e.Position;
            var straight = BarrierPicker.Pick(from, to, s.Buildings);
            // На пути не стена, а дом или башня, где укрылся герой: искать обход в другой стене незачем.
            if (straight == null || !straight.Def.IsWall || !straight.Footprint.Grow(0.1f).Raycast(from, to, out _)) return straight;
            float pace = MathF.Max(0.4f, e.Def.RunPace), damage = Strength(e.Def);
            float sight = Pack.Wits(e.Def.Type, s.Cycle.Day) >= 1 ? 30f : 11f;
            var found = _found ??= new List<(float Time, Building Wall)>();
            found.Clear();
            foreach (var b in s.Buildings)
            {
                if (!b.BlocksPath || !b.Def.IsWall || b.HouseId != null) continue;
                float way = b.Footprint.Distance(from);
                if (way > sight && b != straight) continue;
                int helpers = 0;
                foreach (var o in s.Enemies) if (o != e && o.Alive && o.Brain.TargetBuilding == b) helpers++;
                // Втроём у одной секции ещё помещаются, четвёртому там стоять негде.
                float time = way / pace + b.Health / (damage * (1 + Math.Min(2, Math.Max(crew, helpers)))) + Vec2.Distance(b.Position, to) / pace + (helpers > 3 ? 12f : 0f);
                if (b == current) time -= 3f;
                found.Add((time, b));
            }
            if (found.Count == 0) return straight;
            found.Sort((x, y) => x.Time.CompareTo(y.Time));
            Building best = null;
            for (int i = 0; i < found.Count && i < Shortlist; i++)
            {
                var (time, wall) = found[i];
                if (time >= least) break;
                // Вторая стена за первой тоже займёт время.
                var past = wall.Position + (to - wall.Position).Normalized * (wall.Def.Depth + 0.3f);
                foreach (var b in s.Buildings)
                    if (b != wall && b.BlocksPath && b.Def.IsWall && b.Footprint.Raycast(past, to, out _)) time += b.Health / (damage * (1 + Math.Min(2, crew)));
                if (time < least) { least = time; best = wall; }
            }
            return best ?? straight;
        }

        /// <summary>Сколько прочности мертвец снимает за секунду.</summary>
        static float Strength(ZombieDef def)
        {
            float sum = 0f;
            foreach (var a in def.Attacks) sum += a.Damage / (a.Length + def.Cooldown);
            return MathF.Max(1f, sum / def.Attacks.Length * def.BuildingDamage);
        }
    }
}
