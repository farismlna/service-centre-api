using ServiceCentre.Domain.Users;

namespace ServiceCentre.Domain.Tickets;

public class TicketStatusHistory
{
    private TicketStatusHistory() { }

    internal TicketStatusHistory(TicketStatus? fromStatus, TicketStatus toStatus, int changedByUserId, DateTime changedAt, string? note)
    {
        FromStatus = fromStatus;
        ToStatus = toStatus;
        ChangedByUserId = changedByUserId;
        ChangedAt = changedAt;
        Note = note;
    }

    public int Id { get; private set; }
    public int TicketId { get; private set; }
    public TicketStatus? FromStatus { get; private set; }
    public TicketStatus ToStatus { get; private set; }
    public int ChangedByUserId { get; private set; }
    public User? ChangedBy { get; private set; }
    public DateTime ChangedAt { get; private set; }
    public string? Note { get; private set; }
}
