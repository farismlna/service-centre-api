using ServiceCentre.Application.Abstractions;

namespace ServiceCentre.IntegrationTests.Infrastructure;

// Lets a test pin "now" (e.g. to check ticket codes around WIB midnight).
public sealed class FakeClock : IClock
{
    public DateTime UtcNow { get; set; } = DateTime.UtcNow;
}
