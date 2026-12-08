using EducationExam.Infrastructure.Time;
using Serilog.Core;
using Serilog.Events;

namespace EducationExam.Api.Logging;

/// <summary>Adds the event time in Turkey time (+03:00), independent of the host time zone.</summary>
public sealed class TurkeyTimeEnricher : ILogEventEnricher
{
    public const string PropertyName = "LogTime";

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var turkeyTime = TimeZoneInfo.ConvertTime(logEvent.Timestamp, TurkeyClock.Zone);
        logEvent.AddOrUpdateProperty(new LogEventProperty(PropertyName, new ScalarValue(turkeyTime)));
    }
}
