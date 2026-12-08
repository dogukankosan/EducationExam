using EducationExam.Infrastructure.Time;

namespace EducationExam.Tests.Time;

public class TurkeyClockTests
{
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    [Fact]
    public void Now_IsUtcPlusThree_RegardlessOfServerTimeZone()
    {
        var clock = new TurkeyClock(new FixedTimeProvider(new DateTimeOffset(2026, 12, 7, 21, 30, 0, TimeSpan.Zero)));

        Assert.Equal(new DateTime(2026, 12, 8, 0, 30, 0), clock.Now);
        Assert.Equal(new DateOnly(2026, 12, 8), clock.Today);
        Assert.Equal(DateTimeKind.Unspecified, clock.Now.Kind);
    }
}
