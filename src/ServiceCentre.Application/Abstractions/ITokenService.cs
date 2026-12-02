using ServiceCentre.Domain.Users;

namespace ServiceCentre.Application.Abstractions;

public record TokenResult(string AccessToken, DateTime ExpiresAtUtc);

public interface ITokenService
{
    TokenResult CreateToken(User user);

    // How long a refresh token stays usable; configured next to the access-token lifetime.
    TimeSpan RefreshTokenLifetime { get; }
}
