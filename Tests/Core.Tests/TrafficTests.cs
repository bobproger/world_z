using System;
using System.Collections.Generic;
using Shashki.Core;
using Xunit;

namespace Shashki.Tests;

public class TrafficTests
{
    [Fact]
    public void Idm_FreeRoad_ReachesDesiredSpeed()
    {
        double v = 0, v0 = 2500;
        for (int i = 0; i < 60 * 60; i++)
            v += Idm.Acceleration(v, v0, double.PositiveInfinity, 0, 1.2, 220, 180, 220, 750) * Kit.Dt;
        Assert.InRange(v, v0 * 0.98, v0 * 1.001);
    }

    [Fact]
    public void Idm_IsFiniteForDegenerateInput()
    {
        foreach (double gap in new[] { -500.0, 0, 1e-9, 1e9, double.PositiveInfinity })
            foreach (double v in new[] { 0.0, 1, 9000 })
                foreach (double dv in new[] { -9000.0, 0, 9000 })
                {
                    double a = Idm.Acceleration(v, 2000, gap, dv, 1.2, 220, 180, 220, 750);
                    Assert.True(double.IsFinite(a) && a >= -750 && a <= 180, $"gap={gap} v={v} dv={dv} a={a}");
                }
    }

    [Fact]
    public void LeaderBrakesToStop_FollowerStopsWithoutContact()
    {
        var sim = new TrafficSimulation(Kit.Road(), Kit.Config());
        var follower = Kit.Put(sim, 2, 0, 80);
        var leader = Kit.Put(sim, 2, 40, 80);
        // Соседние полосы заняты, чтобы проверить именно торможение
        Kit.Put(sim, 1, 0, 80); Kit.Put(sim, 3, 0, 80); Kit.Put(sim, 1, 40, 80); Kit.Put(sim, 3, 40, 80);
        var player = Kit.Player(-30000, 0, 0);
        double minGap = double.PositiveInfinity;
        for (int i = 0; i < 60 * 20; i++)
        {
            leader.DesiredSpeed = 1;
            leader.Speed = Math.Max(0, leader.Speed - 600 * Kit.Dt); // 6 м/с²
            sim.Step(Kit.Dt, player);
            minGap = Math.Min(minGap, leader.Rear - follower.Front);
        }
        Assert.True(minGap > 50, $"Минимальный просвет {minGap:F0} см");
        Assert.True(follower.Speed < 60, $"Скорость {follower.Speed:F0} см/с");
        Assert.True(follower.BrakeLight);
    }

    [Fact]
    public void OccupiedNeighbourLane_BlocksLaneChange()
    {
        var sim = new TrafficSimulation(Kit.Road(), Kit.Config());
        var car = Kit.Put(sim, 1, 0, 70, 95);
        Kit.Put(sim, 1, 22, 50);          // медленный лидер — есть желание перестроиться
        Kit.Put(sim, 0, 0, 70);           // обе соседние полосы заняты бок о бок
        Kit.Put(sim, 2, 0, 70);
        var player = Kit.Player(-10000, -525, 60);
        for (int i = 0; i < 60 * 4; i++)
        {
            // Соседи держатся рядом
            sim.Step(Kit.Dt, player);
            Assert.NotEqual(TrafficState.Change, car.State);
        }
    }

    [Fact]
    public void FreeNeighbourLane_AllowsSignalledLaneChange()
    {
        var sim = new TrafficSimulation(Kit.Road(), Kit.Config());
        var car = Kit.Put(sim, 2, 0, 75, 95);
        Kit.Put(sim, 2, 35, 45);
        Kit.Put(sim, 3, 35, 45);
        var player = Kit.Player(-10000, 525, 60);
        bool signalled = false;
        double maxLateral = 0;
        for (int i = 0; i < 60 * 14; i++)
        {
            sim.Step(Kit.Dt, player);
            if (car.State == TrafficState.Signal) signalled = true;
            if (car.State == TrafficState.Change) Assert.True(signalled, "Перестроение без поворотника");
            maxLateral = Math.Max(maxLateral, Math.Abs(car.LateralSpeed));
        }
        Assert.Equal(1, car.Lane);
        Assert.InRange(maxLateral, 1, 300); // плавно, без рывка
        Assert.Equal(0, car.Signal);
    }

    [Fact]
    public void AiReactsToPlayerAheadButNotToFutureCutIn()
    {
        var sim = new TrafficSimulation(Kit.Road(), Kit.Config());
        var car = Kit.Put(sim, 1, 0, 80);
        // Игрок рядом в соседней полосе — ускорение как на свободной дороге
        sim.Step(Kit.Dt, Kit.Player(2500, Kit.Road().LaneCenterX(2), 40));
        Assert.True(car.Accel > -30, $"AI тормозит заранее: {car.Accel}");
        // Игрок уже въехал в полосу — реакция
        sim.Step(Kit.Dt, Kit.Player(2500, Kit.Road().LaneCenterX(1), 40));
        Assert.True(car.Accel < -200, $"AI не реагирует: {car.Accel}");
    }

