using ServiceCentre.Domain.Tickets;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Domain.Inventory;

// One change to a spare part's stock. Rows are only ever added, never edited, and are written
// in the same SaveChanges as the stock change itself, so the history and Stock cannot disagree.
public class StockMovement
{
    private StockMovement() { }

    internal StockMovement(StockMovementType type, int quantity, int stockAfter, int? userId, DateTime occurredAt, ServiceTicket? ticket, string? note)
    {
        Type = type;
        Quantity = quantity;
        StockAfter = stockAfter;
        UserId = userId;
        OccurredAt = occurredAt;
        Ticket = ticket; // navigation, so EF fills TicketId even for a ticket that is not saved yet
        Note = note;
    }

    public int Id { get; private set; }
    public int SparePartId { get; private set; }
    public StockMovementType Type { get; private set; }

    // Signed: positive = into stock, negative = out of stock.
    public int Quantity { get; private set; }
    public int StockAfter { get; private set; }

    public int? TicketId { get; private set; }
    public ServiceTicket? Ticket { get; private set; }

    // Null only for rows written by the system (seed data, the opening-balance migration).
    public int? UserId { get; private set; }
    public User? User { get; private set; }

    public DateTime OccurredAt { get; private set; }
    public string? Note { get; private set; }
}
