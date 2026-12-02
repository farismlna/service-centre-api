using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Infrastructure.Persistence.Configurations;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        // SHA-256 as hex is always 64 characters; every refresh looks a token up by it.
        b.Property(t => t.TokenHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        b.HasIndex(t => t.TokenHash).IsUnique();

        // Reuse detection revokes a whole login at once.
        b.HasIndex(t => t.FamilyId);

        // Two refreshes of the same token at once: the second save finds RevokedAt already set
        // and fails, so only one new token is issued.
        b.Property(t => t.RevokedAt).IsConcurrencyToken();

        b.HasOne(t => t.User).WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
