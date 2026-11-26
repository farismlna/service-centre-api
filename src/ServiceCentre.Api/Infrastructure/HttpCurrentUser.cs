using ServiceCentre.Application.Abstractions;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Api.Infrastructure;

// Reads the logged-in user from the validated JWT of the current request.
// Only used behind [Authorize], so a missing claim is a programming error.
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private System.Security.Claims.ClaimsPrincipal Principal =>
        accessor.HttpContext?.User ?? throw new InvalidOperationException("No HTTP context.");

    public int UserId => int.Parse(Principal.FindFirst("sub")?.Value
        ?? throw new InvalidOperationException("Token has no 'sub' claim."));

    public UserRole Role => Enum.Parse<UserRole>(Principal.FindFirst("role")?.Value
        ?? throw new InvalidOperationException("Token has no 'role' claim."));
}
