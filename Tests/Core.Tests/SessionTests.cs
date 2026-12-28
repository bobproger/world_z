using System;
using System.Collections.Generic;
using Shashki.Core;
using Xunit;

namespace Shashki.Tests;

public class SessionTests
{
    [Fact]
    public void FullCycle_MenuToResultToRestart()
    {
        var m = new SessionStateMachine();
        var log = new List<SessionPhase>();
        m.Changed += (_, to) => log.Add(to);
        for (int run = 0; run < 3; run++)
        {
            m.Go(run == 0 ? SessionPhase.Menu : SessionPhase.Loading);
            if (run == 0) m.Go(SessionPhase.Loading);
            m.Go(SessionPhase.Countdown);
            m.Go(SessionPhase.Running);
            m.Go(SessionPhase.Crashed);
            m.Go(SessionPhase.Results);
        }
        Assert.Equal(1 + 3 * 5, log.Count);
    }

    [Fact]
    public void EveryTransition_IsEitherAllowedOrThrows()
    {
        var expected = new HashSet<(SessionPhase, SessionPhase)>
        {
            (SessionPhase.Boot, SessionPhase.Menu), (SessionPhase.Menu, SessionPhase.Loading),
            (SessionPhase.Loading, SessionPhase.Countdown), (SessionPhase.Loading, SessionPhase.Menu),
            (SessionPhase.Countdown, SessionPhase.Running), (SessionPhase.Countdown, SessionPhase.Paused), (SessionPhase.Countdown, SessionPhase.Menu),
            (SessionPhase.Running, SessionPhase.Paused), (SessionPhase.Running, SessionPhase.Crashed), (SessionPhase.Running, SessionPhase.Results),
            (SessionPhase.Paused, SessionPhase.Countdown), (SessionPhase.Paused, SessionPhase.Running), (SessionPhase.Paused, SessionPhase.Crashed),
            (SessionPhase.Paused, SessionPhase.Loading), (SessionPhase.Paused, SessionPhase.Results), (SessionPhase.Paused, SessionPhase.Menu),
            (SessionPhase.Crashed, SessionPhase.Paused), (SessionPhase.Crashed, SessionPhase.Results),
            (SessionPhase.Results, SessionPhase.Loading), (SessionPhase.Results, SessionPhase.Menu),
        };
        // Путь, которым можно попасть в каждую фазу
        var path = new Dictionary<SessionPhase, SessionPhase[]>
        {
            [SessionPhase.Boot] = Array.Empty<SessionPhase>(),
            [SessionPhase.Menu] = new[] { SessionPhase.Menu },
            [SessionPhase.Loading] = new[] { SessionPhase.Menu, SessionPhase.Loading },
            [SessionPhase.Countdown] = new[] { SessionPhase.Menu, SessionPhase.Loading, SessionPhase.Countdown },
            [SessionPhase.Running] = new[] { SessionPhase.Menu, SessionPhase.Loading, SessionPhase.Countdown, SessionPhase.Running },
            [SessionPhase.Paused] = new[] { SessionPhase.Menu, SessionPhase.Loading, SessionPhase.Countdown, SessionPhase.Running, SessionPhase.Paused },
            [SessionPhase.Crashed] = new[] { SessionPhase.Menu, SessionPhase.Loading, SessionPhase.Countdown, SessionPhase.Running, SessionPhase.Crashed },
            [SessionPhase.Results] = new[] { SessionPhase.Menu, SessionPhase.Loading, SessionPhase.Countdown, SessionPhase.Running, SessionPhase.Results },
        };
        foreach (SessionPhase from in Enum.GetValues<SessionPhase>())
            foreach (SessionPhase to in Enum.GetValues<SessionPhase>())
            {
                var m = new SessionStateMachine();
                foreach (var p in path[from]) m.Go(p);
                if (expected.Contains((from, to))) { m.Go(to); Assert.Equal(to, m.Phase); }
                else { Assert.Throws<InvalidOperationException>(() => m.Go(to)); Assert.Equal(from, m.Phase); }
            }
    }

    [Theory]
    [InlineData(SessionPhase.Countdown)]
    [InlineData(SessionPhase.Running)]
    [InlineData(SessionPhase.Crashed)]
    public void Pause_ReturnsToTheSamePhase(SessionPhase phase)
    {
        var m = new SessionStateMachine();
        m.Go(SessionPhase.Menu); m.Go(SessionPhase.Loading); m.Go(SessionPhase.Countdown);
        if (phase != SessionPhase.Countdown) m.Go(SessionPhase.Running);
        if (phase == SessionPhase.Crashed) m.Go(SessionPhase.Crashed);
        Assert.True(m.Pause());
        Assert.False(m.Pause());
        Assert.False(m.SimulationActive);
        Assert.True(m.Resume());
        Assert.Equal(phase, m.Phase);
        Assert.False(m.Resume());
    }

