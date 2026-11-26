using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Application.Common;
using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Domain.Common;
using ServiceCentre.Domain.Customers;

namespace ServiceCentre.Application.Customers;

public class CustomerService(IAppDbContext db, IClock clock)
{
    private static readonly Dictionary<string, Expression<Func<Customer, object>>> Sorts = new()
    {
        ["name"] = c => c.Name,
        ["createdAt"] = c => c.CreatedAt,
    };

    public static IEnumerable<string> SortKeys => Sorts.Keys;

    public async Task<PagedResult<CustomerDto>> ListAsync(CustomerListQuery query, CancellationToken ct)
    {
        var customers = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            customers = customers.Where(c => c.Name.Contains(query.Search) || c.Phone.Contains(query.Search));
        }

        return await customers
            .ApplySort(query.SortBy, query.SortDir, Sorts, "name")
            .Select(c => new CustomerDto(c.Id, c.Name, c.Phone, c.Email, c.Address, c.CreatedAt))
            .ToPagedResultAsync(query, ct);
    }

    public async Task<CustomerDto> GetAsync(int id, CancellationToken ct) =>
        ToDto(await FindAsync(id, ct, tracking: false));

    public async Task<CustomerDto> CreateAsync(UpsertCustomerRequest request, CancellationToken ct)
    {
        var customer = new Customer
        {
            Name = request.Name,
            Phone = request.Phone,
            Email = NullIfEmpty(request.Email),
            Address = NullIfEmpty(request.Address),
            CreatedAt = clock.UtcNow,
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct); // duplicate phone -> unique index -> 409 resource.duplicate
        return ToDto(customer);
    }

    public async Task<CustomerDto> UpdateAsync(int id, UpsertCustomerRequest request, CancellationToken ct)
    {
        var customer = await FindAsync(id, ct, tracking: true);
        customer.Name = request.Name;
        customer.Phone = request.Phone;
        customer.Email = NullIfEmpty(request.Email);
        customer.Address = NullIfEmpty(request.Address);
        await db.SaveChangesAsync(ct);
        return ToDto(customer);
    }

    // A customer whose devices appear on any ticket is kept: tickets and payments must stay traceable.
    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var customer = await db.Customers.Include(c => c.Devices).SingleOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Customer", id);

        var deviceIds = customer.Devices.Select(d => d.Id).ToList();
        if (await db.ServiceTickets.AnyAsync(t => deviceIds.Contains(t.DeviceId), ct))
        {
            throw new DomainException("resource.in_use", "This customer has service tickets and cannot be deleted.");
        }

        db.Devices.RemoveRange(customer.Devices);
        db.Customers.Remove(customer);
        await db.SaveChangesAsync(ct); // one SaveChanges = one transaction for devices + customer
    }

    private async Task<Customer> FindAsync(int id, CancellationToken ct, bool tracking)
    {
        var query = tracking ? db.Customers : db.Customers.AsNoTracking();
        return await query.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException("Customer", id);
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static CustomerDto ToDto(Customer c) => new(c.Id, c.Name, c.Phone, c.Email, c.Address, c.CreatedAt);
}
