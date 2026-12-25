using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Наполняет поле объектами карты: природа приходит и уходит чанками 256 м вслед за камерой, предметы деревни лежат постоянно.
    /// Состояние (пень, убранный камень, взятый предмет, открытая крышка) берётся из партии по стабильным ID.
    /// </summary>
    public sealed class FieldStreamer
    {
        const ulong ShrubBase = 1UL << 40, PropBase = 2UL << 40;
        public readonly Field Nature, Props;
        readonly MapData _map;
        readonly Func<string, int> _model;
        readonly HashSet<int> _loaded = new HashSet<int>();
        /// <summary>Раненые деревья и камни: их показывает не поле, а собственные сетки с зарубками.</summary>
        readonly HashSet<ulong> _detached = new HashSet<ulong>();
        /// <summary>Все предметы карты подряд: реквизит, мебель, следы. Номер в списке — часть ключа.</summary>
        public readonly List<PropPlacement> PropTable = new List<PropPlacement>();
        GameSession _session;
        readonly Dictionary<int,List<(Vec2 at,float radius)>> _story = new Dictionary<int,List<(Vec2,float)>>();
        Vec2 _readyAt;
        float _readyRange;
        bool _complete;
        static int StoryCell(int x,int z) => (z+1000)*4096+x+1000;
        static int Coord(float v) => (int)MathF.Floor(v/8f);
        void RegisterStory(PropPlacement p)
        {
            if(!MapData.IsStoryRuin(p.Model))return;
            float radius=MapData.SolidRadius(p.Model)*p.Scale*.90f;
            for(int z=Coord(p.Position.Z-radius);z<=Coord(p.Position.Z+radius);z++)
                for(int x=Coord(p.Position.X-radius);x<=Coord(p.Position.X+radius);x++)
                {
                    int key=StoryCell(x,z);
                    if(!_story.TryGetValue(key,out var list)) _story[key]=list=new List<(Vec2,float)>();
                    list.Add((p.Position,radius));
                }
        }
        bool StoryCover(Vec2 p,FieldClass cls)
        {
            if(cls==FieldClass.Tree || cls==FieldClass.Rock)return false;
            if(!_story.TryGetValue(StoryCell(Coord(p.X),Coord(p.Z)),out var list))return false;
            foreach(var v in list) if(Vec2.SqrDistance(v.at,p)<v.radius*v.radius)return true;
            return false;
        }

        /// <summary>model — номер модели в поле по имени; −1, если модели нет.</summary>
        public FieldStreamer(MapData map, List<FieldModel> models, Func<string, int> model)
        {
            _map = map; _model = model;
            Nature = new Field(models);
            Props = new Field(models);
            foreach (var list in new[] { map.Props, map.Furniture, map.Stains })
                foreach (var p in list)
                {
                    int index = model(p.Model);
                    if (index >= 0) Props.Add(FieldItem.Place((ushort)index, p.Position.X, p.Position.Z, p.Elevation, p.YawDeg, p.Scale, PropBase | (uint)PropTable.Count));
                    PropTable.Add(p); RegisterStory(p);
                }
        }

        public int LoadedChunks => _loaded.Count;
        public static ulong PropKey(int index) => PropBase | (uint)index;

        /// <summary>Подключает новую или загруженную партию: всё показанное перечитывается из её состояния.</summary>
        public void Bind(GameSession session)
        {
            _session = session;
            _complete = false;
            _detached.Clear();
            _sizes.Clear();
            foreach (int key in new List<int>(_loaded)) Drop(key);
            Props.ResetCoverage();
            for (int i = 0; i < PropTable.Count; i++) RefreshProp(i);
            if(session!=null) foreach(var b in session.Buildings)
                Props.Cover(b.Position,b.Footprint.Radius+1.5f,session.Buildings);
        }

        /// <summary>
        /// Загружает не больше budget чанков за вызов, начиная с ближайшего, и выгружает далёкие.
        /// true — вокруг точки всё на месте.
        /// </summary>
        public bool Update(Vec2 center, float range, int budget)
        {
            // 24m streaming prefetch allows a short camera travel without repeated chunk searches.
            if (_complete && MathF.Abs(_readyRange-range)<.01f && Vec2.SqrDistance(_readyAt,center)<64f) return true;
            _complete=false;
            List<int> far = null;
            foreach (int key in _loaded)
                if (Distance(center, key % MapData.ChunksEast, key / MapData.ChunksEast) > range + 96f) (far ??= new List<int>()).Add(key);
            if (far != null) foreach (int key in far) Drop(key);

            while (true)
            {
                int best = -1;
                float bestDistance = range;
                for (int n = Math.Max(0, VhmpChunk.IndexNorth(center.Z - range)); n <= Math.Min(MapData.ChunksNorth - 1, VhmpChunk.IndexNorth(center.Z + range)); n++)
                    for (int e = Math.Max(0, VhmpChunk.IndexEast(center.X - range)); e <= Math.Min(MapData.ChunksEast - 1, VhmpChunk.IndexEast(center.X + range)); e++)
                    {
                        int key = n * MapData.ChunksEast + e;
                        if (_loaded.Contains(key)) continue;
                        float d = Distance(center, e, n);
                        if (d < bestDistance) { bestDistance = d; best = key; }
                    }
                if (best < 0) { _readyAt=center; _readyRange=range; _complete=true; return true; }
                if (budget-- <= 0) return false;
                Load(best);
            }
        }

        static float Distance(Vec2 p, int east, int north)
        {
            float x0 = PlanningGrid.OriginEast + east * VhmpChunk.ChunkSize, z0 = PlanningGrid.OriginNorth + north * VhmpChunk.ChunkSize;
            var closest = new Vec2(Num.Clamp(p.X, x0, x0 + VhmpChunk.ChunkSize), Num.Clamp(p.Z, z0, z0 + VhmpChunk.ChunkSize));
            return Vec2.Distance(p, closest);
        }

        void Load(int key)
        {
            _loaded.Add(key);
            int east = key % MapData.ChunksEast, north = key / MapData.ChunksEast;
            var chunk = _map.Chunk(east, north);
            if (chunk == null) return;
            Add(chunk.Trees);
            Add(chunk.Rocks);
            Add(chunk.Plants);
            for (int i = 0; i < chunk.Shrubs.Count; i++)
            {
                var s = chunk.Shrubs[i];
                int model = _model(s.Model);
                if (model >= 0)
                {
                    var item=FieldItem.Place((ushort)model, s.East,s.North,s.Elevation,s.YawDeg,s.Scale,ShrubBase | (uint)key << 20 | (uint)i);
                    item.StaticCovered=StoryCover(item.Position, Nature.Models[model].Class);
                    Nature.Add(item);
                }
            }
            if (_session != null && _session.Buildings.Count > 0)
                foreach (var b in _session.Buildings) Nature.Cover(b.Position, b.Footprint.Radius + 1.5f, _session.Buildings);
        }

        void Add(VhmpRecord[] records)
        {
            foreach (var r in records)
            {
                int model = _model(_map.NameOf(r));
                if (model < 0) continue;
                float size = _session != null && r.Id.IsTree && _session.Harvest.AnySmall ? _session.Harvest.SizeOf(r.Id) : 1f;
                if (size < 1f) _sizes[r.Id.Key] = size; else if (_sizes.Count > 0) _sizes.Remove(r.Id.Key);
                var item = FieldItem.Place((ushort)model, r.East, r.North, r.Elevation, r.YawDeg, r.Scale * size, r.Id.Key);
                if (_session != null) item.State = StateOf(r.Id, _session.Harvest.StateOf(r.Id));
                item.StaticCovered=StoryCover(item.Position,Nature.Models[model].Class);
                Nature.Add(item);
            }
        }

        void Drop(int key)
        {
            int east = key % MapData.ChunksEast, north = key / MapData.ChunksEast;
            Nature.RemoveChunk(east, north);
            _map.Unload(east, north);
            _loaded.Remove(key);
        }

        byte StateOf(EntityId id, HarvestState state) =>
            _detached.Contains(id.Key) ? FieldItem.Hidden : _session != null && _session.Harvest.Growing(id) ? FieldItem.Normal : state == HarvestState.Removed ? FieldItem.Hidden : state == HarvestState.Felled && id.IsTree ? FieldItem.Changed : FieldItem.Normal;

        /// <summary>Какой величины сейчас нарисовано каждое невзрослое дерево.</summary>
        readonly Dictionary<ulong, float> _sizes = new Dictionary<ulong, float>();

        public void OnHarvest(EntityId id, HarvestState state)
        {
            if (id.IsTree && _session != null && (_session.Harvest.AnySmall || _sizes.Count > 0))
            {
                float size = _session.Harvest.SizeOf(id), drawn = _sizes.TryGetValue(id.Key, out float d) ? d : 1f;
                if (MathF.Abs(size - drawn) > 1e-4f && Nature.Resize(id.Key, size / drawn)) { if (size < 1f) _sizes[id.Key] = size; else _sizes.Remove(id.Key); }
            }
            Nature.SetState(id.Key, StateOf(id, state));
        }

        /// <summary>Поле перестаёт рисовать этот объект или берёт его обратно.</summary>
        public void Detach(EntityId id, bool on)
        {
            if (on) _detached.Add(id.Key); else _detached.Remove(id.Key);
            OnHarvest(id, _session.Harvest.StateOf(id));
        }

        public void OnBuildingsChanged(Building b) => OnBuildingsChanged(b.Footprint);

        public void OnBuildingsChanged(Obb site)
        {
            Nature.Cover(site.Center, site.Radius + 1.5f, _session.Buildings);
            Props.Cover(site.Center, site.Radius + 1.5f, _session.Buildings);
        }

        /// <summary>Взятый предмет исчезает, открытый сундук остаётся с поднятой крышкой.</summary>
        public void RefreshProp(int index)
        {
            var p = PropTable[index];
            byte state = FieldItem.Normal;
            if (_session != null && _session.ResearchTaken(p.Id))state=FieldItem.Hidden;
            else if (_session != null && p.HasLoot)
            {
                if (MapData.KindOf(p) == PropKind.Pickup) { if (_session.Loot.IsEmptied(p.Id)) state = FieldItem.Hidden; }
                else if (_session.Loot.IsOpened(p.Id)) state = FieldItem.Changed;
            }
            Props.SetState(PropKey(index), state);
        }

        public void RefreshProp(PropPlacement p) { int i = PropTable.IndexOf(p); if (i >= 0) RefreshProp(i); }

        /// <summary>Свободно ли место, где лежал предмет: взятое не мешает стройке и проходу.</summary>
        public static bool IsTaken(GameSession s, PropPlacement p) => s.ResearchTaken(p.Id) || p.HasLoot && MapData.KindOf(p) == PropKind.Pickup && s.Loot.IsEmptied(p.Id);
    }
}
