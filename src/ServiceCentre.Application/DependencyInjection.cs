using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using ServiceCentre.Application.Auth;
using ServiceCentre.Application.Customers;
using ServiceCentre.Application.Reports;
using ServiceCentre.Application.SpareParts;
using ServiceCentre.Application.Tickets;
using ServiceCentre.Application.Users;

namespace ServiceCentre.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<AuthService>();
        services.AddScoped<UserService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<DeviceService>();
        services.AddScoped<SparePartService>();
        services.AddScoped<TicketCodeGenerator>();
        services.AddScoped<TicketService>();
        services.AddScoped<ReportService>();

        return services;
    }
}
