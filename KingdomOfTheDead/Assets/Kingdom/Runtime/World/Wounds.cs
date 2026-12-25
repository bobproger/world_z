using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using EntityId = Kotd.Core.EntityId;

namespace Kotd.Game
{
    /// <summary>Куда встать, как повернуться и каким ударом бить, чтобы лезвие пришло в дно зарубки, а не мимо и не насквозь.</summary>
    public struct WorkAim
    {
        public int Stroke;
        public Vec2 Place;
        public float Yaw, Lean;
    }

    /// <summary>
    /// Следы работы на деревьях, пнях и камнях: каждый удар вырезает клин из ствола или откалывает кусок от настоящей сетки карты.
    /// Рядом с камерой раненый объект рисуется своей сеткой, вдали его снова рисует общее поле. Объёмы и геометрию считает ядро (MeshCut, Carving).
    /// </summary>
    public sealed class Wounds
    {
        const float Near = 38f, Far = 46f, Gravity = 9.8f, SinkTime = 2.6f;
        const int MaxNotches = 3;
        /// <summary>На сколько градусов вокруг цели герой готов обойти, если с его стороны неудобно: круто или тесно.</summary>
        static readonly float[] Turns = { 0f, 25f, -25f, 50f, -50f, 75f, -75f, 100f, -100f };
        /// <summary>Свежая древесина — годовые кольца из атласа леса, скол камня — светлые клетки палитры, жила — рыжие.</summary>
        static readonly CutPaint FreshWood = new CutPaint { U = 0.125f, V = 0.625f, Span = 0.105f }, WoodChunk = new CutPaint { U = 0.125f, V = 0.625f, Span = 0.09f };
        static readonly CutPaint FreshRock = new CutPaint { U = 0.031f, V = 0.531f }, OreRock = new CutPaint { U = 0.031f, V = 0.531f, OreU = 0.719f, OreV = 0.594f, Ore = 0.42f };

        sealed class View { public GameObject Object; public Transform Transform; public MeshRenderer Renderer; public Mesh Mesh; }
        sealed class Notch { public Vec2 Side; public float Bark, Share; }

        sealed class Wound
        {
            public VhmpRecord Record;
            public bool Rock, Ore;
            public HarvestState State;
            public ModelEntry Entry;
            /// <summary>Радиус по правилам: от него считаются прочность и добыча.</summary>
            public float Radius, Cut, Volume;
            public readonly List<Notch> Notches = new List<Notch>();
            public Notch Active;
            /// <summary>Что осталось от камня или пня, в осях модели.</summary>
            public CutMesh Left;
            /// <summary>Сторона последнего замаха: оттуда откалывается следующий кусок.</summary>
            public Vec2 From;
            public float StrikeY;
            public View View;
            public Bounds Bounds;
            public Rng Rng;
            public float Done, Quiver = 9f, Sink = -1f;
            public bool Chunked => Rock || State == HarvestState.Felled;
        }

        sealed class Shard { public View View; public Vector3 Velocity, Axis; public float Spin, Time, Floor, Rest; public int Bounces; }

        readonly GameMap _map;
        readonly FieldRenderer _field;
        readonly FieldStreamer _stream;
        readonly Effects _fx;
        readonly Material _wood, _stone;
        readonly Transform _root;
        readonly List<Wound> _wounds = new List<Wound>();
        readonly List<Shard> _shards = new List<Shard>();
        readonly Stack<View> _free = new Stack<View>();
        readonly Dictionary<string, CutMesh> _sources = new Dictionary<string, CutMesh>();
        readonly HashSet<ulong> _sleeping = new HashSet<ulong>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>(), _rocks = new List<VhmpRecord>();
        readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<int> _t = new List<int>(), _cut = new List<int>();
        CutMesh _a = new CutMesh(), _b = new CutMesh(), _shard = new CutMesh();
        GameSession _session;
        Vector3 _eye;
        float _wait;

        public Wounds(GameContent content, GameMap map, FieldRenderer field, FieldStreamer stream, Effects effects, Transform parent)
        {
            _wood = content.FreshWood; _stone = content.FreshRock;
            _map = map; _field = field; _stream = stream; _fx = effects;
            _root = parent.Child("Раны").transform;
        }

        public void Clear()
        {
            foreach (var w in _wounds) if (w.View != null) Release(w.View);
            foreach (var s in _shards) Release(s.View);
            _wounds.Clear();
            _shards.Clear();
            _sleeping.Clear();
        }

