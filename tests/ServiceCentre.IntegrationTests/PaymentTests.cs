using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;
using static ServiceCentre.IntegrationTests.Infrastructure.TestData;

namespace ServiceCentre.IntegrationTests;

[Collection("api")]
public class PaymentTests(ApiFactory factory)
{
    // Walks a ticket to Completed with the given labour cost and (optionally) one spare part.
    private async Task<(HttpClient Cashier, TestTechnician Technician, int TicketId)> CompletedTicketAsync(decimal labourCost, decimal? partPrice = null)
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var technician = await NewTechnicianAsync(factory);
        var ticketId = Id(await CreateTicketAsync(cashier, technician.Id));

        (await PatchStatusAsync(technician.Client, ticketId, "InProgress")).EnsureSuccessStatusCode();
        if (partPrice is { } price)
        {
            var partId = await CreateSparePartAsync(admin, stock: 3, price);
            (await technician.Client.PostAsJsonAsync($"/api/tickets/{ticketId}/parts", new { sparePartId = partId, quantity = 1 })).EnsureSuccessStatusCode();
        }
        (await technician.Client.PatchAsJsonAsync($"/api/tickets/{ticketId}/diagnosis", new { diagnosis = "Ganti SSD", labourCost })).EnsureSuccessStatusCode();
        (await PatchStatusAsync(technician.Client, ticketId, "Completed")).EnsureSuccessStatusCode();
        return (cashier, technician, ticketId);
    }

    private static Task<HttpResponseMessage> PayAsync(HttpClient client, int ticketId, decimal amount, string method = "Cash") =>
        client.PostAsJsonAsync($"/api/tickets/{ticketId}/payment", new { amount, method });

    [Fact]
    public async Task Full_flow_received_to_picked_up()
    {
        var (cashier, _, ticketId) = await CompletedTicketAsync(labourCost: 150_000m, partPrice: 75_000m);

        var response = await PayAsync(cashier, ticketId, 225_000m, "Qris");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var payment = await response.Content.ReadFromJsonAsync<JsonElement>();
        payment.GetProperty("amount").GetDecimal().ShouldBe(225_000m);
        payment.GetProperty("method").GetString().ShouldBe("Qris");
        payment.GetProperty("receivedBy").GetString().ShouldBe("Test Cashier");

        var ticket = await cashier.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}");
        ticket.GetProperty("status").GetString().ShouldBe("PickedUp");
        ticket.GetProperty("pickedUpAt").ValueKind.ShouldBe(JsonValueKind.String);
        ticket.GetProperty("payment").GetProperty("amount").GetDecimal().ShouldBe(225_000m);

        // Assigning a technician is not a status change, so the trail is exactly these four steps.
        var history = await cashier.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}/history");
        history.EnumerateArray().Select(h => h.GetProperty("toStatus").GetString())
            .ShouldBe(["Received", "InProgress", "Completed", "PickedUp"]);
        history[3].GetProperty("changedBy").GetString().ShouldBe("Test Cashier");
    }

    [Fact]
    public async Task Payment_before_completed_returns_409()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var ticketId = Id(await CreateTicketAsync(cashier));

        var response = await PayAsync(cashier, ticketId, 0m);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("ticket.invalid_transition");
    }

    [Fact]
    public async Task Wrong_amount_returns_409_amount_mismatch()
    {
        var (cashier, _, ticketId) = await CompletedTicketAsync(labourCost: 150_000m);

        var response = await PayAsync(cashier, ticketId, 100_000m);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("payment.amount_mismatch");
        (await cashier.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}")).GetProperty("status").GetString().ShouldBe("Completed");
    }

    [Fact]
    public async Task Zero_bill_paid_with_zero_succeeds()
    {
        var (cashier, _, ticketId) = await CompletedTicketAsync(labourCost: 0m); // e.g. warranty check, nothing replaced

        (await PayAsync(cashier, ticketId, 0m)).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await cashier.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}")).GetProperty("status").GetString().ShouldBe("PickedUp");
    }

    [Fact]
    public async Task Technician_cannot_record_payment_403()
    {
        var (_, technician, ticketId) = await CompletedTicketAsync(labourCost: 50_000m);

        (await PayAsync(technician.Client, ticketId, 50_000m)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Second_payment_returns_409()
    {
        var (cashier, _, ticketId) = await CompletedTicketAsync(labourCost: 50_000m);
        (await PayAsync(cashier, ticketId, 50_000m)).EnsureSuccessStatusCode();

        var response = await PayAsync(cashier, ticketId, 50_000m);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("ticket.invalid_transition");
    }

    [Fact]
    public async Task Negative_amount_or_unknown_method_returns_400()
    {
        var (cashier, _, ticketId) = await CompletedTicketAsync(labourCost: 50_000m);

        (await PayAsync(cashier, ticketId, -1m)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PayAsync(cashier, ticketId, 50_000m, "Bitcoin")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
