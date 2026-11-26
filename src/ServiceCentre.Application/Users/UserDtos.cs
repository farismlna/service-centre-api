using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Application.Users;

// What the API returns. PasswordHash is deliberately absent: entities never leave the service.
public record UserDto(int Id, string Username, string FullName, string Role, bool IsActive);

public record CreateUserRequest(string Username, string Password, string FullName, UserRole Role);

public record UpdateUserRequest(string FullName, UserRole Role, bool IsActive);

public record UserListQuery : PagedQuery
{
    public UserRole? Role { get; init; }
    public string? Search { get; init; }
}
