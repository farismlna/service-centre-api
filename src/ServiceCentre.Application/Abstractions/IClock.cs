namespace ServiceCentre.Application.Abstractions;

// Business "now" (ticket timestamps, ticket codes, reports). Injected so tests can pin the time.
public interface IClock
{
    DateTime UtcNow { get; }
}