    [Fact]
    public void DenseFlow_TenMinutes_NoOverlapsAndKeepsMoving()
    {
        var cfg = Kit.Config();
        cfg.DensityStart = cfg.DensityMax = 56; // столько же, сколько в игре на пределе сложности
        var sim = new TrafficSimulation(Kit.Road(), cfg);
        var spawner = new SpawnDirector(sim, 12345);
        var player = Kit.Player(0, 525, 78);
        spawner.Prewarm(player, 30);
        double worst = double.PositiveInfinity, speedSum = 0;
        long samples = 0;
        for (int i = 0; i < 60 * 600; i++)
        {
            player.S += player.Speed * Kit.Dt;
            // Игрок в потоке подстраивается под впереди идущего, как живой водитель
            var lead = sim.Leader(3, player.S);
            double a = lead == null ? 60 : Idm.Acceleration(player.Speed, Units.KmhToCms(78), lead.Rear - player.Front,
                player.Speed - lead.Speed, 1, 220, 200, 300, 750);
            player.Speed = Math.Max(0, player.Speed + a * Kit.Dt);
            spawner.Step(Kit.Dt, player);
            sim.Step(Kit.Dt, player);
            if (i % 10 != 0) continue;
            worst = Math.Min(worst, Kit.WorstOverlap(sim));
            for (int k = 0; k < sim.Capacity; k++)
                if (sim.Car(k).Active) { speedSum += sim.Car(k).Speed; samples++; }
        }
        Assert.True(worst > 0, $"Кузова пересеклись, худший зазор {worst:F1} см");
        Assert.True(sim.LaneChanges > 10, $"Перестроений {sim.LaneChanges}");
        Assert.True(Units.CmsToKmh(speedSum / samples) > 45, $"Поток встал: {Units.CmsToKmh(speedSum / samples):F0} км/ч");
    }

    private static List<string> Run(ulong seed, int steps)
    {
        var sim = new TrafficSimulation(Kit.Road(), Kit.Config());
        var spawner = new SpawnDirector(sim, seed);
        var log = new List<string>();
        var player = Kit.Player(0, 175, 130);
        sim.Spawned += c => log.Add($"{c.Id} {c.TypeIndex}/{c.ColorIndex} L{c.Lane} {c.S:R}");
        sim.Despawned += c => log.Add($"- {c.Id} {c.S:R}");
        spawner.Prewarm(player, 60);
        for (int i = 0; i < steps; i++)
        {
            player.S += player.Speed * Kit.Dt;
            spawner.Step(Kit.Dt, player);
            sim.Step(Kit.Dt, player);
        }
        return log;
    }

