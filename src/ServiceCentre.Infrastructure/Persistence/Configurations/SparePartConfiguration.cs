using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceCentre.Domain.Inventory;

namespace ServiceCentre.Infrastructure.Persistence.Configurations;

public class SparePartConfiguration : IEntityTypeConfiguration<SparePart>
{
    public void Configure(EntityTypeBuilder<SparePart> b)
    {
        b.Property(p => p.Sku).HasMaxLength(50);
        b.HasIndex(p => p.Sku).IsUnique();
        b.Property(p => p.Name).HasMaxLength(150);
        b.Property(p => p.RowVersion).IsRowVersion();

        // Movements are added through SparePart only; EF writes the private _movements field.
        // A part can only be deleted while unused on tickets, and its history goes with it.
        b.HasMany(p => p.Movements).WithOne().HasForeignKey(m => m.SparePartId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Movements).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
