using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Application.Common;
using ServiceCentre.Domain.Common;
using ServiceCentre.Domain.Customers;

namespace ServiceCentre.Application.Customers;

// Devices are always addressed through their owner (/customers/{customerId}/devices/{deviceId}),
// so a device id that belongs to another customer is reported as not found.
public class DeviceService(IAppDbContext db)
{
    public async Task<IReadOnlyList<DeviceDto>> ListAsync(int customerId, CancellationToken ct)
    {
        await EnsureCustomerExistsAsync(customerId, ct);
        return await db.Devices.AsNoTracking()
            .Where(d => d.CustomerId == customerId)
            .OrderBy(d => d.Id)
            .Select(d => new DeviceDto(d.Id, d.CustomerId, d.Type.ToString(), d.Brand, d.Model, d.SerialNumber))
            .ToListAsync(ct);
    }

    public async Task<DeviceDto> GetAsync(int customerId, int deviceId, CancellationToken ct) =>
        ToDto(await FindAsync(customerId, deviceId, ct));

    public async Task<DeviceDto> CreateAsync(int customerId, UpsertDeviceRequest request, CancellationToken ct)
    {
        await EnsureCustomerExistsAsync(customerId, ct);
        var device = new Device
        {
            CustomerId = customerId,
            Type = request.Type,
            Brand = request.Brand,
            Model = request.Model,
            SerialNumber = string.IsNullOrWhiteSpace(request.SerialNumber) ? null : request.SerialNumber,
        };
        db.Devices.Add(device);
        await db.SaveChangesAsync(ct);
        return ToDto(device);
    }

    public async Task<DeviceDto> UpdateAsync(int customerId, int deviceId, UpsertDeviceRequest request, CancellationToken ct)
    {
        var device = await FindAsync(customerId, deviceId, ct);
        device.Type = request.Type;
        device.Brand = request.Brand;
        device.Model = request.Model;
        device.SerialNumber = string.IsNullOrWhiteSpace(request.SerialNumber) ? null : request.SerialNumber;
        await db.SaveChangesAsync(ct);
        return ToDto(device);
    }

    public async Task DeleteAsync(int customerId, int deviceId, CancellationToken ct)
    {
        var device = await FindAsync(customerId, deviceId, ct);
        if (await db.ServiceTickets.AnyAsync(t => t.DeviceId == deviceId, ct))
        {
            throw new DomainException("resource.in_use", "This device has service tickets and cannot be deleted.");
        }

        db.Devices.Remove(device);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureCustomerExistsAsync(int customerId, CancellationToken ct)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == customerId, ct))
        {
            throw new NotFoundException("Customer", customerId);
        }
    }

    private async Task<Device> FindAsync(int customerId, int deviceId, CancellationToken ct) =>
        await db.Devices.SingleOrDefaultAsync(d => d.Id == deviceId && d.CustomerId == customerId, ct)
        ?? throw new NotFoundException("Device", deviceId);

    private static DeviceDto ToDto(Device d) => new(d.Id, d.CustomerId, d.Type.ToString(), d.Brand, d.Model, d.SerialNumber);
}
