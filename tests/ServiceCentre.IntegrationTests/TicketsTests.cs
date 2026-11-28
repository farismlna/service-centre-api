using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;

namespace ServiceCentre.IntegrationTests;

[Collection("api")]
public class TicketsTests(ApiFactory factory)
{
    // ---- helpers ----

    private sealed record Technician(int Id, string FullName, HttpClient Client);

    private async Task<Technician> NewTechnicianAsync()
    {
        var (user, password) = await factory.CreateUserAsync(UserRole.Technician);
        return new Technician(user.Id, user.FullName, await factory.LoginAsync(user.Username, password));
    }

    private static async Task<(int CustomerId, int DeviceId)> NewDeviceAsync(HttpClient frontDesk)
    {
        var phone = "08" + Random.Shared.NextInt64(1_000_000_000, 9_999_999_999);
        var customer = await frontDesk.PostAsJsonAsync("/api/customers", new { name = $"Tiket {Guid.NewGuid():N}"[..20], phone });
        customer.EnsureSuccessStatusCode();
        var customerId = (await customer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        var device = await frontDesk.PostAsJsonAsync($"/api/customers/{customerId}/devices", new { type = "Laptop", brand = "Asus", model = "VivoBook 14" });
        device.EnsureSuccessStatusCode();
        return (customerId, (await device.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
    }

    private static async Task<JsonElement> CreateTicketAsync(HttpClient frontDesk, int? technicianId = null)
    {
        var (_, deviceId) = await NewDeviceAsync(frontDesk);
        var response = await frontDesk.PostAsJsonAsync("/api/tickets", new { deviceId, complaint = "Laptop mati total", technicianId });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static int Id(JsonElement ticket) => ticket.GetProperty("id").GetInt32();

    private static Task<HttpResponseMessage> PatchStatusAsync(HttpClient client, int ticketId, string status) =>
        client.PatchAsJsonAsync($"/api/tickets/{ticketId}/status", new { status });

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("code", out var code) ? code.GetString() : null;

    // ---- create ----

    [Fact]
    public async Task Cashier_creates_ticket_code_uses_wib_date()
    {
        factory.Clock.UtcNow = new DateTime(2026, 3, 1, 17, 30, 0, DateTimeKind.Utc); // 00:30 WIB on 2 March
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var (_, deviceId) = await NewDeviceAsync(cashier);

        var response = await cashier.PostAsJsonAsync("/api/tickets", new { deviceId, complaint = "Layar bergaris" });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location.ShouldNotBeNull();
        var ticket = await response.Content.ReadFromJsonAsync<JsonElement>();
        ticket.GetProperty("code").GetString().ShouldStartWith("SC-20260302-");
        ticket.GetProperty("status").GetString().ShouldBe("Received");
        ticket.GetProperty("createdAt").GetDateTime().ShouldBe(factory.Clock.UtcNow);
    }

    [Fact]
    public async Task Second_ticket_same_day_gets_next_number()
    {
        factory.Clock.UtcNow = new DateTime(2031, 5, 5, 3, 0, 0, DateTimeKind.Utc); // a day no other test uses
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        var first = await CreateTicketAsync(cashier);
        var second = await CreateTicketAsync(cashier);

        first.GetProperty("code").GetString().ShouldBe("SC-20310505-0001");
        second.GetProperty("code").GetString().ShouldBe("SC-20310505-0002");
    }

    [Fact]
    public async Task Create_for_unknown_device_returns_404()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        (await cashier.PostAsJsonAsync("/api/tickets", new { deviceId = 999_999, complaint = "x" }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_with_non_technician_user_returns_400()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var (otherCashier, _) = await factory.CreateUserAsync(UserRole.Cashier);
        var (_, deviceId) = await NewDeviceAsync(cashier);

        var response = await cashier.PostAsJsonAsync("/api/tickets", new { deviceId, complaint = "x", technicianId = otherCashier.Id });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("TechnicianId", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Technician_cannot_create_ticket_403()
    {
        var technician = await NewTechnicianAsync();

        (await technician.Client.PostAsJsonAsync("/api/tickets", new { deviceId = 1, complaint = "x" }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---- read ----

    [Fact]
    public async Task Get_detail_includes_customer_device_and_technician()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var technician = await NewTechnicianAsync();
        var created = await CreateTicketAsync(cashier, technician.Id);

        var detail = await cashier.GetFromJsonAsync<JsonElement>($"/api/tickets/{Id(created)}");

        detail.GetProperty("deviceLabel").GetString().ShouldBe("Asus VivoBook 14");
        detail.GetProperty("customerName").GetString().ShouldStartWith("Tiket ");
        detail.GetProperty("technicianName").GetString().ShouldBe(technician.FullName);
        detail.GetProperty("complaint").GetString().ShouldBe("Laptop mati total");
        detail.GetProperty("totalAmount").GetDecimal().ShouldBe(0m);
        detail.GetProperty("parts").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Technician_list_defaults_to_own_tickets()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var me = await NewTechnicianAsync();
        var other = await NewTechnicianAsync();
        var mine = await CreateTicketAsync(cashier, me.Id);
        await CreateTicketAsync(cashier, other.Id);

        var page = await me.Client.GetFromJsonAsync<JsonElement>("/api/tickets");

        page.GetProperty("totalCount").GetInt32().ShouldBe(1);
        page.GetProperty("items")[0].GetProperty("code").GetString().ShouldBe(mine.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Technician_can_see_all_with_assignedToMe_false()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var me = await NewTechnicianAsync();
        var other = await NewTechnicianAsync();
        var theirs = await CreateTicketAsync(cashier, other.Id);
        var code = theirs.GetProperty("code").GetString();

        var page = await me.Client.GetFromJsonAsync<JsonElement>($"/api/tickets?assignedToMe=false&search={code}");

        page.GetProperty("totalCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Filter_by_status_and_search_by_code()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var code = (await CreateTicketAsync(cashier)).GetProperty("code").GetString();

        var received = await cashier.GetFromJsonAsync<JsonElement>($"/api/tickets?search={code}&status=Received");
        var completed = await cashier.GetFromJsonAsync<JsonElement>($"/api/tickets?search={code}&status=Completed");

        received.GetProperty("totalCount").GetInt32().ShouldBe(1);
        completed.GetProperty("totalCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task List_with_unknown_sortBy_returns_400()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        (await cashier.GetAsync("/api/tickets?sortBy=complaint")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    // ---- technician assignment ----

    [Fact]
    public async Task Cashier_assigns_technician_who_then_starts_work()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var technician = await NewTechnicianAsync();
        var ticketId = Id(await CreateTicketAsync(cashier));

        var assign = await cashier.PutAsJsonAsync($"/api/tickets/{ticketId}/technician", new { technicianId = technician.Id });
        assign.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await PatchStatusAsync(technician.Client, ticketId, "InProgress")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Start_without_technician_returns_409_technician_required()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var ticketId = Id(await CreateTicketAsync(admin));

        var response = await PatchStatusAsync(admin, ticketId, "InProgress");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("ticket.technician_required");
    }

    // ---- status changes and ownership ----

    [Fact]
    public async Task Technician_starts_and_completes_own_ticket()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var technician = await NewTechnicianAsync();
        var ticketId = Id(await CreateTicketAsync(cashier, technician.Id));

        (await PatchStatusAsync(technician.Client, ticketId, "InProgress")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await technician.Client.PatchAsJsonAsync($"/api/tickets/{ticketId}/diagnosis", new { diagnosis = "SSD rusak", labourCost = 150_000m }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var completed = await PatchStatusAsync(technician.Client, ticketId, "Completed");

        completed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ticket = await completed.Content.ReadFromJsonAsync<JsonElement>();
        ticket.GetProperty("status").GetString().ShouldBe("Completed");
        ticket.GetProperty("labourCost").GetDecimal().ShouldBe(150_000m);
        ticket.GetProperty("completedAt").ValueKind.ShouldBe(JsonValueKind.String);

        var history = await cashier.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}/history");
        history.EnumerateArray().Select(h => h.GetProperty("toStatus").GetString())
            .ShouldBe(["Received", "InProgress", "Completed"]);
        history[1].GetProperty("changedBy").GetString().ShouldBe(technician.FullName);
    }

    [Fact]
    public async Task Technician_cannot_change_other_technicians_ticket_403()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var owner = await NewTechnicianAsync();
        var intruder = await NewTechnicianAsync();
        var ticketId = Id(await CreateTicketAsync(cashier, owner.Id));

        (await PatchStatusAsync(intruder.Client, ticketId, "InProgress")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await intruder.Client.PatchAsJsonAsync($"/api/tickets/{ticketId}/diagnosis", new { diagnosis = "x", labourCost = 1m }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Cashier_cannot_start_work_403()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var technician = await NewTechnicianAsync();
        var ticketId = Id(await CreateTicketAsync(cashier, technician.Id));

        (await PatchStatusAsync(cashier, ticketId, "InProgress")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Technician_cannot_cancel_403()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var technician = await NewTechnicianAsync();
        var ticketId = Id(await CreateTicketAsync(cashier, technician.Id));

        (await PatchStatusAsync(technician.Client, ticketId, "Cancelled")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Cashier_cancels_ticket()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var ticketId = Id(await CreateTicketAsync(cashier));

        var response = await cashier.PatchAsJsonAsync($"/api/tickets/{ticketId}/status", new { status = "Cancelled", note = "Pelanggan batal" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().ShouldBe("Cancelled");
    }

    [Fact]
    public async Task Patch_status_to_PickedUp_returns_409_payment_required()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var ticketId = Id(await CreateTicketAsync(admin));

        var response = await PatchStatusAsync(admin, ticketId, "PickedUp");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("ticket.payment_required");
    }

    [Fact]
    public async Task Invalid_transition_returns_409_with_code()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var technician = await NewTechnicianAsync();
        var ticketId = Id(await CreateTicketAsync(cashier, technician.Id));

        var response = await PatchStatusAsync(technician.Client, ticketId, "Completed"); // skips InProgress

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("ticket.invalid_transition");
    }

    // ---- diagnosis ----

    [Fact]
    public async Task Negative_labour_cost_returns_400()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var ticketId = Id(await CreateTicketAsync(admin));

        var response = await admin.PatchAsJsonAsync($"/api/tickets/{ticketId}/diagnosis", new { diagnosis = "x", labourCost = -1m });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("LabourCost", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Diagnosis_after_completed_returns_409()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var technician = await NewTechnicianAsync();
        var ticketId = Id(await CreateTicketAsync(cashier, technician.Id));
        await PatchStatusAsync(technician.Client, ticketId, "InProgress");
        await PatchStatusAsync(technician.Client, ticketId, "Completed");

        var response = await technician.Client.PatchAsJsonAsync($"/api/tickets/{ticketId}/diagnosis", new { diagnosis = "ubah", labourCost = 1m });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).ShouldBe("ticket.not_editable");
    }

    // ---- deleting data that tickets still use (deferred from Task 6) ----

    [Fact]
    public async Task Customer_or_device_with_ticket_cannot_be_deleted_409()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);
        var (customerId, deviceId) = await NewDeviceAsync(cashier);
        (await cashier.PostAsJsonAsync("/api/tickets", new { deviceId, complaint = "x" })).EnsureSuccessStatusCode();

        var deleteCustomer = await cashier.DeleteAsync($"/api/customers/{customerId}");
        var deleteDevice = await cashier.DeleteAsync($"/api/customers/{customerId}/devices/{deviceId}");

        deleteCustomer.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(deleteCustomer)).ShouldBe("resource.in_use");
        deleteDevice.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }
}