    private static (TrafficSimulation, ScoreSystem) Score()
        => (new TrafficSimulation(Kit.Road(), Kit.Config()), new ScoreSystem(new ScoreConfig()));

    private static void Drive(TrafficSimulation sim, ScoreSystem score, ref PlayerState p, double seconds)
    {
        for (int i = 0; i < seconds * 60; i++)
        {
            p.S += p.Speed * Kit.Dt;
            sim.Step(Kit.Dt, p);
            score.Step(Kit.Dt, p, sim);
        }
    }

    [Fact]
    public void Overtake_IsCountedOncePerInstance()
    {
        var (sim, score) = Score();
        var car = Kit.Put(sim, 2, 40, 60);
        var p = Kit.Player(0, Kit.Road().LaneCenterX(1), 120);
        int events = 0;
        score.Overtaken += e => { events++; Assert.Equal(car.Id, e.Car); Assert.Equal(-1, e.Side); };
        Drive(sim, score, ref p, 6);
        Assert.Equal(1, events);
        // Машина снова уходит вперёд и снова обогнана: повторно не засчитывается
        p.Speed = 0;
        Drive(sim, score, ref p, 12);
        Assert.True(car.S > p.S);
        p.Speed = Units.KmhToCms(150);
        Drive(sim, score, ref p, 15);
        Assert.True(car.S < p.S);
        Assert.Equal(1, events);
        Assert.Equal(1, score.Overtakes);
    }

    [Fact]
    public void SameSlotNewGeneration_CountsAgain()
    {
        var cfg = Kit.Config();
        cfg.Capacity = 1;
        var sim = new TrafficSimulation(Kit.Road(), cfg);
        var score = new ScoreSystem(new ScoreConfig());
        var p = Kit.Player(0, Kit.Road().LaneCenterX(1), 120);
        for (int k = 0; k < 3; k++)
        {
            var car = Kit.Put(sim, 2, p.S / 100 + 40, 60);
            Drive(sim, score, ref p, 6);
            sim.Despawn(car);
        }
        Assert.Equal(3, score.Overtakes);
    }

    [Fact]
    public void Contact_CancelsOvertakeAndChain()
    {
        var (sim, score) = Score();
        Kit.Put(sim, 2, 40, 60);
        var second = Kit.Put(sim, 2, 90, 60);
        var p = Kit.Player(0, Kit.Road().LaneCenterX(1), 120);
        bool lost = false;
        score.ChainLost += () => lost = true;
        Drive(sim, score, ref p, 3.5);
        Assert.Equal(1, score.Chain);
        score.OnContact(second);
        Assert.True(lost);
        Drive(sim, score, ref p, 5);
        Assert.True(second.S < p.S);
        Assert.Equal(1, score.Overtakes);
    }

    [Fact]
    public void BeingOvertaken_OrFarLane_GivesNothing()
    {
        var (sim, score) = Score();
        Kit.Put(sim, 0, -40, 120);              // едет сзади быстрее игрока
        var far = Kit.Put(sim, 0, 60, 40);      // через две полосы
        var p = Kit.Player(0, Kit.Road().LaneCenterX(3), 80);
        Drive(sim, score, ref p, 12);
        Assert.True(far.S < p.S);
        Assert.Equal(0, score.Overtakes);
    }

    [Fact]
    public void StandingBesideACar_GivesNoPoints()
    {
        var (sim, score) = Score();
        Kit.Put(sim, 2, 1, 60);
        var p = Kit.Player(0, Kit.Road().LaneCenterX(1), 60);
        Drive(sim, score, ref p, 30);
        Assert.Equal(0, score.OvertakeScore);
    }

    [Fact]
    public void HighClosingSpeedAtLowFrameRate_StillCounts()
    {
        var (sim, score) = Score();
        Kit.Put(sim, 2, 50, 30);
        var p = Kit.Player(0, Kit.Road().LaneCenterX(1), 300);
        for (int i = 0; i < 40; i++) // 10 Гц: больше корпуса за шаг
        {
            p.S += p.Speed * 0.1;
            sim.Step(0.1, p);
            score.Step(0.1, p, sim);
        }
        Assert.Equal(1, score.Overtakes);
    }

    [Fact]
    public void PausedTime_ChangesNothing()
    {
        var (sim, score) = Score();
        Kit.Put(sim, 2, 40, 60);
        var p = Kit.Player(0, Kit.Road().LaneCenterX(1), 120);
        Drive(sim, score, ref p, 4);
        long total = score.Total;
        double fraction = score.ChainFraction;
        for (int i = 0; i < 100000; i++)
            score.Step(0, p, sim); // пауза: шагов симуляции нет
        Assert.Equal(total, score.Total);
        Assert.Equal(fraction, score.ChainFraction);
        Assert.Equal(1, score.Chain);
    }

