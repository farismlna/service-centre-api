using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Infrastructure.Auth;

// Uses TimeProvider (real time), not IClock: token expiry must match the clock that
// JwtBearer validates against, even when tests pin IClock to another date.
public sealed class JwtTokenService(JwtOptions options, TimeProvider time) : ITokenService
{
    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(options.RefreshTokenDays);

    public TokenResult CreateToken(User user)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(options.ExpiryMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.UniqueName, user.Username),
                new Claim("role", user.Role.ToString()),
            ]),
            SigningCredentials = new SigningCredentials(options.CreateSigningKey(), SecurityAlgorithms.HmacSha256),
        };

        return new TokenResult(new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}
