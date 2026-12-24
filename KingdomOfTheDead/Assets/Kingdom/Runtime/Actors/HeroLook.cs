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
        readonly Renderer _bow, _string, _relaxedString, _crossbow, _arrow, _bolt;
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
            _bow = body.Find("Hero_Bow"); _string = body.Find("Hero_BowString"); _relaxedString = body.Find("Hero_BowStringRelaxed"); _crossbow = body.Find("Hero_Crossbow");
            _arrow = body.Find("Hero_Arrow"); _bolt = body.Find("Hero_Bolt");
            _body = body;
            _skin = body.Find("Hero_Body");
            _sword = body.Find("Hero_Sword");
            _axe = body.Find("Hero_Axe");
            _pickaxe = body.Find("Hero_Pickaxe");
            _stoneAxe = body.Find("Hero_StoneAxe");
            _stonePickaxe = body.Find("Hero_StonePickaxe");
            _shieldHand = body.Find("Hero_Shield");
            _shieldBack = body.Find("Hero_ShieldBack");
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
            _spine = body.Bone("Spine");
            _handLeft = body.Bone("Left_Hand");
            _handRight = body.Bone("Right_Hand");
            Player = new ClipPlayer(body.Animator,
                new[] { entry.Clip("Idle_relaxed"), entry.Clip("Walk"), entry.Clip("Jog"), entry.Clip("Sprint"), entry.Clip("Ride"), entry.Clip("Ride_Walk"), entry.Clip("Ride_Gallop") }, actions.ToArray(),
                upper.ToArray(), ClipPlayer.UpperBody(body.Animator.transform, body.Bone("Spine")));
        }

        readonly Transform _spine, _handLeft, _handRight;
        float _brace, _swing, _tilt;

        /// <summary>
        /// После анимации корпус доворачивается так, чтобы линия от правой ладони к левой, то есть сама стрела, смотрела туда, куда целятся:
        /// по сторонам и вверх-вниз. Ладони известны только теперь, поэтому поправка берётся с готовой позы. drawn — тетива уже у щеки.
        /// </summary>
        public void Brace(float dt, bool on, bool drawn, float yaw, float pitch, float rest)
        {
            _brace = Mathf.MoveTowards(_brace, on ? 1f : 0f, dt * (on ? 5f : 7f));
            if (_brace <= 0f || _spine == null || _handLeft == null || _handRight == null) return;
            if (drawn)
            {
                var arrow = _handLeft.position - _handRight.position;
                float swing = Angles.Delta(Mathf.Atan2(arrow.x, arrow.z) * Mathf.Rad2Deg, yaw);
                float rise = Mathf.Atan2(arrow.y, new Vector2(arrow.x, arrow.z).magnitude) * Mathf.Rad2Deg;
                float k = 1f - Mathf.Exp(-16f * dt);
                _swing = Mathf.Lerp(_swing, Mathf.Clamp(swing, -95f, 95f), k);
                _tilt = Mathf.Lerp(_tilt, Mathf.Clamp(pitch - rise, -60f, 60f), k);
            }
            else if (_brace < 1f) { _swing = rest; _tilt = pitch * .6f; }
            _spine.rotation = Quaternion.AngleAxis(-_tilt * _brace, Quaternion.Euler(0f, yaw, 0f) * Vector3.right) * Quaternion.AngleAxis(_swing * _brace, Vector3.up) * _spine.rotation;
        }

        TrailRenderer _trail;
        /// <summary>Место у острия: оттуда летят искры огненного меча.</summary>
        public Transform Tip { get; private set; }
        public bool Burning => _blade == ItemId.FireSword && _sword != null && _sword.enabled;
        /// <summary>След клинка: узкая светлая дуга за остриём.</summary>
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
            g.transform.localPosition = tip * 0.72f;
            Tip = g.transform;
            _trail = g.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = mist;
            _trail.time = 0.13f;
            _trail.minVertexDistance = 0.04f;
            _trail.widthMultiplier = Vector3.Distance(bone.TransformPoint(tip), bone.position) * 0.5f;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.25f));
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.97f, 0.88f), 0f), new GradientColorKey(new Color(0.85f, 0.9f, 1f), 1f) }, new[] { new GradientAlphaKey(0.42f, 0f), new GradientAlphaKey(0f, 1f) });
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

        public void Hold(ItemId tool, bool aiming = false, bool handsEmpty = false)
        {
            if (handsEmpty) tool = ItemId.None;
            bool axe = tool == ItemId.Axe, pickaxe = tool == ItemId.Pickaxe, stoneAxe = tool == ItemId.StoneAxe, stonePickaxe = tool == ItemId.StonePickaxe;
            // Топор и кирку держат двумя руками, щит в это время за спиной.
            bool both = axe || pickaxe || stoneAxe || stonePickaxe || ArmoryRules.Ranged(tool);
            Set(_bow, tool == ItemId.Bow); Set(_string, tool == ItemId.Bow && (aiming || _relaxedString == null)); Set(_relaxedString, tool == ItemId.Bow && !aiming); Set(_crossbow, tool == ItemId.Crossbow);
            Set(_arrow, aiming && tool == ItemId.Bow); Set(_bolt, aiming && tool == ItemId.Crossbow);
            Set(_sword, !both && !handsEmpty);
            Set(_fire, !both && !handsEmpty);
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
