using FluentValidation;
using ServiceCentre.Application.Common.Paging;

namespace ServiceCentre.Application.Customers;

public class UpsertCustomerRequestValidator : AbstractValidator<UpsertCustomerRequest>
{
    public UpsertCustomerRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(100);
        RuleFor(r => r.Phone)
            .NotEmpty()
            .Matches(@"^\+?[0-9]{8,15}$")
            .WithMessage("Phone must be 8-15 digits, optionally starting with '+'.");
        RuleFor(r => r.Email).EmailAddress().MaximumLength(254).When(r => !string.IsNullOrEmpty(r.Email));
        RuleFor(r => r.Address).MaximumLength(300);
    }
}

public class UpsertDeviceRequestValidator : AbstractValidator<UpsertDeviceRequest>
{
    public UpsertDeviceRequestValidator()
    {
        RuleFor(r => r.Type).IsInEnum();
        RuleFor(r => r.Brand).NotEmpty().MaximumLength(50);
        RuleFor(r => r.Model).NotEmpty().MaximumLength(100);
        RuleFor(r => r.SerialNumber).MaximumLength(100);
    }
}

public class CustomerListQueryValidator : PagedQueryValidator<CustomerListQuery>
{
    public CustomerListQueryValidator() : base(CustomerService.SortKeys)
    {
        RuleFor(q => q.Search).MaximumLength(100);
    }
}
