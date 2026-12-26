using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Постройки игрока на сцене: появление, двери, дрожь от ударов, разрушение. Прочность и цены считает партия.</summary>
    public sealed class SettlementView
    {
        static readonly int Leaf = Shader.PropertyToID("_BaseColor");
        static readonly Color Sprout = new Color(0.86f, 1.12f, 0.62f), Lush = Color.white, Golden = new Color(1.55f, 1.28f, 0.6f);
        MaterialPropertyBlock _tint;
        sealed class View { public Building Building; public ModelView Model; public Transform Glow, Crops, BallistaTop, Raw, Done, Coals, Catch; public Renderer CropsSkin; public float Ripe, Tint, Turned, Flame, Sizzle; public Vector3 GlowAt; public float Grow, Shake, Health, Tilt; public int Level; public MeshRenderer Trim; public PlinthMesh[] Stones; public Transform Dress; public Heraldry.Set Set; public Renderer[] Cloths; public Transform[] Flags; }
        sealed class Ruin { public Transform Root; public float Time; }

        readonly GameContent _content;
        readonly GameMap _map;
        readonly GameSession _session;
        readonly Effects _effects;
        readonly Transform _root;
        readonly Dictionary<int, View> _views = new Dictionary<int, View>();
        readonly List<Ruin> _ruins = new List<Ruin>();
        float _wait;
        /// <summary>Куда дует ветер: по нему вытянуты все флаги.</summary>
        const float Wind = 35f;
        readonly SettlementTrim _trim = new SettlementTrim();
        readonly Heraldry _heraldry;
        readonly Torchlight _torches;
        /// <summary>Сукно знамён: награда за прошлые партии на этом телефоне.</summary>
        readonly Material _cloth;
        /// <summary>Идёт ли через эту дверь житель: он откроет её и закроет за собой. 0 — никто, 1 — с фасада, −1 — сзади.</summary>
        public System.Func<Building, int> Passing;

        public SettlementView(GameContent content, GameMap map, GameSession session, Effects effects, Transform parent)
        {
            _content = content; _map = map; _session = session; _effects = effects;
            _root = parent.Child("Поселение").transform;
            _heraldry = new Heraldry(_trim);
            _cloth = content.HonourBanners != null && content.HonourBanners.Length > 0 ? content.HonourBanners[Mathf.Min(Honour.Rank(GameSettings.Best), content.HonourBanners.Length - 1)] : content.Banner;
            _torches = new Torchlight(map, content, effects, _root);
            foreach (var b in session.Buildings) Add(b, 1f);
            session.BuildingAdded += b => { Add(b, 0f); _effects.Crumble(b.Position.ToWorld(b.Elevation), Effects.Dust, 0.6f + b.Footprint.Radius * 0.3f); };
            session.BuildingHurt += Hurt;
            session.BuildingRemoved += Remove;
            session.BuildingMoved += Move;
        }

        /// <summary>На новом месте постройка собирается заново: у хижины свой скат под крыльцом, у стен — свои коллайдеры.</summary>
        void Move(Building b, Obb was)
        {
            if (!_views.TryGetValue(b.Id, out var v)) return;
            _effects.Crumble(was.Center.ToWorld(b.Elevation), Effects.Dust, 0.6f + was.Radius * 0.3f);
            v.Model.Root.gameObject.SetActive(false);
            Object.Destroy(v.Model.Root.gameObject);
            Add(b, 0f);
        }

        void Add(Building b, float grown)
        {
            var t = _root.Child($"{b.Def.Name} {b.Id}").transform;
            t.SetPositionAndRotation(b.Position.ToWorld(b.Elevation), Space3.Facade(b.Yaw));
            var model = new ModelView(_content.Building(b.Def.Type, b.Level), t, Layers.Buildings);
            switch (b.Def.Type)
            {
                // По этим моделям ходят внутри или вплотную: стены точные.
                case BuildingType.Hut: case BuildingType.Storage: case BuildingType.Tower: case BuildingType.Gate: case BuildingType.Heart: case BuildingType.Stable:
                case BuildingType.Market: case BuildingType.Treasury: case BuildingType.CartYard:
                    model.AddMeshCollider("Body");
                    model.AddBoxCollider("Door");
                    // Под крыльцом хижины лежит скат: по ступеням поднимаются плавно, а не прыжками.
                    if (b.Def.Type == BuildingType.Hut) Doorstep.Create(t, "Скат", _map, b.Door, Vec2.FromYaw(b.Yaw), Doorstep.Width(model.Entry.Part("Door"), 1f), Layers.Buildings);
                    break;
                case BuildingType.Farm:
                    foreach (var piece in GardenPlot.Fence(b)) Solid(t, "Плетень", piece.Center, piece.Turn, piece.Size);
                    var floor = GardenPlot.Floor(b);
                    Solid(t, "Грядки", floor.Center, floor.Turn, floor.Size);
                    foreach (int end in new[] { -1, 1 }) if (GardenPlot.Ramp(_map, b, end, out var center, out var turn, out var size)) Solid(t, "Скат", center, turn, size);
                    break;
                case BuildingType.Camp:
                    foreach (var piece in CampYard.Solids(b)) Solid(t, "Снаряжение", piece.Center, piece.Turn, piece.Size);
                    var yard = CampYard.Floor(b);
                    Solid(t, "Площадка", yard.Center, yard.Turn, yard.Size);
                    foreach (var ramp in CampYard.Ramps(_map, b)) Solid(t, "Скат", ramp.Center, ramp.Turn, ramp.Size);
                    break;
                case BuildingType.Rug: break;
                default:
                    var box = t.gameObject.AddComponent<BoxCollider>();
                    t.gameObject.layer = Layers.Buildings;
                    float height = (b.Def.Type == BuildingType.StoneWall || b.Def.Type == BuildingType.Palisade && b.Level > 1) ? model.Entry.Bounds.max.y : b.Def.Height;
                    // Мебель не выходит под пол, остальное уходит в землю.
                    float under = b.Host != null ? 0f : 0.5f;
                    box.center = new Vector3(0f, (height - under) * 0.5f, 0f);
                    box.size = new Vector3(b.Def.Width, height + under, b.Def.Depth);
                    break;
            }
            // На фундаменте перепада уже нет.
            if (!_session.Buildings.Exists(o => o.Def.Type == BuildingType.Foundation && o != b && o.Footprint.Contains(b.Position))) Plinth.Create(t, _map, b, model.Entry, _content.Masonry);
            var v = new View { Building = b, Model = model, Grow = grown, Health = b.Health, Level = b.Level, Tilt = Lean(b), Stones = t.GetComponentsInChildren<PlinthMesh>() };
            v.BallistaTop = model.Renderer("AimTop")?.transform;
            var glow = model.Renderer("Glow");
            if (glow != null) { v.Glow = glow.transform; v.GlowAt = v.Glow.localPosition; }
            var crops = model.Renderer("Extra");
            if (crops != null) { v.Crops = crops.transform; v.CropsSkin = crops; v.Tint = -1f; v.Ripe = Garden.Grown(b); }
            v.Raw = model.Renderer("Raw")?.transform;
            v.Done = model.Renderer("Done")?.transform;
            v.Coals = model.Renderer("Coals")?.transform;
            v.Catch = model.Renderer("Catch")?.transform;
            AddTrim(v);
            _views[b.Id] = v;
            Pose(v);
        }

        static void Solid(Transform parent, string name, Vector3 center, Quaternion turn, Vector3 size)
        {
            var g = parent.Child(name);
            g.layer = Layers.Buildings;
            g.transform.SetPositionAndRotation(center, turn);
            g.AddComponent<BoxCollider>().size = size;
        }

        bool Lived(Building hut)
        {
            // Дома заселяются по порядку, примерно по трое.
            int left = _session.Folk.People.Count;
            foreach (var b in _session.Buildings)
            {
                if (b.Def.Type != BuildingType.Hut || !b.IsAlive) continue;
                if (left <= 0) return false;
                if (b == hut) return true;
                left -= 3;
            }
            return false;
        }

        /// <summary>Забор наклоняется вдоль склона: столбы стоят, а жерди идут за землёй.</summary>
        float Lean(Building b)
        {
            if (b.Def.Type != BuildingType.Fence) return 0f;
            var half = b.Footprint.Right * (b.Def.Width * 0.5f);
            return Mathf.Clamp(Mathf.Atan2(_map.Elevation(b.Position + half) - _map.Elevation(b.Position - half), b.Def.Width) * Mathf.Rad2Deg, -30f, 30f);
        }

        void AddTrim(View v)
        {
            Dress(v);
            if (v.Trim != null) { v.Trim.gameObject.SetActive(false); Object.Destroy(v.Trim.gameObject); v.Trim = null; }
            if (v.Building.Def.Type == BuildingType.Ballista) return;
            var mesh = _trim.For(v.Building, v.Model.Entry);
            if (mesh != null && _content.Masonry != null)
                v.Trim = v.Model.Root.MeshChild("Крепления", mesh, _content.Masonry, Layers.Buildings);
        }

        void Hurt(Building b)
        {
            if (!_views.TryGetValue(b.Id, out var v)) return;
            if (v.Level != b.Level)
            {
                // Wall upgrades have actual new meshes; other tiers keep original geometry and get visual reinforcements.
                if (GameContent.Tiered(b.Def.Type))
                {
                    v.Model.Root.gameObject.SetActive(false);
                    Object.Destroy(v.Model.Root.gameObject);
                    Add(b, 1f);
                    _effects.Crumble(b.Position.ToWorld(b.Elevation), Effects.Rock, 0.65f);
                    return;
                }
                v.Level = b.Level; AddTrim(v);
            }
            // Этим же событием партия сообщает о ремонте: тогда прочность выросла.
            if (b.Health < v.Health) v.Shake = 1f;
            else _effects.Clang(b.Position.ToWorld(b.Elevation + 1f));
            v.Health = b.Health;
        }

        /// <summary>Стяги, флаги и факелы по уровню постройки.</summary>
        void Dress(View v)
        {
            if (v.Dress != null) { v.Dress.gameObject.SetActive(false); Object.Destroy(v.Dress.gameObject); }
            v.Dress = null; v.Cloths = null; v.Flags = null;
            v.Set = _heraldry.For(v.Building);
            if (v.Set == null || _content.Banner == null || _content.Masonry == null) return;
            v.Dress = v.Model.Root.Child("Убранство").transform;
            var cloths = new List<Renderer>();
            var flags = new List<Transform>();
            if (v.Set.Frame != null) cloths.Add(v.Dress.MeshChild("Древки и скобы", v.Set.Frame, _content.Masonry, Layers.Buildings));
            int n = v.Building.Id;
            foreach (var c in v.Set.Cloths)
            {
                n++;
                var r = v.Dress.MeshChild(c.Flag ? "Флаг" : "Стяг", c.Flag ? _heraldry.Flag(n) : _heraldry.Banner(n), _cloth, Layers.Buildings);
                r.transform.localPosition = c.At;
                r.transform.localRotation = Quaternion.Euler(0f, c.Turn, 0f);
                r.transform.localScale = new Vector3(c.Width, c.Height, 1f);
                cloths.Add(r);
                if (c.Flag) flags.Add(r.transform);
            }
            v.Cloths = cloths.ToArray();
            v.Flags = flags.ToArray();
        }

        void Remove(Building b)
        {
            if (!_views.TryGetValue(b.Id, out var v)) return;
            _views.Remove(b.Id);
            foreach (var c in v.Model.Root.GetComponentsInChildren<Collider>()) c.enabled = false;
            for (int i = 0; i < 3; i++) _effects.Crumble(b.Footprint.Point(i - 1, 0f).ToWorld(b.Elevation + 0.4f), b.Def.Type == BuildingType.Heart ? Effects.Rock : Effects.Wood, 1f);
            _ruins.Add(new Ruin { Root = v.Model.Root });
        }

        public Vector3? HeartFire
        {
            get
            {
                var h = _session.Heart;
                return h != null ? h.Position.ToWorld(h.Elevation + 1.55f) : (Vector3?)null;
            }
        }

        /// <summary>Ближайший горящий факел поселения.</summary>
        public Vector3? Torch => _torches.Nearest;

        /// <summary>Ближайший горящий костёр и сила его огня: он светит на землю, людей и стены вокруг.</summary>
        public (Vector3 At, float Power) Bonfire(Vector3 from)
        {
            var best = (At: Vector3.zero, Power: 0f);
            float near = 32f * 32f;
            foreach (var v in _views.Values)
            {
                if (v.Coals == null || v.Grow < 1f || !Hearth.Lit(v.Building)) continue;
                float d = (v.Model.Root.position - from).sqrMagnitude;
                if (d >= near) continue;
                near = d;
                best = (v.Model.Root.position + Vector3.up * 0.75f, Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(Hearth.Fuel(v.Building) / 30f)));
            }
            return best;
        }

        public void Tick(float dt, Vector3 camera, LodProfile profile, float time)
        {
            _heraldry.Tick(dt, time, camera);
            _torches.Tick(dt, time, _session.Cycle.Daylight);
            foreach (var v in _views.Values)
            {
                if (v.BallistaTop != null)
                {
                    var b = v.Building;
                    float centre = b.Yaw + 180f;
                    float command = b.Turret ?? centre;
                    if (_session.HeroStation == b) command = _session.Hero.Yaw;
                    else foreach (var f in _session.Friends)
                    {
                        if (f.Alive && f.Shown.Has(Snap.Ballista) && Vec2.Distance(f.Position, _session.Anchor(b).Hold) < .7f)
                        { command = f.Shown.Yaw; break; }
                    }
                    var turn = Quaternion.Euler(0f, Angles.Delta(centre, SiegeRules.Aim(b, command)), 0f);
                    v.BallistaTop.localRotation = Quaternion.RotateTowards(v.BallistaTop.localRotation, turn, dt * 260f);
                }
                if (v.Model.HasDoor)
                {
                    int pass = Passing != null ? Passing(v.Building) : 0;
                    v.Model.MoveDoor(v.Building.DoorOpen || pass != 0, dt, v.Building.DoorOpen ? v.Building.DoorBack : pass > 0);
                }
                if (v.Grow < 1f || v.Shake > 0f)
                {
                    v.Grow = Mathf.Min(1f, v.Grow + dt / 0.4f);
                    v.Shake = Mathf.Max(0f, v.Shake - dt * 3.2f);
                    Pose(v);
                }
                if (v.Glow != null)
                {
                    v.Glow.localPosition = v.GlowAt + Vector3.up * Mathf.Sin(time * 1.4f) * 0.05f;
                    v.Glow.localRotation = Quaternion.Euler(0f, time * 26f % 360f, 0f);
                    if (Random.value < dt * 5f) _effects.Embers(v.Glow.position + Random.insideUnitSphere * 0.4f);
                }
                if (v.Coals != null) Hearthside(v, dt, camera);
                // В доме, где живут, топится печь: вечером и ночью сильнее.
                if (v.Building.Def.Type == BuildingType.Hut && v.Grow >= 1f && v.Model.Entry.Chimney != Vector3.zero && Random.value < dt * (_session.Cycle.Phase == DayPhase.Day ? 0.8f : 1.7f))
                {
                    var pipe = v.Model.Root.TransformPoint(v.Model.Entry.Chimney);
                    if ((pipe - camera).sqrMagnitude < 75f * 75f && Lived(v.Building)) _effects.Plume(pipe, _session.Climate.Wind);
                }
                if (v.Catch != null) Seen(v.Catch, v.Building.Storage.Count(ItemId.Food) > 0);
                if (v.Crops != null)
                {
                    // Всходы низкие и светлые, к зрелости грядка поднимается, раздаётся вширь и желтеет.
                    float grown = Garden.Grown(v.Building);
                    v.Ripe = Mathf.MoveTowards(v.Ripe, grown, dt * (grown < v.Ripe ? 1.6f : 0.35f));
                    v.Crops.localScale = new Vector3(1f, Mathf.Lerp(0.12f, 1f, v.Ripe), 1f);
                    if (Mathf.Abs(v.Ripe - v.Tint) > 0.015f)
                    {
                        v.Tint = v.Ripe;
                        _tint ??= new MaterialPropertyBlock();
                        _tint.SetColor(Leaf, v.Ripe < 0.75f ? Color.Lerp(Sprout, Lush, v.Ripe / 0.75f) : Color.Lerp(Lush, Golden, (v.Ripe - 0.75f) / 0.25f));
                        v.CropsSkin.SetPropertyBlock(_tint);
                    }
                }
            }
            for (int i = _ruins.Count - 1; i >= 0; i--)
            {
                var r = _ruins[i];
                r.Time += dt;
                r.Root.position += Vector3.down * dt * (0.6f + r.Time * 3f);
                r.Root.rotation *= Quaternion.Euler(9f * dt, 0f, 5f * dt);
                if (r.Time < 1.7f) continue;
                Object.Destroy(r.Root.gameObject);
                _ruins.RemoveAt(i);
            }
            _wait -= dt;
            if (_wait > 0f) return;
            _wait = 0.25f;
            _torches.Begin(_session.Cycle.Daylight);
            foreach (var v in _views.Values)
            {
                float d = Vector3.Distance(v.Model.Root.position, camera);
                bool near = d <= profile.BuildingFar;
                bool shadows = d < profile.ShadowDistance + 6f;
                v.Model.SetLod(!near ? -1 : d < profile.BuildingLod ? 0 : 1, shadows);
                foreach (var stone in v.Stones) stone.View.enabled = near;
                if (v.Dress != null)
                {
                    foreach (var r in v.Cloths)
                    {
                        r.enabled = near;
                        r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    // Все флаги смотрят по ветру, как бы ни стояла постройка.
                    if (near) foreach (var f in v.Flags) f.rotation = Quaternion.Euler(0f, Wind + Mathf.Sin(time * 0.35f) * 9f, 0f);
                    if (v.Grow >= 1f) foreach (var fire in v.Set.Torches) _torches.Offer(v.Model.Root.TransformPoint(fire.At), v.Model.Root.TransformDirection(fire.Out), camera);
                }
                if (v.Trim != null)
                {
                    v.Trim.enabled = near;
                    v.Trim.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            _torches.Settle();
        }

        static void Seen(Transform t, bool on) { if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on); }

        /// <summary>Костёр: мясо на вертеле, угли, пламя и дымок видны только тогда, когда они есть на самом деле.</summary>
        void Hearthside(View v, float dt, Vector3 camera)
        {
            var b = v.Building;
            bool lit = Hearth.Lit(b);
            Seen(v.Raw, Hearth.Raw(b) > 0);
            Seen(v.Done, Hearth.Ready(b) > 0);
            Seen(v.Coals, lit);
            if (Hearth.Cooking(b))
            {
                v.Turned = Mathf.Repeat(v.Turned + 46f * dt, 360f);
                v.Raw.localRotation = Quaternion.Euler(v.Turned, 0f, 0f);
                if (v.Done != null) v.Done.localRotation = v.Raw.localRotation;
                v.Sizzle -= dt;
                if (v.Sizzle <= 0f) { v.Sizzle = Random.Range(2.6f, 5f); _effects.Heard?.Invoke("Meat_Sizzle", v.Model.Root.position + Vector3.up * 0.9f, .45f); }
            }
            if (!lit || v.Grow < 1f) return;
            var at = v.Model.Root.position;
            float far = (at - camera).sqrMagnitude;
            if (far > 60f * 60f) return;
            // Издали огоньков меньше, но они крупнее: рисовать их всё равно некому считать.
            float rate = far < 20f * 20f ? 26f : 13f;
            // Последнее полено догорает низким пламенем.
            float strength = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(Hearth.Fuel(b) / 30f));
            for (v.Flame += dt * rate; v.Flame >= 1f; v.Flame--)
            {
                _effects.Flame(at + Vector3.up * 0.12f, strength, rate < 20f ? 1.35f : 1f);
                if (Random.value < 0.07f) _effects.Smoke(at + Vector3.up * 1.05f);
                if (Random.value < 0.09f) _effects.Spark(at + Vector3.up * 0.5f + Random.insideUnitSphere * 0.12f);
                if (Random.value < 0.035f) _effects.Ash(at + Vector3.up * 0.7f, _session.Cycle.Daylight);
            }
        }

        static void Pose(View v)
        {
            float k = Mathf.SmoothStep(0f, 1f, v.Grow), shake = v.Shake * v.Shake;
            var b = v.Building;
            v.Model.Root.localScale = new Vector3(1f, Mathf.Lerp(0.15f, 1f, k), 1f);
            v.Model.Root.SetPositionAndRotation(b.Position.ToWorld(b.Elevation),
                Space3.Facade(b.Yaw) * Quaternion.Euler(Mathf.Sin(v.Shake * 31f) * 1.6f * shake, 0f, Mathf.Sin(v.Shake * 23f) * 1.2f * shake - v.Tilt));
        }
    }
}
