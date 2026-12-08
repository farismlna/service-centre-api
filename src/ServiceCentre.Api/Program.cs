using System.Text.Json.Serialization;
using ServiceCentre.Api.Infrastructure;
using ServiceCentre.Application;
using ServiceCentre.Infrastructure;
using ServiceCentre.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddJwtAuth(builder.Configuration);
builder.Services.AddAuthRateLimiting(builder.Configuration);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services
    .AddControllers(o => o.Filters.Add<ValidationFilter>())
    // Enums travel as names ("Technician") instead of numbers (2) in request and response JSON.
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSwaggerWithJwt();

var app = builder.Build();

await DbInitializer.InitializeAsync(app.Services, app.Lifetime.ApplicationStopping);

// Exceptions -> GlobalExceptionHandler; empty 4xx responses (401, 403, 404, 405) -> ProblemDetails body.
app.UseExceptionHandler();
app.UseStatusCodePages();

// Always on in Development; a public demo can switch it on with Swagger:Enabled=true.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();

    // The API has no page of its own; someone opening the bare site URL lands on Swagger.
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

// Exposes the compiler-generated Program class to WebApplicationFactory<Program> in integration tests.
public partial class Program;
