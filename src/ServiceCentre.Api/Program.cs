using ServiceCentre.Api.Infrastructure;
using ServiceCentre.Application;
using ServiceCentre.Infrastructure;
using ServiceCentre.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddJwtAuth(builder.Configuration);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddControllers(o => o.Filters.Add<ValidationFilter>());
builder.Services.AddSwaggerWithJwt();

var app = builder.Build();

await DbInitializer.InitializeAsync(app.Services, app.Lifetime.ApplicationStopping);

// Exceptions -> GlobalExceptionHandler; empty 4xx responses (401, 403, 404, 405) -> ProblemDetails body.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

// Exposes the compiler-generated Program class to WebApplicationFactory<Program> in integration tests.
public partial class Program;
