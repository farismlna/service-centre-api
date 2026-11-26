using ServiceCentre.Application.Abstractions;

namespace ServiceCentre.Infrastructure.Time;

public sealed class SystemClock(TimeProvider time) : IClock
{
    public DateTime UtcNow => time.GetUtcNow().UtcDateTime;
}
