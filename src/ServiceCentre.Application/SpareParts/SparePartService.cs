using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Application.Common;
using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Domain.Common;
using ServiceCentre.Domain.Inventory;

namespace ServiceCentre.Application.SpareParts;

public class SparePartService(IAppDbContext db, IClock clock, ICurrentUser currentUser)
{
    private static readonly Dictionary<string, Expression<Func<SparePart, object>>> Sorts = new()
    {
        ["name"] = p => p.Name,
        ["stock"] = p => p.Stock,
        ["price"] = p => p.Price,
    };

    public static IEnumerable<string> SortKeys => Sorts.Keys;

    public async Task<PagedResult<SparePartDto>> ListAsync(SparePartListQuery query, CancellationToken ct)
    {
        var parts = db.SpareParts.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            parts = parts.Where(p => p.Sku.Contains(query.Search) || p.Name.Contains(query.Search));
        }
        if (query.LowStock is { } lowStock)
        {
            // Written out (not p.IsLowStock) because EF can only translate mapped columns to SQL.
            parts = lowStock ? parts.Where(p => p.Stock <= p.MinStock) : parts.Where(p => p.Stock > p.MinStock);
        }

        return await parts
            .ApplySort(query.SortBy, query.SortDir, Sorts, "name")
            .Select(p => new SparePartDto(p.Id, p.Sku, p.Name, p.Stock, p.MinStock, p.Price, p.Stock <= p.MinStock))
            .ToPagedResultAsync(query, ct);
    }

    public async Task<SparePartDto> GetAsync(int id, CancellationToken ct) =>
        ToDto(await FindAsync(id, ct));

    public async Task<SparePartDto> CreateAsync(CreateSparePartRequest request, CancellationToken ct)
    {
        var part = new SparePart(request.Sku.ToUpperInvariant(), request.Name, request.Stock, request.MinStock, request.Price, currentUser.UserId, clock.UtcNow);
        db.SpareParts.Add(part);
        await db.SaveChangesAsync(ct); // duplicate SKU -> unique index -> 409 resource.duplicate
        return ToDto(part);
    }

    public async Task<SparePartDto> UpdateAsync(int id, UpdateSparePartRequest request, CancellationToken ct)
    {
        var part = await FindAsync(id, ct);
        part.Name = request.Name;
        part.MinStock = request.MinStock;
        part.Price = request.Price; // past tickets keep their own UnitPrice snapshot
        await db.SaveChangesAsync(ct);
        return ToDto(part);
    }

    public async Task<SparePartDto> AdjustStockAsync(int id, AdjustStockRequest request, CancellationToken ct)
    {
        var part = await FindAsync(id, ct);
        if (request.Delta > 0)
        {
            part.Receive(request.Delta, currentUser.UserId, clock.UtcNow);
        }
        else
        {
            // below zero -> DomainException stock.insufficient -> 409
            part.WriteOff(-request.Delta, currentUser.UserId, clock.UtcNow);
        }

        await db.SaveChangesAsync(ct); // UPDATE the stock + INSERT the movement, one transaction
        return ToDto(part);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var part = await FindAsync(id, ct);
        if (await db.TicketParts.AnyAsync(tp => tp.SparePartId == id, ct))
        {
            throw new DomainException("resource.in_use", "This spare part has been used on tickets and cannot be deleted.");
        }

        db.SpareParts.Remove(part);
        await db.SaveChangesAsync(ct);
    }

    private async Task<SparePart> FindAsync(int id, CancellationToken ct) =>
        await db.SpareParts.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Spare part", id);

    private static SparePartDto ToDto(SparePart p) => new(p.Id, p.Sku, p.Name, p.Stock, p.MinStock, p.Price, p.IsLowStock);
}
