namespace ServiceCentre.Application.Common.Paging;

// Base for every list query string: ?page=1&pageSize=20&sortBy=name&sortDir=asc.
// Feature queries (e.g. CustomerListQuery) inherit it and add their own filters.
public record PagedQuery
{
    public const int MaxPageSize = 100;

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? SortBy { get; init; }
    public string SortDir { get; init; } = "asc";
}
