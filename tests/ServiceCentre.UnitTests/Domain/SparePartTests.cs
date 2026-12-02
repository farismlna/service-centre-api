using ServiceCentre.Domain.Common;
using ServiceCentre.Domain.Inventory;
using Shouldly;

namespace ServiceCentre.UnitTests.Domain;

public class SparePartTests
{
    private const int AdminId = 1;
    private static readonly DateTime Now = new(2026, 3, 1, 3, 0, 0, DateTimeKind.Utc);

    private static SparePart Part(int stock) => new("SSD-512", "SSD 512GB", stock, minStock: 2, price: 650_000m, userId: AdminId, Now);

    [Fact]
    public void New_part_records_its_opening_stock()
    {
        var part = Part(stock: 5);

        part.Stock.ShouldBe(5);
        var movement = part.Movements.ShouldHaveSingleItem();
        movement.Type.ShouldBe(StockMovementType.Initial);
        movement.Quantity.ShouldBe(5);
        movement.StockAfter.ShouldBe(5);
        movement.UserId.ShouldBe(AdminId);
        movement.OccurredAt.ShouldBe(Now);
    }

    [Fact]
    public void New_part_without_stock_records_nothing() =>
        Part(stock: 0).Movements.ShouldBeEmpty();

    [Fact]
    public void New_part_with_negative_stock_throws() =>
        Should.Throw<ArgumentOutOfRangeException>(() => Part(stock: -1));

    [Fact]
    public void WriteOff_reduces_stock_and_records_a_negative_movement()
    {
        var part = Part(stock: 5);

        part.WriteOff(2, AdminId, Now.AddHours(1), "Pecah saat dipasang");

        part.Stock.ShouldBe(3);
        var movement = part.Movements.Last();
        movement.Type.ShouldBe(StockMovementType.WrittenOff);
        movement.Quantity.ShouldBe(-2);
        movement.StockAfter.ShouldBe(3);
        movement.Note.ShouldBe("Pecah saat dipasang");
        movement.OccurredAt.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void WriteOff_exact_stock_leaves_zero()
    {
        var part = Part(stock: 2);

        part.WriteOff(2, AdminId, Now);

        part.Stock.ShouldBe(0);
        part.Movements.Last().StockAfter.ShouldBe(0);
    }

    [Fact]
    public void WriteOff_more_than_stock_throws_insufficient_and_records_nothing()
    {
        var part = Part(stock: 1);

        var ex = Should.Throw<DomainException>(() => part.WriteOff(2, AdminId, Now));

        ex.Code.ShouldBe("stock.insufficient");
        part.Stock.ShouldBe(1);
        part.Movements.Count.ShouldBe(1); // only the opening stock
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void WriteOff_non_positive_quantity_throws(int quantity) =>
        Should.Throw<ArgumentOutOfRangeException>(() => Part(stock: 5).WriteOff(quantity, AdminId, Now));

    [Fact]
    public void Receive_increases_stock_and_records_a_positive_movement()
    {
        var part = Part(stock: 1);

        part.Receive(4, AdminId, Now, "Faktur INV-0042");

        part.Stock.ShouldBe(5);
        var movement = part.Movements.Last();
        movement.Type.ShouldBe(StockMovementType.Received);
        movement.Quantity.ShouldBe(4);
        movement.StockAfter.ShouldBe(5);
        movement.Note.ShouldBe("Faktur INV-0042");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Receive_non_positive_quantity_throws(int quantity) =>
        Should.Throw<ArgumentOutOfRangeException>(() => Part(stock: 5).Receive(quantity, AdminId, Now));

    [Fact]
    public void Movements_add_up_to_the_stock()
    {
        var part = Part(stock: 5);

        part.Receive(10, AdminId, Now);
        part.WriteOff(3, AdminId, Now);
        part.Receive(1, AdminId, Now);

        part.Movements.Sum(m => m.Quantity).ShouldBe(part.Stock);
        part.Movements.Last().StockAfter.ShouldBe(part.Stock);
    }
}
