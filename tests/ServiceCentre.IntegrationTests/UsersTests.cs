using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;

namespace ServiceCentre.IntegrationTests;

[Collection("api")]
public class UsersTests(ApiFactory factory)
{
    private static string NewUsername(string prefix = "u") => $"{prefix}_{Guid.NewGuid():N}"[..20];

    private static object NewUser(string? username = null, string password = "Rahasia#123", string role = "Technician") =>
        new { username = username ?? NewUsername(), password, fullName = "Teknisi Baru", role };

    [Fact]
    public async Task Admin_can_create_and_get_user()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var username = NewUsername();

        var created = await admin.PostAsJsonAsync("/api/users", NewUser(username));

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        created.Headers.Location.ShouldNotBeNull();
        var fetched = await admin.GetFromJsonAsync<JsonElement>(created.Headers.Location);
        fetched.GetProperty("username").GetString().ShouldBe(username);
        fetched.GetProperty("role").GetString().ShouldBe("Technician");
        fetched.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        fetched.TryGetProperty("passwordHash", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Duplicate_username_returns_409_resource_duplicate()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var username = NewUsername();
        (await admin.PostAsJsonAsync("/api/users", NewUser(username))).EnsureSuccessStatusCode();

        var response = await admin.PostAsJsonAsync("/api/users", NewUser(username));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("code").GetString().ShouldBe("resource.duplicate");
    }

    [Fact]
    public async Task Cashier_gets_403_on_users()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        (await cashier.PostAsJsonAsync("/api/users", NewUser())).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Short_password_returns_400()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var response = await admin.PostAsJsonAsync("/api/users", NewUser(password: "short"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errors").TryGetProperty("Password", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Username_with_spaces_returns_400()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        (await admin.PostAsJsonAsync("/api/users", NewUser(username: "budi santoso")))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Deactivated_user_cannot_login()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier);

        var update = await admin.PutAsJsonAsync($"/api/users/{user.Id}", new { fullName = "Kasir Lama", role = "Cashier", isActive = false });
        update.StatusCode.ShouldBe(HttpStatusCode.OK);

        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = user.Username, password });
        login.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_unknown_user_returns_404()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        (await admin.GetAsync("/api/users/999999")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task List_filters_by_role_and_search_with_paging()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var prefix = $"p{Guid.NewGuid():N}"[..10];
        foreach (var (suffix, role) in new[] { ("a", "Technician"), ("b", "Technician"), ("c", "Cashier") })
        {
            (await admin.PostAsJsonAsync("/api/users", NewUser($"{prefix}_{suffix}", role: role))).EnsureSuccessStatusCode();
        }

        var page = await admin.GetFromJsonAsync<JsonElement>($"/api/users?search={prefix}&role=Technician&pageSize=1&sortBy=username&sortDir=desc");

        page.GetProperty("totalCount").GetInt32().ShouldBe(2);
        page.GetProperty("totalPages").GetInt32().ShouldBe(2);
        page.GetProperty("items")[0].GetProperty("username").GetString().ShouldBe($"{prefix}_b");
    }
}
