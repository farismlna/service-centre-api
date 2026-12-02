using ServiceCentre.Domain.Users;
using Shouldly;

namespace ServiceCentre.UnitTests.Domain;

public class RefreshTokenTests
{
    private static readonly DateTime Now = new(2026, 3, 1, 3, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private static RefreshToken Token() =>
        RefreshToken.Issue(userId: 1, tokenHash: new string('a', 64), familyId: Guid.NewGuid(), Now, Lifetime);

    [Fact]
    public void Issued_token_is_active_until_it_expires()
    {
        var token = Token();

        token.CreatedAt.ShouldBe(Now);
        token.ExpiresAt.ShouldBe(Now + Lifetime);
        token.RevokedAt.ShouldBeNull();
        token.IsActive(Now).ShouldBeTrue();
        token.IsActive(Now + Lifetime - TimeSpan.FromSeconds(1)).ShouldBeTrue();
    }

    [Fact]
    public void Expired_token_is_not_active() =>
        Token().IsActive(Now + Lifetime).ShouldBeFalse();

    [Fact]
    public void Revoked_token_is_not_active()
    {
        var token = Token();

        token.Revoke(Now.AddMinutes(5));

        token.RevokedAt.ShouldBe(Now.AddMinutes(5));
        token.IsActive(Now.AddMinutes(6)).ShouldBeFalse();
    }

    [Fact]
    public void Revoke_keeps_the_first_revocation_time()
    {
        var token = Token();

        token.Revoke(Now.AddMinutes(5));
        token.Revoke(Now.AddMinutes(9));

        token.RevokedAt.ShouldBe(Now.AddMinutes(5));
    }
}
