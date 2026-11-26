using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;

namespace ServiceCentre.Application.Auth;

public class AuthService(IAppDbContext db, IPasswordHasher hasher, ITokenService tokens)
{
    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Username == request.Username, ct);

        // Same message for "no such user", "wrong password" and "deactivated", so the response
        // does not reveal which usernames exist.
        if (user is null || !user.IsActive || !hasher.Verify(user.PasswordHash, request.Password))
        {
            throw new UnauthorizedAccessException("Invalid username or password.");
        }

        var token = tokens.CreateToken(user);
        return new LoginResponse(token.AccessToken, token.ExpiresAtUtc, user.Role.ToString(), user.FullName);
    }
}
