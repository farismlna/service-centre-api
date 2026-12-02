using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ServiceCentre.Domain.Customers;
using ServiceCentre.Domain.Inventory;
using ServiceCentre.Domain.Tickets;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Application.Abstractions;

// Defined here, implemented in Infrastructure (dependency inversion):
// services depend on this interface, never on the concrete AppDbContext.
public interface IAppDbContext
{
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Customer> Customers { get; }
    DbSet<Device> Devices { get; }
    DbSet<ServiceTicket> ServiceTickets { get; }
    DbSet<TicketStatusHistory> TicketStatusHistories { get; }
    DbSet<SparePart> SpareParts { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<TicketPart> TicketParts { get; }
    DbSet<Payment> Payments { get; }

    // Lets a use case forget entities from a failed save before it retries.
    ChangeTracker ChangeTracker { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
