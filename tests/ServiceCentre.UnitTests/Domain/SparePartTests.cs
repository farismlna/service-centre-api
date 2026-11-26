using ServiceCentre.Domain.Common;
using ServiceCentre.Domain.Inventory;
using Shouldly;

namespace ServiceCentre.UnitTests.Domain;

public class SparePartTests
{
    private static SparePart Part(int stock) => new("SSD-512", "SSD 512GB", stock, minStock: 2, price: 650_000m);

    [Fact]
    public void Deduct_reduces_stock()
    {
        var part = Part(stock: 5);

        part.Deduct(2);

        part.Stock.ShouldBe(3);
    }

    [Fact]
    public void Deduct_exact_stock_leaves_zero()
    {
        var part = Part(stock: 2);

        part.Deduct(2);

        part.Stock.ShouldBe(0);
    }

    [Fact]
    public void Deduct_more_than_stock_throws_insufficient_and_keeps_stock()
    {
        var part = Part(stock: 1);

        var ex = Should.Throw<DomainException>(() => part.Deduct(2));

        ex.Code.ShouldBe("stock.insufficient");
        part.Stock.ShouldBe(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Deduct_non_positive_quantity_throws(int quantity) =>
        Should.Throw<ArgumentOutOfRangeException>(() => Part(stock: 5).Deduct(quantity));

    [Fact]
    public void Restock_increases_stock()
    {
        var part = Part(stock: 1);

        part.Restock(4);

        part.Stock.ShouldBe(5);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Restock_non_positive_quantity_throws(int quantity) =>
        Should.Throw<ArgumentOutOfRangeException>(() => Part(stock: 5).Restock(quantity));
}
