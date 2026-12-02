using System.Linq.Expressions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Application.Common;
using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Domain.Tickets;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Application.Tickets;

// Orchestrates ticket use cases: loads data, checks WHO may do something (roles, ownership),
// then lets the ServiceTicket entity decide WHETHER it is allowed (status rules), and saves.
// Each operation is one SaveChangesAsync call, so it commits as one database transaction.
public class TicketService(IAppDbContext db, IClock clock, ICurrentUser currentUser, TicketCodeGenerator codes)
{
    private static readonly Dictionary<string, Expression<Func<ServiceTicket, object>>> Sorts = new()
    {
        ["createdAt"] = t => t.CreatedAt,
        ["code"] = t => t.Code,
        ["status"] = t => t.Status,
    };

    public static IEnumerable<string> SortKeys => Sorts.Keys;

    private const int MaxCodeAttempts = 10;

    public async Task<PagedResult<TicketSummaryDto>> ListAsync(TicketListQuery query, CancellationToken ct)
    {
        var tickets = db.ServiceTickets.AsNoTracking();

        var onlyMine = query.AssignedToMe ?? currentUser.Role == UserRole.Technician;
        if (onlyMine)
        {
            var me = currentUser.UserId;
            tickets = tickets.Where(t => t.TechnicianId == me);
        }
        if (query.Status is { } status)
        {
            tickets = tickets.Where(t => t.Status == status);
        }
        if (query.TechnicianId is { } technicianId)
        {
            tickets = tickets.Where(t => t.TechnicianId == technicianId);
        }
        if (query.From is { } from)
        {
            var fromUtc = WibTime.StartOfWibDayUtc(from);
            tickets = tickets.Where(t => t.CreatedAt >= fromUtc);
        }
        if (query.To is { } to)
        {
            var toUtc = WibTime.StartOfWibDayUtc(to.AddDays(1)); // inclusive end date
            tickets = tickets.Where(t => t.CreatedAt < toUtc);
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            tickets = tickets.Where(t => t.Code.Contains(query.Search) || t.Device!.Customer!.Name.Contains(query.Search));
        }

        return await tickets
            .ApplySort(query.SortBy, query.SortDir, Sorts, "createdAt")
            .Select(t => new TicketSummaryDto(
                t.Id,
                t.Code,
                t.Status.ToString(),
                t.Device!.Customer!.Name,
                t.Device.Brand + " " + t.Device.Model,
                t.Technician != null ? t.Technician.FullName : null,
                t.LabourCost + t.Parts.Sum(p => p.Quantity * p.UnitPrice),
                t.CreatedAt))
            .ToPagedResultAsync(query, ct);
    }

    public async Task<TicketDetailDto> GetAsync(int id, CancellationToken ct)
    {
        var ticket = await db.ServiceTickets.AsNoTracking()
            .Include(t => t.Device!).ThenInclude(d => d.Customer)
            .Include(t => t.Technician)
            .Include(t => t.Parts).ThenInclude(p => p.SparePart)
            .Include(t => t.Payment!).ThenInclude(p => p.ReceivedBy)
            .SingleOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new NotFoundException("Ticket", id);
        return ToDetail(ticket);
    }

    public async Task<IReadOnlyList<TicketHistoryDto>> GetHistoryAsync(int id, CancellationToken ct)
    {
        if (!await db.ServiceTickets.AnyAsync(t => t.Id == id, ct))
        {
            throw new NotFoundException("Ticket", id);
        }

        var entries = await db.TicketStatusHistories.AsNoTracking()
            .Include(h => h.ChangedBy)
            .Where(h => h.TicketId == id)
            .OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .ToListAsync(ct);

        return entries
            .Select(h => new TicketHistoryDto(h.FromStatus?.ToString(), h.ToStatus.ToString(), h.ChangedBy!.FullName, h.ChangedAt, h.Note))
            .ToList();
    }

    public async Task<TicketDetailDto> CreateAsync(CreateTicketRequest request, CancellationToken ct)
    {
        if (!await db.Devices.AnyAsync(d => d.Id == request.DeviceId, ct))
        {
            throw new NotFoundException("Device", request.DeviceId);
        }
        await EnsureActiveTechnicianAsync(request.TechnicianId, ct);

        // Requests arriving together count the same tickets for the day and pick the same code;
        // the unique index on Code lets only one of them in. The others retry with a fresh count.
        // Every round lets at least one request through, so N simultaneous requests need at most
        // N attempts; the cap only stops an endless loop if something else keeps failing.
        for (var attempt = 1; ; attempt++)
        {
            var code = await codes.NextAsync(ct);
            var ticket = ServiceTicket.Create(code, request.DeviceId, request.Complaint, request.TechnicianId, currentUser.UserId, clock.UtcNow);
            db.ServiceTickets.Add(ticket);
            try
            {
                await db.SaveChangesAsync(ct);
                return await GetAsync(ticket.Id, ct);
            }
            catch (DbUpdateException) when (attempt < MaxCodeAttempts)
            {
                // Nothing was saved. Drop the failed ticket (only reads happened before it, so the
                // tracker holds nothing else) and retry only if its code was the problem.
                db.ChangeTracker.Clear();
                if (!await db.ServiceTickets.AnyAsync(t => t.Code == code, ct))
                {
                    throw;
                }
            }
        }
    }

