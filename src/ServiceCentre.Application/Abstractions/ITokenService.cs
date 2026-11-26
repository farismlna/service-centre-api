using ServiceCentre.Domain.Users;

namespace ServiceCentre.Application.Abstractions;

public record TokenResult(string AccessToken, DateTime ExpiresAtUtc);

public interface ITokenService
{
    TokenResult CreateToken(User user);
}
