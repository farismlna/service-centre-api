using FluentValidation;

namespace ServiceCentre.Application.Auth;

public record LoginRequest(string Username, string Password);

public record LoginResponse(string AccessToken, DateTime ExpiresAtUtc, string Role, string FullName);

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.Username).NotEmpty().MaximumLength(50);
        RuleFor(r => r.Password).NotEmpty().MaximumLength(128);
    }
}
