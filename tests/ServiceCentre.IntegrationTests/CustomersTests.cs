using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;

namespace ServiceCentre.IntegrationTests;

[Collection("api")]
public class CustomersTests(ApiFactory factory)
{
    private static string NewPhone() => "08" + Random.Shared.NextInt64(1_000_000_000, 9_999_999_999);

    private static string NewPrefix() => $"C{Guid.NewGuid():N}"[..10];

    private static object NewCustomer(string? name = null, string? phone = null) =>
        new { name = name ?? $"{NewPrefix()} Pelanggan", phone = phone ?? NewPhone(), email = "pelanggan@example.com", address = "Jl. Uji No. 1" };

    private static async Task<JsonElement> CreateCustomerAsync(HttpClient client, string? name = null)
    {
        var response = await client.PostAsJsonAsync("/api/customers", NewCustomer(name));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Cashier_can_create_customer_returns_201_with_location()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        var response = await cashier.PostAsJsonAsync("/api/customers", NewCustomer());

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var fetched = await cashier.GetFromJsonAsync<JsonElement>(response.Headers.Location);
        fetched.GetProperty("address").GetString().ShouldBe("Jl. Uji No. 1");
        fetched.GetProperty("createdAt").GetDateTime().ShouldNotBe(default);
    }

    [Fact]
    public async Task Duplicate_phone_returns_409()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var phone = NewPhone();
        (await cashier.PostAsJsonAsync("/api/customers", NewCustomer(phone: phone))).EnsureSuccessStatusCode();

        var response = await cashier.PostAsJsonAsync("/api/customers", NewCustomer(phone: phone));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("resource.duplicate");
    }

    [Fact]
    public async Task Invalid_phone_returns_400()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        var response = await cashier.PostAsJsonAsync("/api/customers", NewCustomer(phone: "08-12abc"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("Phone", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Technician_cannot_create_customer_403()
    {
        var technician = await factory.CreateClientAsAsync(UserRole.Technician);

        (await technician.PostAsJsonAsync("/api/customers", NewCustomer())).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Technician_can_read_customers()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var customer = await CreateCustomerAsync(cashier);
        var technician = await factory.CreateClientAsAsync(UserRole.Technician);

        (await technician.GetAsync($"/api/customers/{customer.GetProperty("id").GetInt32()}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task List_paginates_and_reports_total()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var prefix = NewPrefix();
        for (var i = 0; i < 3; i++)
        {
            await CreateCustomerAsync(cashier, $"{prefix} {i}");
        }

        var page = await cashier.GetFromJsonAsync<JsonElement>($"/api/customers?search={prefix}&pageSize=2");

        page.GetProperty("items").GetArrayLength().ShouldBe(2);
        page.GetProperty("totalCount").GetInt32().ShouldBe(3);
        page.GetProperty("totalPages").GetInt32().ShouldBe(2);
        page.GetProperty("page").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task List_sorts_by_name_desc()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var prefix = NewPrefix();
        foreach (var suffix in new[] { "B", "A", "C" })
        {
            await CreateCustomerAsync(cashier, $"{prefix} {suffix}");
        }

        var page = await cashier.GetFromJsonAsync<JsonElement>($"/api/customers?search={prefix}&sortBy=name&sortDir=desc");

        page.GetProperty("items").EnumerateArray().Select(c => c.GetProperty("name").GetString())
            .ShouldBe([$"{prefix} C", $"{prefix} B", $"{prefix} A"]);
    }

    [Fact]
    public async Task List_with_pageSize_1000_returns_400()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        (await cashier.GetAsync("/api/customers?pageSize=1000")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task List_with_unknown_sortBy_returns_400()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        var response = await cashier.GetAsync("/api/customers?sortBy=hacker");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("SortBy", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Get_unknown_customer_returns_404_problem()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        var response = await cashier.GetAsync("/api/customers/999999");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task Can_add_and_list_devices_of_customer()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var customerId = (await CreateCustomerAsync(cashier)).GetProperty("id").GetInt32();

        var created = await cashier.PostAsJsonAsync($"/api/customers/{customerId}/devices",
            new { type = "Laptop", brand = "Asus", model = "VivoBook 14", serialNumber = "SN-1" });

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var devices = await cashier.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}/devices");
        devices.GetArrayLength().ShouldBe(1);
        devices[0].GetProperty("type").GetString().ShouldBe("Laptop");
        devices[0].GetProperty("customerId").GetInt32().ShouldBe(customerId);
    }

    [Fact]
    public async Task Device_of_other_customer_returns_404()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var owner = (await CreateCustomerAsync(cashier)).GetProperty("id").GetInt32();
        var other = (await CreateCustomerAsync(cashier)).GetProperty("id").GetInt32();
        var device = await (await cashier.PostAsJsonAsync($"/api/customers/{owner}/devices",
            new { type = "Phone", brand = "Samsung", model = "A54" })).Content.ReadFromJsonAsync<JsonElement>();

        var response = await cashier.PutAsJsonAsync($"/api/customers/{other}/devices/{device.GetProperty("id").GetInt32()}",
            new { type = "Phone", brand = "Samsung", model = "A55" });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_customer_without_tickets_removes_customer_and_devices()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var customerId = (await CreateCustomerAsync(cashier)).GetProperty("id").GetInt32();
        (await cashier.PostAsJsonAsync($"/api/customers/{customerId}/devices",
            new { type = "Tablet", brand = "Xiaomi", model = "Pad 6" })).EnsureSuccessStatusCode();

        (await cashier.DeleteAsync($"/api/customers/{customerId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await cashier.GetAsync($"/api/customers/{customerId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
