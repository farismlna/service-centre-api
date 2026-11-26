using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Application.Customers;

namespace ServiceCentre.Api.Controllers;

// Any logged-in role can read; only Admin and Cashier (front desk) can change customer data.
[ApiController]
[Route("api/customers")]
[Authorize]
public class CustomersController(CustomerService customers, DeviceService devices) : ControllerBase
{
    private const string FrontDesk = "Admin,Cashier";

    [HttpGet]
    public Task<PagedResult<CustomerDto>> List([FromQuery] CustomerListQuery query, CancellationToken ct) =>
        customers.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<CustomerDto> Get(int id, CancellationToken ct) => customers.GetAsync(id, ct);

    [HttpPost]
    [Authorize(Roles = FrontDesk)]
    [ProducesResponseType<CustomerDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CustomerDto>> Create(UpsertCustomerRequest request, CancellationToken ct)
    {
        var customer = await customers.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = customer.Id }, customer);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = FrontDesk)]
    public Task<CustomerDto> Update(int id, UpsertCustomerRequest request, CancellationToken ct) =>
        customers.UpdateAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Roles = FrontDesk)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await customers.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("{customerId:int}/devices")]
    public Task<IReadOnlyList<DeviceDto>> ListDevices(int customerId, CancellationToken ct) =>
        devices.ListAsync(customerId, ct);

    [HttpGet("{customerId:int}/devices/{deviceId:int}")]
    public Task<DeviceDto> GetDevice(int customerId, int deviceId, CancellationToken ct) =>
        devices.GetAsync(customerId, deviceId, ct);

    [HttpPost("{customerId:int}/devices")]
    [Authorize(Roles = FrontDesk)]
    [ProducesResponseType<DeviceDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<DeviceDto>> CreateDevice(int customerId, UpsertDeviceRequest request, CancellationToken ct)
    {
        var device = await devices.CreateAsync(customerId, request, ct);
        return CreatedAtAction(nameof(GetDevice), new { customerId, deviceId = device.Id }, device);
    }

    [HttpPut("{customerId:int}/devices/{deviceId:int}")]
    [Authorize(Roles = FrontDesk)]
    public Task<DeviceDto> UpdateDevice(int customerId, int deviceId, UpsertDeviceRequest request, CancellationToken ct) =>
        devices.UpdateAsync(customerId, deviceId, request, ct);

    [HttpDelete("{customerId:int}/devices/{deviceId:int}")]
    [Authorize(Roles = FrontDesk)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteDevice(int customerId, int deviceId, CancellationToken ct)
    {
        await devices.DeleteAsync(customerId, deviceId, ct);
        return NoContent();
    }
}
