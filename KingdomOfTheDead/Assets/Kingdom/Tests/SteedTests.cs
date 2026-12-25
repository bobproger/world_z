using System;
using System.Collections.Generic;
using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Верховой конь: ход, зов, конюшня, бой с седла, сохранение.</summary>
    public class SteedTests
    {
        const float Dt = 0.05f;

        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        static HeadlessGame Camp(int camp = 0, GameConfig config = null)
        {
            var g = new HeadlessGame(TestMap.Fresh(), 5, config) { Bot = null };
            g.S.Folk.Enter(g.Map);
            g.Heart(g.Map.Camps[camp].Position);
            g.S.Hero.Position = g.Map.Camps[camp].Position + new Vec2(3f, 3f);
            return g;
        }

        /// <summary>Сел и слез: конь стал своим и стоит у героя.</summary>
        static void Tame(HeadlessGame g) { Assert.IsTrue(g.S.Steed.Mount()); g.S.Steed.Dismount(); }

        static Building Stable(HeadlessGame g, float yaw = 0f)
        {
            var def = BuildingDef.Get(BuildingType.Stable);
            foreach (var p in def.Cost.Parts) g.S.Bag.Add(p.Item, p.Count);
            for (int i = 0; i < 400; i++)
            {
                var b = g.S.Build(def, g.S.Heart.Position + Vec2.FromYaw(i * 137.5f) * (8f + i * 0.05f), yaw, g.Map, out _);
                if (b != null) return b;
            }
            throw new Exception("для конюшни нет места");
        }

        /// <summary>Конь под седлом мордой на север, грудью к врагу.</summary>
        static void Bring(Steed h, Enemy e, float distance) { h.Yaw = 0f; h.Carry(e.Position - new Vec2(0f, distance), e.Elevation); }

        static float Run(HeadlessGame g, float limit, Func<bool> done = null)
        {
            float t = 0f;
            for (; t < limit && (done == null || !done()); t += Dt) g.Step(Dt);
            return t;
        }

        // ---------------------------------------------------------------- ход

        [Test]
        public void GaitsFollowTheJoystick()
        {
            float speed = 0f, yaw = 0f, time = 0f;
            for (; time < 2f; time += Dt) SteedMotion.Ride(ref speed, ref yaw, 0.35f, false, 0f, Dt);
            Assert.That(speed, Is.EqualTo(SteedMotion.Walk).Within(0.01f), "чуть отклонён джойстик — шаг");
            for (time = 0f; speed < SteedMotion.Gallop - 0.01f && time < 5f; time += Dt) SteedMotion.Ride(ref speed, ref yaw, 1f, true, 0f, Dt);
            Assert.That(time, Is.InRange(1.2f, 2.2f), "полный ход набирается не сразу");
            for (time = 0f; speed > 0f && time < 5f; time += Dt) SteedMotion.Ride(ref speed, ref yaw, 0f, false, 0f, Dt);
            Assert.That(time, Is.InRange(0.8f, 1.5f), "останавливается плавно");
            Assert.That(SteedMotion.Gallop, Is.GreaterThan(HeroMotion.Sprint * 1.3f), "верхом быстрее, чем бегом");
        }

        [Test]
        public void TurningBackIsAWideSlowArc()
        {
            float speed = SteedMotion.Gallop, yaw = 0f, time = 0f, slowest = speed;
            var at = new Vec2(0f, 0f);
            float side = 0f;
            for (; time < 6f && MathF.Abs(Angles.Delta(yaw, 180f)) > 1f; time += Dt)
            {
                SteedMotion.Ride(ref speed, ref yaw, 1f, true, 180f, Dt);
                at += Vec2.FromYaw(yaw) * (speed * Dt);
                slowest = MathF.Min(slowest, speed);
                side = MathF.Max(side, MathF.Abs(at.X));
            }
            Assert.That(time, Is.InRange(1.3f, 3f));
            Assert.That(slowest, Is.LessThan(SteedMotion.Canter), "назад на полном скаку не повернуть");
            Assert.That(side, Is.InRange(1f, 9f));
            TestContext.WriteLine($"разворот с полного скока: {time:0.0} с, дуга {side:0.0} м, самая малая скорость {slowest:0.0} м/с");
        }

        [Test]
        public void GaitDoesNotFlickerBetweenWalkAndGallop()
        {
            var gait = SteedGait.Stand;
            int changes = 0;
            for (int i = 0; i < 400; i++)
            {
                var next = SteedMotion.GaitFor(2.35f + 0.25f * MathF.Sin(i * 0.7f), gait);
                if (next != gait) changes++;
                gait = next;
            }
            Assert.AreEqual(1, changes, "около порога ход не мечется");
            Assert.AreEqual(SteedGait.Gallop, SteedMotion.GaitFor(SteedMotion.Canter, SteedGait.Walk));
            Assert.AreEqual(SteedGait.Walk, SteedMotion.GaitFor(SteedMotion.Walk, SteedGait.Gallop));
            // До лёгкого галопа копыта не скользят: путь за цикл равен длине скока.
            Assert.That(SteedMotion.Canter / SteedMotion.Cycles(SteedGait.Gallop, SteedMotion.Canter), Is.EqualTo(SteedMotion.CanterStride).Within(0.01f));
            Assert.That(SteedMotion.Gallop / SteedMotion.Cycles(SteedGait.Gallop, SteedMotion.Gallop), Is.EqualTo(SteedMotion.GallopStride).Within(0.01f));
            Assert.That(SteedMotion.Trot / SteedMotion.Cycles(SteedGait.Trot, SteedMotion.Trot), Is.EqualTo(SteedMotion.TrotStride).Within(0.01f));
            // Живой конь идёт шагом меньше одного круга в секунду, а во весь опор — около двух с третью.
            Assert.That(SteedMotion.Cycles(SteedGait.Walk, SteedMotion.Walk), Is.InRange(0.7f, 1f));
            Assert.That(SteedMotion.Cycles(SteedGait.Gallop, SteedMotion.Gallop), Is.InRange(2f, 2.5f));
            Assert.That(SteedMotion.Walk / SteedMotion.Cycles(SteedGait.Walk, SteedMotion.Walk), Is.EqualTo(SteedMotion.WalkStride).Within(0.01f));
        }

        [Test]
        public void SteersPastTrunksButNotIntoWalls()
        {
            // Ствол чуть левее курса: конь сам берёт правее. Стена мимо ствола его не касается.
            var trunk = new List<Obstacle> { new Obstacle(new Vec2(-0.3f, 6f), 0.5f, PlacementError.Tree) };
            float speed = 8f, yaw = 0f;
            var at = new Vec2(0f, 0f);
            float closest = 99f;
            for (int i = 0; i < 40; i++)
            {
                SteedMotion.Ride(ref speed, ref yaw, 1f, true, 0f + SteedMotion.Avoid(at, yaw, speed, trunk), Dt);
                at += Vec2.FromYaw(yaw) * (speed * Dt);
                closest = MathF.Min(closest, Vec2.Distance(at, trunk[0].Position) - trunk[0].Radius);
            }
            Assert.That(closest, Is.GreaterThan(SteedMotion.HalfWidth), "прошёл мимо ствола, не задев");
            Assert.That(MathF.Abs(Angles.Delta(yaw, 0f)), Is.LessThan(3f), "после ствола вернулся на курс");
            Assert.AreEqual(0f, SteedMotion.Avoid(new Vec2(0f, 0f), 0f, 1.4f, trunk), "на шагу всадник правит сам");
        }

        [Test]
        public void WalksAroundABarrelInsteadOfPushingIt([Values(0.02f, 0.25f, -0.4f)] float off)
        {
            var barrel = new[] { new Obstacle(new Vec2(off, 3f), 0.41f, PlacementError.Prop) };
            var at = new Vec2(0f, 0f);
            float speed = 0f, yaw = 0f, time = 0f, closest = 99f, sway = 0f;
            for (; time < 12f && at.Z < 6f; time += Dt)
            {
                float was = yaw;
                SteedMotion.Ride(ref speed, ref yaw, 0.35f, false, SteedMotion.Around(at, yaw, 0f, barrel), Dt);
                if (Vec2.Distance(at, barrel[0].Position) < 1.5f) sway += MathF.Abs(Angles.Delta(was, yaw));
                at += Vec2.FromYaw(yaw) * (speed * Dt);
                closest = MathF.Min(closest, Vec2.Distance(at, barrel[0].Position));
            }
            Assert.That(closest, Is.GreaterThan(0.41f + SteedMotion.HalfWidth), "не задел");
            Assert.That(sway, Is.LessThan(260f), "голова не мотается из стороны в сторону");
            Assert.That(at.Z, Is.GreaterThanOrEqualTo(6f), $"за {time:0.0} с не обошёл: {at}");
            Assert.That(time, Is.LessThan(8f));
            Assert.That(MathF.Abs(at.X), Is.LessThan(2.2f), "обошёл рядом, а не ушёл в сторону");
        }

        [Test]
        public void JumpClearsFenceButNotPalisade()
        {
            float fence = BuildingDef.Get(BuildingType.Fence).Height, wall = BuildingDef.Get(BuildingType.Palisade).Height, over = 0f, top = 0f;
            for (float t = SteedMotion.JumpLaunch; t < SteedMotion.JumpLength; t += 0.005f)
            {
                float s = t - SteedMotion.JumpLaunch, y = MathF.Max(0f, SteedMotion.JumpSpeed * s - HeroMotion.Gravity * 0.5f * s * s) + SteedMotion.HoofLift(t);
                if (y > fence) over += 0.005f;
                top = MathF.Max(top, y);
            }
            // За время полёта над оградой проходит весь корпус-капсула.
            Assert.That(over * SteedMotion.Canter, Is.GreaterThan(Steed.Radius * 2f + 0.2f), $"над оградой {fence} м всего {over:0.00} с");
            Assert.That(top, Is.LessThan(wall * 0.6f));
            TestContext.WriteLine($"копыта выше ограды {over:0.00} с, наибольшая высота {top:0.00} м");
        }

        [Test]
        public void TakesOffSoThatTheTopIsOverTheFence([Values(3.6f, 5.4f, 10f)] float speed, [Values(0.0167f, 0.05f)] float dt)
        {
            const float fence = 9f;
            float at = 0f, start = -1f;
            for (int i = 0; i < 2000 && start < 0f; i++) { start = SteedMotion.JumpStart(fence - at, speed); if (start < 0f) at += speed * dt; }
            Assert.That(start, Is.InRange(SteedMotion.JumpFrom, SteedMotion.JumpFrom + 0.1f), "толкается не позже, чем нужно");
            float carry = MathF.Max(speed, SteedMotion.JumpCarry);
            at += carry * (SteedMotion.JumpLaunch + SteedMotion.JumpRise - start);
            Assert.That(at, Is.EqualTo(fence).Within(carry * dt + 0.12f), "верхняя точка пришлась на ограду");

            // Нажал поздно: клип начинается ближе к толчку. Совсем вплотную толкаться уже нечем.
            Assert.That(SteedMotion.JumpStart(carry * 0.45f, speed), Is.InRange(0.3f, 0.5f));
            Assert.That(SteedMotion.JumpStart(carry * 0.2f, speed), Is.GreaterThan(SteedMotion.JumpLaunch));
        }

        // ---------------------------------------------------------------- чей он и где

        [Test]
        public void WaitsInTheVillageUntilSomeoneMounts()
        {
            var g = Camp();
            var h = g.S.Steed;
            Assert.IsFalse(h.Owned);
            Assert.IsFalse(h.Call(out _), "чужого коня не зовут");
            Run(g, 120f);
            Assert.That(Vec2.Distance(h.Position, Steed.Pasture), Is.LessThan(5.5f), "пасётся у корыта");
            foreach (var v in g.Map.Village) Assert.That(v.Footprint.Distance(h.Position), Is.GreaterThan(Steed.Radius), "не заходит в дом " + v.Id);

            // Сесть можно, только подойдя: действие появляется рядом.
            var hand = new Interactor(g.Map);
            Assert.AreNotEqual(InteractionKind.Steed, hand.Find(g.S).Kind);
            g.S.Hero.Elevation = h.Elevation;
            // У корыта стоят ящики: с их стороны рука тянется к ящику, с другой — к седлу.
            foreach (float side in new[] { 90f, -90f })
            {
                g.S.Hero.Position = h.Position + Vec2.FromYaw(h.Yaw + side) * 1.2f;
                if (hand.Find(g.S).Kind == InteractionKind.Steed) break;
            }
            Assert.AreEqual(InteractionKind.Steed, hand.Find(g.S).Kind);
            StringAssert.Contains("Сесть", hand.Find(g.S).Verb);
            Assert.IsTrue(h.Mount());
            Assert.IsTrue(h.Owned && h.Ridden);
            Assert.IsFalse(h.Mount(), "дважды не сесть");
        }

        [Test]
        public void RiderAndSteedMoveTogether()
        {
            var g = Camp();
            var h = g.S.Steed;
            g.S.Hero.Position = h.Position;
            h.Mount();
            var from = h.Position;
            for (float t = 0f; t < 10f; t += Dt) { g.Ride(1f, true, 250f, Dt); g.Step(Dt); }
            Assert.That(Vec2.Distance(from, h.Position), Is.InRange(80f, 100f));
            Assert.AreEqual(h.Position, g.S.Hero.Position);
            Assert.AreEqual(h.Yaw, g.S.Hero.Yaw);
            var at = h.Position;
            h.Dismount();
            Run(g, 5f);
            Assert.That(Vec2.Distance(at, h.Position), Is.LessThan(0.1f), "без всадника стоит на месте");
        }

        [Test]
        public void WithoutStableHearsOnlyNearby()
        {
            var g = Camp();
            var h = g.S.Steed;
            g.S.Hero.Position = h.Position;
            Tame(g);
            g.S.Hero.Position = h.Position + new Vec2(-40f, 30f);
            Assert.IsTrue(h.Call(out string problem), problem);
            float time = Run(g, 60f, () => h.Errand != SteedErrand.Come);
            Assert.That(Vec2.Distance(h.Position, g.S.Hero.Position), Is.InRange(1f, 3.5f));
            Assert.That(time, Is.InRange(5f, 25f));
            g.S.Hero.Position = g.Map.Camps[0].Position + new Vec2(3f, 3f);
            Assert.IsFalse(h.Call(out problem));
            StringAssert.Contains("не слышит", problem);
        }

        [Test]
        public void ComesFromTheStableToEveryCorner([Values(1, 2, 3, 4)] int camp)
        {
            var g = Camp(0, new GameConfig { DayLength = 5000f });
            var h = g.S.Steed;
            g.S.Hero.Position = h.Position;
            Tame(g);
            var stable = Stable(g);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(2f, 2f);
            Assert.AreEqual(SteedErrand.Home, h.Errand, "построили конюшню — конь идёт в неё");
            float home = Run(g, 200f, () => h.Errand == SteedErrand.Stall);
            Assert.AreEqual(SteedErrand.Stall, h.Errand, $"за {home:0} с не встал в стойло: {h.Position}");
            Assert.IsTrue(stable.Footprint.Contains(h.Position));
            Run(g, 2f);
            Assert.That(MathF.Abs(Angles.Delta(h.Yaw, stable.Yaw)), Is.LessThan(2f), "стоит мордой наружу");

            var target = g.Map.Camps[camp].Position;
            g.S.Hero.Position = target;
            Assert.IsTrue(h.Call(out string problem), problem);
            float time = Run(g, 400f, () => h.Errand != SteedErrand.Come);
            Assert.That(Vec2.Distance(h.Position, target), Is.LessThan(4f), $"за {time:0} с не дошёл: {h.Position}");
            Assert.That(g.FolkDeepest, Is.LessThan(0.95f), "ручей перешёл вброд");
            Assert.That(g.FolkJump, Is.LessThan(0.02f), "без телепортов");
            TestContext.WriteLine($"{g.Map.Camps[camp].Name}: домой {home:0} с, на зов {time:0} с, глубже всего {g.FolkDeepest:0.00} м");
        }

        [Test]
        public void GoesHomeByItselfInTheEvening()
        {
            var g = Camp();
            var h = g.S.Steed;
            g.S.Hero.Position = h.Position;
            Tame(g);
            var stable = Stable(g, 90f);
            Run(g, 200f, () => h.Errand == SteedErrand.Stall);
            // Днём герой привёл его к лесу и оставил.
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(20f, 20f);
            Assert.IsTrue(h.Call(out _));
            Run(g, 60f, () => h.Errand == SteedErrand.Graze);
            Assert.AreEqual(SteedErrand.Graze, h.Errand);
            Assert.IsFalse(stable.Footprint.Contains(h.Position));
            g.S.Cycle.SkipTo(65f);
            Run(g, 60f, () => h.Errand == SteedErrand.Stall);
            Assert.AreEqual(SteedErrand.Stall, h.Errand, $"к ночи не вернулся: {h.Position}");

            // Конюшню сломали: конь не остаётся в обломках «в стойле».
            g.S.DamageBuilding(stable, 9999f);
            Run(g, 1f);
            Assert.AreEqual(SteedErrand.Graze, h.Errand);
        }

        // ---------------------------------------------------------------- бой

        [Test]
        public void ChargeKnocksDownAndHeavyOnesStopTheHorse()
        {
            var s = Game.New();
            Game.ToNight(s);
            var e = Game.SpawnFirst(s);
            var h = s.Steed;
            h.Mount();
            Bring(h, e, 1.2f);
            h.Speed = 3f;
            s.Tick(0.02f);
            Assert.AreEqual(e.Def.Health, e.Health, "на шагу никого не сбивает");
            h.Speed = SteedMotion.Gallop;
            int hits = 0;
            h.Trampled += (who, r) => { hits++; Assert.IsTrue(r.Landed); };
            s.Tick(0.02f);
            Assert.That(e.Health, Is.LessThan(e.Def.Health - 20f));
            Assert.That(h.Speed, Is.InRange(8f, 9.5f), "обычного конь почти не замечает");
            for (int i = 0; i < 20; i++) { h.Speed = SteedMotion.Gallop; s.Tick(0.02f); }
            Assert.AreEqual(1, hits, "одного и того же не чаще раза в секунду");

            var king = Game.SpawnFirst(s, ZombieType.King);
            Assert.IsTrue(Steed.Heavy(king.Def));
            Bring(h, king, 1.2f);
            h.Speed = SteedMotion.Gallop;
            for (int i = 0; i < 60 && hits < 2; i++) s.Tick(0.02f);
            Assert.That(h.Speed, Is.LessThan(4f), "об короля конь останавливается");
        }

        [Test]
        public void CrowdHoldsTheHorseUntilItCharges()
        {
            var s = Game.New();
            Game.ToNight(s);
            var e = Game.SpawnFirst(s);
            var h = s.Steed;
            h.Mount();
            Bring(h, e, 1.3f);
            h.Speed = SteedMotion.Walk;
            Assert.That(h.Held(), Is.LessThan(SteedMotion.Walk), "сквозь мертвеца шагом не пройти");
            h.Yaw = 180f;
            Assert.AreEqual(SteedMotion.Gallop, h.Held(), "от него уходит свободно");
            Bring(h, e, 1.3f);
            h.Speed = SteedMotion.Gallop;
            Assert.AreEqual(SteedMotion.Gallop, h.Held(), "разогнавшегося не удержать");
            s.Tick(0.02f);
            h.Speed = 2f;
            Assert.AreEqual(SteedMotion.Gallop, h.Held(), "только что сбитый не держит");
        }

        [Test]
        public void SaddleStrikeReachesOnlyItsOwnSide()
        {
            var at = new Vec2(0f, 0f);
            Vec2 right = new Vec2(1.7f, 0.3f), left = new Vec2(-1.7f, 0.3f), ahead = new Vec2(0f, 1.8f), behind = new Vec2(0f, -1.8f);
            Assert.IsTrue(SaddleStrike.Reaches(at, 0f, true, right, 0.35f));
            Assert.IsTrue(SaddleStrike.Reaches(at, 0f, false, left, 0.35f));
            Assert.IsFalse(SaddleStrike.Reaches(at, 0f, true, left, 0.35f));
            Assert.IsFalse(SaddleStrike.Reaches(at, 0f, false, right, 0.35f));
            Assert.IsFalse(SaddleStrike.Reaches(at, 0f, true, behind, 0.35f));
            Assert.IsTrue(SaddleStrike.Reaches(at, 0f, true, ahead + new Vec2(0.7f, -0.4f), 0.35f), "того, кто впереди сбоку, клинок достаёт");
            Assert.That(SaddleStrike.Damage(0f), Is.LessThan(SaddleStrike.Damage(SteedMotion.Gallop)));
            Assert.That(SaddleStrike.Damage(0f), Is.GreaterThan(HeroAttack.All[0].Windows[0].Damage * 0.8f));
        }

        [Test]
        public void ZombieReachesTheRiderThroughTheHorse()
        {
            var s = Game.New();
            Game.ToNight(s);
            var e = Game.SpawnFirst(s);
            s.Steed.Mount();
            // Мертвец у самой морды: до героя в седле 1,8 м, до груди коня — рукой подать.
            Bring(s.Steed, e, 1.8f);
            Assert.That(Vec2.Distance(s.HeroSpot(e.Position), e.Position), Is.LessThan(1.3f));
            s.Steed.Dismount();
            Assert.AreEqual(s.Hero.Position, s.HeroSpot(e.Position), "пешему это не помогает");
        }

        [Test]
        public void DeathThrowsTheHeroOffTheSaddle()
        {
            var s = Game.New();
            Game.ToNight(s);
            var e = Game.SpawnFirst(s);
            s.Steed.Mount();
            Bring(s.Steed, e, 1.1f);
            s.Hero.Health = 1f;
            e.Yaw = 180f;
            e.Brain.Tick(0.05f, new ZombieSenses { Self = e.Position, Hero = s.HeroSpot(e.Position), Yaw = 180f, HeroAlive = true, PathComplete = true });
            for (int i = 0; i < 200 && s.Hero.Alive; i++)
            {
                var intent = e.Brain.Tick(0.05f, new ZombieSenses { Self = e.Position, Hero = s.HeroSpot(e.Position), Yaw = 180f, HeroAlive = true, PathComplete = true });
                if (intent.Contact) s.ResolveEnemyContact(e);
            }
            Assert.IsFalse(s.Hero.Alive);
            Assert.IsFalse(s.Steed.Ridden);
            Assert.IsTrue(s.Steed.Owned, "конь остаётся своим");
            Assert.IsFalse(s.Steed.Mount(), "мёртвый в седло не садится");
        }

        // ---------------------------------------------------------------- сохранение

        [Test]
        public void SaveKeepsTheSteed([Values(false, true)] bool ridden)
        {
            var g = Camp();
            g.S.Hero.Position = g.S.Steed.Position;
            Tame(g);
            Stable(g);
            Run(g, 12f);
            if (ridden) { g.S.Hero.Position = g.S.Steed.Position; g.S.Steed.Mount(); g.Ride(1f, true, 30f, Dt); }
            string text = SaveCodec.Encode(g.S);
            var r = SaveCodec.Decode(text, new GameConfig(), g.Map.Grid);
            Assert.AreEqual(text, SaveCodec.Encode(r));
            Assert.IsTrue(r.Steed.Owned);
            Assert.AreEqual(ridden, r.Steed.Ridden);
            Assert.That(Vec2.Distance(g.S.Steed.Position, r.Steed.Position), Is.LessThan(0.01f));
            if (!ridden) Assert.AreEqual(g.S.Steed.Errand, r.Steed.Errand);
        }

        [Test]
        public void OldSaveFindsTheSteedInTheVillage()
        {
            var g = Camp();
            string text = SaveCodec.Encode(g.S);
            int from = text.IndexOf("\"steed\":", StringComparison.Ordinal), to = text.IndexOf('}', from) + 2;
            var r = SaveCodec.Decode(text.Remove(from, to - from), new GameConfig(), g.Map.Grid);
            Assert.IsFalse(r.Steed.Owned);
            Assert.That(Vec2.Distance(r.Steed.Position, Steed.Pasture), Is.LessThan(0.01f));
        }

        [Test]
        public void SaddleReachesOnlyGates()
        {
            var g = Camp();
            var hand = new Interactor(g.Map);
            g.S.Hero.Position = g.S.Heart.Position + new Vec2(0f, -2.2f);
            g.S.Hero.Elevation = g.S.Heart.Elevation;
            Assert.AreEqual(InteractionKind.Heart, hand.Find(g.S).Kind);
            g.S.Steed.Mount();
            Assert.AreEqual(InteractionKind.None, hand.Find(g.S).Kind);
            var def = BuildingDef.Get(BuildingType.Gate);
            foreach (var p in def.Cost.Parts) g.S.Bag.Add(p.Item, p.Count);
            Building gate = null;
            for (int a = 0; a < 360 && gate == null; a += 15) gate = g.S.Build(def, g.S.Heart.Position + Vec2.FromYaw(a) * 7f, a, g.Map, out _);
            var at = gate.Position + Vec2.FromYaw(gate.Yaw) * 2.6f;
            g.S.Hero.Position = at;
            g.S.Hero.Elevation = gate.Elevation;
            Assert.AreEqual(InteractionKind.Door, hand.Find(g.S).Kind, "ворота открываются прямо с седла");
        }
    }
}