        /// <summary>Новая или загруженная партия: старые следы убираются, начатая работа из сохранения появится, когда герой подойдёт.</summary>
        public void Bind(GameSession session)
        {
            Clear();
            _session = session;
            foreach (var e in session.Harvest.Entries()) if (e.damage > 0f && e.state != HarvestState.Removed) _sleeping.Add(e.id.Key);
        }

        // ---------------------------------------------------------------- куда бить

        public bool Aim(in VhmpRecord r, bool rock, Vec2 from, ItemId tool, int turn, out WorkAim aim)
        {
            var w = Get(r, rock, -1f);
            aim = default;
            w.From = (from - r.Position).Normalized;
            return w.Rock ? AimRock(w, from, tool, turn, out aim) : AimTrunk(w, from, tool, turn, out aim);
        }

        /// <summary>
        /// Ствол и пень рубят сбоку: цель слева от лезвия. Рядом с начатой зарубкой удар идёт в неё, с другой стороны открывается новая.
        /// </summary>
        bool AimTrunk(Wound w, Vec2 from, ItemId tool, int turn, out WorkAim aim)
        {
            aim = default;
            var r = w.Record;
            bool stump = w.State == HarvestState.Felled;
            float health = stump ? HarvestLedger.StumpHealth(w.Radius) : HarvestLedger.TreeHealth(w.Radius), step = HarvestLedger.DamageTo(false, tool) / health;
            aim.Stroke = WorkStroke.Choose(Items.ToolOf(tool), false, 0f, turn);
            var stroke = WorkStroke.All[aim.Stroke];
            float level;
            if (stump)
            {
                MeshCut.Extent(w.Left, 0f, 1f, 0f, out _, out float top);
                w.StrikeY = top * 0.72f;
                level = r.Elevation + w.StrikeY * r.Scale;
            }
            else level = r.Elevation + w.Cut * r.Scale;

            Notch best = null;
            float nearest = 1.15f;
            foreach (var n in w.Notches)
            {
                var spot = At(w, n, step, stroke, level);
                float d = Vec2.Distance(spot.Place, from);
                if (d < nearest || best == null && w.Notches.Count >= MaxNotches) { nearest = d; best = n; }
            }
            if (best == null)
            {
                float bark = w.Radius, bestCost = float.MaxValue;
                float side = stump ? bark * 0.8f : Carving.Apex(bark, step);
                foreach (float turned in Turns)
                {
                    var start = r.Position + Vec2.FromYaw((from - r.Position).Yaw + turned) * 3f;
                    WorkStroke.Approach(start, r.Position, stroke.Forward, side, out var place, out float yaw);
                    float height = level - _map.Elevation(place), cost = Mathf.Abs(turned) / 60f + stroke.Miss(height) * 14f + (Blocked(place, r) ? 6f : 0f);
                    if (cost >= bestCost) continue;
                    bestCost = cost;
                    best = new Notch { Side = Vec2.FromYaw(yaw + 90f) };
                    if (cost < 0.05f) break;
                }
                best.Bark = Bark(w, best.Side);
                if (stump) w.Notches.Clear();
                w.Notches.Add(best);
            }
            w.Active = best;
            var at = At(w, best, step, stroke, level);
            aim.Place = at.Place;
            aim.Yaw = at.Yaw;
            aim.Lean = at.Lean;
            return true;
        }

        /// <summary>Место для удара в эту зарубку: лезвие должно дойти до нового дна.</summary>
        WorkAim At(Wound w, Notch n, float step, WorkStroke stroke, float level)
        {
            var aim = new WorkAim();
            float side = w.State == HarvestState.Felled ? n.Bark * 0.8f : Carving.Apex(n.Bark, n.Share + step), forward = stroke.Forward;
            for (int i = 0; i < 2; i++)
            {
                WorkStroke.Stance(w.Record.Position, n.Side, forward, side, out aim.Place, out aim.Yaw);
                forward = stroke.Reach(level - _map.Elevation(aim.Place), out aim.Lean);
            }
            WorkStroke.Stance(w.Record.Position, n.Side, forward, side, out aim.Place, out aim.Yaw);
            return aim;
        }

