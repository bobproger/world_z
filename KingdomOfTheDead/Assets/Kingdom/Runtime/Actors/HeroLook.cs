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
        readonly Renderer _sword, _axe, _pickaxe, _stoneAxe, _stonePickaxe, _shieldHand, _shieldBack;

        public HeroLook(CharacterEntry entry, CharacterBody body)
        {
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
            Player = new ClipPlayer(body.Animator,
                new[] { entry.Clip("Idle_relaxed"), entry.Clip("Walk"), entry.Clip("Jog"), entry.Clip("Sprint"), entry.Clip("Ride"), entry.Clip("Ride_Walk"), entry.Clip("Ride_Gallop") }, actions.ToArray(),
                new[] { entry.Clip("Shield_Hit_Front"), entry.Clip("Ride_Slash_Left"), entry.Clip("Ride_Slash_Right") }, ClipPlayer.UpperBody(body.Animator.transform, body.Bone("Spine")));
        }

        public void Hold(ItemId tool)
        {
            bool axe = tool == ItemId.Axe, pickaxe = tool == ItemId.Pickaxe, stoneAxe = tool == ItemId.StoneAxe, stonePickaxe = tool == ItemId.StonePickaxe;
            // Топор и кирку держат двумя руками, щит в это время за спиной.
            bool both = axe || pickaxe || stoneAxe || stonePickaxe;
            Set(_sword, !both);
            Set(_axe, axe);
            Set(_pickaxe, pickaxe);
            Set(_stoneAxe, stoneAxe);
            Set(_stonePickaxe, stonePickaxe);
            Set(_shieldHand, !both);
            Set(_shieldBack, both);
        }

        static void Set(Renderer r, bool on) { if (r != null && r.enabled != on) r.enabled = on; }
    }
}
