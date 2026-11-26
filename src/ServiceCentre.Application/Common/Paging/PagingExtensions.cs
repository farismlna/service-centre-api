using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace ServiceCentre.Application.Common.Paging;

public static class PagingExtensions
{
    // Sorting by a whitelisted key only: the client picks a name, never a column expression,
    // so ?sortBy=... can't reach arbitrary properties. Unknown keys are rejected earlier by
    // PagedQueryValidator; this falls back to defaultKey only when sortBy is empty.
    public static IQueryable<T> ApplySort<T>(
        this IQueryable<T> query,
        string? sortBy,
        string sortDir,
        IReadOnlyDictionary<string, Expression<Func<T, object>>> allowed,
        string defaultKey)
    {
        var key = string.IsNullOrWhiteSpace(sortBy) ? defaultKey : sortBy;
        var match = allowed.FirstOrDefault(kv => string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase));
        if (match.Value is null)
        {
            throw new ArgumentException($"Sort key '{key}' is not allowed.", nameof(sortBy));
        }

        var descending = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);
        return descending ? query.OrderByDescending(match.Value) : query.OrderBy(match.Value);
    }

    // Two SQL queries: COUNT(*) for the total, then OFFSET/FETCH for one page.
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(this IQueryable<T> query, PagedQuery paging, CancellationToken ct)
    {
        var total = await query.CountAsync(ct);
        var items = await query
            .Skip((paging.Page - 1) * paging.PageSize)
            .Take(paging.PageSize)
            .ToListAsync(ct);

        return new PagedResult<T>(items, paging.Page, paging.PageSize, total);
    }
}
