using ServiceCentre.Domain.Customers;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Domain.Tickets;

public class ServiceTicket
{
    private readonly List<TicketPart> _parts = [];
    private readonly List<TicketStatusHistory> _history = [];

    // Used by EF Core. Tickets are created through ServiceTicket.Create (added in Task 8).
    private ServiceTicket() { }

    public int Id { get; private set; }
    public string Code { get; private set; } = null!;
    public int DeviceId { get; private set; }
    public Device? Device { get; private set; }
    public string Complaint { get; private set; } = null!;
    public string? Diagnosis { get; private set; }
    public int? TechnicianId { get; private set; }
    public User? Technician { get; private set; }
    public TicketStatus Status { get; private set; }
    public decimal LabourCost { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    public DateTime? PickedUpAt { get; private set; }
    public Payment? Payment { get; private set; }

    // Read-only views: outside code cannot Add/Remove directly, only through ticket methods.
    public IReadOnlyCollection<TicketPart> Parts => _parts;
    public IReadOnlyCollection<TicketStatusHistory> History => _history;
}
