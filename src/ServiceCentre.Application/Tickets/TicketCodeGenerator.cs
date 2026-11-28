using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Application.Common;

namespace ServiceCentre.Application.Tickets;

// Ticket codes read like the shop's paper slips: SC-<WIB date>-<number of the day>,
// e.g. SC-20260302-0003 is the third ticket received on 2 March (Jakarta time).
// Two tickets created in the very same instant could compute the same number; the unique
// index on Code then rejects the second one (409 resource.duplicate) instead of storing a duplicate.
public class TicketCodeGenerator(IAppDbContext db, IClock clock)
{
    public async Task<string> NextAsync(CancellationToken ct)
    {
        var prefix = $"SC-{WibTime.ToWib(clock.UtcNow):yyyyMMdd}-";
        var todayCount = await db.ServiceTickets.CountAsync(t => t.Code.StartsWith(prefix), ct);
        return $"{prefix}{todayCount + 1:D4}";
    }
}
