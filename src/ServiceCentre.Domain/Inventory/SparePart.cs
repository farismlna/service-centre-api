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

    // Only changes through Deduct/Restock (added in Task 8), so stock rules live in one place.
    public int Stock { get; private set; }
    public int MinStock { get; set; }
    public decimal Price { get; set; }

    // SQL Server rowversion: changes on every UPDATE, used to detect concurrent stock edits.
    public byte[] RowVersion { get; private set; } = [];
}
