using ServiceCentre.Domain.Inventory;
using ServiceCentre.Domain.Tickets;

namespace ServiceCentre.UnitTests.Domain;

// Builds tickets already in a given state, so each test starts from where it needs to be
// instead of repeating the whole Received -> InProgress -> Completed walk.
internal static class TicketBuilder
{
    public static readonly DateTime Now = new(2026, 3, 1, 3, 0, 0, DateTimeKind.Utc);
    public const int CashierId = 1;
    public const int TechnicianId = 7;

    public static ServiceTicket Received(int? technicianId = TechnicianId) =>
        ServiceTicket.Create("SC-20260301-0001", deviceId: 10, complaint: "Laptop mati total", technicianId, CashierId, Now);

    public static ServiceTicket InProgress(int technicianId = TechnicianId)
    {
        var ticket = Received(technicianId);
        ticket.ChangeStatus(TicketStatus.InProgress, technicianId, Now.AddHours(1));
        return ticket;
    }

    public static ServiceTicket Completed(decimal labourCost = 0m)
    {
        var ticket = InProgress();
        ticket.UpdateDiagnosis("Ganti SSD", labourCost);
        ticket.ChangeStatus(TicketStatus.Completed, TechnicianId, Now.AddHours(2));
        return ticket;
    }

    public static ServiceTicket InState(TicketStatus status) => status switch
    {
        TicketStatus.Received => Received(),
        TicketStatus.InProgress => InProgress(),
        TicketStatus.Completed => Completed(),
        TicketStatus.Cancelled => Cancelled(),
        TicketStatus.PickedUp => PickedUp(),
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static SparePart Part(int stock = 5, decimal price = 75_000m) => new("SSD-512", "SSD NVMe 512GB", stock, minStock: 1, price, userId: null, Now);

    private static ServiceTicket Cancelled()
    {
        var ticket = Received();
        ticket.ChangeStatus(TicketStatus.Cancelled, CashierId, Now.AddHours(1));
        return ticket;
    }

    private static ServiceTicket PickedUp()
    {
        var ticket = Completed();
        ticket.RecordPayment(ticket.TotalAmount, PaymentMethod.Cash, CashierId, Now.AddHours(3));
        return ticket;
    }
}
