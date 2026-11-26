using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceCentre.Domain.Customers;

namespace ServiceCentre.Infrastructure.Persistence.Configurations;

public class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> b)
    {
        b.Property(d => d.Brand).HasMaxLength(50);
        b.Property(d => d.Model).HasMaxLength(100);
        b.Property(d => d.SerialNumber).HasMaxLength(100);
    }
}
