using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Domain.Customers;
using ServiceCentre.Domain.Inventory;
using ServiceCentre.Domain.Tickets;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<ServiceTicket> ServiceTickets => Set<ServiceTicket>();
    public DbSet<TicketStatusHistory> TicketStatusHistories => Set<TicketStatusHistory>();
    public DbSet<SparePart> SpareParts => Set<SparePart>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<TicketPart> TicketParts => Set<TicketPart>();
    public DbSet<Payment> Payments => Set<Payment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Picks up every IEntityTypeConfiguration<T> class in this assembly (Configurations/*.cs).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Conventions apply to every entity, so the per-entity configurations stay short.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
        configurationBuilder.Properties<UserRole>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<DeviceType>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<TicketStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<PaymentMethod>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<StockMovementType>().HaveConversion<string>().HaveMaxLength(30);
    }
}
