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
