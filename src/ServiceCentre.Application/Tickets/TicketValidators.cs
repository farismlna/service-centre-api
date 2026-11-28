using FluentValidation;
using ServiceCentre.Application.Common.Paging;

namespace ServiceCentre.Application.Tickets;

public class CreateTicketRequestValidator : AbstractValidator<CreateTicketRequest>
{
    public CreateTicketRequestValidator()
    {
        RuleFor(r => r.DeviceId).GreaterThan(0);
        RuleFor(r => r.Complaint).NotEmpty().MaximumLength(1000);
        RuleFor(r => r.TechnicianId).GreaterThan(0).When(r => r.TechnicianId is not null);
    }
}

public class AssignTechnicianRequestValidator : AbstractValidator<AssignTechnicianRequest>
{
    public AssignTechnicianRequestValidator()
    {
        RuleFor(r => r.TechnicianId).GreaterThan(0).When(r => r.TechnicianId is not null);
    }
}

public class UpdateDiagnosisRequestValidator : AbstractValidator<UpdateDiagnosisRequest>
{
    public UpdateDiagnosisRequestValidator()
    {
        RuleFor(r => r.Diagnosis).MaximumLength(2000);
        RuleFor(r => r.LabourCost).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
    }
}

public class ChangeStatusRequestValidator : AbstractValidator<ChangeStatusRequest>
{
    public ChangeStatusRequestValidator()
    {
        RuleFor(r => r.Status).IsInEnum();
        RuleFor(r => r.Note).MaximumLength(500);
    }
}

public class AddTicketPartRequestValidator : AbstractValidator<AddTicketPartRequest>
{
    public AddTicketPartRequestValidator()
    {
        RuleFor(r => r.SparePartId).GreaterThan(0);
        RuleFor(r => r.Quantity).InclusiveBetween(1, 1000);
    }
}

public class TicketListQueryValidator : PagedQueryValidator<TicketListQuery>
{
    public TicketListQueryValidator() : base(TicketService.SortKeys)
    {
        RuleFor(q => q.Search).MaximumLength(100);
        RuleFor(q => q.To).GreaterThanOrEqualTo(q => q.From).When(q => q.From is not null && q.To is not null);
    }
}