        /// <summary>Камень бьют перед собой, в ту его грань, что ближе к герою.</summary>
        bool AimRock(Wound w, Vec2 from, ItemId tool, int turn, out WorkAim aim)
        {
            aim = default;
            var r = w.Record;
            float bestCost = float.MaxValue;
            var mid = MeshCut.Center(w.Left);
            MeshCut.Extent(w.Left, 0f, 1f, 0f, out _, out float top);
            var center = ToWorld(r, new Vector3(mid.X, mid.Y, mid.Z)).ToMap();
            float facing = (from - center).Yaw;
            foreach (float turned in Turns)
            {
                var side = Vec2.FromYaw(facing + turned);
                // Опора берётся там, где герой встанет: на склоне она выше или ниже подошвы камня.
                float ground = _map.Elevation(center + side * (w.Radius + 0.8f)), high = r.Elevation + top * r.Scale - ground;
                float height = Mathf.Clamp(high * 0.62f, 0.1f, 0.95f);
                int index = WorkStroke.Choose(Items.ToolOf(tool), true, height, turn);
                var stroke = WorkStroke.All[index];
                var local = Quaternion.Inverse(Space3.FromMap(r.YawDeg)) * side.ToWorld(0f);
                float y = (ground + height - r.Elevation) / r.Scale;
                if (!Carving.Face(w.Left, local.x, local.z, y, out var hit)) continue;
                var point = ToWorld(r, new Vector3(hit.X, hit.Y, hit.Z));
                float forward = stroke.Forward, lean = 0f;
                Vec2 place = default;
                float yaw = 0f;
                for (int i = 0; i < 2; i++)
                {
                    WorkStroke.Approach(point.ToMap() + side * 3f, point.ToMap(), forward, 0f, out place, out yaw);
                    forward = stroke.Reach(point.y - _map.Elevation(place), out lean);
                }
                float cost = Mathf.Abs(turned) / 60f + stroke.Miss(point.y - _map.Elevation(place)) * 14f + (Blocked(place, r) ? 6f : 0f);
                if (cost >= bestCost) continue;
                bestCost = cost;
                w.From = side;
                w.StrikeY = hit.Y;
                aim = new WorkAim { Stroke = index, Place = place, Yaw = yaw, Lean = lean };
                if (cost < 0.05f) break;
            }
            return bestCost < float.MaxValue;
        }

