using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Domain.Customers;

namespace ServiceCentre.Application.Customers;

public record CustomerDto(int Id, string Name, string Phone, string? Email, string? Address, DateTime CreatedAt);

public record UpsertCustomerRequest(string Name, string Phone, string? Email, string? Address);

public record CustomerListQuery : PagedQuery
{
    // Matches name or phone.
    public string? Search { get; init; }
}

public record DeviceDto(int Id, int CustomerId, string Type, string Brand, string Model, string? SerialNumber);

public record UpsertDeviceRequest(DeviceType Type, string Brand, string Model, string? SerialNumber);
