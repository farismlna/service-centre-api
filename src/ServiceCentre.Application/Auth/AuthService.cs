using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Application.Auth;

public class AuthService(IAppDbContext db, IPasswordHasher hasher, ITokenService tokens, IClock clock)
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

        // Each login starts a new family: reuse of one of its tokens signs out only this login.
        var response = IssueTokens(user, familyId: Guid.NewGuid(), clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return response;
    }

    public async Task<LoginResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var hash = RefreshTokenValue.Hash(request.RefreshToken);
        var token = await db.RefreshTokens.Include(t => t.User).SingleOrDefaultAsync(t => t.TokenHash == hash, ct)
            ?? throw InvalidRefreshToken();

        if (token.RevokedAt is not null)
        {
            // A rotated token came back: either the client or a thief holds a stale copy, and we
            // cannot tell which, so the whole login is signed out.
            await RevokeFamilyAsync(token.FamilyId, now, ct);
            throw InvalidRefreshToken();
        }

        if (!token.IsActive(now))
        {
            throw InvalidRefreshToken();
        }

        // Role and IsActive are read again here, so an admin's change applies from the next refresh.
        // A deactivated user's token is spent without a replacement.
        var user = token.User!;
        token.Revoke(now);
        var response = user.IsActive ? IssueTokens(user, token.FamilyId, now) : null;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request rotated the same token a moment earlier (RevokedAt is a
            // concurrency token); that request got the new pair, this one gets nothing.
            throw InvalidRefreshToken();
        }

        return response ?? throw InvalidRefreshToken();
    }

    // Always succeeds, so a caller cannot probe which tokens exist. Logging out signs out the
    // whole login the token belongs to, whichever token of the chain the client sends.
    public async Task LogoutAsync(LogoutRequest request, CancellationToken ct)
    {
        var hash = RefreshTokenValue.Hash(request.RefreshToken);
        var familyId = await db.RefreshTokens.Where(t => t.TokenHash == hash).Select(t => (Guid?)t.FamilyId).SingleOrDefaultAsync(ct);
        if (familyId is { } family)
        {
            await RevokeFamilyAsync(family, clock.UtcNow, ct);
        }
    }

    private LoginResponse IssueTokens(User user, Guid familyId, DateTime nowUtc)
    {
        var refreshToken = RefreshTokenValue.Generate();
        var stored = RefreshToken.Issue(user.Id, RefreshTokenValue.Hash(refreshToken), familyId, nowUtc, tokens.RefreshTokenLifetime);
        db.RefreshTokens.Add(stored);

        var access = tokens.CreateToken(user);
        return new LoginResponse(access.AccessToken, access.ExpiresAtUtc, user.Role.ToString(), user.FullName, refreshToken, stored.ExpiresAt);
    }

    // One set-based UPDATE instead of load-and-save: it cannot lose a race with a refresh of the
    // same family, and a token rotated a moment later is still covered by its RevokedAt check.
    private Task RevokeFamilyAsync(Guid familyId, DateTime nowUtc, CancellationToken ct) =>
        db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, nowUtc), ct);

    private static UnauthorizedAccessException InvalidRefreshToken() => new("Invalid or expired refresh token.");
}
