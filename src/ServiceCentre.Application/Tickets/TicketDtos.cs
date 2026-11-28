using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Domain.Tickets;

namespace ServiceCentre.Application.Tickets;

public record TicketSummaryDto(
    int Id, string Code, string Status, string CustomerName, string DeviceLabel,
    string? TechnicianName, decimal TotalAmount, DateTime CreatedAt);

public record TicketDetailDto(
    int Id, string Code, string Status, string CustomerName, string DeviceLabel,
    int? TechnicianId, string? TechnicianName, decimal TotalAmount, DateTime CreatedAt,
    string Complaint, string? Diagnosis, decimal LabourCost,
    IReadOnlyList<TicketPartDto> Parts, PaymentDto? Payment,
    DateTime? CompletedAt, DateTime? PickedUpAt);

public record TicketPartDto(int Id, int SparePartId, string Sku, string Name, int Quantity, decimal UnitPrice, decimal Subtotal);

public record PaymentDto(decimal Amount, string Method, DateTime PaidAt, string ReceivedBy);

public record TicketHistoryDto(string? FromStatus, string ToStatus, string ChangedBy, DateTime ChangedAt, string? Note);

public record CreateTicketRequest(int DeviceId, string Complaint, int? TechnicianId);

public record AssignTechnicianRequest(int? TechnicianId);

public record UpdateDiagnosisRequest(string? Diagnosis, decimal LabourCost);

public record ChangeStatusRequest(TicketStatus Status, string? Note);

public record AddTicketPartRequest(int SparePartId, int Quantity);

public record RecordPaymentRequest(decimal Amount, PaymentMethod Method);

public record TicketListQuery : PagedQuery
{
    // Newest tickets first unless the client asks otherwise.
    public TicketListQuery() => SortDir = "desc";

    public TicketStatus? Status { get; init; }
    public int? TechnicianId { get; init; }

    // For technicians a missing value means "only my tickets"; pass false to see everyone's.
    public bool? AssignedToMe { get; init; }

    // Dates in WIB (the shop's local calendar), inclusive.
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    // Matches the ticket code or the customer's name.
    public string? Search { get; init; }
}
