using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Application.SpareParts;

namespace ServiceCentre.Api.Controllers;

// Everyone can look up parts (technicians need stock and prices); only Admin manages inventory.
[ApiController]
[Route("api/spare-parts")]
[Authorize]
public class SparePartsController(SparePartService parts) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<SparePartDto>> List([FromQuery] SparePartListQuery query, CancellationToken ct) =>
        parts.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<SparePartDto> Get(int id, CancellationToken ct) => parts.GetAsync(id, ct);

    [HttpPost]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<SparePartDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SparePartDto>> Create(CreateSparePartRequest request, CancellationToken ct)
    {
        var part = await parts.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = part.Id }, part);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    public Task<SparePartDto> Update(int id, UpdateSparePartRequest request, CancellationToken ct) =>
        parts.UpdateAsync(id, request, ct);

    [HttpPost("{id:int}/stock-adjustments")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<SparePartDto> AdjustStock(int id, AdjustStockRequest request, CancellationToken ct) =>
        parts.AdjustStockAsync(id, request, ct);

    // Every change to the stock, newest first. Readable by everyone who can see the stock itself.
    [HttpGet("{id:int}/movements")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<PagedResult<StockMovementDto>> Movements(int id, [FromQuery] StockMovementListQuery query, CancellationToken ct) =>
        parts.ListMovementsAsync(id, query, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await parts.DeleteAsync(id, ct);
        return NoContent();
    }
}
