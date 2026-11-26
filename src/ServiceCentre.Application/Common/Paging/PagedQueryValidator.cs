using FluentValidation;

namespace ServiceCentre.Application.Common.Paging;

// Shared paging rules. A feature validator inherits it with its own sort keys, e.g.
// public class CustomerListQueryValidator() : PagedQueryValidator<CustomerListQuery>(CustomerSorts.Keys)
public class PagedQueryValidator<TQuery> : AbstractValidator<TQuery> where TQuery : PagedQuery
{
    public PagedQueryValidator(IEnumerable<string> allowedSortKeys)
    {
        var keys = new HashSet<string>(allowedSortKeys, StringComparer.OrdinalIgnoreCase);

        RuleFor(q => q.Page).GreaterThanOrEqualTo(1);
        RuleFor(q => q.PageSize).InclusiveBetween(1, PagedQuery.MaxPageSize);
        RuleFor(q => q.SortDir)
            .Must(d => string.Equals(d, "asc", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(d, "desc", StringComparison.OrdinalIgnoreCase))
            .WithMessage("SortDir must be 'asc' or 'desc'.");
        RuleFor(q => q.SortBy)
            .Must(s => s is null || keys.Contains(s))
            .WithMessage($"SortBy must be one of: {string.Join(", ", keys)}.");
    }
}
