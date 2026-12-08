using EducationExam.Application.Abstractions.Time;

namespace EducationExam.Infrastructure.Time;

public sealed class TurkeyClock(TimeProvider timeProvider) : IClock
{
    private static readonly TimeZoneInfo TurkeyTimeZone = ResolveTimeZone();

    /// <summary>Turkey time zone for components created before DI (e.g. logging).</summary>
    public static TimeZoneInfo Zone => TurkeyTimeZone;

    public TimeZoneInfo TimeZone => TurkeyTimeZone;

    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    public DateTime Now => ToTurkeyTime(UtcNow);

    public DateOnly Today => DateOnly.FromDateTime(Now);

    public DateTime ToTurkeyTime(DateTimeOffset value) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(value, TurkeyTimeZone).DateTime, DateTimeKind.Unspecified);

    private static TimeZoneInfo ResolveTimeZone()
    {
        // IANA id works on Linux and on Windows with ICU; Windows id is the fallback.
        foreach (var id in new[] { "Europe/Istanbul", "Turkey Standard Time" })
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var tz))
                return tz;
        }

        // Turkey has been fixed at UTC+3 (no DST) since 2016.
        return TimeZoneInfo.CreateCustomTimeZone("Turkey", TimeSpan.FromHours(3), "Türkiye", "Türkiye");
    }
}
