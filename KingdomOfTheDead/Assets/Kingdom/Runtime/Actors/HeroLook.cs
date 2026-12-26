using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Снаряжение и клипы рыцаря. У своего героя и у героя друга они одни и те же, поэтому номер клипа значит на обоих телефонах одно.</summary>
    public sealed class HeroLook
    {
        public const int RideStand = 4, RideWalk = 5, RideGallop = 6;
        public readonly ClipPlayer Player;
        readonly Dictionary<string, AnimationClip> _armory = new Dictionary<string, AnimationClip>();
        readonly int _climbAction, _descendAction;
        readonly Archery _archery;
        ItemId _tool;
        bool _full;
        readonly CharacterBody _body;
        readonly Renderer _skin;
        ItemId _blade, _armor;
        bool _iron;
        readonly GameContent _content;
        /// <summary>Лезвие огненного меча и драконьи наплечники: появляются вместе с этими вещами.</summary>
        Renderer _fire;
        List<Renderer> _scales;
        Mesh _steel;
        Material _plain;
        readonly Renderer _sword, _axe, _pickaxe, _stoneAxe, _stonePickaxe, _shieldHand, _shieldBack;

        public HeroLook(GameContent content, CharacterBody body)
        {
            var entry = content.Hero;
            _content = content;
            // Лук и арбалет из файла героя нарисованы кистью вместе с телом и держатся неверно: их место заняли настоящие.
            foreach (string old in new[] { "Hero_Bow", "Hero_BowString", "Hero_BowStringRelaxed", "Hero_Crossbow", "Hero_Arrow", "Hero_Bolt" }) Set(body.Find(old), false);
            _archery = Archery.Try(content, body);
            _body = body;
            _skin = body.Find("Hero_Body");
            _cloak = new Cloak(_skin, body.Pivot.GetInstanceID() % 97 * 0.37f);
            _sword = body.Find("Hero_Sword");
            _axe = body.Find("Hero_Axe");
            _pickaxe = body.Find("Hero_Pickaxe");
            _stoneAxe = body.Find("Hero_StoneAxe");
            _stonePickaxe = body.Find("Hero_StonePickaxe");
            Belt();
            _shieldHand = body.Find("Hero_Shield");
            _shieldBack = body.Find("Hero_ShieldBack");
            // За спиной щит висит на ремне вплотную, а не на вытянутых рукоятях.
            if (_shieldBack != null) _shieldBack.transform.position += body.Pivot.forward * 0.075f;
            var actions = new List<AnimationClip>();
            foreach (var a in HeroAttack.All) actions.Add(entry.Clip(a.Clip));
            foreach (string name in new[] { "Jump_Up", "Leap_Left", "Leap_Right", "Action_pick_up_from_a_table", "Action_interact", "Mount_Left", "Mount_Right", "Shield_Hit_Front", "Shield_Hit_Left", "Shield_Hit_Right", "Shield_Hit_Back" })
                actions.Add(entry.Clip(name));
            foreach (var w in WorkStroke.All) if (!actions.Contains(entry.Clip(w.Clip))) actions.Add(entry.Clip(w.Clip));
            foreach (string name in new[] { "Bow_Charge", "Bow_Aim", "Bow_Release", "Crossbow_Charge", "Crossbow_Aim", "Crossbow_Release", "Ballista_Charge", "Ballista_Aim", "Ballista_Release", "Tower_Climb", "Tower_Descend" })
                foreach (var c in entry.Clips) if (c != null && (c.name == name || c.name.EndsWith("|" + name, System.StringComparison.Ordinal))) { _armory.Add(name, c); actions.Add(c);
                    if (name == "Tower_Climb") _climbAction = actions.Count;
                    if (name == "Tower_Descend") _descendAction = actions.Count;
                    break; }
            var upper = new List<AnimationClip> { entry.Clip("Shield_Hit_Front"), entry.Clip("Ride_Slash_Left"), entry.Clip("Ride_Slash_Right") };
            foreach (var item in new[] { ItemId.Bow, ItemId.Crossbow })
            {
                var carry = ArmoryClip(item, "Charge");
                if (carry != null) upper.Add(carry);
            }
            // Новые клипы только в конец: номера прежних знают телефоны друзей.
            foreach (var item in new[] { ItemId.Bow, ItemId.Crossbow })
                foreach (string phase in new[] { "Aim", "Release" })
                    if (ArmoryClip(item, phase) is AnimationClip more) upper.Add(more);
            Player = new ClipPlayer(body.Animator,
                new[] { entry.Clip("Idle_relaxed"), entry.Clip("Walk"), entry.Clip("Jog"), entry.Clip("Sprint"), entry.Clip("Ride"), entry.Clip("Ride_Walk"), entry.Clip("Ride_Gallop") }, actions.ToArray(),
                upper.ToArray(), ClipPlayer.UpperBody(body.Animator.transform, body.Bone("Spine")));
        }

        /// <summary>
        /// После анимации: оружие ложится в ладони, а руки и плечи доворачиваются туда, куда смотрит крестик.
        /// draw — натяжение 0…1, loosed — тетива уже спущена, busy — правая рука занята другим.
        /// </summary>
        public void Arms(float dt, bool on, bool loosed, bool busy, float draw, float yaw, float pitch)
        {
            _cloak.Tick(dt, _body.Pivot.position);
            _archery?.Pose(dt, new Archery.Order { Weapon = ArmoryRules.Ranged(_tool) ? _tool : ItemId.None, On = on, Loosed = loosed, Busy = busy, Slung = _full, Draw = draw, Yaw = yaw, Pitch = pitch });
        }

        readonly Cloak _cloak;

        /// <summary>Упал: стойки нет, оружие остаётся в кисти.</summary>
        public void Limp() => _archery?.Limp(ArmoryRules.Ranged(_tool) && !_full ? _tool : ItemId.None);

        /// <summary>Откуда сейчас вылетит стрела.</summary>
        public Vector3? Muzzle => _archery?.Muzzle;

        /// <summary>Натянута ли тетива на экране друга: по сети приходит только номер клипа и его время.</summary>
        public float Pull(int upper, float time, out bool loosed)
        {
            loosed = false;
            foreach (var item in new[] { ItemId.Bow, ItemId.Crossbow })
            {
                if (Player.UpperClip(upper) is not { } clip) return 0f;
                if (clip == ArmoryClip(item, "Charge")) return Mathf.Clamp01(time / Mathf.Max(.01f, clip.length));
                if (clip == ArmoryClip(item, "Aim")) return 1f;
                if (clip == ArmoryClip(item, "Release")) { loosed = true; return 0f; }
            }
            return 0f;
        }

        TrailRenderer _trail;
        /// <summary>Место у острия: оттуда летят искры огненного меча.</summary>
        public Transform Tip { get; private set; }
        public bool Burning => _blade == ItemId.FireSword && _sword != null && _sword.enabled;
        /// <summary>След клинка: тонкий, едва заметный отблеск за остриём. Камера близко, широкая лента смотрелась бы бумажной.</summary>
        public void Trail(Material mist)
        {
            var hand = _sword;
            if (hand == null) return;
            Transform bone = hand.transform;
            Bounds box;
            var toBone = Matrix4x4.identity;
            if (hand is SkinnedMeshRenderer skin)
            {
                box = skin.sharedMesh.bounds;
                int index = System.Array.FindIndex(skin.bones, b => b != null && b.name == "Right_Hand");
                if (index < 0) return;
                bone = skin.bones[index];
                toBone = skin.sharedMesh.bindposes[index];
            }
            else box = hand.GetComponent<MeshFilter>().sharedMesh.bounds;
            // Клинок — самая длинная сторона меча, остриё — дальний от ладони конец.
            var e = box.extents;
            var along = e.x > e.y && e.x > e.z ? Vector3.right * e.x : e.y > e.z ? Vector3.up * e.y : Vector3.forward * e.z;
            Vector3 a = toBone.MultiplyPoint3x4(box.center + along), b2 = toBone.MultiplyPoint3x4(box.center - along);
            var tip = a.sqrMagnitude > b2.sqrMagnitude ? a : b2;
            var g = bone.Child("След клинка");
            g.transform.localPosition = tip * 0.9f;
            Tip = g.transform;
            _trail = g.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = mist;
            _trail.time = 0.09f;
            _trail.minVertexDistance = 0.02f;
            _trail.widthMultiplier = 0.055f;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.25f));
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.97f, 0.88f), 0f), new GradientColorKey(new Color(0.85f, 0.9f, 1f), 1f) }, new[] { new GradientAlphaKey(0.2f, 0f), new GradientAlphaKey(0f, 1f) });
            _trail.colorGradient = fade;
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail.receiveShadows = false;
            _trail.emitting = false;
        }

        public void Slash(bool on) { if (_trail != null && _trail.emitting != on) _trail.emitting = on; }

        public AnimationClip ArmoryClip(ItemId id, string phase, bool ballista = false)
        {
            if (ballista && _armory.TryGetValue("Ballista_" + phase, out var siege)) return siege;
            return _armory.TryGetValue(ArmoryRules.Prefix(id) + phase, out var clip) ? clip : null;
        }

        public AnimationClip StationClip(bool up) => _armory.TryGetValue(up ? "Tower_Climb" : "Tower_Descend", out var clip) ? clip : null;

        public bool IsStationAction(int act) => act > 0 && (act == _climbAction || act == _descendAction);

        /// <summary>Доспех, меч и щит из сумки видны на герое: сделал — и сразу в них.</summary>
        public void Wear(Inventory bag)
        {
            var blade = Gear.Blade(bag, out _);
            var armor = Gear.Armor(bag, out _);
            bool iron = Gear.Shield(bag);
            if (blade == _blade && armor == _armor && iron == _iron) return;
            _blade = blade; _armor = armor; _iron = iron;
            Texture2D Look(string name) => name == null ? null : Resources.Load<Texture2D>("KingdomLook/" + name);
            _body.Dress(_skin, Color.white, Look(armor == ItemId.DragonArmor ? "Hero_Dragon" : armor == ItemId.Plate ? "Hero_Plate" : armor == ItemId.Mail ? "Hero_Mail" : armor == ItemId.Gambeson ? "Hero_Gambeson" : null), Look(armor == ItemId.Plate || armor == ItemId.DragonArmor ? "Hero_Plate_Metal" : null));
            _body.Dress(_sword, blade == ItemId.KnightSword ? new Color(1.75f, 1.42f, .82f) : blade == ItemId.SteelSword ? new Color(1.4f, 1.55f, 1.75f) : Color.white);
            Forge(blade == ItemId.FireSword);
            if (_belt != null)
            {
                _belt.GetComponent<MeshFilter>().sharedMesh = _sword.GetComponent<MeshFilter>().sharedMesh;
                _belt.sharedMaterial = _sword.sharedMaterial;
                var shine = new MaterialPropertyBlock();
                _sword.GetPropertyBlock(shine);
                _belt.SetPropertyBlock(shine);
            }
            bool scales = armor == ItemId.DragonArmor;
            if (scales && _scales == null) _scales = _body.Graft(_content.DragonParts.Model, _ => _content.Treasures);
            if (_scales != null) foreach (var r in _scales) r.enabled = scales;
            var shield = Look(iron ? "Shield_Iron" : null);
            _body.Dress(_shieldHand, Color.white, shield);
            _body.Dress(_shieldBack, Color.white, shield);
        }

        /// <summary>Огненный меч сделан в осях обычного, поэтому в руке меняется только сетка.</summary>
        void Forge(bool fire)
        {
            if (_sword == null || !_sword.TryGetComponent<MeshFilter>(out var filter) || fire == (_fire != null && _fire.gameObject.activeSelf)) return;
            if (_fire == null)
            {
                _steel = filter.sharedMesh;
                _plain = _sword.sharedMaterial;
                foreach (var part in _content.FireSword.GetComponentsInChildren<MeshFilter>(true))
                    if (part.name.StartsWith("Glow")) _fire = _sword.transform.MeshChild("Пламя", part.sharedMesh, _content.FireGlow, Layers.Creatures);
                    else _blazing = part.sharedMesh;
            }
            filter.sharedMesh = fire ? _blazing : _steel;
            _sword.sharedMaterial = fire ? _content.Treasures : _plain;
            _fire.gameObject.SetActive(fire);
        }
        Mesh _blazing;

        MeshRenderer _belt;
        /// <summary>Где сейчас меч: в руке, на поясе или нигде. Для проверок.</summary>
        public string Sword => _sword != null && _sword.enabled && _sword.gameObject.activeInHierarchy ? "в руке" : _belt != null && _belt.enabled ? "на поясе" : "нет";
        /// <summary>Тот же меч на поясе слева: виден, пока руки заняты поводом, луком, топором или лестницей. Клинок никогда не пропадает с героя.</summary>
        void Belt()
        {
            var hips = _body.Bone("Hips");
            if (_sword == null || hips == null) return;
            if (!_sword.TryGetComponent<MeshFilter>(out var blank)) return;
            var mesh = blank.sharedMesh;
            var hand = _body.Bone("Right_Hand");
            var grip = hand != null ? _sword.transform.InverseTransformPoint(hand.position) : Vector3.zero;
            var e = mesh.bounds.extents;
            var along = e.x > e.y && e.x > e.z ? Vector3.right * e.x : e.y > e.z ? Vector3.up * e.y : Vector3.forward * e.z;
            Vector3 a = mesh.bounds.center + along, b2 = mesh.bounds.center - along, tip = (a - grip).sqrMagnitude > (b2 - grip).sqrMagnitude ? a : b2;
            var pivot = _body.Pivot;
            var g = hips.Child("Меч на поясе");
            g.layer = _sword.gameObject.layer;
            g.transform.localScale = Vector3.one;
            float size = _sword.transform.lossyScale.x / g.transform.lossyScale.x;
            g.transform.localScale = Vector3.one * size;
            var blade = pivot.up * -0.72f - pivot.forward * 0.62f - pivot.right * 0.2f;
            g.transform.rotation = Quaternion.FromToRotation(tip - grip, blade);
            g.transform.position = hips.position - pivot.right * 0.19f + pivot.up * 0.07f + pivot.forward * 0.1f - g.transform.TransformVector(grip);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            _belt = g.AddComponent<MeshRenderer>();
            _belt.sharedMaterials = _sword.sharedMaterials;
            _belt.enabled = false;
        }

        /// <summary>saddle — герой на коне: меч в правой руке, повод в левой, щит за спиной.</summary>
        public void Hold(ItemId tool, bool handsEmpty = false, bool saddle = false)
        {
            _tool = tool;
            _full = handsEmpty;
            if (handsEmpty) tool = ItemId.None;
            bool axe = tool == ItemId.Axe, pickaxe = tool == ItemId.Pickaxe, stoneAxe = tool == ItemId.StoneAxe, stonePickaxe = tool == ItemId.StonePickaxe;
            // Топор и кирку держат двумя руками, щит в это время за спиной.
            bool both = axe || pickaxe || stoneAxe || stonePickaxe || ArmoryRules.Ranged(tool);
            bool drawn = saddle || !both && !handsEmpty;
            Set(_sword, drawn);
            Set(_fire, drawn);
            Set(_belt, !drawn);
            Set(_axe, axe);
            Set(_pickaxe, pickaxe);
            Set(_stoneAxe, stoneAxe);
            Set(_stonePickaxe, stonePickaxe);
            Set(_shieldHand, !both && !handsEmpty);
            Set(_shieldBack, both || handsEmpty);
        }

        static void Set(Renderer r, bool on) { if (r != null && r.enabled != on) r.enabled = on; }
    }
}
