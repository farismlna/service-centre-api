using ServiceCentre.Application.Common.Paging;

namespace ServiceCentre.Application.SpareParts;

public record SparePartDto(int Id, string Sku, string Name, int Stock, int MinStock, decimal Price, bool IsLowStock);

public record CreateSparePartRequest(string Sku, string Name, int Stock, int MinStock, decimal Price);

// Stock is deliberately not here: it only changes through stock adjustments or ticket usage.
public record UpdateSparePartRequest(string Name, int MinStock, decimal Price);

// Positive delta = goods received, negative = write-off (damaged, lost).
public record AdjustStockRequest(int Delta);

public record SparePartListQuery : PagedQuery
{
    // Matches SKU or name.
    public string? Search { get; init; }
    public bool? LowStock { get; init; }
}