        /// <summary>Занято ли место стеной, соседним деревом или камнем. Сама цель не в счёт: до неё герой стоит вплотную.</summary>
        bool Blocked(Vec2 place, in VhmpRecord target)
        {
            float y = _map.Elevation(place);
            var probe = place + (place - target.Position).Normalized * 0.12f;
            return Physics.CheckCapsule(probe.ToWorld(y + 0.55f), probe.ToWorld(y + 1.35f), 0.2f, Layers.BarrierMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Сколько от оси до коры на высоте реза, в метрах мира.</summary>
        float Bark(Wound w, Vec2 side)
        {
            var d = Quaternion.Inverse(Space3.FromMap(w.Record.YawDeg)) * side.ToWorld(0f);
            var mesh = w.State == HarvestState.Felled ? w.Left : Source(w.Entry, "Whole");
            float unit = w.Radius / w.Record.Scale, start = unit * 1.7f, y = w.State == HarvestState.Felled ? w.StrikeY : w.Cut + 0.02f;
            float hit = MeshCut.Cast(mesh, d.x * start, y, d.z * start, -d.x, 0f, -d.z), bark = hit > 0f ? start - hit : unit;
            return Mathf.Clamp(bark, unit * 0.45f, unit * 1.5f) * w.Record.Scale;
        }

        // ---------------------------------------------------------------- удар дошёл

        /// <summary>
        /// Удар засчитан правилами: показать, что от него осталось. from — где стоит тот, кто ударил; у героя зарубку уже выбрал Aim,
        /// у лесоруба она открывается сбоку, чтобы дерево не упало на него самого. Возвращает точку удара.
        /// </summary>
        public Vector3 Struck(in VhmpRecord r, bool rock, HarvestResult h, Vec2 from, bool hero)
        {
            var w = Get(r, rock, h.Before);
            if (!hero && !w.Chunked) w.Active = Beside(w, (r.Position - from).Yaw + 120f);
            if (w.Chunked) { if (!hero) w.From = (from - r.Position).Normalized; return Break(w, h); }
            var n = w.Active ?? Beside(w, (r.Position - from).Yaw + 90f);
            w.Active = n;
            n.Share = h.Finished ? Mathf.Max(0f, 1f - Others(w, n)) : n.Share + h.After - h.Before;
            w.Done = h.After;
            _session.Harvest.Mark(r.Id, n.Side.Yaw);
            var at = (r.Position + n.Side * n.Bark).ToWorld(r.Elevation + w.Cut * r.Scale + 0.06f);
            _fx.Woodchips(at, n.Side.ToWorld(0.45f), Mathf.Lerp(6f, 14f, w.Radius));
            float crown = Species.Get(w.Entry.Name).Height * r.Scale;
            _fx.Leaves((r.Position).ToWorld(r.Elevation + crown * 0.62f), crown * 0.16f, w.Entry.Name, h.Finished ? 34 : 7);
            if (h.Finished) { Topple(w, n); return at; }
            w.Quiver = 0f;
            Rebuild(w);
            return at;
        }

        static float Others(Wound w, Notch active) { float sum = 0f; foreach (var n in w.Notches) if (n != active) sum += n.Share; return sum; }

        Notch Beside(Wound w, float yaw)
        {
            foreach (var n in w.Notches) if (Mathf.Abs(Angles.Delta(n.Side.Yaw, yaw)) < 50f || w.Notches.Count >= MaxNotches) return n;
            var made = new Notch { Side = Vec2.FromYaw(yaw) };
            made.Bark = Bark(w, made.Side);
            w.Notches.Add(made);
            return made;
        }

        /// <summary>Прорублено насквозь: верх падает в сторону последней зарубки, на месте остаётся пень карты.</summary>
        void Topple(Wound w, Notch n)
        {
            var part = w.Entry.Part("Fell");
            var mesh = new Mesh { name = "Срубленное дерево" };
            bool fresh = Upload(mesh, Notched(w, Source(w.Entry, "Fell"), 0f), Vector3.zero);
            var tip = w.Record.Position + n.Side * 6f;
            _fx.Fell(mesh, Paint(part.Material, fresh, false), w.Record, part.Pivot, n.Side, n.Bark, _map.Elevation(tip), Species.Get(w.Entry.Name));
            bool near = w.View != null;
            Forget(w);
            // Пень первое время светлый, как и дно зарубки; когда герой уйдёт, его снова рисует общее поле.
            if (near) Show(Make(w.Record, false, HarvestState.Felled, 0f));
        }

        Material[] Paint(Material old, bool fresh, bool rock) => fresh ? new[] { old, rock ? _stone : _wood } : new[] { old };

        CutMesh Notched(Wound w, CutMesh from, float floor)
        {
            var paint = FreshWood;
            var result = from;
            var turn = Quaternion.Inverse(Space3.FromMap(w.Record.YawDeg));
            foreach (var n in w.Notches)
            {
                if (n.Share <= 0.001f) continue;
                var d = turn * n.Side.ToWorld(0f);
                float bark = n.Bark / w.Record.Scale;
                var notch = new WoodNotch { DirX = d.x, DirZ = d.z, Apex = Carving.Apex(bark, n.Share), Floor = floor, Slope = Carving.Slope, Radius = Mathf.Max(bark, w.Radius / w.Record.Scale) };
                MeshCut.Notch(result, notch, paint, _b);
                result = _b;
                (_a, _b) = (_b, _a);
            }
            return result;
        }

        /// <summary>От камня или пня отлетает кусок, а последний удар разваливает остаток.</summary>
        Vector3 Break(Wound w, HarvestResult h)
        {
            var r = w.Record;
            bool wood = !w.Rock;
            var side = wood && w.Active != null ? w.Active.Side : w.From;
            var local = Quaternion.Inverse(Space3.FromMap(r.YawDeg)) * side.ToWorld(0f);
            MeshCut.Extent(w.Left, 0f, 1f, 0f, out _, out float top);
            float y = w.StrikeY > 0f && w.StrikeY < top ? w.StrikeY : top * 0.62f;
            if (!Carving.Face(w.Left, local.x, local.z, y, out var hit)) hit = MeshCut.Center(w.Left);
            var at = ToWorld(r, new Vector3(hit.X, hit.Y, hit.Z));
            var push = side.ToWorld(0.55f).normalized;
            if (wood) _fx.Woodchips(at, side.ToWorld(0.5f), 9f); else _fx.RockChips(at, side.ToWorld(0.45f), w.Ore);
            w.Done = h.After;
            _session.Harvest.Mark(r.Id, side.Yaw);
            var paint = wood ? WoodChunk : w.Ore ? OreRock : FreshRock;
            if (h.Finished)
            {
                Shatter(w, paint, push);
                _fx.Crumble(r.Position.ToWorld(r.Elevation), wood ? Effects.Wood : Effects.Rock, Mathf.Min(1.4f, w.Radius));
                Forget(w);
                return at;
            }
            float target = w.Volume * Carving.Crumbs * (h.After - h.Before);
            if (Carving.Chip(w.Left, hit, local.x * 0.87f, 0.5f, local.z * 0.87f, target, ref w.Rng, paint, _shard, _a))
            {
                (w.Left, _a) = (_a, w.Left);
                Fling(w, _shard, paint, push * 1.5f, 4);
                Rebuild(w);
            }
            w.Active = null;
            w.Notches.Clear();
            return at;
        }

        void Shatter(Wound w, in CutPaint paint, Vector3 push)
        {
            _shard.Copy(w.Left);
            Fling(w, _shard, paint, push * 0.5f, 7);
        }

        /// <summary>
        /// Отколотое летит не плитой, а горстью кусков: слой раскалывается по самой длинной стороне, а то, что крупнее ладони, крошится до неё.
        /// </summary>
        void Fling(Wound w, CutMesh mesh, in CutPaint paint, Vector3 push, int most)
        {
            var parts = new List<CutMesh> { new CutMesh() };
            parts[0].Copy(mesh);
            for (int step = 0; parts.Count < most && step < most; step++)
            {
                int big = -1;
                float width = 0.16f / w.Record.Scale;
                float ax = 1f, ay = 0f, az = 0f;
                for (int i = 0; i < parts.Count; i++)
                    foreach (var (x, y, z) in Axes)
                    {
                        MeshCut.Extent(parts[i], x, y, z, out float min, out float max);
                        if (max - min <= width) continue;
                        width = max - min;
                        (big, ax, ay, az) = (i, x, y, z);
                    }
                if (big < 0) break;
                var plane = new CutPlane(ax + w.Rng.Range(-0.35f, 0.35f), ay + w.Rng.Range(-0.35f, 0.35f), az + w.Rng.Range(-0.35f, 0.35f), 0f);
                plane.D = plane.Distance(MeshCut.Center(parts[big]));
                CutMesh front = new CutMesh(), back = new CutMesh();
                MeshCut.Split(parts[big], plane, paint, front, back);
                if (front.IsEmpty || back.IsEmpty) break;
                parts[big] = front;
                parts.Add(back);
            }
            var whole = MeshCut.Center(mesh);
            var turn = Space3.FromMap(w.Record.YawDeg);
            foreach (var p in parts)
            {
                if (p.IsEmpty) continue;
                var c = MeshCut.Center(p);
                var pivot = new Vector3(c.X, c.Y, c.Z);
                var apart = turn * new Vector3(c.X - whole.X, 0f, c.Z - whole.Z);
                MeshCut.Extent(p, 0f, 1f, 0f, out float low, out float high);
                var view = Take();
                Fill(view, w, p, pivot);
                view.Transform.SetPositionAndRotation(ToWorld(w.Record, pivot), turn);
                float long1 = 0f;
                foreach (var (ax, ay, az) in Axes) { MeshCut.Extent(p, ax, ay, az, out float min, out float max); long1 = Mathf.Max(long1, max - min); }
                float size = Mathf.Min(1f, w.Rng.Range(w.Rock ? 0.17f : 0.2f, w.Rock ? 0.34f : 0.42f) / Mathf.Max(0.01f, long1 * w.Record.Scale));
                view.Transform.localScale = Vector3.one * (w.Record.Scale * size);
                float x = w.Rng.Range(-0.7f, 0.7f), z = w.Rng.Range(-0.7f, 0.7f), lift = w.Rng.Range(1.3f, 2.7f);
                _shards.Add(new Shard
                {
                    View = view, Velocity = push + (apart.sqrMagnitude > 1e-6f ? apart.normalized * 1.1f : Vector3.zero) + new Vector3(x, lift, z),
                    Axis = new Vector3(push.z + x, 0.2f, -push.x + z).normalized, Spin = w.Rng.Range(220f, 640f),
                    Floor = float.NaN, Rest = Mathf.Max(0.02f, (high - low) * 0.38f * w.Record.Scale * size)
                });
            }
        }
        static readonly (float, float, float)[] Axes = { (1f, 0f, 0f), (0f, 1f, 0f), (0f, 0f, 1f), (0.7071f, 0f, 0.7071f), (0.7071f, 0f, -0.7071f) };

        /// <summary>Пень истлел. Рядом с камерой он на глазах оседает в землю, вдали просто исчезает.</summary>
        public void Rot(EntityId id)
        {
            var w = Find(id);
            if (w == null)
            {
                _trees.Clear();
                _map.Nearby(_eye.ToMap(), Near, _trees, null);
                foreach (var t in _trees) if (t.Id.Key == id.Key) w = Make(t, false, HarvestState.Felled, 0f);
            }
            if (w == null) return;
            if (w.View == null) Show(w);
            w.Sink = 0f;
        }

        /// <summary>Габариты того, что осталось от камня, в осях модели: по ним стоит коллайдер.</summary>
        public Bounds? Shape(EntityId id)
        {
            var w = Find(id);
            if (w == null || w.Left == null) return null;
            MeshCut.Extent(w.Left, 1f, 0f, 0f, out float x0, out float x1);
            MeshCut.Extent(w.Left, 0f, 1f, 0f, out float y0, out float y1);
            MeshCut.Extent(w.Left, 0f, 0f, 1f, out float z0, out float z1);
            return new Bounds(new Vector3(x0 + x1, y0 + y1, z0 + z1) * 0.5f, new Vector3(x1 - x0, y1 - y0, z1 - z0));
        }

        // ---------------------------------------------------------------- кадр

        public void Tick(float dt, Vector3 eye)
        {
            _eye = eye;
            _wait -= dt;
            if (_wait <= 0f) { _wait = 0.7f; Wake(); }
            for (int i = _wounds.Count - 1; i >= 0; i--)
            {
                var w = _wounds[i];
                var at = w.Record.Position.ToWorld(w.Record.Elevation);
                float d = Vector3.Distance(at, eye);
                if (w.Sink >= 0f)
                {
                    w.Sink += dt / SinkTime;
                    if (w.Sink >= 1f || w.View == null) { Forget(w); continue; }
                    w.View.Transform.position = at + Vector3.down * (w.Bounds.max.y * w.Record.Scale * 1.05f * w.Sink * w.Sink);
                    continue;
                }
                if (w.View == null) { if (d < Near && w.Done > 0f) Show(w); continue; }
                if (d > Far) { Hide(w); continue; }
                if (w.Quiver > 1.6f) continue;
                w.Quiver += dt;
                Sway(w);
            }
            for (int i = _shards.Count - 1; i >= 0; i--) if (!Fly(_shards[i], dt)) { Release(_shards[i].View); _shards.RemoveAt(i); }
        }

        /// <summary>Дерево вздрагивает от удара: тонкое сильно и часто, толстое едва и медленно. Перед падением оно уже клонится к зарубке.</summary>
        static void Sway(Wound w)
        {
            if (w.Chunked || w.Active == null) return;
            float thick = Mathf.InverseLerp(0.2f, 0.7f, w.Radius), swing = Mathf.Lerp(1.5f, 0.4f, thick) * Mathf.Exp(-3.6f * w.Quiver) * Mathf.Sin(w.Quiver * Mathf.PI * 2f * Mathf.Lerp(3.2f, 1.7f, thick));
            float lean = 1.3f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, w.Done)) * Mathf.Min(1f, w.Quiver * 3f);
            w.View.Transform.rotation = Quaternion.AngleAxis(lean - swing, Vector3.Cross(Vector3.up, w.Active.Side.ToWorld(0f))) * Space3.FromMap(w.Record.YawDeg);
        }

