using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>То, что Unity-слой только показывает: движение, раскладка экрана, взаимодействия, иконки.</summary>
    [Parallelizable(ParallelScope.Self | ParallelScope.Children)]
    public class ViewRulesTests
    {
        [Test]
        public void GaitKeepsFeetOnTheGround()
        {
            var w = new float[4];
            foreach (var c in new[] { HeroMotion.Walk, HeroMotion.Jog, HeroMotion.Dash })
            {
                HeroMotion.Blend(c.Speed, w, out float rate);
                Assert.That(rate, Is.EqualTo(1f / c.Length).Within(0.01f), "на своей скорости клип идёт в родном темпе");
            }
            float last = 0;
            for (float v = 0; v <= HeroMotion.Sprint; v += 0.1f)
            {
                HeroMotion.Blend(v, w, out float rate);
                Assert.That(w[0] + w[1] + w[2] + w[3], Is.EqualTo(1f).Within(1e-4f));
                if (v > 1f) Assert.That(rate, Is.GreaterThanOrEqualTo(last - 1e-3f), $"темп шагов не падает с ростом скорости ({v:0.0} м/с)");
                last = rate;
            }
            HeroMotion.Blend(0, w, out float idle);
            Assert.AreEqual(0f, idle);
            Assert.AreEqual(1f, w[0]);
        }

        [Test]
        public void JumpArcMatchesClip()
        {
            float air = 2f * HeroMotion.JumpSpeed / HeroMotion.JumpGravity, height = HeroMotion.JumpSpeed * HeroMotion.JumpSpeed / (2f * HeroMotion.JumpGravity);
            Assert.That(height, Is.EqualTo(0.8f).Within(0.02f));
            foreach (var clip in new[] { HeroMotion.Hop, HeroMotion.Leap })
            {
                Assert.That(clip.Launch + air, Is.EqualTo(clip.Land).Within(0.001f), "ноги касаются земли тогда же, когда в клипе");
                Assert.That(clip.Free, Is.InRange(clip.Land + 0.05f, clip.Length));
            }
        }

        [Test]
        public void StickTiltGivesWalkAndRun()
        {
            Assert.AreEqual(0f, HeroMotion.SpeedFor(0.05f, false, false));
            Assert.That(HeroMotion.SpeedFor(0.4f, false, false), Is.InRange(1f, 1.7f));
            Assert.That(HeroMotion.SpeedFor(1f, false, false), Is.EqualTo(HeroMotion.Run).Within(1e-3f));
            Assert.AreEqual(HeroMotion.Sprint, HeroMotion.SpeedFor(1f, true, false));
            Assert.AreEqual(HeroMotion.Guard, HeroMotion.SpeedFor(1f, true, true), "со щитом не побежишь");
        }

        [TestCase(1440f)] [TestCase(1920f)] [TestCase(2160f)] [TestCase(2340f)] [TestCase(2520f)]
        public void HudFitsEveryScreen(float width)
        {
            // Вырез камеры и скругления: безопасная область уже экрана.
            foreach (var (inset, height) in new[] { (0f, HudLayout.Height), (90f, HudLayout.Height), (90f, 1016f) })
                foreach (var mode in new[] { HudMode.Play, HudMode.Build })
                {
                    float w = width - inset;
                    var rects = new List<(HudSlot slot, HudRect r)>();
                    foreach (var s in HudLayout.All)
                        if ((s.Mode & mode) != 0) rects.Add((s, s.Id == "Palette" ? HudLayout.Palette(w) : s.Resolve(w, height)));
                    if (mode == HudMode.Play) for (int i = 0; i < HudLayout.Arms; i++) rects.Add((new HudSlot("Arm" + i, HudCorner.Bottom, 0, 0, 0, 0, HudMode.Play), HudLayout.Arm(w, i)));
                    if (mode == HudMode.Build) rects.Add((new HudSlot("PaletteInfo", HudCorner.Bottom, 0, 0, 0, 0, HudMode.Build, false, false), HudLayout.PaletteInfo(w)));
                    foreach (var (s, r) in rects)
                    {
                        Assert.That(r.X, Is.GreaterThanOrEqualTo(0), s.Id); Assert.That(r.Y, Is.GreaterThanOrEqualTo(0), s.Id);
                        Assert.That(r.Right, Is.LessThanOrEqualTo(w), s.Id); Assert.That(r.Top, Is.LessThanOrEqualTo(height), s.Id);
                        if (s.Touch) Assert.That(Math.Min(r.W, r.H), Is.GreaterThanOrEqualTo(HudLayout.MinTouch), s.Id);
                    }
                    for (int i = 0; i < rects.Count; i++)
                        for (int k = i + 1; k < rects.Count; k++)
                        {
                            var (a, ra) = rects[i]; var (b, rb) = rects[k];
                            float gap = Gap(a, ra, b, rb);
                            Assert.That(gap, Is.GreaterThanOrEqualTo(a.Touch && b.Touch ? 8f : 0f), $"{a.Id} и {b.Id}, экран {w}×{height}, режим {mode}");
                        }
                }
        }

        static float Gap(HudSlot a, HudRect ra, HudSlot b, HudRect rb)
        {
            float dx = ra.CenterX - rb.CenterX, dy = ra.CenterY - rb.CenterY;
            if (a.Round && b.Round) return MathF.Sqrt(dx * dx + dy * dy) - (ra.W + rb.W) * 0.5f;
            if (a.Round != b.Round)
            {
                var (c, r) = a.Round ? (ra, rb) : (rb, ra);
                float nx = Num.Clamp(c.CenterX, r.X, r.Right), ny = Num.Clamp(c.CenterY, r.Y, r.Top);
                return MathF.Sqrt((c.CenterX - nx) * (c.CenterX - nx) + (c.CenterY - ny) * (c.CenterY - ny)) - c.W * 0.5f;
            }
            return Math.Max(Math.Max(ra.X - rb.Right, rb.X - ra.Right), Math.Max(ra.Y - rb.Top, rb.Y - ra.Top));
        }

        [Test]
        public void EveryIconExists()
        {
            var project = new DirectoryInfo(TestMap.Folder).Parent.Parent.Parent.FullName;
            var atlas = new Csv(File.ReadAllText(Path.Combine(project, "Assets/Kingdom/UI/UI_Atlas.csv")));
            var names = new HashSet<string>();
            for (int i = 0; i < atlas.Rows.Count; i++) names.Add(atlas.Str(i, "name"));
            // The four armory icons use their own 2x2 atlas, registered by UiKit.
            // Verify the actual PNG dimensions and each declared registration, rather than weakening the atlas test.
            var armoryPng = File.ReadAllBytes(Path.Combine(project, "Assets/Kingdom/UI/KD_ArmoryIcons.png"));
            Assert.That(armoryPng.Length, Is.GreaterThan(33));
            Assert.AreEqual(137, armoryPng[0]);
            int WidthAt(int at) => (armoryPng[at] << 24) | (armoryPng[at + 1] << 16) | (armoryPng[at + 2] << 8) | armoryPng[at + 3];
            Assert.AreEqual(256, WidthAt(16)); Assert.AreEqual(256, WidthAt(20)); Assert.AreEqual(6, armoryPng[25]);
            string uiKit = File.ReadAllText(Path.Combine(project, "Assets/Kingdom/Runtime/UI/UiKit.cs"));
            foreach (string icon in new[] { "Item_Bow", "Item_Crossbow", "Item_Arrow", "Item_Bolt" })
            {
                Assert.That(uiKit, Does.Contain("\"" + icon + "\""));
                names.Add(icon);
            }
            foreach (var item in Items.All) Assert.IsTrue(names.Contains(Icons.Of(item)), Icons.Of(item));
            foreach (var b in BuildingDef.All) Assert.IsTrue(names.Contains(Icons.Of(b.Type)), Icons.Of(b.Type));
            // Все имена картинок, упомянутые в коде, есть в атласе.
            foreach (string file in Directory.GetFiles(Path.Combine(project, "Assets/Kingdom/Runtime"), "*.cs", SearchOption.AllDirectories))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"((?:I|C|P)_[A-Za-z]+)\""))
                    Assert.IsTrue(names.Contains(m.Groups[1].Value), $"{Path.GetFileName(file)}: {m.Groups[1].Value}");
        }

        [Test]
        public void InteractionTakesLootOnce()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var act = new Interactor(map);
            var log = map.Props.Find(p => p.Model == "Fallen_Log_01" && p.HasLoot);
            s.Hero.Position = log.Position + new Vec2(1.6f, 0); s.Hero.Elevation = log.Elevation; s.Hero.Yaw = 270;
            var i = act.Find(s);
            Assert.AreEqual(InteractionKind.Loot, i.Kind);
            Assert.AreEqual("Взять", i.Verb);
            Assert.IsFalse(act.Find(s, (p, y) => false).Exists, "сквозь стену не достать");
            Assert.IsTrue(act.Use(s, i));
            Assert.That(s.Bag.Count(ItemId.Wood), Is.GreaterThan(0));
            Assert.AreNotEqual(log, act.Find(s).Prop, "взятое бревно больше не предлагается");
        }

        [Test]
        public void InteractionOpensDoorsAndScreens()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var act = new Interactor(map);
            var house = map.Village.Find(h => h.Model == "HearthCottage");
            var outward = (house.Entry - house.Position).Normalized;
            s.Hero.Position = house.Entry + outward * 1.2f; s.Hero.Elevation = house.Elevation; s.Hero.Yaw = (outward * -1f).Yaw;
            var door = act.Find(s);
            Assert.AreEqual(InteractionKind.Door, door.Kind);
            act.Use(s, door);
            Assert.IsTrue(s.Opened.Contains(house.Id));
            Assert.AreEqual("Закрыть", act.Find(s).Verb);
            act.Use(s, act.Find(s));
            Assert.IsFalse(s.Opened.Contains(house.Id));
            // Изнутри закрытого дома дверь тоже открывается, хотя створка закрывает вид наружу: герой не окажется в ловушке.
            foreach (var h in map.Village)
            {
                if (!Interactor.HasDoor(h.Model)) continue;
                var outside = (h.Entry - h.Position).Normalized;
                s.Hero.Position = h.Door - outside * 0.6f; s.Hero.Elevation = h.Elevation; s.Hero.Yaw = outside.Yaw;
                Assert.AreEqual(h, act.Find(s, (p, y) => false).House, h.Id);
                s.Hero.Position = h.Entry + outside * 0.2f; s.Hero.Yaw = (outside * -1f).Yaw;
                Assert.AreEqual(h, act.Find(s, (p, y) => false).House, h.Id + " снаружи");
            }

            var heart = Game.Heart(s, map);
            s.Hero.Position = heart.Position + new Vec2(0, 2.6f); s.Hero.Elevation = heart.Elevation; s.Hero.Yaw = 180;
            var center = act.Find(s);
            Assert.AreEqual(InteractionKind.Heart, center.Kind);
            Assert.IsFalse(act.Use(s, center), "сердце открывает экран");
            Assert.IsNull(act.FindDamaged(s));
            s.DamageBuilding(heart, 100);
            Assert.AreEqual(heart, act.FindDamaged(s));
        }

        [Test]
        public void StreamGivesWaterAndSeaDoesNot()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var act = new Interactor(map);
            var ford = new Vec2(-84, 30);
            s.Hero.Position = ford; s.Hero.Elevation = map.Elevation(ford);
            var i = act.Find(s);
            Assert.AreEqual(InteractionKind.Water, i.Kind);
            act.Use(s, i);
            Assert.AreEqual(1, s.Bag.Count(ItemId.Water));
            Assert.IsFalse(map.IsFreshWater(new Vec2(-1100, 0)));
        }

        [Test]
        public void BestToolIsChosenForTarget()
        {
            var s = Game.New();
            s.EquipFor(false); Assert.AreEqual(ItemId.None, s.Hero.Tool);
            s.Bag.Add(ItemId.StoneAxe, 1); s.Bag.Add(ItemId.StonePickaxe, 1);
            s.EquipFor(false); Assert.AreEqual(ItemId.StoneAxe, s.Hero.Tool);
            s.EquipFor(true); Assert.AreEqual(ItemId.StonePickaxe, s.Hero.Tool);
            s.Bag.Add(ItemId.Axe, 1); s.Bag.Add(ItemId.Pickaxe, 1);
            s.EquipFor(false); Assert.AreEqual(ItemId.Axe, s.Hero.Tool);
            s.EquipFor(true); Assert.AreEqual(ItemId.Pickaxe, s.Hero.Tool);
            Assert.AreEqual(ItemId.None, s.BestHeal());
            s.Hero.Hurt(70); s.Bag.Add(ItemId.Food, 1);
            Assert.AreEqual(ItemId.Food, s.BestHeal());
            s.Bag.Add(ItemId.Bandage, 1);
            Assert.AreEqual(ItemId.Bandage, s.BestHeal());
        }
    }
}
