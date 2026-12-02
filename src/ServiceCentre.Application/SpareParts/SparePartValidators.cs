using FluentValidation;
using ServiceCentre.Application.Common.Paging;

namespace ServiceCentre.Application.SpareParts;

public class CreateSparePartRequestValidator : AbstractValidator<CreateSparePartRequest>
{
    public CreateSparePartRequestValidator()
    {
        RuleFor(r => r.Sku)
            .NotEmpty()
            .Matches("^[A-Za-z0-9-]{2,50}$")
            .WithMessage("SKU must be 2-50 characters: letters, digits or '-'.");
        RuleFor(r => r.Name).NotEmpty().MaximumLength(150);
        RuleFor(r => r.Stock).GreaterThanOrEqualTo(0);
        RuleFor(r => r.MinStock).GreaterThanOrEqualTo(0);
        RuleFor(r => r.Price).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
    }
}

public class UpdateSparePartRequestValidator : AbstractValidator<UpdateSparePartRequest>
{
    public UpdateSparePartRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(150);
        RuleFor(r => r.MinStock).GreaterThanOrEqualTo(0);
        RuleFor(r => r.Price).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
    }
}

public class AdjustStockRequestValidator : AbstractValidator<AdjustStockRequest>
{
    public AdjustStockRequestValidator()
    {
        RuleFor(r => r.Delta).NotEqual(0).InclusiveBetween(-100_000, 100_000);
        RuleFor(r => r.Note).MaximumLength(500);
    }
}

public class StockMovementListQueryValidator : PagedQueryValidator<StockMovementListQuery>
{
    public StockMovementListQueryValidator() : base(SparePartService.MovementSortKeys)
    {
        RuleFor(q => q.Type).IsInEnum();
    }
}

public class SparePartListQueryValidator : PagedQueryValidator<SparePartListQuery>
{
    public SparePartListQueryValidator() : base(SparePartService.SortKeys)
    {
        RuleFor(q => q.Search).MaximumLength(100);
    }
}
