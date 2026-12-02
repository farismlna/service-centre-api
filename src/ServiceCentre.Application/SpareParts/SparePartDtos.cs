using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Domain.Inventory;

namespace ServiceCentre.Application.SpareParts;

public record SparePartDto(int Id, string Sku, string Name, int Stock, int MinStock, decimal Price, bool IsLowStock);

public record CreateSparePartRequest(string Sku, string Name, int Stock, int MinStock, decimal Price);

// Stock is deliberately not here: it only changes through stock adjustments or ticket usage.
public record UpdateSparePartRequest(string Name, int MinStock, decimal Price);

// Positive delta = goods received, negative = write-off (damaged, lost).
// The note is kept in the stock history, e.g. a supplier invoice number or what happened.
public record AdjustStockRequest(int Delta, string? Note = null);

public record SparePartListQuery : PagedQuery
{
    // Matches SKU or name.
    public string? Search { get; init; }
    public bool? LowStock { get; init; }
}

// Quantity is signed: positive = into stock, negative = out of stock.
public record StockMovementDto(
    int Id,
    string Type,
    int Quantity,
    int StockAfter,
    int? TicketId,
    string? TicketCode,
    string? ChangedBy,
    string? Note,
    DateTime OccurredAt);

public record StockMovementListQuery : PagedQuery
{
    // History reads newest first unless the client asks otherwise.
    public StockMovementListQuery() => SortDir = "desc";

    public StockMovementType? Type { get; init; }
}
