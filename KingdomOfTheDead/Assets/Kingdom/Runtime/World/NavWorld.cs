using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Kotd.Game
{
    /// <summary>
    /// NavMesh вокруг места обороны. Строится на лету из рельефа, домов, стволов, камней, построек и глубокой воды
    /// и обновляется при каждом изменении: новая стена, срубленное дерево, открытые ворота. Крупным зомби нужен свой радиус.
    /// </summary>
    public sealed class NavWorld
    {
        /// <summary>Встроенная область Not Walkable.</summary>
        public const int Blocked = 1;
        /// <summary>Проём закрытых ворот: житель створку откроет сам, а мертвецу её придётся выломать.</summary>
        const int Gateway = 3;
        /// <summary>Внутри домов: людям и мертвецам можно, коню — нет.</summary>
        public const int Indoors = 4;
        /// <summary>Перелаз через стену: только людям.</summary>
        const int Over = 5;
        /// <summary>Огород: в калитку войти можно, но мимо дешевле обойти. Плетень топчут только великаны: в калитку они не пройдут.</summary>
        const int Garden = 6, Wattle = 7;
        public const int PeopleAreas = ~(1 << Wattle), SteedAreas = ~(1 << Indoors | 1 << Over | 1 << Garden | 1 << Wattle);
        const int Dead = ~(1 << Gateway | 1 << Over);
        public static int Areas(ZombieDef def) => def.Radius > 0.45f ? Dead : Dead & ~(1 << Wattle);
        const float Half = 78f, Shift = 22f, Field = 48f;

        sealed class Layer
        {
            public NavMeshBuildSettings Settings;
            public NavMeshData Data;
            public NavMeshDataInstance Instance;
            public bool Ready;
        }

        readonly GameMap _map;
        readonly Ground _ground;
        readonly Village _village;
        readonly GameSession _session;
        readonly Layer _small, _large;
        /// <summary>Ещё одна маленькая сетка: у места, где поднялись мертвецы. Она того же вида, что и мелкая.</summary>
        readonly Layer _field;
        List<NavMeshBuildSource> _sources = new List<NavMeshBuildSource>(), _spare = new List<NavMeshBuildSource>();
        Vec2 _fieldAt;
        bool _fieldStale = true;
        float _half = Half;
        readonly List<Obstacle> _obstacles = new List<Obstacle>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>();
        readonly List<NavMeshLinkInstance> _links = new List<NavMeshLinkInstance>();
        /// <summary>Стены, через которые кто-то лезет прямо сейчас: второй ждёт своей очереди.</summary>
        readonly HashSet<Building> _climbed = new HashSet<Building>();
        readonly NavMeshPath _path = new NavMeshPath();
        Layer _building;
        AsyncOperation _job;
        Vec2 _center;
        bool _dirty = true, _largeStale = true;
        int _version = -1;
        float _delay;

        public NavWorld(GameMap map, Ground ground, Village village, GameSession session)
        {
            _map = map; _ground = ground; _village = village; _session = session;
            // Проёмы домов в свету от 0,84 × 1,84 м, а отступы сетка округляет вверх до целых клеток. Поэтому обычным зомби нужны
            // мелкая клетка, отступ в две клетки (половина ширины плеч) и просвет ниже их роста. Крупные в двери не пролезают вовсе.
            _small = Create(0.239f, 1.6f, 0.12f);
            _large = Create(0.64f, 2.6f, 0.17f);
            var data = new NavMeshData(_small.Settings.agentTypeID);
            _field = new Layer { Settings = _small.Settings, Data = data, Instance = NavMesh.AddNavMeshData(data) };
            NavMesh.SetAreaCost(Garden, 8f);
        }

        static Layer Create(float radius, float height, float voxel)
        {
            var s = NavMesh.CreateSettings();
            s.agentRadius = radius;
            s.agentHeight = height;
            s.agentSlope = 42f;
            s.agentClimb = 0.42f;
            s.minRegionArea = 2f;
            // Плитки небольшие: после первой сборки пересчитываются только те, где что-то изменилось.
            s.overrideVoxelSize = true;
            s.voxelSize = voxel;
            s.overrideTileSize = true;
            s.tileSize = 128;
            var data = new NavMeshData(s.agentTypeID);
            return new Layer { Settings = s, Data = data, Instance = NavMesh.AddNavMeshData(data) };
        }

        public void Dispose()
        {
            // Сборка идёт в фоне: без отмены она дописывала бы данные, которые уже удалены.
            if (_job != null && !_job.isDone) NavMeshBuilder.Cancel(_building.Data);
            _job = null;
            Unlink();
            _field.Instance.Remove();
            Object.Destroy(_field.Data);
            foreach (var l in new[] { _small, _large })
            {
                l.Instance.Remove();
                NavMesh.RemoveSettings(l.Settings.agentTypeID);
                Object.Destroy(l.Data);
            }
        }

        Layer For(ZombieDef def) => def.Radius > 0.45f ? _large : _small;
        public int AgentType(ZombieDef def) => For(def).Settings.agentTypeID;
        public bool IsReady(ZombieDef def) => For(def).Ready;
        /// <summary>Жители ходят по той же мелкой сетке, что и обычные зомби.</summary>
        public int PeopleType => _small.Settings.agentTypeID;
        public bool PeopleReady => _small.Ready;
        /// <summary>Растёт после каждой перестройки: по нему зомби пересматривают путь.</summary>
        public int Revision { get; private set; }
        public void MarkDirty() => _dirty = true;

        /// <summary>Крупные зомби приходят не с каждым нападением: пока их не ждут, их сетка не строится.</summary>
        bool NeedsLarge
        {
            get
            {
                foreach (var e in _session.Enemies) if (e.Def.Radius > 0.45f) return true;
                if (!_session.Wave.Active && !_session.Raids.Tonight) return false;
                foreach (var t in WaveTable.Compose(_session.Wave.Active ? _session.Wave.Raid : _session.Raids.Next, _session.Seed)) if (ZombieDef.Get(t).Radius > 0.45f) return true;
                return false;
            }
        }

        public void Tick(float dt)
        {
            if (_job != null)
            {
                if (!_job.isDone) return;
                _job = null;
                _building.Ready = true;
                if (_building == _small) Link();
                Revision++;
                if (_building == _small && _largeStale && NeedsLarge) { _largeStale = false; Start(_large); }
                return;
            }
            _delay -= dt;
            if (_delay > 0f) return;
            _delay = 0.35f;
            var focus = _session.Heart != null ? _session.Heart.Position : _session.Hero.Position;
            bool stale = _dirty || _village.DoorsChanged || _version != _session.BuildingsVersion || Vec2.Distance(focus, _center) > Shift || !_small.Ready;
            if (!stale)
            {
                if (_largeStale && NeedsLarge) { _largeStale = false; Start(_large); }
                else Outfield();
                return;
            }
            _fieldStale |= _dirty || _village.DoorsChanged;
            _dirty = _village.DoorsChanged = false;
            _version = _session.BuildingsVersion;
            _center = focus;
            _largeStale = true;
            Collect();
            Start(_small);
        }

        /// <summary>Далеко от сердца сетки нет: там, где лежат мертвецы, строится своя.</summary>
        void Outfield()
        {
            if (_session.Heart == null) return;
            var lair = _session.Lairs.Lively(_session.Hero.Position);
            if (lair == null || !_fieldStale && Vec2.Distance(lair.Site.Position, _fieldAt) < 1f) return;
            _fieldStale = false;
            _fieldAt = lair.Site.Position;
            // Источники поселения ещё нужны большой сетке, а его середина — перелазам.
            var home = _center;
            (_sources, _spare) = (_spare, _sources);
            _center = _fieldAt;
            _half = Field;
            Collect();
            Start(_field);
            _center = home;
            _half = Half;
            (_sources, _spare) = (_spare, _sources);
        }

        void Start(Layer layer)
        {
            float y = _map.Grid.Elevation(_center);
            _building = layer;
            _job = NavMeshBuilder.UpdateNavMeshDataAsync(layer.Data, layer.Settings, _sources, new Bounds(_center.ToWorld(y), new Vector3(_half * 2f, 160f, _half * 2f)));
        }

        void Collect()
        {
            _sources.Clear();
            var area = new Bounds(_center.ToWorld(_map.Grid.Elevation(_center)), new Vector3(_half * 2f, 400f, _half * 2f));
            _ground.AddNavSources(_sources, area);
            _village.AddNavSources(_sources, area);

            _trees.Clear();
            _map.Nearby(_center, _half * 1.42f, _trees, null);
            foreach (var t in _trees)
            {
                var state = _session.Harvest.StateOf(t.Id);
                if (state == HarvestState.Removed) continue;
                var s = _map.SpeciesOf(t);
                float r = s.Trunk * t.Scale * 1.7f, h = state == HarvestState.Intact ? 3f : s.Cut * t.Scale;
                Solid(t.Position.ToWorld(t.Elevation + h * 0.5f - 0.3f), Quaternion.identity, new Vector3(r, h + 0.6f, r));
            }
            _obstacles.Clear();
            _map.Obstacles(_center, _half, _obstacles);
            foreach (var o in _obstacles)
                if (o.Kind != PlacementError.Tree && o.Radius > 0.3f)
                    Solid(o.Position.ToWorld(_map.Grid.Elevation(o.Position) + 0.5f), Quaternion.identity, new Vector3(o.Radius * 1.5f, o.Radius > 3f ? 12f : 1.8f, o.Radius * 1.5f));

            foreach (var b in _session.Buildings)
            {
                var rotation = Quaternion.Euler(0f, b.Yaw, 0f);
                // Мебель закрыта стенами своей хижины.
                if (b.Host != null) continue;
                float under = b.Def.MaxDrop + 0.3f;
                if (b.Def.Type == BuildingType.Gate) Gate(b, rotation);
                else if (b.Def.Type == BuildingType.Farm) Plot(b);
                else if (b.Def.Type == BuildingType.Camp) Yard(b);
                else if (b.BlocksPath) Solid(b.Position.ToWorld(b.Elevation + (b.Def.Height - under) * 0.5f), rotation, new Vector3(b.Def.Width, b.Def.Height + under, b.Def.Depth));
                else if (b.Def.Type == BuildingType.Foundation)
                    _sources.Add(new NavMeshBuildSource
                    {
                        shape = NavMeshBuildSourceShape.Box, size = new Vector3(b.Def.Width, b.Def.Height + 0.6f, b.Def.Depth), area = 0,
                        transform = Matrix4x4.TRS(b.Position.ToWorld(b.Elevation + b.Def.Height * 0.5f - 0.3f), rotation, Vector3.one)
                    });
            }
            Water();
        }

        /// <summary>Огород: внутрь ведут две калитки, у каждой скат до земли; вплотную к плетню не ходят.</summary>
        void Plot(Building b)
        {
            const float body = 0.22f;
            void Walk(Vector3 center, Quaternion turn, Vector3 size) =>
                _sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = size, area = Garden, transform = Matrix4x4.TRS(center, turn, Vector3.one) });
            var floor = GardenPlot.Floor(b);
            Walk(floor.Center, floor.Turn, floor.Size);
            foreach (int end in new[] { -1, 1 })
                if (GardenPlot.Ramp(_map, b, end, out var center, out var turn, out var size)) Walk(center, turn, size);
            foreach (var (center, turn, size) in GardenPlot.Fence(b))
                _sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.ModifierBox, size = size + new Vector3(body * 2f, 2f, body * 2f), area = Wattle,
                    transform = Matrix4x4.TRS(center, turn, Vector3.one)
                });
        }

        /// <summary>Площадка лагеря проходима, а палатка, чучела, щиты и ограда — нет.</summary>
        void Yard(Building b)
        {
            void Walk((Vector3 Center, Quaternion Turn, Vector3 Size) p) =>
                _sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = p.Size, area = 0, transform = Matrix4x4.TRS(p.Center, p.Turn, Vector3.one) });
            Walk(CampYard.Floor(b));
            foreach (var ramp in CampYard.Ramps(_map, b)) Walk(ramp);
            foreach (var (center, turn, size) in CampYard.Solids(b)) Solid(center, turn, size);
        }

        /// <summary>Столбы ворот стоят всегда. Закрытая створка меняет только то, кому можно в проём.</summary>
        void Gate(Building b, Quaternion rotation)
        {
            // Столбы модели: по 0,44 м в 1,32 м от середины, между ними 2,2 м.
            for (int side = -1; side <= 1; side += 2)
                Solid(b.Footprint.Point(side * 0.88f, 0f).ToWorld(b.Elevation + b.Def.Height * 0.5f - 0.4f), rotation, new Vector3(0.44f, b.Def.Height + 0.8f, 0.5f));
            if (!b.BlocksPath) return;
            _sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.ModifierBox, size = new Vector3(b.Def.Width, 4f, b.Def.Depth + 0.3f), area = Gateway,
                transform = Matrix4x4.TRS(b.Position.ToWorld(b.Elevation + 0.6f), rotation, Vector3.one)
            });
        }

        /// <summary>
        /// Перелазы: по одному посередине каждой секции частокола и ограды. Цена считается на метр между концами, поэтому до ворот
        /// житель идёт, пока крюк короче Climb.Toll. Ставятся после каждой сборки сетки: концам нужна поверхность под ними.
        /// </summary>
        void Link()
        {
            Unlink();
            foreach (var b in _session.Buildings)
            {
                if (!b.BlocksPath || !Climb.Over(b) || Mathf.Abs(b.Position.X - _center.X) > Half - 4f || Mathf.Abs(b.Position.Z - _center.Z) > Half - 4f) continue;
                float gap = Climb.Gap(b.Def);
                Vec2 a = b.Position + b.Footprint.Forward * gap, c = b.Position - b.Footprint.Forward * gap;
                _links.Add(NavMesh.AddLink(new NavMeshLinkData
                {
                    startPosition = a.ToWorld(_map.Elevation(a)), endPosition = c.ToWorld(_map.Elevation(c)), width = 0f, bidirectional = true,
                    costModifier = Climb.Toll / (gap * 2f), area = Over, agentTypeID = PeopleType
                }));
            }
        }

        void Unlink() { foreach (var l in _links) NavMesh.RemoveLink(l); _links.Clear(); }

        /// <summary>Стена под серединой перелаза. null — её уже нет.</summary>
        public Building WallAt(Vec2 middle)
        {
            foreach (var b in _session.Buildings) if (b.BlocksPath && Climb.Over(b) && b.Footprint.Distance(middle) < 0.35f) return b;
            return null;
        }
        /// <summary>Занять стену: false — через неё уже лезут.</summary>
        public bool Mount(Building wall) => _climbed.Add(wall);
        public void Clear(Building wall) => _climbed.Remove(wall);

        void Solid(Vector3 center, Quaternion rotation, Vector3 size) =>
            _sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = size, area = Blocked, transform = Matrix4x4.TRS(center, rotation, Vector3.one) });

        /// <summary>Глубже 0,85 м не ходят: клетки 2 м склеены в полосы, чтобы источников было немного.</summary>
        void Water()
        {
            const float step = PlanningGrid.Step;
            for (float z = _center.Z - _half; z <= _center.Z + _half; z += step)
            {
                float from = float.NaN;
                for (float x = _center.X - _half; x <= _center.X + _half + step; x += step)
                {
                    var p = new Vec2(x, z);
                    bool deep = x <= _center.X + _half && _map.Grid.NearWater(p) && _map.WaterDepth(p) > MapData.WadeDepth;
                    if (deep) { if (float.IsNaN(from)) from = x; continue; }
                    if (float.IsNaN(from)) continue;
                    float width = x - from;
                    _sources.Add(new NavMeshBuildSource
                    {
                        shape = NavMeshBuildSourceShape.ModifierBox, size = new Vector3(width, 400f, step), area = Blocked,
                        transform = Matrix4x4.Translate(new Vector3(from + width * 0.5f - step * 0.5f, 0f, z))
                    });
                    from = float.NaN;
                }
            }
        }

        /// <summary>
        /// Есть ли полный путь до цели. goal — точка у поверхности цели, slack — насколько далеко от неё путь ещё считается дошедшим:
        /// сердце и герой за сплошной стеной недостижимы, даже если стена стоит вплотную.
        /// </summary>
        public bool TryReach(ZombieDef def, Vector3 from, Vector3 goal, float slack, out Vector3 point) => Reach(new NavMeshQueryFilter { agentTypeID = AgentType(def), areaMask = Areas(def) }, from, goal, slack, out point);
        public bool Sample(ZombieDef def, Vector3 near, float distance, out Vector3 point) => Sample(new NavMeshQueryFilter { agentTypeID = AgentType(def), areaMask = Areas(def) }, near, distance, out point);

        /// <summary>То же для жителей и коня: закрытые ворота им не преграда, а людям и стены. areas — PeopleAreas или SteedAreas.</summary>
        public bool TryReach(int areas, Vector3 from, Vector3 goal, float slack, out Vector3 point) => Reach(new NavMeshQueryFilter { agentTypeID = PeopleType, areaMask = areas }, from, goal, slack, out point);
        public bool Sample(int areas, Vector3 near, float distance, out Vector3 point) => Sample(new NavMeshQueryFilter { agentTypeID = PeopleType, areaMask = areas }, near, distance, out point);

        bool Reach(NavMeshQueryFilter filter, Vector3 from, Vector3 goal, float slack, out Vector3 point)
        {
            point = goal;
            if (!NavMesh.SamplePosition(goal, out var hit, slack + 1.5f, filter)) return false;
            point = hit.position;
            var d = hit.position - goal;
            if (d.x * d.x + d.z * d.z > slack * slack) return false;
            return NavMesh.CalculatePath(from, point, filter, _path) && _path.status == NavMeshPathStatus.PathComplete;
        }

        static readonly Vector3[] Corners = new Vector3[96];
        /// <summary>Длина последнего найденного пути, м.</summary>
        public float WayLength()
        {
            float sum = 0f;
            for (int i = 1, n = _path.GetCornersNonAlloc(Corners); i < n; i++) sum += Vector3.Distance(Corners[i - 1], Corners[i]);
            return sum;
        }

        static bool Sample(NavMeshQueryFilter filter, Vector3 near, float distance, out Vector3 point)
        {
            bool ok = NavMesh.SamplePosition(near, out var hit, distance, filter);
            point = ok ? hit.position : near;
            return ok;
        }
    }
}
