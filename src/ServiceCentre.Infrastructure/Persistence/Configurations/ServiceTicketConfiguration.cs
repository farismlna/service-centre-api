using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceCentre.Domain.Tickets;

namespace ServiceCentre.Infrastructure.Persistence.Configurations;

public class ServiceTicketConfiguration : IEntityTypeConfiguration<ServiceTicket>
{
    public void Configure(EntityTypeBuilder<ServiceTicket> b)
    {
        b.Property(t => t.Code).HasMaxLength(20);
        b.HasIndex(t => t.Code).IsUnique();
        b.Property(t => t.Complaint).HasMaxLength(1000);
        b.Property(t => t.Diagnosis).HasMaxLength(2000);
        b.HasIndex(t => t.Status);
        b.HasIndex(t => t.CreatedAt);

        b.HasOne(t => t.Device).WithMany().HasForeignKey(t => t.DeviceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(t => t.Technician).WithMany().HasForeignKey(t => t.TechnicianId).OnDelete(DeleteBehavior.Restrict);

        // Parts and History are exposed as read-only collections; EF reads and writes
        // the private backing fields (_parts, _history) instead.
        // A part line only exists as part of its ticket. ClientCascade lets EF delete the row when
        // ServiceTicket.RemovePart drops it from the collection (an "orphan"), while the database
        // FK stays NO ACTION, so nothing is ever cascade-deleted by SQL Server itself.
        b.HasMany(t => t.Parts).WithOne().HasForeignKey(p => p.TicketId).OnDelete(DeleteBehavior.ClientCascade);
        b.Navigation(t => t.Parts).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasMany(t => t.History).WithOne().HasForeignKey(h => h.TicketId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(t => t.History).UsePropertyAccessMode(PropertyAccessMode.Field);

        // One ticket has at most one payment; EF adds a unique index on Payments.TicketId.
        b.HasOne(t => t.Payment).WithOne().HasForeignKey<Payment>(p => p.TicketId).OnDelete(DeleteBehavior.Restrict);
    }
}
