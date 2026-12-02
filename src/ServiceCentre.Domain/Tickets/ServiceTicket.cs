using ServiceCentre.Domain.Common;
using ServiceCentre.Domain.Customers;
using ServiceCentre.Domain.Inventory;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Domain.Tickets;

// The service ticket is where the business rules live: which status changes are allowed,
// when parts and diagnosis can still change, and when a ticket may be paid and handed back.
// Every rule is a method here, so it is enforced the same way from any caller and can be
// unit-tested without a database.
public class ServiceTicket
{
    // The whole state machine in one table. PickedUp is reachable only through RecordPayment,
    // so it is deliberately not listed as a target here.
    private static readonly Dictionary<TicketStatus, TicketStatus[]> AllowedTransitions = new()
    {
        [TicketStatus.Received] = [TicketStatus.InProgress, TicketStatus.Cancelled],
        [TicketStatus.InProgress] = [TicketStatus.Completed, TicketStatus.Cancelled],
        [TicketStatus.Completed] = [],
        [TicketStatus.PickedUp] = [],
        [TicketStatus.Cancelled] = [],
    };

    private readonly List<TicketPart> _parts = [];
    private readonly List<TicketStatusHistory> _history = [];

    // Used by EF Core when loading rows. New tickets go through Create.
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

    public decimal TotalAmount => LabourCost + _parts.Sum(p => p.Quantity * p.UnitPrice);

    public static ServiceTicket Create(string code, int deviceId, string complaint, int? technicianId, int createdByUserId, DateTime nowUtc)
    {
        var ticket = new ServiceTicket
        {
            Code = code,
            DeviceId = deviceId,
            Complaint = complaint,
            TechnicianId = technicianId,
            Status = TicketStatus.Received,
            CreatedAt = nowUtc,
        };
        ticket._history.Add(new TicketStatusHistory(null, TicketStatus.Received, createdByUserId, nowUtc, note: null));
        return ticket;
    }

    public void ChangeStatus(TicketStatus to, int userId, DateTime nowUtc, string? note = null)
    {
        if (to == TicketStatus.PickedUp)
        {
            throw new DomainException("ticket.payment_required", "A ticket becomes PickedUp only by recording its payment.");
        }
        if (!AllowedTransitions[Status].Contains(to))
        {
            throw new DomainException("ticket.invalid_transition", $"Cannot change a ticket from {Status} to {to}.");
        }
        if (to == TicketStatus.InProgress && TechnicianId is null)
        {
            throw new DomainException("ticket.technician_required", "Assign a technician before starting work.");
        }

        if (to == TicketStatus.Completed)
        {
            CompletedAt = nowUtc;
        }
        if (to == TicketStatus.Cancelled)
        {
            // Parts taken for this ticket go back on the shelf.
            foreach (var line in _parts)
            {
                RequireLoaded(line).ReturnFromTicket(line.Quantity, this, StockMovementType.TicketCancelled, userId, nowUtc);
            }
        }

        MoveTo(to, userId, nowUtc, note);
    }

    public void AssignTechnician(int? technicianId)
    {
        switch (Status)
        {
            case TicketStatus.Received:
                TechnicianId = technicianId;
                break;
            case TicketStatus.InProgress when technicianId is null:
                throw new DomainException("ticket.technician_required", "A ticket in progress must keep a technician.");
            case TicketStatus.InProgress:
                TechnicianId = technicianId;
                break;
            default:
                throw NotEditable();
        }
    }

    public void UpdateDiagnosis(string? diagnosis, decimal labourCost)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(labourCost);
        EnsureOpen();

        Diagnosis = diagnosis;
        LabourCost = labourCost;
    }

    public TicketPart AddPart(SparePart part, int quantity, int userId, DateTime nowUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        EnsureInProgress();

        part.TakeForTicket(quantity, this, userId, nowUtc); // throws stock.insufficient before anything is added
        var line = new TicketPart(part, quantity);
        _parts.Add(line);
        return line;
    }

    public void RemovePart(int ticketPartId, int userId, DateTime nowUtc)
    {
        EnsureInProgress();

        var line = _parts.FirstOrDefault(p => p.Id == ticketPartId)
            ?? throw new DomainException("ticket.part_not_found", $"Ticket part {ticketPartId} is not on this ticket.");
        RequireLoaded(line).ReturnFromTicket(line.Quantity, this, StockMovementType.ReturnedFromTicket, userId, nowUtc);
        _parts.Remove(line);
    }

    public Payment RecordPayment(decimal amount, PaymentMethod method, int receivedByUserId, DateTime nowUtc)
    {
        if (Status != TicketStatus.Completed)
        {
            throw new DomainException("ticket.invalid_transition", $"Only a Completed ticket can be paid (this one is {Status}).");
        }
        if (amount != TotalAmount)
        {
            throw new DomainException("payment.amount_mismatch", $"Payment must equal the bill: {TotalAmount:0.##}, got {amount:0.##}.");
        }

        Payment = new Payment(amount, method, nowUtc, receivedByUserId);
        PickedUpAt = nowUtc;
        MoveTo(TicketStatus.PickedUp, receivedByUserId, nowUtc, note: null);
        return Payment;
    }

    private void MoveTo(TicketStatus to, int userId, DateTime nowUtc, string? note)
    {
        _history.Add(new TicketStatusHistory(Status, to, userId, nowUtc, note));
        Status = to;
    }

    // Diagnosis and labour cost stay editable until the work is finished.
    private void EnsureOpen()
    {
        if (Status is not (TicketStatus.Received or TicketStatus.InProgress))
        {
            throw NotEditable();
        }
    }

    // Parts can only be taken while someone is actually working on the device.
    private void EnsureInProgress()
    {
        if (Status != TicketStatus.InProgress)
        {
            throw NotEditable();
        }
    }

    private DomainException NotEditable() =>
        new("ticket.not_editable", $"A ticket that is {Status} can no longer be changed this way.");

    // Restocking needs the SparePart entity; the service must Include it when loading the ticket.
    private static SparePart RequireLoaded(TicketPart line) =>
        line.SparePart ?? throw new InvalidOperationException(
            $"TicketPart {line.Id} was loaded without its SparePart. Include Parts.SparePart when loading the ticket.");
}