        /// <summary>Осколок летит, один-два раза подскакивает, лежит и тает. false — всё, часть возвращается в запас.</summary>
        bool Fly(Shard s, float dt)
        {
            var t = s.View.Transform;
            s.Time += dt;
            if (s.Bounces < 3)
            {
                s.Velocity += Vector3.down * (Gravity * dt);
                var p = t.position + s.Velocity * dt;
                if (float.IsNaN(s.Floor) || s.Time % 0.25f < dt) s.Floor = Ground(p);
                if (p.y < s.Floor + s.Rest && s.Velocity.y < 0f)
                {
                    p.y = s.Floor + s.Rest;
                    s.Bounces++;
                    s.Velocity = new Vector3(s.Velocity.x * 0.5f, -s.Velocity.y * 0.28f, s.Velocity.z * 0.5f);
                    s.Spin *= 0.4f;
                    if (s.Bounces == 1) _fx.Chips(p, Vector3.up * 0.2f, Effects.Dust);
                }
                t.position = p;
                t.rotation = Quaternion.AngleAxis(s.Spin * dt, s.Axis) * t.rotation;
                if (s.Bounces >= 3) s.Time = 0f;
                return s.Time < 5f || s.Bounces >= 3;
            }
            float left = 1f - Mathf.InverseLerp(1.6f, 2.3f, s.Time);
            if (left <= 0f) return false;
            if (left < 1f) t.position += Vector3.down * (s.Rest * 2f * dt / 0.7f);
            return true;
        }

