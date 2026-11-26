namespace ServiceCentre.Domain.Common;

// A business rule was broken (e.g. invalid status change, not enough stock).
// Code is a stable, machine-readable id such as "ticket.invalid_transition" that clients can
// switch on; the API returns it as 409 Conflict (or 404 when the code ends with "_not_found").
public class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
