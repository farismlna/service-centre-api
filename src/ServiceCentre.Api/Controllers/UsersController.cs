using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Application.Users;

namespace ServiceCentre.Api.Controllers;

// Admin-only user management. There is no DELETE: users are deactivated (IsActive = false)
// so tickets and payments keep pointing at who handled them.
[ApiController]
[Route("api/users")]
[Authorize(Roles = "Admin")]
public class UsersController(UserService users) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<UserDto>> List([FromQuery] UserListQuery query, CancellationToken ct) =>
        users.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<UserDto> Get(int id, CancellationToken ct) => users.GetAsync(id, ct);

    [HttpPost]
    [ProducesResponseType<UserDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserDto>> Create(CreateUserRequest request, CancellationToken ct)
    {
        var user = await users.CreateAsync(request, ct);
        // 201 Created + Location: /api/users/{id}
        return CreatedAtAction(nameof(Get), new { id = user.Id }, user);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<UserDto> Update(int id, UpdateUserRequest request, CancellationToken ct) =>
        users.UpdateAsync(id, request, ct);
}
