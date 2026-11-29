using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Application.Common;
using ServiceCentre.Domain.Tickets;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Application.Reports;

// Read-only reports for the owner. Each one is a single SQL query: the database does the
// grouping and counting, and only the small result set comes back to the API.
public class ReportService(IAppDbContext db, IClock clock)
{
    public async Task<IReadOnlyList<MonthlyRevenueDto>> RevenueByMonthAsync(RevenueQuery query, CancellationToken ct)
    {
        var year = query.Year ?? WibTime.ToWib(clock.UtcNow).Year;

        // Payments are stored in UTC, but "January" means January in Jakarta. Filter on the
        // UTC instants where the WIB year starts and ends, then shift by +7 hours to pick the month.
        var fromUtc = WibTime.StartOfWibDayUtc(new DateOnly(year, 1, 1));
        var toUtc = WibTime.StartOfWibDayUtc(new DateOnly(year + 1, 1, 1));
        var offsetHours = WibTime.Offset.TotalHours;

        var rows = await db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= fromUtc && p.PaidAt < toUtc)
            .GroupBy(p => p.PaidAt.AddHours(offsetHours).Month)
            .Select(g => new { Month = g.Key, Revenue = g.Sum(p => p.Amount), Count = g.Count() })
            .ToListAsync(ct);

        // Always 12 rows, so a chart never has gaps for months without payments.
        return Enumerable.Range(1, 12)
            .Select(month => rows.FirstOrDefault(r => r.Month == month) is { } row
                ? new MonthlyRevenueDto(month, row.Revenue, row.Count)
                : new MonthlyRevenueDto(month, 0m, 0))
            .ToList();
    }

    public async Task<IReadOnlyList<TechnicianWorkloadDto>> TechnicianWorkloadAsync(WorkloadQuery query, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(WibTime.ToWib(clock.UtcNow));
        var to = query.To ?? today;
        var from = query.From ?? to.AddDays(-29);
        var fromUtc = WibTime.StartOfWibDayUtc(from);
        var toUtc = WibTime.StartOfWibDayUtc(to.AddDays(1)); // inclusive end date

        // Two correlated COUNT subqueries per technician, all in one round trip.
        return await db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Technician && u.IsActive)
            .OrderBy(u => u.FullName)
            .Select(u => new TechnicianWorkloadDto(
                u.Id,
                u.FullName,
                db.ServiceTickets.Count(t => t.TechnicianId == u.Id
                    && (t.Status == TicketStatus.Received || t.Status == TicketStatus.InProgress)),
                db.ServiceTickets.Count(t => t.TechnicianId == u.Id
                    && t.CompletedAt >= fromUtc && t.CompletedAt < toUtc)))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<LowStockDto>> LowStockAsync(CancellationToken ct) =>
        await db.SpareParts.AsNoTracking()
            .Where(p => p.Stock <= p.MinStock)
            .OrderBy(p => p.Stock - p.MinStock) // most urgent (furthest below minimum) first
            .ThenBy(p => p.Name)
            .Select(p => new LowStockDto(p.Id, p.Sku, p.Name, p.Stock, p.MinStock))
            .ToListAsync(ct);
}
