using System.Net;
using Microsoft.AspNetCore.Hosting;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;

namespace ServiceCentre.IntegrationTests;

// Swagger is always on in Development. A public demo runs in Production (no detailed errors)
// but can switch Swagger on with the Swagger:Enabled setting.
[Collection("api")]
public class SwaggerTests(ApiFactory factory)
{
    [Fact]
    public async Task Swagger_is_off_outside_development_by_default()
    {
        var response = await factory.CreateClient().GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Swagger_can_be_enabled_by_configuration()
    {
        using var withSwagger = factory.WithWebHostBuilder(b => b.UseSetting("Swagger:Enabled", "true"));

        var response = await withSwagger.CreateClient().GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
