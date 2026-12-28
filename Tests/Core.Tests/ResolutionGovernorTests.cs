using Shashki.Core;
using Xunit;

namespace Core.Tests;

public class ResolutionGovernorTests
{
    private const double Target = 1000.0 / 30;

    /// <summary>Телефон с вертикальной синхронизацией: кадр не бывает короче цели, GPU растёт с площадью картинки.</summary>
    private static (int Changes, double Slow) Drive(ResolutionGovernor g, double seconds, System.Func<double, double> cost)
    {
        int changes = 0;
        double time = 0, slow = 0;
        while (time < seconds)
        {
            double ms = System.Math.Max(Target, cost(g.Scale));
            time += ms / 1000;
            if (ms > Target * 1.1)
                slow += ms / 1000;
            if (g.Add(ms))
                changes++;
        }
        return (changes, slow);
    }

    [Fact]
    public void FastPhone_KeepsFullResolution()
    {
        var g = new ResolutionGovernor(Target, 0.6);
        Assert.Equal(0, Drive(g, 600, _ => 12).Changes);
        Assert.Equal(1, g.Scale);
    }

    [Fact]
    public void SlowGpu_SettlesWhereFrameFits()
    {
        var g = new ResolutionGovernor(Target, 0.6);
        var run = Drive(g, 1800, s => 6 + 44 * s * s); // при полном разрешении 50 мс
        Assert.InRange(6 + 44 * g.Scale * g.Scale, 20, 50);
        Assert.InRange(g.Scale, 0.68, 0.86);
        Assert.True(run.Slow < 60, "медленных секунд " + run.Slow); // не больше 3 % получаса вместе с пробами
        Assert.True(run.Changes < 24, "переключений " + run.Changes);
    }

    [Fact]
    public void ProcessorBound_ReturnsSharpness()
    {
        var g = new ResolutionGovernor(Target, 0.6);
        double lowest = 1, time = 0, sharp = 0;
        while (time < 600)
        {
            g.Add(45);
            time += 0.045;
            lowest = System.Math.Min(lowest, g.Scale);
            if (g.Scale > 0.99) sharp += 0.045;
        }
        Assert.True(lowest < 1);
        Assert.True(sharp > 540, "чёткая картинка " + sharp + " с");
    }

    [Fact]
    public void Heating_LowersThenRecovers()
    {
        var g = new ResolutionGovernor(Target, 0.6);
        Drive(g, 60, s => 30 * s * s);
        Assert.Equal(1, g.Scale);
        Drive(g, 60, s => 46 * s * s);
        Assert.True(g.Scale < 0.95);
        Drive(g, 600, s => 28 * s * s);
        Assert.Equal(1, g.Scale, 6);
    }

    [Fact]
    public void SpikesAndPausesAreIgnored()
    {
        var g = new ResolutionGovernor(Target, 0.6);
        for (int i = 0; i < 3000; i++)
            Assert.False(g.Add(i % 40 == 0 ? 900 : Target));
        for (int i = 0; i < 40; i++)
        {
            for (int k = 0; k < 30; k++) Assert.False(g.Add(50)); // 1,5 с медленных кадров, затем пауза
            g.Interrupt();
        }
        Assert.Equal(1, g.Scale);
    }

    [Fact]
    public void NeverLeavesLimits()
    {
        var g = new ResolutionGovernor(Target, 0.6);
        g.Reset(0.85);
        var random = new System.Random(3);
        for (int i = 0; i < 200000; i++)
        {
            g.Add(20 + random.NextDouble() * 60);
            Assert.InRange(g.Scale, 0.6 - 1e-9, 0.85 + 1e-9);
        }
        g.Reset(0.4);
        Assert.Equal(0.6, g.Scale);
    }
}
