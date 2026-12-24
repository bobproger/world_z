using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Одна телега на сцене: кузов наклоняется по земле, колёса крутятся по пройденному пути, груз виден снаружи.</summary>
    public sealed class WagonView
    {
        public readonly Transform Transform;
        readonly CartDef _def;
        readonly ModelView _view;
        readonly GameContent _content;
        readonly GameMap _map;
        readonly List<(Transform Wheel, float Radius)> _wheels = new List<(Transform, float)>();
        readonly Transform _shafts;
        readonly BoxCollider _box;
        Transform _load;
        string _shown = "";
        float _pitch, _roll, _shaft, _y;
        bool _placed, _visible = true;

        public WagonView(GameContent content, GameMap map, CartDef def, Transform parent, string name)
        {
            _content = content; _map = map; _def = def;
            Transform = parent.Child(name).transform;
            string model = def.Kind == CartKind.Small ? "KD_Cart_Small" : def.Kind == CartKind.Large ? "KD_Cart_Large" : "KD_Cart_People";
            _view = new ModelView(content.Realm(model), Transform, Layers.Creatures);
            foreach (var part in _view.Entry.Parts)
                if (part.Role.StartsWith("Wheel")) _wheels.Add((_view.Renderer(part.Role).transform, part.Pivot.y));
            _shafts = _view.Renderer("Shafts").transform;
            Transform.gameObject.layer = Layers.Creatures;
            _box = Transform.gameObject.AddComponent<BoxCollider>();
            _box.center = new Vector3(0f, 0.75f, 0f);
            _box.size = new Vector3(def.Width - 0.1f, 1.3f, def.Length - 0.1f);
        }

        /// <summary>at и yaw — середина кузова и куда смотрит перёд; horse — запряжена ли; rolled — путь колёс.</summary>
        public void Place(Vec2 at, float yaw, bool horse, float rolled, float dt)
        {
            Vec2 forward = Vec2.FromYaw(yaw), right = Vec2.FromYaw(yaw + 90f);
            float half = _def.Length * 0.4f, side = _def.Width * 0.45f;
            float front = _map.Elevation(at + forward * half), back = _map.Elevation(at - forward * half), l = _map.Elevation(at - right * side), r = _map.Elevation(at + right * side);
            float k = _placed ? 1f - Mathf.Exp(-9f * dt) : 1f;
            _pitch = Mathf.Lerp(_pitch, Mathf.Clamp(Mathf.Atan2(front - back, half * 2f) * Mathf.Rad2Deg, -24f, 24f), k);
            _roll = Mathf.Lerp(_roll, Mathf.Clamp(Mathf.Atan2(r - l, side * 2f) * Mathf.Rad2Deg, -18f, 18f), k);
            _y = Mathf.Lerp(_y, (front + back + l + r) * 0.25f, _placed ? 1f - Mathf.Exp(-16f * dt) : 1f);
            // Модель смотрит оглоблями назад по своим осям, поэтому подъём и крен берутся с обратным знаком.
            Transform.SetPositionAndRotation(at.ToWorld(_y), Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-_pitch, 0f, _roll) * Quaternion.Euler(0f, 180f, 0f));
            _placed = true;
            // Без лошади оглобли лежат на земле.
            _shaft = Mathf.MoveTowards(_shaft, horse ? 0f : 10.5f, 40f * dt);
            _shafts.localRotation = Quaternion.Euler(-_shaft, 0f, 0f);
            foreach (var (wheel, radius) in _wheels) wheel.localRotation = Quaternion.Euler(-(rolled / radius * Mathf.Rad2Deg) % 360f, 0f, 0f);
        }

        /// <summary>Место на телеге в мире: вправо, вверх и вперёд от середины.</summary>
        public Vector3 Point(float right, float up, float forward) => Transform.TransformPoint(new Vector3(-right, up, -forward));

        /// <summary>Чем занят кузов: вид груза по самой тяжёлой вещи, половина или с верхом.</summary>
        public void Load(ItemId item, float fill)
        {
            string kind = item == ItemId.None || fill <= 0f || _def.Seats > 0 ? "" : item == ItemId.Wood ? "Wood" : item == ItemId.Stone ? "Stone" : item == ItemId.Iron ? "Iron" :
                item == ItemId.Food || item == ItemId.RawMeat || item == ItemId.Water ? "Food" : "Goods";
            string want = kind == "" ? "" : "KD_Load_" + kind + (fill > 0.45f ? "_Full" : "_Half");
            if (want == _shown) return;
            _shown = want;
            if (_load != null) { Object.Destroy(_load.gameObject); _load = null; }
            if (want == "") return;
            var part = _content.Realm(want).Part("Body");
            bool small = _def.Kind == CartKind.Small;
            var r = Transform.MeshChild("Груз", part.Lods[0], part.Material, Layers.Creatures);
            r.enabled = _visible;
            _load = r.transform;
            _load.localPosition = small ? new Vector3(0f, 0.79f, 0.05f) : new Vector3(0f, 0.88f, 0.1f);
            _load.localScale = small ? new Vector3(0.88f, 0.9f, 0.8f) : new Vector3(1.15f, 1.1f, 1.12f);
        }

        public void Detail(float distance, LodProfile profile)
        {
            _visible = distance < profile.BuildingFar;
            bool shadows = distance < profile.ShadowDistance;
            _view.SetLod(!_visible ? -1 : distance < profile.BuildingLod ? 0 : 1, shadows);
            if (_load != null && _load.TryGetComponent<Renderer>(out var r)) { r.enabled = _visible; r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off; }
        }

        public void Remove() { Transform.gameObject.SetActive(false); Object.Destroy(Transform.gameObject); }
    }

    /// <summary>Телеги поселения и караваны торговцев на сцене.</summary>
    public sealed class Wagons
    {
        /// <summary>Караван: лошадь, телега и торговец на козлах, а на стоянке — рядом с товаром.</summary>
        sealed class Train
        {
            public Caravan Caravan;
            public Transform Horse;
            public CharacterBody Body;
            public ClipPlayer Player;
            public WagonView Wagon;
            public Townsman Driver;
            public float Phase, Idle, Speed, Pitch;
            public int Beat;
        }

        readonly GameContent _content;
        readonly GameMap _map;
        readonly GameSession _s;
        readonly Transform _root;
        readonly Horses _horses;
        readonly Dictionary<Cart, WagonView> _carts = new Dictionary<Cart, WagonView>();
        readonly Dictionary<Caravan, Train> _trains = new Dictionary<Caravan, Train>();
        readonly List<Caravan> _gone = new List<Caravan>();
        float _wait;
        /// <summary>Копыта и колёса каравана: где стучит.</summary>
        public System.Action<string, Vector3, float> Heard;

        public Wagons(GameContent content, GameMap map, GameSession session, Horses horses, Transform parent)
        {
            _content = content; _map = map; _s = session; _horses = horses;
            _root = parent.Child("Телеги").transform;
            foreach (var c in session.Carts.All) Add(c);
            session.Carts.Added += Add;
            session.Carts.Removed += c => { if (_carts.TryGetValue(c, out var v)) { v.Remove(); _carts.Remove(c); } };
        }

        void Add(Cart c) { if (!_carts.ContainsKey(c)) _carts[c] = new WagonView(_content, _map, c.Def, _root, c.Def.Name + " " + c.Id); }

        public WagonView Of(Cart c) => c != null && _carts.TryGetValue(c, out var v) ? v : null;
        public int Trains => _trains.Count;

        /// <summary>Лошадь и торговец каравана живут вместе со всеми, до того как Unity посчитает позы.</summary>
        public void Tick(float dt)
        {
            foreach (var t in _trains.Values)
            {
                var c = t.Caravan;
                t.Speed = Mathf.MoveTowards(t.Speed, c.Trading ? 0f : Mathf.Min(c.Speed, 3f), 2.5f * dt);
                float walk = Mathf.Clamp01(t.Speed / 0.5f);
                t.Phase = Mathf.Repeat(t.Phase + SteedMotion.Cycles(SteedGait.Walk, t.Speed) * dt, 1f);
                t.Idle = Mathf.Repeat(t.Idle + dt / 2.7f, 1f);
                t.Player.Move(0, 1f - walk, t.Idle);
                t.Player.Move(1, walk, t.Phase);
                if (c.Trading && !t.Player.Playing) t.Player.Play(_content.Horse.Clip("Eating"), 0.4f);
                else if (!c.Trading && t.Player.Playing) t.Player.Stop(0.3f);
                if (t.Player.Playing && t.Player.Time >= _content.Horse.Clip("Eating").length - 0.05f) t.Player.Time = 0f;
                t.Player.Tick(dt);
                t.Driver.Tick(dt, 0f, c.Trading && Vec2.Distance(c.Trader, _s.Hero.Position) < 4f);
                int beat = (int)(t.Phase * 4f);
                if (beat != t.Beat && t.Speed > 0.3f) Heard?.Invoke("Hoof_Walk", t.Horse.position, 0.3f);
                t.Beat = beat;
            }
        }

        /// <summary>После коней и до людей: телега стоит точно за своим конём в этом кадре, а люди сидят на её скамьях.</summary>
        public void Show(float dt, Vector3 camera, LodProfile profile)
        {
            foreach (var kv in _carts)
            {
                var c = kv.Key;
                var at = c.Position;
                if (c.Horse != null) at = _horses.All[c.Horse.Index].Transform.position.ToMap() - Vec2.FromYaw(c.Yaw) * c.Def.Reach;
                kv.Value.Place(at, c.Yaw, c.Horse != null, c.Rolled, dt);
            }
            foreach (var c in _s.Realms.Caravans) if (c.Placed && !_trains.ContainsKey(c) && Vec2.Distance(c.Position, _s.Hero.Position) < 170f) { _trains[c] = Make(c); break; }
            _gone.Clear();
            foreach (var kv in _trains)
            {
                if (!_s.Realms.Caravans.Contains(kv.Key) || Vec2.Distance(kv.Key.Position, _s.Hero.Position) > 200f) { _gone.Add(kv.Key); continue; }
                Drive(kv.Value, dt, camera, profile);
            }
            foreach (var c in _gone) { var t = _trains[c]; t.Player.Dispose(); t.Driver.Remove(); t.Wagon.Remove(); Object.Destroy(t.Horse.gameObject); _trains.Remove(c); }
            _wait -= dt;
            if (_wait > 0f) return;
            _wait = 0.25f;
            foreach (var kv in _carts)
            {
                var c = kv.Key;
                float slots = 0f;
                for (int i = 0; i < c.Cargo.SlotCount; i++) if (!c.Cargo[i].IsEmpty) slots++;
                kv.Value.Load(c.Bulk, Mathf.Max(c.Weight / c.Def.Room, slots / c.Cargo.SlotCount));
                kv.Value.Detail(Vector3.Distance(kv.Value.Transform.position, camera), profile);
            }
            foreach (var t in _trains.Values)
            {
                var c = t.Caravan;
                var most = ItemId.None;
                float kg = 0f;
                foreach (var g in c.Goods) { float w = Items.Weight(g.Key) * g.Value; if (w > kg) { kg = w; most = g.Key; } }
                t.Wagon.Load(most, c.Goods.Count == 0 ? 0f : c.Goods.Count > 1 ? 0.7f : 0.4f);
                float d = Vector3.Distance(t.Wagon.Transform.position, camera);
                t.Wagon.Detail(d, profile);
                if (!t.Body.ArtLod(true, d, profile)) t.Body.Lod(true, d > (profile == LodProfile.Low ? 9f : 16f));
                var mode = d < profile.ShadowDistance ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                foreach (var r in t.Body.Renderers) r.shadowCastingMode = mode;
            }
        }

        Train Make(Caravan c)
        {
            var t = new Train { Caravan = c, Horse = _root.Child("Конь торговца").transform };
            // У Стальгарда вороные, у Златополья соловые. Выбираем весь набор слотов до создания тела:
            // для V4 коня нельзя заменять только первый материал во всех рендерах.
            var entry = SteedActor.Coat(_content, c.From.Index == 0 ? 2 : 4);
            t.Body = new CharacterBody(entry, t.Horse);
            t.Body.Renderers.AddRange(t.Body.Graft(_content.Harness.Model, _ => _content.Harness.MeshMaterials[0]));
            t.Player = new ClipPlayer(t.Body.Animator, new[] { entry.Clip("Idle"), entry.Clip("Walk") }, new[] { entry.Clip("Eating") });
            var body = t.Horse.gameObject.AddComponent<CapsuleCollider>();
            t.Horse.gameObject.layer = Layers.Creatures;
            body.direction = 2; body.radius = 0.32f; body.height = 2.1f; body.center = new Vector3(0f, 1.1f, 0f);
            t.Wagon = new WagonView(_content, _map, CartDef.All[0], _root, "Телега торговца");
            t.Driver = new Townsman(_content, c.From.Index == 0 ? "Trader_North" : "Trader_Gold", c.Id, _root);
            return t;
        }

        void Drive(Train t, float dt, Vector3 camera, LodProfile profile)
        {
            var c = t.Caravan;
            Vec2 forward = Vec2.FromYaw(c.Yaw);
            float front = _map.Elevation(c.Position + forward * 0.7f), back = _map.Elevation(c.Position - forward * 0.7f);
            t.Pitch = Mathf.Lerp(t.Pitch, Mathf.Clamp(Mathf.Atan2(front - back, 1.4f) * Mathf.Rad2Deg, -22f, 22f), 1f - Mathf.Exp(-9f * dt));
            t.Horse.SetPositionAndRotation(c.Position.ToWorld((front + back) * 0.5f), Quaternion.Euler(-t.Pitch, c.Yaw, 0f));
            t.Wagon.Place(c.Wagon, c.WagonYaw, true, c.Rolled, dt);
            if (c.Trading)
            {
                float near = Vec2.Distance(c.Trader, _s.Hero.Position);
                t.Driver.Place(c.Trader.ToWorld(_map.Elevation(c.Trader)), near < 4f ? (_s.Hero.Position - c.Trader).Yaw : c.WagonYaw + 90f, dt, 200f);
            }
            else
            {
                // На козлах, лицом вперёд.
                t.Driver.Sit(t.Wagon.Point(0f, 1.163f, 0.965f), t.Wagon.Transform.rotation * Quaternion.Euler(0f, 180f, 0f));
            }
            t.Driver.Show(Vector3.Distance(t.Driver.Transform.position, camera), profile);
        }

        public void Dispose() { foreach (var t in _trains.Values) { t.Player.Dispose(); t.Driver.Dispose(); } _trains.Clear(); }
    }
}
