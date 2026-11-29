using FluentValidation;

namespace ServiceCentre.Application.Reports;

public record MonthlyRevenueDto(int Month, decimal Revenue, int PaymentCount);

public record TechnicianWorkloadDto(int TechnicianId, string FullName, int OpenTickets, int CompletedInRange);

public record LowStockDto(int Id, string Sku, string Name, int Stock, int MinStock);

public record RevenueQuery
{
    // Calendar year in WIB; defaults to the current one.
    public int? Year { get; init; }
}

public record WorkloadQuery
{
    // Inclusive WIB dates; default is the last 30 days ending today.
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
}

public class RevenueQueryValidator : AbstractValidator<RevenueQuery>
{
    public RevenueQueryValidator()
    {
        RuleFor(q => q.Year).InclusiveBetween(2000, 2100).When(q => q.Year is not null);
    }
}

public class WorkloadQueryValidator : AbstractValidator<WorkloadQuery>
{
    public WorkloadQueryValidator()
    {
        RuleFor(q => q.To).GreaterThanOrEqualTo(q => q.From).When(q => q.From is not null && q.To is not null);
    }
}
