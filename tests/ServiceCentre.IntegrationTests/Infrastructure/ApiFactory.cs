using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Domain.Users;
using ServiceCentre.Infrastructure.Persistence;
using Testcontainers.MsSql;

namespace ServiceCentre.IntegrationTests.Infrastructure;

// One real SQL Server container (via Docker) and one API host shared by every test class in
// the "api" collection. Tests never reset the database; each creates its own uniquely named data.
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public FakeClock Clock { get; } = new();
    public string AdminPassword { get; } = RandomSecret();
    public string DemoPassword { get; } = RandomSecret();

    public async Task InitializeAsync() => await _sql.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _sql.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" (not Development) so user-secrets and appsettings.Development.json are not loaded.
        builder.UseEnvironment("Testing");

        var connection = new SqlConnectionStringBuilder(_sql.GetConnectionString()) { InitialCatalog = "ServiceCentreTests" };
        builder.UseSetting("ConnectionStrings:Default", connection.ConnectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Jwt:SigningKey", RandomSecret(64));
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        builder.UseSetting("Seed:DemoPassword", DemoPassword);
        builder.UseSetting("Seed:DemoData", "false");
        // Every test logs in through the same test server, so the login limit is lifted here;
        // RateLimitingTests sets its own low limit.
        builder.UseSetting("RateLimiting:Auth:PermitLimit", "100000");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

    public async Task<(User User, string Password)> CreateUserAsync(UserRole role, bool isActive = true)
    {
        var password = RandomSecret();
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        var user = new User
        {
            Username = $"{role.ToString().ToLowerInvariant()}_{Guid.NewGuid():N}"[..30],
            PasswordHash = hasher.Hash(password),
            FullName = $"Test {role}",
            Role = role,
            IsActive = isActive,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user, password);
    }

    public async Task<HttpClient> CreateClientAsAsync(UserRole role)
    {
        var (user, password) = await CreateUserAsync(role);
        return await LoginAsync(user.Username, password);
    }

    public async Task<HttpClient> LoginAsync(string username, string password)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<LoginBody>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private static string RandomSecret(int length = 24) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(length))[..length];

    private sealed record LoginBody(string AccessToken);
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>;
