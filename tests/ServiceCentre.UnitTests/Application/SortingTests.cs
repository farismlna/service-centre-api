using System.Linq.Expressions;
using ServiceCentre.Application.Common.Paging;
using Shouldly;

namespace ServiceCentre.UnitTests.Application;

public class SortingTests
{
    private record Item(string Name, int Stock);

    private static readonly Dictionary<string, Expression<Func<Item, object>>> Sorts = new()
    {
        ["name"] = i => i.Name,
        ["stock"] = i => i.Stock,
    };

    private static readonly IQueryable<Item> Items = new[]
    {
        new Item("b", 2), new Item("a", 3), new Item("c", 1),
    }.AsQueryable();

    [Fact]
    public void ApplySort_asc_orders_ascending() =>
        Items.ApplySort("name", "asc", Sorts, "name").Select(i => i.Name).ShouldBe(["a", "b", "c"]);

    [Fact]
    public void ApplySort_desc_orders_descending() =>
        Items.ApplySort("name", "desc", Sorts, "name").Select(i => i.Name).ShouldBe(["c", "b", "a"]);

    [Fact]
    public void ApplySort_null_uses_default_key() =>
        Items.ApplySort(null, "asc", Sorts, "stock").Select(i => i.Stock).ShouldBe([1, 2, 3]);

    [Fact]
    public void ApplySort_key_is_case_insensitive() =>
        Items.ApplySort("STOCK", "DESC", Sorts, "name").Select(i => i.Stock).ShouldBe([3, 2, 1]);

    [Fact]
    public void TotalPages_rounds_up() =>
        new PagedResult<int>([], 1, 20, 41).TotalPages.ShouldBe(3);

    [Fact]
    public void TotalPages_is_zero_when_empty() =>
        new PagedResult<int>([], 1, 20, 0).TotalPages.ShouldBe(0);
}
