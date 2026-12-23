using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Kotd.Core
{
    /// <summary>
    /// Дальняя дорога пешком. Навигация движка есть только вокруг сердца, а жители ходят из деревни и к ручью, поэтому дальше
    /// они идут по тропе: грубый маршрут по острову и точный обход стволов, камней и домов на ближайшие метры.
    /// </summary>
    public sealed class Trail
    {
        const float CoarseStep = 2f, FineStep = 0.5f, Ahead = 14f;
        /// <summary>Грубый маршрут считается в фоне, чтобы не ронять кадр. Тесты считают сразу, иначе они не повторяются.</summary>
        public static bool Background = true;

        readonly MapData _map;
        readonly IReadOnlyList<Building> _buildings;
        readonly float _radius;
        readonly bool _climbs;
        readonly List<Obstacle> _obstacles = new List<Obstacle>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>();
        Task<List<Vec2>> _planning;
        List<Vec2> _far, _near;
        int _farNext, _nearNext, _fails;
        bool _last;
        Vec2 _goal;

        /// <summary>radius — ширина того, кто идёт: коню между стволами нужно больше места, чем человеку. climbs — умеет ли перелезать через стены.</summary>
        public Trail(MapData map, IReadOnlyList<Building> buildings, float radius = Villager.Radius, bool climbs = true) { _map = map; _buildings = buildings; _radius = radius; _climbs = climbs; }

        /// <summary>Дороги нет: ни моста, ни брода, ни прохода.</summary>
        public bool Failed { get; private set; }
        public bool Ready => _far != null;
        /// <summary>Тропа пройдена: ближе к цели она не подводит.</summary>
        public bool Arrived { get; private set; }
        public IReadOnlyList<Vec2> Route => _far;

        /// <summary>Начать дорогу. Повторный вызов с той же целью ничего не меняет.</summary>
        public void Go(Vec2 from, Vec2 to)
        {
            // Пока идёт, цель может немного сдвинуться. Дошёл не туда — дорога считается заново.
            if ((_far != null || _planning != null) && Vec2.Distance(_goal, to) < (Arrived ? 0.3f : 3f)) return;
            Stop();
            _goal = to;
            var map = _map;
            if (Background) _planning = Task.Run(() => Plan(map, from, to));
            else Accept(Plan(map, from, to));
        }

        public void Stop() { _far = _near = null; _planning = null; _farNext = _nearNext = _fails = 0; Failed = Arrived = false; }

        /// <summary>Идёт по навигации поселения: на тропу вернётся с ближайшей точки, а не с той, где её оставил.</summary>
        public void Rest() { _near = null; Arrived = false; }

        void Accept(List<Vec2> route) { _far = route; Failed = route == null; }

        /// <summary>Готов ли маршрут. Пока он считается, житель стоит.</summary>
        public bool Poll()
        {
            if (_planning != null && _planning.IsCompleted) { Accept(_planning.Status == TaskStatus.RanToCompletion ? _planning.Result : null); _planning = null; }
            return _far != null;
        }

        /// <summary>Грубый маршрут. Не обращается к движку, поэтому считается в любом потоке. null — дороги нет.</summary>
        public static List<Vec2> Plan(MapData map, Vec2 from, Vec2 to)
        {
            // Запас по сторонам нужен для обходов: к броду, вокруг скалы. Не хватило — пробуем вдвое шире.
            for (float margin = 170f; margin <= 700f; margin *= 2f)
            {
                var nav = new GridNav((from + to) * 0.5f, Vec2.Distance(from, to) * 0.5f + margin, CoarseStep, p => Passable(map, p));
                var path = nav.Find(from, to, out bool complete, 3f);
                if (complete) return path;
            }
            return null;
        }

        internal static bool Passable(MapData map, Vec2 p)
        {
            if (!PlanningGrid.InBounds(p) || map.Grid.SlopeDegrees(p) > 36f || map.DepthAt(p, map.Grid.Elevation(p)) > MapData.WadeDepth * 0.92f) return false;
            foreach (var h in map.Village) if (Vec2.SqrDistance(h.Position, p) < 64f && h.Footprint.Grow(0.9f).Contains(p)) return false;
            return true;
        }

        /// <summary>Точка маршрута на расстоянии distance от центра: здесь тропа выходит из навигации поселения.</summary>
        public Vec2 Exit(Vec2 center, float distance)
        {
            foreach (var p in _far) if (Vec2.Distance(p, center) > distance) return p;
            return _goal;
        }

        /// <summary>Проходит до distance метров по тропе и возвращает новое место. Курс — туда, куда шагнул.</summary>
        public Vec2 Walk(Vec2 at, float distance)
        {
            if (_far == null) return at;
            while (distance > 1e-4f)
            {
                if (_near == null || _nearNext >= _near.Count)
                {
                    if (Vec2.Distance(at, _goal) < 0.45f || _near != null && _last) { Arrived = true; return at; }
                    if (!Look(at)) return at;
                }
                var to = _near[_nearNext] - at;
                float d = to.Length;
                if (d <= distance) { at = _near[_nearNext++]; distance -= d; continue; }
                at += to * (distance / d);
                distance = 0f;
            }
            return at;
        }

        /// <summary>Точный путь до точки маршрута в полутора десятках метров впереди.</summary>
        bool Look(Vec2 at)
        {
            if (_near == null)
                for (int i = _farNext + 1; i < _far.Count; i++) if (Vec2.SqrDistance(_far[i], at) < Vec2.SqrDistance(_far[_farNext], at)) _farNext = i;
            while (_farNext < _far.Count - 1 && Vec2.Distance(at, _far[_farNext]) < Ahead) _farNext++;
            bool last = _farNext >= _far.Count - 1 && Vec2.Distance(at, _goal) < Ahead * 1.5f;
            var target = last ? _goal : _far[_farNext];
            float half = Vec2.Distance(at, target) * 0.5f + 7f;
            var center = (at + target) * 0.5f;
            Collect(center, half * 1.42f);
            var nav = new GridNav(center, half, FineStep, Clear, _climbs ? Toll : (Func<Vec2, float>)null);
            _near = nav.Find(at, target, out bool complete, last ? 0.4f : 0.8f);
            _nearNext = _near.Count > 1 ? 1 : 0;
            // Последний отрезок: подошёл к цели вплотную или настолько, насколько пускают берег и стволы.
            _last = last && Vec2.Distance(_near.Count > 0 ? _near[_near.Count - 1] : at, _goal) < 1f;
            if (_last) complete = true;
            bool moves = _near.Count > 1 && Vec2.Distance(_near[_near.Count - 1], at) > 1.5f;
            _fails = complete || moves && _fails < 2 ? complete ? 0 : _fails + 1 : _fails + 1;
            if (_fails > 3) { Failed = true; _near = null; return false; }
            if (_near.Count > 1) return true;
            Arrived = _last;
            _near = null;
            return false;
        }

        void Collect(Vec2 center, float radius) => Gather(_map, center, radius, _trees, _obstacles);

        /// <summary>Что обходить на пути. У деревьев для ходьбы важен ствол, а не корни, которые мешают стройке. trees — рабочий список.</summary>
        public static void Gather(MapData map, Vec2 center, float radius, List<VhmpRecord> trees, List<Obstacle> result)
        {
            result.Clear();
            trees.Clear();
            map.Obstacles(center, radius, result);
            result.RemoveAll(o => o.Kind == PlacementError.Tree);
            map.Nearby(center, radius, trees, null);
            foreach (var t in trees)
                if (map.Harvest == null || map.Harvest.StateOf(t.Id) != HarvestState.Removed)
                    result.Add(new Obstacle(t.Position, map.SpeciesOf(t).Trunk * t.Scale, PlacementError.Tree));
        }

        bool Clear(Vec2 p)
        {
            if (!Passable(_map, p)) return false;
            foreach (var o in _obstacles) if (Vec2.SqrDistance(o.Position, p) < (o.Radius + _radius) * (o.Radius + _radius)) return false;
            // Ворота житель открывает сам, через стену перелезает, остальное обходит.
            foreach (var b in _buildings) if (b.BlocksPath && b.Def.Type != BuildingType.Gate && !(_climbs && Climb.Over(b)) && b.Footprint.Distance(p) < _radius + 0.05f) return false;
            return true;
        }

        float Toll(Vec2 p) => Toll(_buildings, p, _radius);
        /// <summary>Во сколько раз дороже обычного идти через эту точку: стена стоит Climb.Toll метров на всю свою толщину.</summary>
        public static float Toll(IReadOnlyList<Building> buildings, Vec2 p, float radius)
        {
            foreach (var b in buildings) if (b.BlocksPath && Climb.Over(b) && b.Footprint.Distance(p) < radius) return 1f + Climb.Toll / (b.Def.Depth + radius * 2f);
            return 1f;
        }
    }

    /// <summary>
    /// Каким способом идти: рядом с сердцем — по навигации поселения, где учтены стены и ворота, дальше — по тропе.
    /// Общая для игры и проверок без движка.
    /// </summary>
    public sealed class Journey
    {
        /// <summary>Радиус вокруг сердца, где есть навигация поселения.</summary>
        public const float Region = 66f;
        /// <summary>Выход на тропу — с запасом за границей: к точке подходят не вплотную, и без запаса идущий застрял бы, не дойдя до границы полметра.</summary>
        const float Outside = Region + 4f;
        public readonly Trail Trail;
        /// <summary>true — идти по тропе методом Trail.Walk, false — к точке Target по навигации поселения.</summary>
        public bool ByTrail { get; private set; }
        public Vec2 Target { get; private set; }
        /// <summary>По тропе дальше не пройти: она кончилась у цели.</summary>
        public bool Arrived => ByTrail && Trail.Arrived;

        public Journey(MapData map, IReadOnlyList<Building> buildings, float radius = Villager.Radius, bool climbs = true) { Trail = new Trail(map, buildings, radius, climbs); }

        /// <summary>false — дороги нет или она ещё считается (тогда Trail.Failed = false).</summary>
        public bool Choose(Vec2 self, Vec2 goal, Vec2 center)
        {
            bool here = Vec2.Distance(self, center) < Region, there = Vec2.Distance(goal, center) < Region;
            Target = goal;
            if (here && there) { ByTrail = false; Trail.Stop(); return true; }
            Trail.Go(self, goal);
            if (!Trail.Poll() || Trail.Failed) return false;
            // Из-за стен и ворот выводит навигация, а не тропа.
            ByTrail = !here;
            if (here) { Trail.Rest(); Target = Trail.Exit(center, Outside); }
            return true;
        }
    }
}
