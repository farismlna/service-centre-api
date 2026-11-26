using ServiceCentre.Domain.Inventory;

namespace ServiceCentre.Domain.Tickets;

public class TicketPart
{
    private TicketPart() { }

    internal TicketPart(SparePart sparePart, int quantity)
    {
        SparePart = sparePart;
        SparePartId = sparePart.Id;
        Quantity = quantity;
        UnitPrice = sparePart.Price; // price snapshot: later price changes do not alter old bills
    }

    public int Id { get; private set; }
    public int TicketId { get; private set; }
    public int SparePartId { get; private set; }
    public SparePart? SparePart { get; private set; }
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
}
