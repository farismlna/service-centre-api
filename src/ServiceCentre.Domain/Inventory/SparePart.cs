using ServiceCentre.Domain.Common;
using ServiceCentre.Domain.Tickets;

namespace ServiceCentre.Domain.Inventory;

public class SparePart
{
    private readonly List<StockMovement> _movements = [];

    // Used by EF Core when loading rows from the database.
    private SparePart() { }

    // userId is null when the system creates the part (seed data).
    public SparePart(string sku, string name, int stock, int minStock, decimal price, int? userId, DateTime nowUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stock);
        Sku = sku;
        Name = name;
        MinStock = minStock;
        Price = price;

        if (stock > 0)
        {
            Add(stock, StockMovementType.Initial, userId, nowUtc, ticket: null, note: null);
        }
    }

    public int Id { get; private set; }
    public string Sku { get; private set; } = null!;
    public string Name { get; set; } = null!;

    // Only changes through the methods below, and every change adds a StockMovement,
    // so the stock rules and the history live in one place.
    public int Stock { get; private set; }
    public int MinStock { get; set; }
    public decimal Price { get; set; }

    // SQL Server rowversion: changes on every UPDATE, used to detect concurrent stock edits.
    public byte[] RowVersion { get; private set; } = [];

    public bool IsLowStock => Stock <= MinStock;

    // Only the movements added since this entity was loaded; read the full history from the database.
    public IReadOnlyCollection<StockMovement> Movements => _movements;

    // Goods received from a supplier.
    public void Receive(int quantity, int userId, DateTime nowUtc, string? note = null) =>
        Add(quantity, StockMovementType.Received, userId, nowUtc, ticket: null, note);

    // Damaged, lost or otherwise gone without a ticket.
    public void WriteOff(int quantity, int userId, DateTime nowUtc, string? note = null) =>
        Take(quantity, StockMovementType.WrittenOff, userId, nowUtc, ticket: null, note);

    // Ticket movements go through ServiceTicket, which owns the rules for when parts may change.
    internal void TakeForTicket(int quantity, ServiceTicket ticket, int userId, DateTime nowUtc) =>
        Take(quantity, StockMovementType.UsedOnTicket, userId, nowUtc, ticket, note: null);

    internal void ReturnFromTicket(int quantity, ServiceTicket ticket, StockMovementType type, int userId, DateTime nowUtc) =>
        Add(quantity, type, userId, nowUtc, ticket, note: null);

    private void Take(int quantity, StockMovementType type, int? userId, DateTime nowUtc, ServiceTicket? ticket, string? note)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        if (quantity > Stock)
        {
            throw new DomainException("stock.insufficient", $"Only {Stock} unit(s) of {Sku} left, {quantity} requested.");
        }

        Stock -= quantity;
        _movements.Add(new StockMovement(type, -quantity, Stock, userId, nowUtc, ticket, note));
    }

    private void Add(int quantity, StockMovementType type, int? userId, DateTime nowUtc, ServiceTicket? ticket, string? note)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        Stock += quantity;
        _movements.Add(new StockMovement(type, quantity, Stock, userId, nowUtc, ticket, note));
    }
}
