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
        readonly Renderer _sword, _axe, _pickaxe, _stoneAxe, _stonePickaxe, _shieldHand, _shieldBack;

        public HeroLook(CharacterEntry entry, CharacterBody body)
        {
            _bow = body.Find("Hero_Bow"); _string = body.Find("Hero_BowString"); _relaxedString = body.Find("Hero_BowStringRelaxed"); _crossbow = body.Find("Hero_Crossbow");
            _arrow = body.Find("Hero_Arrow"); _bolt = body.Find("Hero_Bolt");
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
            Player = new ClipPlayer(body.Animator,
                new[] { entry.Clip("Idle_relaxed"), entry.Clip("Walk"), entry.Clip("Jog"), entry.Clip("Sprint"), entry.Clip("Ride"), entry.Clip("Ride_Walk"), entry.Clip("Ride_Gallop") }, actions.ToArray(),
                upper.ToArray(), ClipPlayer.UpperBody(body.Animator.transform, body.Bone("Spine")));
        }

        TrailRenderer _trail;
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

        public void Hold(ItemId tool, bool aiming = false, bool handsEmpty = false)
        {
            if (handsEmpty) tool = ItemId.None;
            bool axe = tool == ItemId.Axe, pickaxe = tool == ItemId.Pickaxe, stoneAxe = tool == ItemId.StoneAxe, stonePickaxe = tool == ItemId.StonePickaxe;
            // Топор и кирку держат двумя руками, щит в это время за спиной.
            bool both = axe || pickaxe || stoneAxe || stonePickaxe || ArmoryRules.Ranged(tool);
            Set(_bow, tool == ItemId.Bow); Set(_string, tool == ItemId.Bow && (aiming || _relaxedString == null)); Set(_relaxedString, tool == ItemId.Bow && !aiming); Set(_crossbow, tool == ItemId.Crossbow);
            Set(_arrow, aiming && tool == ItemId.Bow); Set(_bolt, aiming && tool == ItemId.Crossbow);
            Set(_sword, !both && !handsEmpty);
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
