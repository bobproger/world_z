using Shashki.Core;
using Xunit;

namespace Core.Tests;

public class StuckWatchTests
{
    private static bool Run(StuckWatch w, double seconds, double throttle, double kmh)
    {
        bool stuck = false;
        for (double t = 0; t < seconds; t += 1 / 60.0)
            stuck = w.Step(1 / 60.0, throttle, kmh);
        return stuck;
    }

    [Fact]
    public void PushingAgainstObstacle_IsStuck_UntilDrivingAgain()
    {
        var w = new StuckWatch();
        Assert.False(Run(w, 1.3, 1, 0.5));
        Assert.True(Run(w, 0.5, 1, 0.5));
        Assert.True(Run(w, 2, 0, -12));  // сдаёт назад: подсказка остаётся, пока не поедет вперёд
        Assert.False(Run(w, 0.1, 1, 14));
        Assert.False(Run(w, 1, 1, 0));
    }

    [Fact]
    public void StandingWithoutThrottle_OrStarting_IsNotStuck()
    {
        var w = new StuckWatch();
        Assert.False(Run(w, 20, 0, 0));
        Assert.False(Run(w, 1, 1, 2));
        Assert.False(Run(w, 1, 1, 7));
        Assert.False(Run(w, 1, 1, 2));
    }
}
