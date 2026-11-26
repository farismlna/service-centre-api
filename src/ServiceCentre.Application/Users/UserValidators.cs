using FluentValidation;
using ServiceCentre.Application.Common.Paging;

namespace ServiceCentre.Application.Users;

public class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(r => r.Username)
            .NotEmpty()
            .Matches("^[A-Za-z0-9._]{3,50}$")
            .WithMessage("Username must be 3-50 characters: letters, digits, '.' or '_'.");
        RuleFor(r => r.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
        RuleFor(r => r.FullName).NotEmpty().MaximumLength(100);
        RuleFor(r => r.Role).IsInEnum();
    }
}

public class UpdateUserRequestValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserRequestValidator()
    {
        RuleFor(r => r.FullName).NotEmpty().MaximumLength(100);
        RuleFor(r => r.Role).IsInEnum();
    }
}

public class UserListQueryValidator : PagedQueryValidator<UserListQuery>
{
    public UserListQueryValidator() : base(UserService.SortKeys)
    {
        RuleFor(q => q.Search).MaximumLength(100);
    }
}
