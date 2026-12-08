using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;

namespace ServiceCentre.IntegrationTests;

[Collection("api")]
public class AuthTests(ApiFactory factory)
{
    private const string ProblemJson = "application/problem+json";

    [Fact]
    public async Task Login_with_valid_admin_returns_token()
    {
        var response = await factory.CreateClient()
            .PostAsJsonAsync("/api/auth/login", new { username = "admin", password = factory.AdminPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("accessToken").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("role").GetString().ShouldBe("Admin");
        body.GetProperty("expiresAtUtc").GetDateTime().ShouldBeGreaterThan(DateTime.UtcNow);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401_problem()
    {
        var response = await factory.CreateClient()
            .PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "wrong-password" });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.ShouldBe(ProblemJson);
    }

    [Fact]
    public async Task Login_with_unknown_username_returns_401()
    {
        var response = await factory.CreateClient()
            .PostAsJsonAsync("/api/auth/login", new { username = "nobody_here", password = "whatever1" });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_as_inactive_user_returns_401()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Cashier, isActive: false);

        var response = await factory.CreateClient()
            .PostAsJsonAsync("/api/auth/login", new { username = user.Username, password });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_with_empty_username_returns_400_with_errors()
    {
        var response = await factory.CreateClient()
            .PostAsJsonAsync("/api/auth/login", new { username = "", password = "something" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe(ProblemJson);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errors").TryGetProperty("Username", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Protected_endpoint_without_token_returns_401_problem()
    {
        var response = await factory.CreateClient().GetAsync("/api/users");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.ShouldBe(ProblemJson);
    }

    [Fact]
    public async Task Protected_endpoint_with_garbage_token_returns_401()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not.a.jwt");

        var response = await client.GetAsync("/api/users");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Admin_token_can_reach_admin_endpoint()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Admin);

        (await client.GetAsync("/api/users")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cashier_token_on_admin_endpoint_returns_403_problem()
    {
        var client = await factory.CreateClientAsAsync(UserRole.Cashier);

        var response = await client.GetAsync("/api/users");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        response.Content.Headers.ContentType!.MediaType.ShouldBe(ProblemJson);
    }

    // A lifetime of 0 would let the API start and then expire every token at once.
    [Theory]
    [InlineData("Jwt:ExpiryMinutes", "0")]
    [InlineData("Jwt:RefreshTokenDays", "-1")]
    public void Startup_rejects_a_token_lifetime_that_is_not_positive(string key, string value)
    {
        using var broken = factory.WithWebHostBuilder(b => b.UseSetting(key, value));

        var error = Should.Throw<InvalidOperationException>(() => broken.CreateClient());

        error.Message.ShouldContain(key);
    }
}