        float Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var hit, 8f, Layers.SolidMask, QueryTriggerInteraction.Ignore) ? hit.point.y : _map.Elevation(p.ToMap());

        /// <summary>Начатая до загрузки работа: зарубка появляется, как только герой оказывается рядом.</summary>
        void Wake()
        {
            if (_sleeping.Count == 0) return;
            _trees.Clear();
            _rocks.Clear();
            _map.Nearby(_eye.ToMap(), Near, _trees, _rocks);
            foreach (var t in _trees) if (_sleeping.Remove(t.Id.Key)) Get(t, false, -1f);
            foreach (var r in _rocks) if (_sleeping.Remove(r.Id.Key)) Get(r, true, -1f);
        }

        // ---------------------------------------------------------------- состояние

        Wound Find(EntityId id) { foreach (var w in _wounds) if (w.Record.Id.Key == id.Key) return w; return null; }

        /// <summary>share — доля работы, уже видная на объекте; меньше нуля — взять из партии.</summary>
        Wound Get(in VhmpRecord r, bool rock, float share)
        {
            var w = Find(r.Id);
            if (w != null && w.Sink < 0f) return w;
            if (w != null) Forget(w);
            float radius = rock ? MapData.RockRadius(_map.NameOf(r)) * r.Scale : _map.SpeciesOf(r).Trunk * r.Scale;
            var state = _session.Harvest.StateOf(r.Id);
            // Удар уже засчитан, и у срубленного дерева состояние успело смениться: что было до него, видно по доле.
            if (share < 0f) share = _session.Harvest.WorkDone(r.Id, rock, radius);
            else if (!rock) state = state == HarvestState.Removed ? HarvestState.Felled : _session.Harvest.WorkDone(r.Id, false, radius) > 0f ? state : HarvestState.Intact;
            return Make(r, rock, state, share);
        }

