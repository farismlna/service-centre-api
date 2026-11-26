using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Infrastructure.Auth;
using ServiceCentre.Infrastructure.Persistence;
using ServiceCentre.Infrastructure.Time;

namespace ServiceCentre.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:Default is not configured. For local development run: " +
                "dotnet user-secrets set \"ConnectionStrings:Default\" \"<connection string>\" --project src/ServiceCentre.Api");
        }

        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connectionString));
        // Same scoped instance whether a class asks for AppDbContext or IAppDbContext.
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(JwtOptions.FromConfiguration(config));
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IPasswordHasher, PasswordHasherAdapter>();

        return services;
    }
}
