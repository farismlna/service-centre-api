using ServiceCentre.Domain.Common;

namespace ServiceCentre.Domain.Inventory;

public class SparePart
{
    // Used by EF Core when loading rows from the database.
    private SparePart() { }

    public SparePart(string sku, string name, int stock, int minStock, decimal price)
    {
        Sku = sku;
        Name = name;
        Stock = stock;
        MinStock = minStock;
        Price = price;
    }

    public int Id { get; private set; }
    public string Sku { get; private set; } = null!;
    public string Name { get; set; } = null!;

    // Only changes through Deduct/Restock, so the stock rules live in one place.
    public int Stock { get; private set; }
    public int MinStock { get; set; }
    public decimal Price { get; set; }

    // SQL Server rowversion: changes on every UPDATE, used to detect concurrent stock edits.
    public byte[] RowVersion { get; private set; } = [];

    public bool IsLowStock => Stock <= MinStock;

    public void Deduct(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        if (quantity > Stock)
        {
            throw new DomainException("stock.insufficient", $"Only {Stock} unit(s) of {Sku} left, {quantity} requested.");
        }

        Stock -= quantity;
    }

    public void Restock(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        Stock += quantity;
    }
}