        Wound Make(in VhmpRecord r, bool rock, HarvestState state, float share)
        {
            var w = new Wound { Record = r, Rock = rock, State = state, Entry = _field.Entry(_map.NameOf(r)), Rng = Rng.For(_session.Seed, r.Id.ToString(), 0x51AB), Done = share };
            if (rock) { w.Radius = MapData.RockRadius(w.Entry.Name) * r.Scale; w.Ore = HarvestLedger.RockIron(_session.Seed, r.Id, Tool.Pickaxe) > 0; }
            else { var s = _map.SpeciesOf(r); w.Radius = s.Trunk * r.Scale; w.Cut = s.Cut; }
            _wounds.Add(w);
            if (w.Chunked)
            {
                w.Left = new CutMesh();
                w.Left.Copy(Source(w.Entry, rock ? "Body" : "Stump"));
                w.Volume = MeshCut.Volume(w.Left);
            }
            if (share <= 0.001f) return w;
            var side = Vec2.FromYaw(_session.Harvest.NotchYaw(r.Id));
            if (!w.Chunked)
            {
                var n = new Notch { Side = side, Share = share };
                n.Bark = Bark(w, side);
                w.Notches.Add(n);
                return w;
            }
            // Прежние осколки уже улетели: от камня сразу остаётся нужная часть.
            var local = Quaternion.Inverse(Space3.FromMap(r.YawDeg)) * side.ToWorld(0f);
            for (int i = 0; i < 3; i++)
            {
                MeshCut.Extent(w.Left, 0f, 1f, 0f, out _, out float top);
                if (!Carving.Face(w.Left, local.x, local.z, top * 0.62f, out var hit)) break;
                if (!Carving.Chip(w.Left, hit, local.x * 0.87f, 0.5f, local.z * 0.87f, w.Volume * Carving.Crumbs * share / 3f, ref w.Rng, rock ? w.Ore ? OreRock : FreshRock : WoodChunk, _shard, _a)) break;
                (w.Left, _a) = (_a, w.Left);
            }
            return w;
        }

        void Forget(Wound w)
        {
            if (w.View != null) Hide(w);
            _wounds.Remove(w);
        }

        void Show(Wound w)
        {
            w.View = Take();
            w.View.Transform.SetPositionAndRotation(w.Record.Position.ToWorld(w.Record.Elevation), Space3.FromMap(w.Record.YawDeg));
            w.View.Transform.localScale = Vector3.one * w.Record.Scale;
            Rebuild(w);
            Sway(w);
            _stream.Detach(w.Record.Id, true);
        }

