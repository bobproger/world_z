using System;
using Shashki.Core;
using Xunit;

namespace Core.Tests;

public class WreckGripTests
{
    private const double H = 1 / 60.0, Mass = 700;

    [Fact]
    public void RollsFirst_ThenBrakes()
    {
        double v = 2000, t = 0, atReaction = 0;
        while (v > 1 && t < 30)
        {
            v += WreckGrip.Axle(v, 0, Mass, WreckGrip.Brake(t), H).Along / Mass * H;
            t += H;
            if (t < WreckGrip.Reaction) atReaction = v;
        }
        Assert.InRange(atReaction, 1950, 2000);  // первую секунду катится почти свободно
        Assert.InRange(t, 6, 7);                 // с 72 км/ч останавливается за шесть с половиной секунд
    }

    [Fact]
    public void PushedForward_DoesNotSlideSideways()
    {
        // Толкают вбок с ускорением 1,2 м/с², как при трении бамперов: боковая скорость не накапливается
        double side = 0;
        for (int i = 0; i < 600; i++)
            side += 120 * H + WreckGrip.Axle(1500, side, Mass, WreckGrip.BrakeCms2, H).Across / Mass * H;
        Assert.InRange(side, 0, 10);
    }

    [Fact]
    public void ForceNeverExceedsGrip_AndNeverAccelerates()
    {
        var random = new Random(4);
        for (int i = 0; i < 20000; i++)
        {
            double f = (random.NextDouble() - 0.5) * 8000, s = (random.NextDouble() - 0.5) * 4000;
            var (along, across) = WreckGrip.Axle(f, s, Mass, WreckGrip.Brake(random.NextDouble() * 3), H);
            Assert.True(Math.Sqrt(along * along + across * across) <= WreckGrip.GripCms2 * Mass * 1.0001);
            double nf = f + along / Mass * H, ns = s + across / Mass * H;
            Assert.True(nf * nf + ns * ns <= f * f + s * s + 1e-6);
        }
        Assert.Equal((0.0, 0.0), WreckGrip.Axle(0, 0, Mass, 480, H));
    }
}