    [Fact]
    public void Multiplier_WeaveAndClosePass()
    {
        var (sim, score) = Score();
        var road = Kit.Road();
        // Змейка: машины поочерёдно справа и слева от траектории игрока
        for (int k = 0; k < 9; k++)
            Kit.Put(sim, k % 2 == 0 ? 2 : 0, 40 + k * 30, 50);
        var p = Kit.Player(0, road.LaneCenterX(1), 130);
        var events = new List<OvertakeEvent>();
        score.Overtaken += events.Add;
        Drive(sim, score, ref p, 16);
        Assert.Equal(9, events.Count);
        Assert.False(events[0].Weave);
        Assert.True(events[1].Weave);
        Assert.True(events[^1].Multiplier >= 3);
        Assert.Equal(9, score.BestChain);
        // Боковой просвет в соседней полосе около 167 см: это не «впритирку»
        Assert.All(events, e => Assert.False(e.Close));
        Drive(sim, score, ref p, 10);
        Assert.Equal(0, score.Chain); // серия погасла по времени симуляции
    }

    [Fact]
    public void Record_OnlyFromValidResult()
    {
        var (sim, score) = Score();
        var records = new GameRecords();
        var p = Kit.Player(0, 0, 100);
        Drive(sim, score, ref p, 2);
        Assert.False(records.Apply(score)); // слишком короткий заезд
        Assert.Equal(0, records.BestScore);
        Drive(sim, score, ref p, 30);
        Assert.True(records.Apply(score));
        long best = records.BestScore;
        Assert.True(best > 0);
        Assert.False(records.Apply(score)); // тот же результат — не новый рекорд
        score.Reset();
        score.MarkTainted();
        p.Speed = 9000;
        Drive(sim, score, ref p, 60);
        Assert.False(records.Apply(score));
        Assert.Equal(best, records.BestScore);
        Assert.Equal(4, records.Runs);
    }

    [Fact]
    public void Crash_LightTouchDoesNotEndRun_FrontalDoes()
    {
        var judge = new CrashJudge(new CrashConfig(), 1500);
        var id = new TrafficId(1, 1);
        double Impulse(double kmh) => 1500 * Units.KmhToCms(kmh);
        var light = judge.Impact(ContactSurface.Traffic, id, Impulse(3), Units.KmhToCms(4));
        Assert.Equal(ImpactClass.Light, light.Class);
        Assert.False(light.EndsRun);
        double damage = judge.Damage;
        // Повторные контакты той же пары в окне не множат урон
        for (int i = 0; i < 20; i++) { judge.Step(Kit.Dt); judge.Impact(ContactSurface.Traffic, id, Impulse(0.2), Units.KmhToCms(4)); }
        Assert.True(judge.Damage < damage + 25, $"Урон накручен повторными контактами: {judge.Damage}");
        Assert.False(judge.RunEnded);
        for (int i = 0; i < 120; i++) judge.Step(Kit.Dt);
        var fatal = judge.Impact(ContactSurface.Traffic, new TrafficId(2, 1), Impulse(45), Units.KmhToCms(80));
        Assert.True(fatal.EndsRun);
        Assert.Equal(ImpactClass.Fatal, fatal.Class);
        // После конца заезда новых событий нет
        Assert.Equal(ImpactClass.None, judge.Impact(ContactSurface.Traffic, id, Impulse(45), Units.KmhToCms(80)).Class);
    }

    [Fact]
    public void Crash_SolverSpikeIsBoundedByClosingSpeed()
    {
        var judge = new CrashJudge(new CrashConfig(), 1500);
        var r = judge.Impact(ContactSurface.Traffic, new TrafficId(1, 1), 1500 * Units.KmhToCms(500), Units.KmhToCms(3));
        Assert.False(r.EndsRun);
        Assert.InRange(r.DeltaKmh, 0, 5);
    }

    [Fact]
    public void Crash_ManyMediumHitsExhaustDurability_AndScrapeWearsOut()
    {
        var judge = new CrashJudge(new CrashConfig(), 1500);
        int hits = 0;
        while (!judge.RunEnded && hits < 50)
        {
            hits++;
            judge.Impact(ContactSurface.Traffic, new TrafficId(hits, 1), 1500 * Units.KmhToCms(10), Units.KmhToCms(20));
            for (int i = 0; i < 60; i++) judge.Step(Kit.Dt);
        }
        Assert.InRange(hits, 2, 6);
        judge.Reset();
        double t = 0;
        while (!judge.Scrape(Kit.Dt)) t += Kit.Dt;
        Assert.InRange(t, 15, 25);
    }
}
