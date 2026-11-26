using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceCentre.Domain.Tickets;

namespace ServiceCentre.Infrastructure.Persistence.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        // The one-to-one link to the ticket is configured in ServiceTicketConfiguration.
        b.HasIndex(p => p.PaidAt); // revenue report filters by payment date
        b.HasOne(p => p.ReceivedBy).WithMany().HasForeignKey(p => p.ReceivedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
