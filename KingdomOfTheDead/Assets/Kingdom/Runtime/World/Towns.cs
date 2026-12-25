using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Города соседних королевств на сцене. Раскладку знает ядро, здесь модели: стены каждой стороны слиты в один кусок,
    /// чтобы телефон не рисовал их по одной, замок — с настоящим залом внутри, у мельницы крутятся крылья.
    /// </summary>
    public sealed class Towns
    {
        sealed class Piece { public TownPiece Data; public ModelView View; public CastleHallLayer Hall; public PublicRoomLayer Room; public StockDisplay Stock; public Vector3 Center; public bool High; public CityWellMotion Well; }
        // One sample stall per city; renderer references are resolved once at city creation.
        sealed class StockDisplay
        {
            readonly Renderer _l0, _l1, _r0, _r1;
            public StockDisplay(ModelView view) {
                _l0 = view.Renderer("LeftLow"); _l1 = view.Renderer("LeftAdd");
                _r0 = view.Renderer("RightLow"); _r1 = view.Renderer("RightAdd");
            }
            public void Set(Realm realm, bool near, bool networkGuest) {
                bool north = realm != null && realm.Def.Key == "North";
                int l = near && realm != null ? realm.DisplayStock(north ? ItemId.Iron : ItemId.Food, networkGuest) : 0;
                int r = near && realm != null ? realm.DisplayStock(north ? ItemId.Stone : ItemId.Cloth, networkGuest) : 0;
                State(_l0, l >= 1); State(_l1, l >= 2); State(_r0, r >= 1); State(_r1, r >= 2);
            }
            static void State(Renderer r, bool show) { if (r != null && r.enabled != show) r.enabled = show; }
        }

        sealed class Side { public Mesh[] Lods; public MeshFilter Filter; public MeshRenderer Renderer; public Vector3 Center; public int Lod = -1; }
        /// <summary>Вещи одного двора с одной картинкой: одна сетка на каждую подробность.</summary>
        sealed class Yard { public Mesh[] Lods; public MeshFilter Filter; public MeshRenderer Renderer; public Vector3 Center; public float Reach; public bool Trees; public int Lod = -2; }
        sealed class City
        {
            public Town Town;
            public GameObject Root;
            public readonly List<Piece> Pieces = new List<Piece>();
            public readonly List<Side> Walls = new List<Side>();
            public readonly List<Yard> Yards = new List<Yard>();
            public readonly List<CityWellMotion> Wells = new List<CityWellMotion>();
            public Transform Sails;
            public readonly List<Transform> Cloths = new List<Transform>();
            public Vector3? Chimney, Forge;
            public float Smoke, Hammer = 3f;
            /// <summary>Трубы жилых домов.</summary>
            public readonly List<Vector3> Stoves = new List<Vector3>();
            public Barnyard Yard;
            public List<BeastActor> Hens;
            // The fourth existing faction standard stands in the guard court, not in the gate passage.
            public Renderer WarnPennon, BattlePennon;
            public Vector3 PennonPoint;
        }

        readonly List<City> _cities = new List<City>();
        float _wind;
        /// <summary>Не зависит от загрузки моделей или LOD; только проверенные координаты и ID.</summary>
        public readonly CityLivingLayout Living;
        /// <summary>Огни города: площадь, ворота, зал замка. Ночью у ближайшего горит свет.</summary>
        public readonly List<Vector3> Lamps = new List<Vector3>();
        float _wait;
        Vec2? _interactingHero;
        readonly GameContent _content;
        readonly GameMap _map;
        /// <summary>Звук города: молот в кузнице, куры во дворе.</summary>
        public System.Action<string, Vector3, float> Heard;

        /// <summary>Вытоптанное и вымощенное в городах.</summary>
        public readonly List<System.Func<Vec2, float>> Worn = new List<System.Func<Vec2, float>>();

        public static string Prefix(Town t) => t.Key == "Gold" ? "KD_Gold_" : "KD_North_";

        public Towns(GameContent content, GameMap map, Transform parent)
        {
            Living = new CityLivingLayout(map.Towns);
            foreach (var town in map.Towns)
            {
                var city = Raise(content, town, parent);
                Worn.Add(TownPaving.Lay(town, map, city.Root.transform, town.Key == "Gold" ? content.PavingGold : content.PavingNorth, content.TownEarth));
                city.Yard = new Barnyard(town);
                _cities.Add(city);
            }
            _content = content; _map = map;
        }

        City Raise(GameContent content, Town town, Transform parent)
        {
            var city = new City { Town = town, Root = parent.Child("Город " + town.Key) };
            var root = city.Root.transform;
            string prefix = Prefix(town);
            ModelEntry wall = content.Realm(prefix + "Wall"), tower = content.Realm(prefix + "Tower");
            var group = new List<(ModelEntry Model, TownPiece Piece)>();
            int stalls = 0, banners = 0;
            var yards = new Dictionary<string, List<TownPiece>>();
            foreach (var p in town.Pieces)
            {
                if (p.Model == "Wall" || p.Model == "Tower")
                {
                    group.Add((p.Model == "Wall" ? wall : tower, p));
                    foreach (var b in p.Solid) Box(root, b, town.Elevation, p.Model == "Wall" ? 6f : 11f);
                    if (p.Model == "Tower") { city.Walls.Add(Merge(group, town, root)); group.Clear(); }
                    continue;
                }
                bool rowan = p.Model == "KD_CL_CourtRowan";
                if ((rowan ? "StreamAlder" : TownYards.Name(p)) is string item)
                {
                    if (!yards.TryGetValue(p.Id, out var things)) yards[p.Id] = things = new List<TownPiece>();
                    // Рябина комплекта рядом с живыми деревьями выглядит бумажной: на её месте растёт такая же ольха, как в лесу.
                    things.Add(rowan ? new TownPiece(TownYards.Prefix + item, p.At, p.Yaw, p.Solid, p.Id) : p);
                    foreach (var b in p.Solid) Box(root, b, town.Elevation, TownYards.Height(item) - 0.5f);
                    continue;
                }
                if (CityLivingLayout.IsPiece(p.Model))
                {
                    RaiseLiving(city, content, p);
                    continue;
                }
                var t = root.Child(p.Model).transform;
                t.SetPositionAndRotation(p.At.ToWorld(town.Elevation), Space3.Facade(p.Yaw));
                bool supply = p.Model == "Stall" && stalls++ == 2;
                var view = new ModelView(content.Realm(prefix + (supply ? "SupplyStall" : p.Model)), t, Layers.Static);
                StockDisplay stock = supply ? new StockDisplay(view) : null;
                stock?.Set(null, false, false);
                if (p.Model != "Banner") view.AddMeshCollider("Body");
                // Ворота города и замка днём и ночью распахнуты внутрь.
                foreach (var (leaf, turn) in new[] { ("Gate_L", -96f), ("Gate_R", 96f), ("Door_L", -92f), ("Door_R", 92f) })
                    if (view.Renderer(leaf) is Renderer r) { r.transform.localRotation = Quaternion.Euler(0f, turn, 0f); view.AddBoxCollider(leaf); }
                if (view.Renderer("Sails") is Renderer sails) city.Sails = sails.transform;
                if (view.Renderer("Cloth") is Renderer cloth) city.Cloths.Add(cloth.transform);
                if (p.Model == "Works" && town.Key != "Gold") { city.Chimney = t.TransformPoint(new Vector3(3.19f, 7.03f, 0.02f)); city.Forge = t.TransformPoint(new Vector3(3.19f, 1.42f, -1.14f)); }
                if (Stove(prefix + p.Model) is Vector3 stove) city.Stoves.Add(t.TransformPoint(stove));
                CastleHallLayer hall = null;
                if (p.Model == "Keep" && content.HallLayers != null && content.HallLayers.Length == 4)
                {
                    int k = town.Key == "Gold" ? 2 : 0;
                    hall = CastleHallLayer.Attach(t, town.Key, content.HallLayers[k], content.HallLayers[k + 1], content.HallMaterial, content.HallFrame(k), content.HallFrame(k+1));
                }
                PublicRoomLayer room=null;
                if(PublicVenueLayout.IsPublic(p.Id)) {
                    // Native southern leaf is fixed OPEN under its original hinge. Keep Town.Solid and nav in that same state.
                    if(p.Id==PublicVenueLayout.FactorsId && view.Renderer("Door") is Renderer originalDoor) {
                        originalDoor.transform.localRotation=Quaternion.Euler(0f,-92f,0f);
                        view.AddBoxCollider("Door");
                    }
                    room=PublicRoomLayer.Attach(t,p.Id,content.PublicRoomLayers,content.HallMaterial,content.PublicRoomFrames);
                }
                city.Pieces.Add(new Piece { Data = p, View = view, Hall = hall, Room = room, Stock = stock, Center = t.TransformPoint(view.Entry.Bounds.center), High = p.Model == "Keep" || p.Model == "Gatehouse" || p.Model == "Works" });
                if (p.Model == "Banner" && ++banners == 4) {
                    var signals = new ModelView(content.Realm(prefix + "WatchPennons"), t, Layers.Static);
                    city.WarnPennon = signals.Renderer("Warning"); city.BattlePennon = signals.Renderer("Battle");
                    city.WarnPennon.enabled = city.BattlePennon.enabled = false;
                    city.WarnPennon.shadowCastingMode = city.BattlePennon.shadowCastingMode = ShadowCastingMode.Off;
                    city.PennonPoint = p.At.ToWorld(town.Elevation + 3.5f);
                }
                if (p.Model == "Keep") Lamps.Add(p.At.ToWorld(town.Elevation + 2.6f));
            }
            foreach (var things in yards.Values) RaiseYard(city, content, things);
            Lamps.Add(town.Square.ToWorld(town.Elevation + 2.8f));
            Lamps.Add(town.Gate.ToWorld(town.Elevation + 2.8f));
            Lamps.Add(town.Street[1].ToWorld(town.Elevation + 2.8f));
            city.Root.SetActive(false);
            return city;
        }

        /// <summary>Верх трубы в осях модели; у остальных домов трубы нет.</summary>
        static Vector3? Stove(string model) => model switch
        {
            "KD_North_House_A" => new Vector3(-2.3f, 7.05f, 1.3f),
            "KD_North_House_B" => new Vector3(2.35f, 7.05f, 1.35f),
            "KD_Gold_House_A" => new Vector3(2f, 7.05f, 1.5f),
            "KD_Gold_Trade" => new Vector3(2.5f, 7.05f, 2.15f),
            _ => null
        };

        void Live(City c, float dt, Vector3 camera, Effects effects)
        {
            // Куры есть только рядом: вдали их всё равно не разглядеть.
            bool near = Vector2.Distance(new Vector2(camera.x, camera.z), new Vector2(c.Town.Center.X, c.Town.Center.Z)) < Town.Radius + 12f;
            if (!near) { if (c.Hens != null) { foreach (var h in c.Hens) h.Dispose(); foreach (var h in c.Hens) Object.Destroy(h.Transform.gameObject); c.Hens = null; } return; }
            if (c.Hens == null)
            {
                c.Hens = new List<BeastActor>();
                foreach (var hen in c.Yard.Hens) { var actor = new BeastActor(_content, BeastKind.Hen, c.Root.transform, _map); actor.Take(hen); c.Hens.Add(actor); }
            }
            c.Yard.Tick(dt, _interactingHero ?? new Vec2(1e6f, 1e6f));
            foreach (var h in c.Hens)
            {
                bool shown = (h.Transform.position - camera).sqrMagnitude < 45f * 45f;
                if (h.Transform.gameObject.activeSelf != shown) { if (shown) h.Take(h.Beast); else h.Transform.gameObject.SetActive(false); }
                if (!shown) continue;
                h.Tick(dt, _map, camera);
                h.Voice -= dt;
                if (h.Voice > 0f) continue;
                h.Voice = Random.Range(5f, 14f);
                if ((h.Transform.position - camera).sqrMagnitude < 14f * 14f) Heard?.Invoke(h.Beast.State == BeastState.Flee ? "Hen_Alarm" : "Hen_Cluck", h.Chest, 0.45f);
            }
            if (c.Forge is Vector3 forge && (forge - camera).sqrMagnitude < 38f * 38f)
            {
                c.Hammer -= dt;
                // Кузнец бьёт по три-четыре раза и переводит дух.
                if (c.Hammer <= 0f) { Heard?.Invoke("Hammer", forge, 0.55f); c.Hammer = Random.value < 0.28f ? Random.Range(4f, 9f) : Random.Range(0.62f, 0.8f); }
            }
        }

        /// <summary>Где сейчас первая курица города: для съёмки протокола.</summary>
        public Vector3? AnyHen(Town town) { foreach (var c in _cities) if (c.Town == town && c.Hens != null && c.Hens.Count > 0) return c.Hens[0].Transform.position; return null; }

        static void RaiseYard(City city, GameContent content, List<TownPiece> things)
        {
            var middle = new Vec2(0f, 0f);
            foreach (var p in things) middle += p.At * (1f / things.Count);
            var center = middle.ToWorld(city.Town.Elevation);
            var groups = new Dictionary<Material, List<(ModelPart Part, Matrix4x4 At, bool Tree)>>();
            float reach = 0f;
            foreach (var p in things)
            {
                string name = TownYards.Name(p);
                ModelEntry model = null;
                foreach (var m in CityLivingLayout.IsPiece(name) ? content.Realms : content.Models) if (m.Name == name) { model = m; break; }
                if (model == null) throw new KeyNotFoundException("Нет вещи двора " + name);
                reach = Mathf.Max(reach, Vec2.Distance(p.At, middle) + 1.5f);
                var at = Matrix4x4.TRS(p.At.ToWorld(city.Town.Elevation) - center, Space3.Facade(p.Yaw), Vector3.one * TownYards.Scale(name));
                foreach (var part in model.Parts)
                {
                    if (part.Role == "Whole" && model.Part("Fell") != null) continue;
                    if (!groups.TryGetValue(part.Material, out var list)) groups[part.Material] = list = new List<(ModelPart, Matrix4x4, bool)>();
                    list.Add((part, at * Matrix4x4.Translate(part.Pivot), TownYards.IsTree(name)));
                }
            }
            foreach (var g in groups)
            {
                bool trees = g.Value[0].Tree;
                // Мелочь двора вблизи берёт среднюю подробность: полная видна только в упор, а памяти просит втрое.
                var yard = new Yard { Center = center, Reach = reach, Trees = trees, Lods = new Mesh[trees ? 3 : 2] };
                for (int lod = 0; lod < yard.Lods.Length; lod++)
                {
                    var parts = new CombineInstance[g.Value.Count];
                    int count = 0;
                    for (int i = 0; i < parts.Length; i++)
                    {
                        var mesh = g.Value[i].Part.Lod(trees ? lod : lod + 1);
                        parts[i] = new CombineInstance { mesh = mesh, transform = g.Value[i].At };
                        count += mesh.vertexCount;
                    }
                    var whole = yard.Lods[lod] = new Mesh { name = "Двор " + lod };
                    if (count > 65000) whole.indexFormat = IndexFormat.UInt32;
                    whole.CombineMeshes(parts, true, true);
                    whole.UploadMeshData(true);
                }
                yard.Renderer = city.Root.transform.MeshChild(trees ? "Деревья двора" : "Двор", yard.Lods[yard.Lods.Length - 1], g.Key, Layers.Static);
                yard.Renderer.transform.position = center;
                yard.Filter = yard.Renderer.GetComponent<MeshFilter>();
                city.Yards.Add(yard);
            }
        }

        void RaiseLiving(City city, GameContent content, TownPiece p)
        {
            var root = city.Root.transform;
            var t = root.Child(p.Id).transform;
            t.SetPositionAndRotation(p.At.ToWorld(city.Town.Elevation), Space3.Facade(p.Yaw));
            var view = new ModelView(content.Realm(p.Model), t, Layers.Static);
            // Keep all box colliders independent of render LOD; do not block an entire roof or arch span.
            for (int i = 0; i < p.Solid.Length; i++)
            {
                var b = p.Solid[i];
                float h = CityLivingLayout.Height(p.Model, i);
                var collider = t.Child("Solid_" + i);
                collider.layer = Layers.Static;
                collider.transform.SetPositionAndRotation(b.Center.ToWorld(city.Town.Elevation + h * 0.5f), Quaternion.Euler(0f, b.Yaw, 0f));
                collider.AddComponent<BoxCollider>().size = new Vector3(b.HalfWidth * 2f, h, b.HalfDepth * 2f);
            }
            var piece = new Piece { Data = p, View = view, Center = t.TransformPoint(view.Entry.Bounds.center) };
            if (p.Model == "KD_CL_WaterCourtWell")
                foreach (var spot in Living.Spots)
                    if (spot.Id == p.Id + "/At_DrawWater" && spot.Town == city.Town)
                    {
                        piece.Well = new CityWellMotion(spot.Id, spot.Approach, view);
                        city.Wells.Add(piece.Well);
                        break;
                    }
            city.Pieces.Add(piece);
        }

        /// <summary>Show the authored well cycle only after a validated, confirmed draw from this exact ID.
        /// This method does not validate inventory, trade, network messages or interaction authority.</summary>
        public bool ShowDrawWater(string stableId)
        {
            if (string.IsNullOrEmpty(stableId)) return false;
            foreach (var city in _cities)
                foreach (var well in city.Wells)
                    if (well.StableId == stableId) return well.Start(_interactingHero);
            return false;
        }

        static Side Merge(List<(ModelEntry Model, TownPiece Piece)> group, Town town, Transform root)
        {
            var middle = new Vec2(0f, 0f);
            foreach (var g in group) middle += g.Piece.At * (1f / group.Count);
            var center = middle.ToWorld(town.Elevation);
            var side = new Side { Lods = new Mesh[3], Center = center + Vector3.up * 4f };
            for (int lod = 0; lod < 3; lod++)
            {
                var parts = new CombineInstance[group.Count];
                for (int i = 0; i < parts.Length; i++)
                    parts[i] = new CombineInstance { mesh = group[i].Model.Part("Body").Lod(lod), transform = Matrix4x4.TRS(group[i].Piece.At.ToWorld(town.Elevation) - center, Space3.Facade(group[i].Piece.Yaw), Vector3.one) };
                var mesh = side.Lods[lod] = new Mesh { name = "Стена " + lod };
                mesh.CombineMeshes(parts, true, true);
                mesh.UploadMeshData(true);
            }
            side.Renderer = root.MeshChild("Стена", side.Lods[2], group[0].Model.Part("Body").Material, Layers.Static);
            side.Renderer.transform.position = center;
            side.Filter = side.Renderer.GetComponent<MeshFilter>();
            return side;
        }

        static void Box(Transform root, Obb b, float ground, float height)
        {
            var g = root.Child("Преграда");
            g.layer = Layers.Static;
            g.transform.SetPositionAndRotation(b.Center.ToWorld(ground + height * 0.5f - 0.5f), Quaternion.Euler(0f, b.Yaw, 0f));
            g.AddComponent<BoxCollider>().size = new Vector3(b.HalfWidth * 2f, height + 1f, b.HalfDepth * 2f);
        }

        public void Tick(float dt, Vector3 camera, LodProfile profile, float time, Effects effects, GameSession session = null)
        {
            _interactingHero = session == null ? (Vec2?)null : session.Hero.Position;
            _wind = session == null ? 0f : session.Climate.Wind;
            foreach (var city in _cities)
                foreach (var well in city.Wells) well.Tick(dt, _interactingHero);
            foreach (var c in _cities)
            {
                if (c.Root == null || !c.Root.activeSelf) continue;
                if (c.Sails != null) c.Sails.localRotation = Quaternion.Euler(0f, 0f, time * 14f % 360f);
                for (int i = 0; i < c.Cloths.Count; i++) c.Cloths[i].localRotation = Quaternion.Euler(Mathf.Sin(time * 1.3f + i * 1.7f) * 3.5f, Mathf.Sin(time * 0.8f + i) * 5f, 0f);
                Live(c, dt, camera, effects);
                // Дымит одна труба за раз, по кругу: частиц немного, а курятся все.
                if (c.Stoves.Count > 0 && Random.value < dt * (profile == LodProfile.Low ? 0.9f : 1.7f) * c.Stoves.Count) { var stove = c.Stoves[Random.Range(0, c.Stoves.Count)]; if ((stove - camera).sqrMagnitude < 95f * 95f) effects.Plume(stove, _wind); }
                if (c.Chimney == null || (c.Chimney.Value - camera).sqrMagnitude > 90f * 90f) continue;
                c.Smoke += dt * 2.2f;
                if (c.Smoke < 1f) continue;
                c.Smoke -= 1f;
                effects.Plume(c.Chimney.Value, _wind);
                if ((c.Forge.Value - camera).sqrMagnitude < 40f * 40f) effects.Flame(c.Forge.Value, 0.7f, 1f);
            }
            _wait -= dt;
            if (_wait > 0f) return;
            _wait = 0.25f;
            float far = profile.Land + 40f;
            foreach (var c in _cities)
            {
                if (c.Root == null) continue;
                float d = Vector2.Distance(new Vector2(camera.x, camera.z), new Vector2(c.Town.Center.X, c.Town.Center.Z));
                bool on = d < far + Town.Radius;
                if (c.Root.activeSelf != on)
                {
                    if (!on) foreach (var well in c.Wells) well.Lod(-1);
                    c.Root.SetActive(on);
                    if (on) Physics.SyncTransforms();
                }
                if (!on) continue;
                foreach (var p in c.Pieces)
                {
                    float q = Vector3.Distance(p.Center, camera), size = p.High ? 14f : 5f;
                    if (CityLivingLayout.IsPiece(p.Data.Model))
                    {
                        bool large = p.Data.Model == "KD_CL_CourtRowan" || p.Data.Model.EndsWith("GuildArch");
                        float near = Mathf.Min(20f, profile.BuildingLod);
                        float middle = Mathf.Min(42f, near * 2.3f);
                        float cutoff = Mathf.Min(large ? 75f : 60f, profile.BuildingFar);
                        int lod = q > cutoff ? -1 : q < near ? 0 : q < middle ? 1 : 2;
                        p.Well?.Lod(lod);
                        p.View.SetLod(lod, q < Mathf.Min(profile.ShadowDistance, 28f));
                        continue;
                    }
                    int level = q > (p.High ? far : profile.BuildingFar) ? -1 : q < profile.BuildingLod + size ? 0 : q < profile.BuildingLod * 2.6f + size ? 1 : 2;
                    p.View.SetLod(level, q < profile.ShadowDistance + size);
                    if (p.Hall != null) p.Hall.SetKeepLod(level);
                    if (p.Room != null) p.Room.SetLod(level);
                    if (p.Stock != null) p.Stock.Set(session?.Realms.Get(c.Town.Key == "Gold" ? 1 : 0), level >= 0 && q < Mathf.Min(24f, profile.BuildingLod + 5f), session?.Owner != null);
                }

                foreach (var y in c.Yards)
                {
                    float q = Mathf.Max(0f, Vector3.Distance(y.Center, camera) - y.Reach);
                    int lod = q > (y.Trees ? far : Mathf.Min(60f, profile.BuildingFar)) ? -1 : q < (y.Trees ? 16f : 13f) ? 0 : q < 38f || !y.Trees ? 1 : 2;
                    var cast = q < Mathf.Min(profile.ShadowDistance, y.Trees ? 40f : 20f) ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    if (y.Renderer.shadowCastingMode != cast) y.Renderer.shadowCastingMode = cast;
                    if (lod == y.Lod) continue;
                    y.Lod = lod;
                    y.Renderer.enabled = lod >= 0;
                    if (lod >= 0) y.Filter.sharedMesh = y.Lods[lod];
                }

                if (c.WarnPennon != null) {
                    bool near = (c.PennonPoint - camera).sqrMagnitude < 55f * 55f;
                    var news = near ? HeartWatch.Read(session) : HeartWatchState.NoWord;
                    bool first = news == HeartWatchState.Warned || news == HeartWatchState.UnderAttack;
                    bool second = news == HeartWatchState.UnderAttack;
                    if (c.WarnPennon.enabled != first) c.WarnPennon.enabled = first;
                    if (c.BattlePennon.enabled != second) c.BattlePennon.enabled = second;
                }
                foreach (var s in c.Walls)
                {
                    float q = Vector3.Distance(s.Center, camera);
                    int lod = q > far ? -1 : q < profile.BuildingLod + 12f ? 0 : q < profile.BuildingLod * 2.6f + 12f ? 1 : 2;
                    s.Renderer.shadowCastingMode = q < profile.ShadowDistance + 16f ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    if (lod == s.Lod) continue;
                    s.Lod = lod;
                    s.Renderer.enabled = lod >= 0;
                    if (lod >= 0) s.Filter.sharedMesh = s.Lods[lod];
                }
            }
        }

        public Vector3? Lamp(Vec2 p, float range)
        {
            Vector3? best = null;
            foreach (var l in Lamps) { float d = Vec2.Distance(l.ToMap(), p); if (d < range) { range = d; best = l; } }
            return best;
        }

        public void AddNavSources(List<NavMeshBuildSource> sources, Bounds area)
        {
            foreach (var c in _cities)
            {
                if (new Vector2(area.center.x - c.Town.Center.X, area.center.z - c.Town.Center.Z).magnitude > area.extents.x * 1.5f + Town.Radius) continue;
                // Static furnishings must remain obstacles in this city, even if the camera switched to a distant LOD.
                foreach (var placed in c.Pieces)
                {
                    if (placed.Hall == null) continue;
                    var boxes = placed.Hall.FurnitureObstacles;
                    for (int i = 0; i < boxes.Count; i++)
                    {
                        var box = boxes[i];
                        if (box == null) continue;
                        var center = box.transform.TransformPoint(box.center);
                        var scale = box.transform.lossyScale;
                        float radius = Vector3.Scale(box.size, scale).magnitude * .5f;
                        if (Mathf.Abs(center.x - area.center.x) > area.extents.x + radius || Mathf.Abs(center.z - area.center.z) > area.extents.z + radius) continue;
                        sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = box.size,
                            area = NavWorld.Blocked, transform = box.transform.localToWorldMatrix * Matrix4x4.Translate(box.center) });
                    }
                }
                foreach (var p in c.Town.Pieces)
                    foreach (var b in p.Solid)
                        if (area.Contains(new Vector3(b.Center.X, area.center.y, b.Center.Z)))
                            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(b.HalfWidth * 2f, 5f, b.HalfDepth * 2f), area = NavWorld.Blocked, transform = Matrix4x4.TRS(b.Center.ToWorld(c.Town.Elevation + 1.5f), Quaternion.Euler(0f, b.Yaw, 0f), Vector3.one) });
            }
        }
    }
}