    [Fact]
    public void SameSeed_SameTraffic_DifferentSeed_Differs()
    {
        var a = Run(777, 60 * 90);
        Assert.Equal(a, Run(777, 60 * 90));
        Assert.NotEqual(a, Run(778, 60 * 90));
        Assert.True(a.Count > 50);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    [InlineData(130)]
    [InlineData(230)]
    public void NoVisiblePopIn(double kmh)
    {
        var cfg = Kit.Config();
        var sim = new TrafficSimulation(Kit.Road(), cfg);
        var spawner = new SpawnDirector(sim, 99);
        var player = Kit.Player(0, -175, kmh);
        spawner.Prewarm(player, 60);
        bool started = false;
        sim.Spawned += c =>
        {
            if (!started) return;
            double d = (c.S - player.S) / 100;
            Assert.True(d >= cfg.SpawnAheadM - 0.01 || d <= -(cfg.SpawnBehindM - 12.01), $"Появление на {d:F0} м");
        };
        sim.Despawned += c =>
        {
            double d = (c.S - player.S) / 100;
            Assert.True(d > cfg.DespawnAheadM || d < -cfg.DespawnBehindM, $"Исчезновение на {d:F0} м");
        };
        started = true;
        for (int i = 0; i < 60 * 120; i++)
        {
            player.S += player.Speed * Kit.Dt;
            spawner.Step(Kit.Dt, player);
            sim.Step(Kit.Dt, player);
        }
        Assert.True(sim.ActiveCount > 0);
    }

    [Fact]
    public void SpawnNeverClosesTheLastLane()
    {
        var cfg = Kit.Config();
        cfg.DensityStart = cfg.DensityMax = 60;
        var sim = new TrafficSimulation(Kit.Road(), cfg);
        var spawner = new SpawnDirector(sim, 5);
        var player = Kit.Player(0, 175, 120);
        sim.Spawned += c =>
        {
            int free = 0;
            for (int l = 0; l < 4; l++)
                if (l != c.Lane && sim.IsFree(l, c.S, 0, c.Length * 0.5 + 1400)) free++;
            Assert.True(free > 0, $"Стена машин у {c.Id}");
        };
        spawner.Prewarm(player, 40);
        for (int i = 0; i < 60 * 180; i++)
        {
            player.S += player.Speed * Kit.Dt;
            spawner.Step(Kit.Dt, player);
            sim.Step(Kit.Dt, player);
        }
        Assert.True(spawner.Skipped > 0, "Плотность должна упираться в проверку места");
    }

    [Fact]
    public void DensityGrowsMonotonicallyAndSaturates()
    {
        var sim = new TrafficSimulation(Kit.Road(), Kit.Config());
        var spawner = new SpawnDirector(sim, 1);
        double previous = 0;
        for (int km = 0; km <= 100; km++)
        {
            double d = spawner.DensityAt(km * 100000.0);
            Assert.True(d >= previous && d <= sim.Config.DensityMax + 1e-9);
            previous = d;
        }
        Assert.True(previous > sim.Config.DensityMax * 0.99);
    }

    [Fact]
    public void PoolReuse_ResetsEverythingAndBumpsGeneration()
    {
        var cfg = Kit.Config();
        cfg.Capacity = 1;
        var sim = new TrafficSimulation(Kit.Road(), cfg);
        var car = Kit.Put(sim, 1, 0, 80);
        var first = car.Id;
        car.Scored = car.Touched = car.WasAhead = true;
        sim.MarkCrashed(car);
        Assert.Equal(2, car.Signal);
        sim.Despawn(car);
        Assert.Equal(0, sim.ActiveCount);
        var again = Kit.Put(sim, 2, 10, 60);
        Assert.Same(car, again);
        Assert.NotEqual(first, again.Id);
        Assert.False(again.Scored || again.Touched || again.WasAhead || again.BrakeLight);
        Assert.Equal(0, again.Signal);
        Assert.Equal(TrafficState.Cruise, again.State);
        Assert.Null(sim.Spawn(1, 0, 3, 0, 1000, 1000, 1)); // пул исчерпан
    }

    [Fact]
    public void CrashedCar_IsAvoidedByTraffic()
    {
        var sim = new TrafficSimulation(Kit.Road(), Kit.Config());
        var wreck = Kit.Put(sim, 2, 120, 0, 1);
        sim.MarkCrashed(wreck);
        sim.SetPhysicalState(wreck, wreck.S, wreck.X, 0, 0);
        var car = Kit.Put(sim, 2, 0, 80);
        var player = Kit.Player(-20000, 0, 0);
        double worst = double.PositiveInfinity;
        for (int i = 0; i < 60 * 40; i++)
        {
            sim.Step(Kit.Dt, player);
            worst = Math.Min(worst, Kit.WorstOverlap(sim));
        }
        Assert.True(worst > 0, $"Въехал в аварию: {worst:F0}");
        Assert.True(car.S > wreck.S || car.Speed < 30);
    }

    [Fact]
    public void LowFrameRate_StaysStable()
    {
        var sim = new TrafficSimulation(Kit.Road(), Kit.Config());
        var spawner = new SpawnDirector(sim, 3);
        var player = Kit.Player(0, 175, 90);
        spawner.Prewarm(player, 40);
        for (int i = 0; i < 10 * 120; i++) // 10 шагов в секунду
        {
            player.S += player.Speed * 0.1;
            spawner.Step(0.1, player);
            sim.Step(0.1, player);
            Assert.True(Kit.WorstOverlap(sim) > 0);
        }
    }

    [Fact]
    public void Step_DoesNotAllocate()
    {
        var sim = new TrafficSimulation(Kit.Road(), Kit.Config());
        var spawner = new SpawnDirector(sim, 11);
        var score = new ScoreSystem(new ScoreConfig());
        var player = Kit.Player(0, 175, 140);
        spawner.Prewarm(player, 40);
        void Advance(int n)
        {
            for (int i = 0; i < n; i++)
            {
                player.S += player.Speed * Kit.Dt;
                spawner.Step(Kit.Dt, player);
                sim.Step(Kit.Dt, player);
                score.Step(Kit.Dt, player, sim);
            }
        }
        Advance(600);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Advance(3600);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void BadConfig_IsRejectedWithReadableText()
    {
        var cfg = Kit.Config();
        cfg.LaneSpeedKmh = new[] { 90.0, 80 };
        var e = Assert.Throws<ConfigException>(() => new TrafficSimulation(Kit.Road(), cfg));
        Assert.Contains("LaneSpeedKmh", e.Message);
        cfg = Kit.Config();
        cfg.Types[0].WidthCm = 900;
        Assert.Contains("hatch", Assert.Throws<ConfigException>(() => new TrafficSimulation(Kit.Road(), cfg)).Message);
    }
}
