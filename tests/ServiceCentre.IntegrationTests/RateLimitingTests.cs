using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;

namespace ServiceCentre.IntegrationTests;

// Login and refresh are the only anonymous endpoints that check a secret, so they are the ones
// a password-guessing script would hammer. The shared test host sets a very high limit (every
// test logs in); these tests use their own host with a limit of 2 to reach it quickly.
[Collection("api")]
public class RateLimitingTests(ApiFactory factory)
{
    private const int Limit = 2;

    private WebApplicationFactory<Program> WithLimit() =>
        factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:Auth:PermitLimit", Limit.ToString()));

    [Fact]
    public async Task Login_over_the_limit_returns_429_problem_with_retry_after()
    {
        using var host = WithLimit();
        var client = host.CreateClient();
        var wrong = new { username = "admin", password = "wrong-password" };

        for (var i = 0; i < Limit; i++)
        {
            (await client.PostAsJsonAsync("/api/auth/login", wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
        var response = await client.PostAsJsonAsync("/api/auth/login", wrong);

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        response.Headers.RetryAfter.ShouldNotBeNull();
    }

    [Fact]
    public async Task Refresh_over_the_limit_returns_429()
    {
        using var host = WithLimit();
        var client = host.CreateClient();
        var unknown = new { refreshToken = "not-a-real-refresh-token-0000000000000000000" };

        for (var i = 0; i < Limit; i++)
        {
            (await client.PostAsJsonAsync("/api/auth/refresh", unknown)).StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        }
        var response = await client.PostAsJsonAsync("/api/auth/refresh", unknown);

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Other_endpoints_are_not_limited()
    {
        using var host = WithLimit();
        var client = host.CreateClient();

        for (var i = 0; i < Limit + 3; i++)
        {
            (await client.GetAsync("/health")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }
}