        void Hide(Wound w)
        {
            Release(w.View);
            w.View = null;
            _stream.Detach(w.Record.Id, false);
        }

        void Rebuild(Wound w)
        {
            if (w.View == null) { if (Vector3.Distance(w.Record.Position.ToWorld(w.Record.Elevation), _eye) < Near) Show(w); return; }
            Fill(w.View, w, w.Chunked ? w.Left : Notched(w, Source(w.Entry, "Whole"), w.Cut), Vector3.zero);
            w.Bounds = w.View.Mesh.bounds;
        }

        void Fill(View view, Wound w, CutMesh mesh, Vector3 pivot)
        {
            var part = w.Entry.Part("Whole") ?? w.Entry.Part("Body");
            view.Renderer.sharedMaterials = Paint(part.Material, Upload(view.Mesh, mesh, pivot), w.Rock);
        }

        // ---------------------------------------------------------------- сетки

        static Vector3 ToWorld(in VhmpRecord r, Vector3 local) => r.Position.ToWorld(r.Elevation) + Space3.FromMap(r.YawDeg) * (local * r.Scale);

        View Take()
        {
            View v;
            if (_free.Count > 0) v = _free.Pop();
            else
            {
                v = new View { Mesh = new Mesh { name = "Рана" } };
                v.Mesh.MarkDynamic();
                v.Renderer = _root.MeshChild("Рана", v.Mesh, _wood, 0);
                v.Object = v.Renderer.gameObject;
                v.Transform = v.Object.transform;
            }
            v.Object.SetActive(true);
            return v;
        }

        void Release(View v)
        {
            v.Object.SetActive(false);
            v.Mesh.Clear();
            _free.Push(v);
        }

        /// <summary>Сетка модели в виде, который умеет резать ядро. Читается один раз на модель.</summary>
        CutMesh Source(ModelEntry entry, string role)
        {
            string key = entry.Name + "/" + role;
            if (_sources.TryGetValue(key, out var cut)) return cut;
            var mesh = entry.Part(role).Lods[0];
            cut = new CutMesh();
            mesh.GetVertices(_v);
            mesh.GetNormals(_n);
            mesh.GetUVs(0, _uv);
            // Торцы пня и ствола в модели уже есть: это клетки годовых колец в Forest_Atlas, у светлой и у тёмной коры своя.
            bool wood = role != "Body";
            for (int i = 0; i < _v.Count; i++)
                cut.Vertices.Add(new CutVertex { X = _v[i].x, Y = _v[i].y, Z = _v[i].z, NX = _n[i].x, NY = _n[i].y, NZ = _n[i].z, U = _uv[i].x, V = _uv[i].y, Fresh = wood && Rings(_uv[i]) });
            mesh.GetTriangles(_t, 0);
            cut.Triangles.AddRange(_t);
            return _sources[key] = cut;
        }

        static bool Rings(Vector2 uv) => uv.y > 0.505f && uv.y < 0.745f && (uv.x > 0.005f && uv.x < 0.245f || uv.x > 0.505f && uv.x < 0.745f);

        /// <summary>true — есть свежий срез: он идёт второй частью сетки, со своим материалом.</summary>
        bool Upload(Mesh mesh, CutMesh from, Vector3 pivot)
        {
            _v.Clear(); _n.Clear(); _uv.Clear(); _t.Clear(); _cut.Clear();
            foreach (var p in from.Vertices)
            {
                _v.Add(new Vector3(p.X - pivot.x, p.Y - pivot.y, p.Z - pivot.z));
                _n.Add(new Vector3(p.NX, p.NY, p.NZ));
                _uv.Add(new Vector2(p.U, p.V));
            }
            mesh.Clear();
            mesh.SetVertices(_v);
            mesh.SetNormals(_n);
            mesh.SetUVs(0, _uv);
            for (int i = 0; i < from.Triangles.Count; i += 3)
            {
                var into = from.Vertices[from.Triangles[i]].Fresh ? _cut : _t;
                for (int k = 0; k < 3; k++) into.Add(from.Triangles[i + k]);
            }
            bool fresh = _cut.Count > 0;
            mesh.subMeshCount = fresh ? 2 : 1;
            mesh.SetTriangles(_t, 0);
            if (fresh) mesh.SetTriangles(_cut, 1);
            mesh.RecalculateBounds();
            return fresh;
        }
    }
}
