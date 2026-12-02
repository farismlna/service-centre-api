namespace ServiceCentre.Domain.Inventory;

public enum StockMovementType
{
    // Stock the part started with (on creation, or the opening balance when history began).
    Initial,

    // Manual adjustments by an admin.
    Received,
    WrittenOff,

    // Movements caused by repair tickets.
    UsedOnTicket,
    ReturnedFromTicket,
    TicketCancelled,
}
