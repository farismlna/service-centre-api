using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;

namespace ServiceCentre.IntegrationTests;

[Collection("api")]
public class SparePartsTests(ApiFactory factory)
{
    private static string NewSku() => $"T-{Guid.NewGuid():N}"[..14].ToUpperInvariant();

    private static object NewPart(string? sku = null, string name = "Part uji", int stock = 5, int minStock = 2, decimal price = 100_000m) =>
        new { sku = sku ?? NewSku(), name, stock, minStock, price };

    private static async Task<JsonElement> CreatePartAsync(HttpClient admin, object part)
    {
        var response = await admin.PostAsJsonAsync("/api/spare-parts", part);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Admin_creates_part()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var response = await admin.PostAsJsonAsync("/api/spare-parts", NewPart(stock: 2, minStock: 2));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("stock").GetInt32().ShouldBe(2);
        body.GetProperty("isLowStock").GetBoolean().ShouldBeTrue();
        body.TryGetProperty("rowVersion", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Duplicate_sku_returns_409()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var sku = NewSku();
        await CreatePartAsync(admin, NewPart(sku));

        var response = await admin.PostAsJsonAsync("/api/spare-parts", NewPart(sku));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("resource.duplicate");
    }

    [Fact]
    public async Task Cashier_cannot_create_part_403()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        (await cashier.PostAsJsonAsync("/api/spare-parts", NewPart())).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Technician_can_read_parts()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var part = await CreatePartAsync(admin, NewPart());
        var technician = await factory.CreateClientAsAsync(UserRole.Technician);

        (await technician.GetAsync($"/api/spare-parts/{part.GetProperty("id").GetInt32()}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task LowStock_filter_returns_only_parts_at_or_below_min()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var tag = $"Low{Guid.NewGuid():N}"[..11];
        await CreatePartAsync(admin, NewPart(name: $"{tag} below", stock: 1, minStock: 2));
        await CreatePartAsync(admin, NewPart(name: $"{tag} equal", stock: 2, minStock: 2));
        await CreatePartAsync(admin, NewPart(name: $"{tag} above", stock: 3, minStock: 2));

        var page = await admin.GetFromJsonAsync<JsonElement>($"/api/spare-parts?search={tag}&lowStock=true&sortBy=stock");

        page.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("name").GetString())
            .ShouldBe([$"{tag} below", $"{tag} equal"]);
    }

    [Fact]
    public async Task Negative_price_returns_400()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var response = await admin.PostAsJsonAsync("/api/spare-parts", NewPart(price: -1m));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("Price", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Adjustment_adds_stock()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var id = (await CreatePartAsync(admin, NewPart(stock: 1))).GetProperty("id").GetInt32();

        var response = await admin.PostAsJsonAsync($"/api/spare-parts/{id}/stock-adjustments", new { delta = 4 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("stock").GetInt32().ShouldBe(5);
    }

    [Fact]
    public async Task Adjustment_below_zero_returns_409_and_keeps_stock()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var id = (await CreatePartAsync(admin, NewPart(stock: 2))).GetProperty("id").GetInt32();

        var response = await admin.PostAsJsonAsync($"/api/spare-parts/{id}/stock-adjustments", new { delta = -3 });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("stock.insufficient");
        (await admin.GetFromJsonAsync<JsonElement>($"/api/spare-parts/{id}")).GetProperty("stock").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Zero_adjustment_returns_400()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var id = (await CreatePartAsync(admin, NewPart())).GetProperty("id").GetInt32();

        (await admin.PostAsJsonAsync($"/api/spare-parts/{id}/stock-adjustments", new { delta = 0 }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_changes_price_but_not_stock()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var id = (await CreatePartAsync(admin, NewPart(stock: 7, price: 100_000m))).GetProperty("id").GetInt32();

        var response = await admin.PutAsJsonAsync($"/api/spare-parts/{id}", new { name = "Part uji v2", minStock = 1, price = 125_000.50m });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("price").GetDecimal().ShouldBe(125_000.50m);
        body.GetProperty("stock").GetInt32().ShouldBe(7);
    }

    [Fact]
    public async Task Delete_unused_part_returns_204()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var id = (await CreatePartAsync(admin, NewPart())).GetProperty("id").GetInt32();

        (await admin.DeleteAsync($"/api/spare-parts/{id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.GetAsync($"/api/spare-parts/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
