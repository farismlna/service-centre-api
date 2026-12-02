using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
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

    [Fact]
    public async Task Root_redirects_to_swagger_when_it_is_enabled()
    {
        using var withSwagger = factory.WithWebHostBuilder(b => b.UseSetting("Swagger:Enabled", "true"));
        var client = withSwagger.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/");

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldBe("/swagger");
    }

    [Fact]
    public async Task Root_returns_404_when_swagger_is_off()
    {
        var response = await factory.CreateClient().GetAsync("/");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
