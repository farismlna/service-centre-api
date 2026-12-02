using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Application.Common;
using ServiceCentre.Application.Common.Paging;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Application.Users;

public class UserService(IAppDbContext db, IPasswordHasher hasher, IClock clock)
{
    private static readonly Dictionary<string, Expression<Func<User, object>>> Sorts = new()
    {
        ["username"] = u => u.Username,
        ["fullName"] = u => u.FullName,
    };

    public static IEnumerable<string> SortKeys => Sorts.Keys;

    public async Task<PagedResult<UserDto>> ListAsync(UserListQuery query, CancellationToken ct)
    {
        var users = db.Users.AsNoTracking();

        if (query.Role is { } role)
        {
            users = users.Where(u => u.Role == role);
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            users = users.Where(u => u.Username.Contains(query.Search) || u.FullName.Contains(query.Search));
        }

        // Sort and page on the entity (SQL), then project only the columns the DTO needs.
        var page = await users
            .ApplySort(query.SortBy, query.SortDir, Sorts, "username")
            .Select(u => new UserDto(u.Id, u.Username, u.FullName, u.Role.ToString(), u.IsActive))
            .ToPagedResultAsync(query, ct);
        return page;
    }

    public async Task<UserDto> GetAsync(int id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new NotFoundException("User", id);
        return ToDto(user);
    }

    public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        var user = new User
        {
            Username = request.Username,
            PasswordHash = hasher.Hash(request.Password),
            FullName = request.FullName,
            Role = request.Role,
        };
        db.Users.Add(user);

        // A duplicate username is caught by the unique index and returned as 409 resource.duplicate.
        await db.SaveChangesAsync(ct);
        return ToDto(user);
    }

    public async Task<UserDto> UpdateAsync(int id, UpdateUserRequest request, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new NotFoundException("User", id);

        var deactivating = user.IsActive && !request.IsActive;
        user.FullName = request.FullName;
        user.Role = request.Role;
        user.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);

        // Deactivating signs the user out everywhere, so reactivating later does not bring an old
        // login back. This runs after the save as one set-based UPDATE: it cannot lose a race with a
        // refresh happening at the same moment (a tracked revoke would fail the whole update), and
        // if it never runs, a refresh still refuses the user while IsActive is false.
        if (deactivating)
        {
            await db.RefreshTokens
                .Where(t => t.UserId == id && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, clock.UtcNow), ct);
        }

        return ToDto(user);
    }

    private static UserDto ToDto(User u) => new(u.Id, u.Username, u.FullName, u.Role.ToString(), u.IsActive);
}
