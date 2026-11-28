using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Application.Tickets;

namespace ServiceCentre.Api.Controllers;

// Role attributes here are the coarse gate (which roles may call an endpoint at all).
// Finer rules — "only the assigned technician", "only the front desk may cancel" — live in
// TicketService, because they depend on the ticket's data.
[ApiController]
[Route("api/tickets")]
[Authorize]
public class TicketsController(TicketService tickets) : ControllerBase
{
    private const string FrontDesk = "Admin,Cashier";

    [HttpGet]
    public Task<PagedResult<TicketSummaryDto>> List([FromQuery] TicketListQuery query, CancellationToken ct) =>
        tickets.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<TicketDetailDto> Get(int id, CancellationToken ct) => tickets.GetAsync(id, ct);

    [HttpGet("{id:int}/history")]
    public Task<IReadOnlyList<TicketHistoryDto>> History(int id, CancellationToken ct) => tickets.GetHistoryAsync(id, ct);

    [HttpPost]
    [Authorize(Roles = FrontDesk)]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetailDto>> Create(CreateTicketRequest request, CancellationToken ct)
    {
        var ticket = await tickets.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = ticket.Id }, ticket);
    }

    [HttpPut("{id:int}/technician")]
    [Authorize(Roles = FrontDesk)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<TicketDetailDto> AssignTechnician(int id, AssignTechnicianRequest request, CancellationToken ct) =>
        tickets.AssignTechnicianAsync(id, request, ct);

    [HttpPatch("{id:int}/diagnosis")]
    [Authorize(Roles = "Admin,Technician")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<TicketDetailDto> UpdateDiagnosis(int id, UpdateDiagnosisRequest request, CancellationToken ct) =>
        tickets.UpdateDiagnosisAsync(id, request, ct);

    [HttpPatch("{id:int}/status")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<TicketDetailDto> ChangeStatus(int id, ChangeStatusRequest request, CancellationToken ct) =>
        tickets.ChangeStatusAsync(id, request, ct);
}
