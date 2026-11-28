using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;
using static ServiceCentre.IntegrationTests.Infrastructure.TestData;

namespace ServiceCentre.IntegrationTests;

[Collection("api")]
public class TicketPartsTests(ApiFactory factory)
{
    // A ticket in progress owned by a fresh technician, plus an admin client to manage stock.
    private async Task<(HttpClient Admin, TestTechnician Technician, int TicketId)> TicketInProgressAsync()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var technician = await NewTechnicianAsync(factory);
        var ticketId = Id(await CreateTicketAsync(admin, technician.Id));
        (await PatchStatusAsync(technician.Client, ticketId, "InProgress")).EnsureSuccessStatusCode();
        return (admin, technician, ticketId);
    }

    private static Task<HttpResponseMessage> AddPartAsync(HttpClient client, int ticketId, int sparePartId, int quantity) =>
        client.PostAsJsonAsync($"/api/tickets/{ticketId}/parts", new { sparePartId, quantity });

    [Fact]
    public async Task Add_part_deducts_stock()
    {
        var (admin, technician, ticketId) = await TicketInProgressAsync();
        var partId = await CreateSparePartAsync(admin, stock: 5, price: 75_000m);

        var response = await AddPartAsync(technician.Client, ticketId, partId, 2);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var line = await response.Content.ReadFromJsonAsync<JsonElement>();
        line.GetProperty("quantity").GetInt32().ShouldBe(2);
        line.GetProperty("unitPrice").GetDecimal().ShouldBe(75_000m);
        line.GetProperty("subtotal").GetDecimal().ShouldBe(150_000m);
        (await StockOfAsync(admin, partId)).ShouldBe(3);

        var ticket = await admin.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}");
        ticket.GetProperty("parts").GetArrayLength().ShouldBe(1);
        ticket.GetProperty("totalAmount").GetDecimal().ShouldBe(150_000m);
    }

    [Fact]
    public async Task Add_more_than_stock_returns_409_and_stock_unchanged()
    {
        var (admin, technician, ticketId) = await TicketInProgressAsync();
        var partId = await CreateSparePartAsync(admin, stock: 1);

        var response = await AddPartAsync(technician.Client, ticketId, partId, 2);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("stock.insufficient");
        (await StockOfAsync(admin, partId)).ShouldBe(1);
    }

    [Fact]
    public async Task Quantity_zero_returns_400()
    {
        var (admin, technician, ticketId) = await TicketInProgressAsync();
        var partId = await CreateSparePartAsync(admin, stock: 5);

        var response = await AddPartAsync(technician.Client, ticketId, partId, 0);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await StockOfAsync(admin, partId)).ShouldBe(5);
    }

    [Fact]
    public async Task Unknown_spare_part_returns_404()
    {
        var (_, technician, ticketId) = await TicketInProgressAsync();

        (await AddPartAsync(technician.Client, ticketId, 999_999, 1)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Add_part_before_work_started_returns_409_not_editable()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var technician = await NewTechnicianAsync(factory);
        var ticketId = Id(await CreateTicketAsync(admin, technician.Id)); // still Received
        var partId = await CreateSparePartAsync(admin, stock: 5);

        var response = await AddPartAsync(technician.Client, ticketId, partId, 1);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("ticket.not_editable");
    }

    [Fact]
    public async Task Other_technician_and_cashier_cannot_add_parts_403()
    {
        var (admin, _, ticketId) = await TicketInProgressAsync();
        var partId = await CreateSparePartAsync(admin, stock: 5);
        var intruder = await NewTechnicianAsync(factory);
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        (await AddPartAsync(intruder.Client, ticketId, partId, 1)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await AddPartAsync(cashier, ticketId, partId, 1)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await StockOfAsync(admin, partId)).ShouldBe(5);
    }

    [Fact]
    public async Task Remove_part_restores_stock()
    {
        var (admin, technician, ticketId) = await TicketInProgressAsync();
        var partId = await CreateSparePartAsync(admin, stock: 5);
        var line = await (await AddPartAsync(technician.Client, ticketId, partId, 2)).Content.ReadFromJsonAsync<JsonElement>();

        var response = await technician.Client.DeleteAsync($"/api/tickets/{ticketId}/parts/{Id(line)}");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StockOfAsync(admin, partId)).ShouldBe(5);
        (await admin.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}")).GetProperty("parts").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Remove_unknown_part_returns_404()
    {
        var (_, technician, ticketId) = await TicketInProgressAsync();

        var response = await technician.Client.DeleteAsync($"/api/tickets/{ticketId}/parts/999999");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ErrorCodeAsync(response)).ShouldBe("ticket.part_not_found");
    }

    [Fact]
    public async Task Cancel_ticket_with_parts_restores_stock()
    {
        var (admin, technician, ticketId) = await TicketInProgressAsync();
        var partId = await CreateSparePartAsync(admin, stock: 4);
        (await AddPartAsync(technician.Client, ticketId, partId, 3)).EnsureSuccessStatusCode();
        (await StockOfAsync(admin, partId)).ShouldBe(1);

        (await PatchStatusAsync(admin, ticketId, "Cancelled")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await StockOfAsync(admin, partId)).ShouldBe(4);
    }

    [Fact]
    public async Task Used_spare_part_cannot_be_deleted_409()
    {
        var (admin, technician, ticketId) = await TicketInProgressAsync();
        var partId = await CreateSparePartAsync(admin, stock: 2);
        (await AddPartAsync(technician.Client, ticketId, partId, 1)).EnsureSuccessStatusCode();

        var response = await admin.DeleteAsync($"/api/spare-parts/{partId}");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("resource.in_use");
    }

    [Fact]
    public async Task Two_concurrent_requests_for_last_unit_only_one_succeeds()
    {
        var (admin, technician, ticketId) = await TicketInProgressAsync();
        var partId = await CreateSparePartAsync(admin, stock: 1);

        // Admin and the technician both grab the last unit at the same moment.
        var responses = await Task.WhenAll(
            AddPartAsync(admin, ticketId, partId, 1),
            AddPartAsync(technician.Client, ticketId, partId, 1));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
        (await StockOfAsync(admin, partId)).ShouldBe(0);
        (await admin.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}")).GetProperty("parts").GetArrayLength().ShouldBe(1);
    }
}
