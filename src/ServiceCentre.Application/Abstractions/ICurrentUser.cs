using ServiceCentre.Domain.Users;

namespace ServiceCentre.Application.Abstractions;

// The logged-in user, read from the JWT claims of the current request.
public interface ICurrentUser
{
    int UserId { get; }
    UserRole Role { get; }
}
