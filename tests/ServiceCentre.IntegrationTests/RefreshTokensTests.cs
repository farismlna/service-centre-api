using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;

namespace ServiceCentre.IntegrationTests;

[Collection("api")]
public class RefreshTokensTests(ApiFactory factory)
{
    [Fact]
    public async Task Login_returns_a_refresh_token()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier);

        var body = await LoginAsync(user.Username, password);

        body.GetProperty("refreshToken").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("refreshTokenExpiresAtUtc").GetDateTime()
            .ShouldBe(factory.Clock.UtcNow.AddDays(7), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Refresh_returns_a_new_pair_that_works()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Admin);
        var login = await LoginAsync(user.Username, password);

        var response = await RefreshAsync(RefreshTokenOf(login));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        RefreshTokenOf(body).ShouldNotBe(RefreshTokenOf(login));
        body.GetProperty("role").GetString().ShouldBe("Admin");
        (await ClientWith(body).GetAsync("/api/users")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RefreshAsync(RefreshTokenOf(body))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Reusing_a_rotated_token_revokes_the_whole_login()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier);
        var first = RefreshTokenOf(await LoginAsync(user.Username, password));
        var second = RefreshTokenOf(await (await RefreshAsync(first)).Content.ReadFromJsonAsync<JsonElement>());

        (await RefreshAsync(first)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // The stolen copy was used, so the token the real client holds stops working too.
        (await RefreshAsync(second)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_after_seven_days_returns_401()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier);
        var token = RefreshTokenOf(await LoginAsync(user.Username, password));
        var original = factory.Clock.UtcNow;

        try
        {
            factory.Clock.UtcNow = original.AddDays(8);

            (await RefreshAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
        finally
        {
            factory.Clock.UtcNow = original;
        }
    }

    [Fact]
    public async Task Logout_revokes_the_token()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier);
        var token = RefreshTokenOf(await LoginAsync(user.Username, password));

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/logout", new { refreshToken = token });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RefreshAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_with_an_unknown_token_returns_204()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/logout", new { refreshToken = "not-a-real-token" });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Deactivated_user_cannot_refresh()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier);
        var token = RefreshTokenOf(await LoginAsync(user.Username, password));

        await UpdateUserAsync(user.Id, UserRole.Cashier, isActive: false);

        (await RefreshAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Reactivated_user_has_to_log_in_again()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier);
        var token = RefreshTokenOf(await LoginAsync(user.Username, password));

        await UpdateUserAsync(user.Id, UserRole.Cashier, isActive: false);
        await UpdateUserAsync(user.Id, UserRole.Cashier, isActive: true);

        (await RefreshAsync(token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Role_change_applies_on_refresh()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier);
        var token = RefreshTokenOf(await LoginAsync(user.Username, password));

        await UpdateUserAsync(user.Id, UserRole.Admin, isActive: true);
        var body = await (await RefreshAsync(token)).Content.ReadFromJsonAsync<JsonElement>();

        body.GetProperty("role").GetString().ShouldBe("Admin");
        (await ClientWith(body).GetAsync("/api/users")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Two_refreshes_with_the_same_token_only_one_succeeds()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier);
        var token = RefreshTokenOf(await LoginAsync(user.Username, password));

        var responses = await Task.WhenAll(RefreshAsync(token), RefreshAsync(token));

        responses.Select(r => r.StatusCode).OrderBy(s => s)
            .ShouldBe([HttpStatusCode.OK, HttpStatusCode.Unauthorized]);
    }

    [Fact]
    public async Task Empty_refresh_token_returns_400()
    {
        var response = await RefreshAsync("");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errors").TryGetProperty("RefreshToken", out _).ShouldBeTrue();
    }

    private async Task<JsonElement> LoginAsync(string username, string password)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username, password });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        factory.CreateClient().PostAsJsonAsync("/api/auth/refresh", new { refreshToken });

    private async Task UpdateUserAsync(int id, UserRole role, bool isActive)
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var response = await admin.PutAsJsonAsync($"/api/users/{id}", new { fullName = "Kasir Uji", role = role.ToString(), isActive });
        response.EnsureSuccessStatusCode();
    }

    private HttpClient ClientWith(JsonElement tokens)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens.GetProperty("accessToken").GetString());
        return client;
    }

    private static string RefreshTokenOf(JsonElement body) => body.GetProperty("refreshToken").GetString()!;
}
