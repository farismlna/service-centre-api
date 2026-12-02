namespace ServiceCentre.Domain.Users;

/// <summary>
/// One refresh token handed to a client. Only the SHA-256 hash of the token is stored, so a copy
/// of the database cannot be used to sign in. Every token from the same login shares a
/// <see cref="FamilyId"/>: when a revoked token is presented again, the whole family is revoked,
/// because one of the copies must have been stolen.
/// </summary>
public class RefreshToken
{
    private RefreshToken() { }

    public int Id { get; private set; }
    public int UserId { get; private set; }
    public User? User { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public Guid FamilyId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    public static RefreshToken Issue(int userId, string tokenHash, Guid familyId, DateTime nowUtc, TimeSpan lifetime) => new()
    {
        UserId = userId,
        TokenHash = tokenHash,
        FamilyId = familyId,
        CreatedAt = nowUtc,
        ExpiresAt = nowUtc + lifetime
    };

    public bool IsActive(DateTime nowUtc) => RevokedAt is null && nowUtc < ExpiresAt;

    // The first revocation is the one that matters for an audit; later calls change nothing.
    public void Revoke(DateTime nowUtc) => RevokedAt ??= nowUtc;
}
