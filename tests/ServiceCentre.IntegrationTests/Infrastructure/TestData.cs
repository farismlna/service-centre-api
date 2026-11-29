using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.IntegrationTests.Infrastructure;

public sealed record TestTechnician(int Id, string FullName, HttpClient Client);

// Builders for the data most ticket tests need, created through the real API so each test
// exercises the same paths a client would. Use with `using static ...TestData;`.
public static class TestData
{
    public static async Task<TestTechnician> NewTechnicianAsync(ApiFactory factory)
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Technician);
        return new TestTechnician(user.Id, user.FullName, await factory.LoginAsync(user.Username, password));
    }

    public static async Task<(int CustomerId, int DeviceId)> NewDeviceAsync(HttpClient frontDesk)
    {
        var phone = "08" + Random.Shared.NextInt64(1_000_000_000, 9_999_999_999);
        var customer = await frontDesk.PostAsJsonAsync("/api/customers", new { name = $"Tiket {Guid.NewGuid():N}"[..20], phone });
        customer.EnsureSuccessStatusCode();
        var customerId = (await customer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        var device = await frontDesk.PostAsJsonAsync($"/api/customers/{customerId}/devices", new { type = "Laptop", brand = "Asus", model = "VivoBook 14" });
        device.EnsureSuccessStatusCode();
        return (customerId, (await device.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
    }

    public static async Task<JsonElement> CreateTicketAsync(HttpClient frontDesk, int? technicianId = null)
    {
        var (_, deviceId) = await NewDeviceAsync(frontDesk);
        var response = await frontDesk.PostAsJsonAsync("/api/tickets", new { deviceId, complaint = "Laptop mati total", technicianId });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static async Task<int> CreateSparePartAsync(HttpClient admin, int stock, decimal price = 100_000m, int minStock = 0)
    {
        var sku = $"T-{Guid.NewGuid():N}"[..14].ToUpperInvariant();
        var response = await admin.PostAsJsonAsync("/api/spare-parts", new { sku, name = "Part uji", stock, minStock, price });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    public static async Task<int> StockOfAsync(HttpClient client, int sparePartId) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/spare-parts/{sparePartId}")).GetProperty("stock").GetInt32();

    public static int Id(JsonElement entity) => entity.GetProperty("id").GetInt32();

    public static Task<HttpResponseMessage> PatchStatusAsync(HttpClient client, int ticketId, string status) =>
        client.PatchAsJsonAsync($"/api/tickets/{ticketId}/status", new { status });

    public static async Task<string?> ErrorCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("code", out var code) ? code.GetString() : null;
}
