namespace EducationExam.Application.Abstractions.Time;

/// <summary>
/// Single source of current time. Always Turkey local time (Europe/Istanbul, UTC+3),
/// independent of the hosting server's time zone. The database never generates timestamps.
/// </summary>
public interface IClock
{
    TimeZoneInfo TimeZone { get; }

    /// <summary>Current Turkey local time.</summary>
    DateTime Now { get; }

    DateOnly Today { get; }

    DateTimeOffset UtcNow { get; }

    DateTime ToTurkeyTime(DateTimeOffset value);
}
