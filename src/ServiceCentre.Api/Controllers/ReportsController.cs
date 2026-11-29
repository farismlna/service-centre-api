using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ServiceCentre.Application.Reports;

namespace ServiceCentre.Api.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize(Roles = "Admin")]
public class ReportsController(ReportService reports) : ControllerBase
{
    // GET /api/reports/revenue?year=2026
    [HttpGet("revenue")]
    public Task<IReadOnlyList<MonthlyRevenueDto>> Revenue([FromQuery] RevenueQuery query, CancellationToken ct) =>
        reports.RevenueByMonthAsync(query, ct);

    // GET /api/reports/technician-workload?from=2026-11-01&to=2026-11-30
    [HttpGet("technician-workload")]
    public Task<IReadOnlyList<TechnicianWorkloadDto>> TechnicianWorkload([FromQuery] WorkloadQuery query, CancellationToken ct) =>
        reports.TechnicianWorkloadAsync(query, ct);

    // GET /api/reports/low-stock
    [HttpGet("low-stock")]
    public Task<IReadOnlyList<LowStockDto>> LowStock(CancellationToken ct) => reports.LowStockAsync(ct);
}
