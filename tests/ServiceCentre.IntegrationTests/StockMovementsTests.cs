using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;
using static ServiceCentre.IntegrationTests.Infrastructure.TestData;

namespace ServiceCentre.IntegrationTests;

[Collection("api")]
public class StockMovementsTests(ApiFactory factory)
{
    private static Task<HttpResponseMessage> AdjustAsync(HttpClient admin, int partId, int delta, string? note = null) =>
        admin.PostAsJsonAsync($"/api/spare-parts/{partId}/stock-adjustments", new { delta, note });

    private static async Task<JsonElement[]> MovementsAsync(HttpClient client, int partId, string query = "") =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/spare-parts/{partId}/movements{query}"))
            .GetProperty("items").EnumerateArray().ToArray();

    [Fact]
    public async Task Every_stock_change_is_recorded_newest_first()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var technician = await NewTechnicianAsync(factory);
        var partId = await CreateSparePartAsync(admin, stock: 5);

        (await AdjustAsync(admin, partId, 3, "Faktur INV-0042")).EnsureSuccessStatusCode();
        (await AdjustAsync(admin, partId, -1, "Pecah saat dipasang")).EnsureSuccessStatusCode();

        var ticket = await CreateTicketAsync(admin, technician.Id);
        (await PatchStatusAsync(technician.Client, Id(ticket), "InProgress")).EnsureSuccessStatusCode();
        (await technician.Client.PostAsJsonAsync($"/api/tickets/{Id(ticket)}/parts", new { sparePartId = partId, quantity = 2 }))
            .EnsureSuccessStatusCode();

        var movements = await MovementsAsync(admin, partId);

        movements.Select(m => m.GetProperty("type").GetString())
            .ShouldBe(["UsedOnTicket", "WrittenOff", "Received", "Initial"]);
        movements.Select(m => m.GetProperty("quantity").GetInt32()).ShouldBe([-2, -1, 3, 5]);
        movements.Select(m => m.GetProperty("stockAfter").GetInt32()).ShouldBe([5, 7, 8, 5]);
        movements[0].GetProperty("stockAfter").GetInt32().ShouldBe(await StockOfAsync(admin, partId));

        movements[0].GetProperty("ticketId").GetInt32().ShouldBe(Id(ticket));
        movements[0].GetProperty("ticketCode").GetString().ShouldBe(ticket.GetProperty("code").GetString());
        movements[0].GetProperty("changedBy").GetString().ShouldBe(technician.FullName);
        movements[1].GetProperty("note").GetString().ShouldBe("Pecah saat dipasang");
        movements[2].GetProperty("note").GetString().ShouldBe("Faktur INV-0042");
        movements[3].GetProperty("changedBy").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Removing_a_part_and_cancelling_a_ticket_put_stock_back_on_record()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var technician = await NewTechnicianAsync(factory);
        var partId = await CreateSparePartAsync(admin, stock: 4);
        var ticketId = Id(await CreateTicketAsync(admin, technician.Id));
        (await PatchStatusAsync(technician.Client, ticketId, "InProgress")).EnsureSuccessStatusCode();

        var first = await technician.Client.PostAsJsonAsync($"/api/tickets/{ticketId}/parts", new { sparePartId = partId, quantity = 1 });
        var lineId = Id(await first.Content.ReadFromJsonAsync<JsonElement>());
        (await technician.Client.DeleteAsync($"/api/tickets/{ticketId}/parts/{lineId}")).EnsureSuccessStatusCode();
        (await technician.Client.PostAsJsonAsync($"/api/tickets/{ticketId}/parts", new { sparePartId = partId, quantity = 3 }))
            .EnsureSuccessStatusCode();
        (await PatchStatusAsync(admin, ticketId, "Cancelled")).EnsureSuccessStatusCode();

        var movements = await MovementsAsync(admin, partId, "?sortDir=asc");

        movements.Select(m => (m.GetProperty("type").GetString(), m.GetProperty("quantity").GetInt32(), m.GetProperty("stockAfter").GetInt32()))
            .ShouldBe([("Initial", 4, 4), ("UsedOnTicket", -1, 3), ("ReturnedFromTicket", 1, 4), ("UsedOnTicket", -3, 1), ("TicketCancelled", 3, 4)]);
        movements.Skip(1).ShouldAllBe(m => m.GetProperty("ticketId").GetInt32() == ticketId);
        (await StockOfAsync(admin, partId)).ShouldBe(4);
    }

    [Fact]
    public async Task Failed_adjustment_records_nothing()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var partId = await CreateSparePartAsync(admin, stock: 2);

        (await AdjustAsync(admin, partId, -3)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await MovementsAsync(admin, partId)).ShouldHaveSingleItem().GetProperty("type").GetString().ShouldBe("Initial");
    }

    [Fact]
    public async Task Technician_can_read_history_filtered_by_type()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var partId = await CreateSparePartAsync(admin, stock: 1);
        (await AdjustAsync(admin, partId, 2)).EnsureSuccessStatusCode();
        (await AdjustAsync(admin, partId, 5)).EnsureSuccessStatusCode();
        var technician = await factory.CreateClientAsAsync(UserRole.Technician);

        var received = await MovementsAsync(technician, partId, "?type=Received");

        received.Select(m => m.GetProperty("quantity").GetInt32()).ShouldBe([5, 2]);
    }

    [Fact]
    public async Task Unknown_part_returns_404()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        (await admin.GetAsync("/api/spare-parts/999999/movements")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("?type=Stolen")]
    [InlineData("?sortBy=quantity")]
    public async Task Invalid_query_returns_400(string query)
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var partId = await CreateSparePartAsync(admin, stock: 1);

        (await admin.GetAsync($"/api/spare-parts/{partId}/movements{query}")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Note_longer_than_500_characters_returns_400()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var partId = await CreateSparePartAsync(admin, stock: 1);

        (await AdjustAsync(admin, partId, 1, new string('x', 501))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