    public async Task<TicketDetailDto> AssignTechnicianAsync(int id, AssignTechnicianRequest request, CancellationToken ct)
    {
        var ticket = await LoadForUpdateAsync(id, ct);
        await EnsureActiveTechnicianAsync(request.TechnicianId, ct);

        ticket.AssignTechnician(request.TechnicianId);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<TicketDetailDto> UpdateDiagnosisAsync(int id, UpdateDiagnosisRequest request, CancellationToken ct)
    {
        var ticket = await LoadForUpdateAsync(id, ct);
        EnsureCanWorkOn(ticket);

        ticket.UpdateDiagnosis(request.Diagnosis, request.LabourCost);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<TicketDetailDto> ChangeStatusAsync(int id, ChangeStatusRequest request, CancellationToken ct)
    {
        var ticket = await LoadForUpdateAsync(id, ct);

        // WHO may ask for this change is checked here (403); WHETHER the ticket allows it is
        // the entity's job (409). Checking roles first keeps a wrong role from learning ticket state.
        if (request.Status == TicketStatus.Cancelled)
        {
            if (currentUser.Role is not (UserRole.Admin or UserRole.Cashier))
            {
                throw new ForbiddenException("Only the front desk (Admin or Cashier) can cancel a ticket.");
            }
        }
        else
        {
            EnsureCanWorkOn(ticket);
        }

        ticket.ChangeStatus(request.Status, currentUser.UserId, clock.UtcNow, request.Note);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<TicketPartDto> AddPartAsync(int id, AddTicketPartRequest request, CancellationToken ct)
    {
        var ticket = await LoadForUpdateAsync(id, ct);
        EnsureCanWorkOn(ticket);
        var part = await db.SpareParts.SingleOrDefaultAsync(p => p.Id == request.SparePartId, ct)
            ?? throw new NotFoundException("Spare part", request.SparePartId);

        var line = ticket.AddPart(part, request.Quantity, currentUser.UserId, clock.UtcNow); // deducts stock in memory

        // One SaveChanges = one transaction: INSERT the ticket line and the stock movement + UPDATE the stock.
        // The stock UPDATE carries "WHERE RowVersion = <value we read>". If another request
        // changed this spare part since we loaded it, no row matches, EF throws
        // DbUpdateConcurrencyException, the transaction rolls back and the API answers
        // 409 stock.concurrency_conflict — so two technicians can never both take the last unit.
        await db.SaveChangesAsync(ct);

        return new TicketPartDto(line.Id, part.Id, part.Sku, part.Name, line.Quantity, line.UnitPrice, line.Quantity * line.UnitPrice);
    }

    public async Task RemovePartAsync(int id, int ticketPartId, CancellationToken ct)
    {
        var ticket = await LoadForUpdateAsync(id, ct);
        EnsureCanWorkOn(ticket);

        ticket.RemovePart(ticketPartId, currentUser.UserId, clock.UtcNow); // restocks; unknown id -> ticket.part_not_found (404)
        await db.SaveChangesAsync(ct);
    }

    // Front desk only (enforced by the controller). The ticket checks it is Completed and that
    // the amount equals the bill, then moves itself to PickedUp — the only way to get there.
    public async Task<PaymentDto> RecordPaymentAsync(int id, RecordPaymentRequest request, CancellationToken ct)
    {
        var ticket = await LoadForUpdateAsync(id, ct); // parts are loaded, so TotalAmount is complete

        ticket.RecordPayment(request.Amount, request.Method, currentUser.UserId, clock.UtcNow);
        await db.SaveChangesAsync(ct);

        return (await GetAsync(id, ct)).Payment!;
    }

    // Tracked load with the spare parts, because cancelling or removing a part restocks them.
    private async Task<ServiceTicket> LoadForUpdateAsync(int id, CancellationToken ct) =>
        await db.ServiceTickets
            .Include(t => t.Parts).ThenInclude(p => p.SparePart)
            .SingleOrDefaultAsync(t => t.Id == id, ct)
        ?? throw new NotFoundException("Ticket", id);

    // Repair work (status, diagnosis, parts) belongs to the assigned technician; Admin can step in.
    private void EnsureCanWorkOn(ServiceTicket ticket)
    {
        var allowed = currentUser.Role == UserRole.Admin
            || (currentUser.Role == UserRole.Technician && ticket.TechnicianId == currentUser.UserId);
        if (!allowed)
        {
            throw new ForbiddenException("Only the assigned technician or an admin can work on this ticket.");
        }
    }

    private async Task EnsureActiveTechnicianAsync(int? technicianId, CancellationToken ct)
    {
        if (technicianId is null)
        {
            return;
        }

        var isTechnician = await db.Users.AnyAsync(u => u.Id == technicianId && u.Role == UserRole.Technician && u.IsActive, ct);
        if (!isTechnician)
        {
            // Same 400 shape as the request validators, pointing at the offending field.
            throw new ValidationException([new ValidationFailure(nameof(CreateTicketRequest.TechnicianId), "TechnicianId must be an active technician.")]);
        }
    }

    private static TicketDetailDto ToDetail(ServiceTicket t) => new(
        t.Id,
        t.Code,
        t.Status.ToString(),
        t.Device!.Customer!.Name,
        $"{t.Device.Brand} {t.Device.Model}",
        t.TechnicianId,
        t.Technician?.FullName,
        t.TotalAmount,
        t.CreatedAt,
        t.Complaint,
        t.Diagnosis,
        t.LabourCost,
        t.Parts.OrderBy(p => p.Id)
            .Select(p => new TicketPartDto(p.Id, p.SparePartId, p.SparePart!.Sku, p.SparePart.Name, p.Quantity, p.UnitPrice, p.Quantity * p.UnitPrice))
            .ToList(),
        t.Payment is null ? null : new PaymentDto(t.Payment.Amount, t.Payment.Method.ToString(), t.Payment.PaidAt, t.Payment.ReceivedBy!.FullName),
        t.CompletedAt,
        t.PickedUpAt);
}
