using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace ServiceCentre.Infrastructure.Auth;

// Bound from the "Jwt" configuration section. SigningKey comes from user-secrets or an
// environment variable (Jwt__SigningKey), never from a committed file.
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; init; } = "ServiceCentre";
    public string Audience { get; init; } = "ServiceCentre";
    public string SigningKey { get; init; } = "";
    // Access tokens cannot be revoked, so they stay short; the refresh token keeps the user signed in.
    public int ExpiryMinutes { get; init; } = 15;
    public int RefreshTokenDays { get; init; } = 7;

    public SymmetricSecurityKey CreateSigningKey() => new(Encoding.UTF8.GetBytes(SigningKey));

    public static JwtOptions FromConfiguration(IConfiguration config)
    {
        var options = config.GetSection(SectionName).Get<JwtOptions>() ?? new JwtOptions();

        // HMAC-SHA256 needs a key of at least 256 bits; a short key is rejected at startup.
        if (Encoding.UTF8.GetByteCount(options.SigningKey) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey must be at least 32 bytes. For local development run: " +
                "dotnet user-secrets set \"Jwt:SigningKey\" \"<random 64 characters>\" --project src/ServiceCentre.Api");
        }

        // A lifetime of 0 or less would let the API start and then expire every token at once.
        if (options.ExpiryMinutes <= 0)
        {
            throw new InvalidOperationException($"Jwt:ExpiryMinutes must be greater than 0 (got {options.ExpiryMinutes}).");
        }
        if (options.RefreshTokenDays <= 0)
        {
            throw new InvalidOperationException($"Jwt:RefreshTokenDays must be greater than 0 (got {options.RefreshTokenDays}).");
        }

        return options;
    }
}
