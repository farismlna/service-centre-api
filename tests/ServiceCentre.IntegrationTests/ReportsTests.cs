using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ServiceCentre.Domain.Users;
using ServiceCentre.IntegrationTests.Infrastructure;
using Shouldly;
using static ServiceCentre.IntegrationTests.Infrastructure.TestData;

namespace ServiceCentre.IntegrationTests;

// The database is shared by all tests, so every report test works in a year (or with
// technicians and parts) that no other test touches.
[Collection("api")]
public class ReportsTests(ApiFactory factory)
{
    private async Task<int> CompletedTicketAsync(HttpClient admin, TestTechnician technician, decimal labourCost)
    {
        var ticketId = Id(await CreateTicketAsync(admin, technician.Id));
        (await PatchStatusAsync(technician.Client, ticketId, "InProgress")).EnsureSuccessStatusCode();
        (await technician.Client.PatchAsJsonAsync($"/api/tickets/{ticketId}/diagnosis", new { diagnosis = "Servis", labourCost })).EnsureSuccessStatusCode();
        (await PatchStatusAsync(technician.Client, ticketId, "Completed")).EnsureSuccessStatusCode();
        return ticketId;
    }

    private async Task PayAtAsync(HttpClient admin, TestTechnician technician, decimal amount, DateTime paidAtUtc)
    {
        var ticketId = await CompletedTicketAsync(admin, technician, amount);
        factory.Clock.UtcNow = paidAtUtc;
        (await admin.PostAsJsonAsync($"/api/tickets/{ticketId}/payment", new { amount, method = "Cash" })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Revenue_groups_by_wib_month()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var technician = await NewTechnicianAsync(factory);
        // 31 Jan 23:00 WIB -> January; 1 Feb 01:00 WIB (still 31 Jan in UTC) -> February.
        await PayAtAsync(admin, technician, 100_000m, new DateTime(2032, 1, 31, 16, 0, 0, DateTimeKind.Utc));
        await PayAtAsync(admin, technician, 250_000m, new DateTime(2032, 1, 31, 18, 0, 0, DateTimeKind.Utc));
        await PayAtAsync(admin, technician, 50_000m, new DateTime(2032, 2, 10, 3, 0, 0, DateTimeKind.Utc));

        var months = await admin.GetFromJsonAsync<JsonElement>("/api/reports/revenue?year=2032");

        months[0].GetProperty("month").GetInt32().ShouldBe(1);
        months[0].GetProperty("revenue").GetDecimal().ShouldBe(100_000m);
        months[0].GetProperty("paymentCount").GetInt32().ShouldBe(1);
        months[1].GetProperty("revenue").GetDecimal().ShouldBe(300_000m);
        months[1].GetProperty("paymentCount").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Revenue_returns_12_months_with_zeros()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        var months = await admin.GetFromJsonAsync<JsonElement>("/api/reports/revenue?year=2033");

        months.GetArrayLength().ShouldBe(12);
        months.EnumerateArray().Select(m => m.GetProperty("month").GetInt32()).ShouldBe(Enumerable.Range(1, 12));
        months.EnumerateArray().ShouldAllBe(m => m.GetProperty("revenue").GetDecimal() == 0m && m.GetProperty("paymentCount").GetInt32() == 0);
    }

    [Fact]
    public async Task Revenue_with_invalid_year_returns_400()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        (await admin.GetAsync("/api/reports/revenue?year=1999")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Workload_counts_open_and_completed_in_range()
    {
        factory.Clock.UtcNow = new DateTime(2034, 6, 10, 3, 0, 0, DateTimeKind.Utc);
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var technician = await NewTechnicianAsync(factory);
        await CreateTicketAsync(admin, technician.Id);                                   // open: Received
        var inProgress = Id(await CreateTicketAsync(admin, technician.Id));
        (await PatchStatusAsync(technician.Client, inProgress, "InProgress")).EnsureSuccessStatusCode(); // open: InProgress
        await CompletedTicketAsync(admin, technician, 10_000m);                          // completed on 10 June

        var june = await admin.GetFromJsonAsync<JsonElement>("/api/reports/technician-workload?from=2034-06-01&to=2034-06-30");
        var july = await admin.GetFromJsonAsync<JsonElement>("/api/reports/technician-workload?from=2034-07-01&to=2034-07-31");

        var juneRow = june.EnumerateArray().Single(r => r.GetProperty("technicianId").GetInt32() == technician.Id);
        juneRow.GetProperty("fullName").GetString().ShouldBe(technician.FullName);
        juneRow.GetProperty("openTickets").GetInt32().ShouldBe(2);
        juneRow.GetProperty("completedInRange").GetInt32().ShouldBe(1);

        var julyRow = july.EnumerateArray().Single(r => r.GetProperty("technicianId").GetInt32() == technician.Id);
        julyRow.GetProperty("openTickets").GetInt32().ShouldBe(2);
        julyRow.GetProperty("completedInRange").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Workload_with_to_before_from_returns_400()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);

        (await admin.GetAsync("/api/reports/technician-workload?from=2034-06-30&to=2034-06-01"))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Low_stock_lists_parts_at_or_below_min()
    {
        var admin = await factory.CreateClientAsAsync(UserRole.Admin);
        var below = await CreateSparePartAsync(admin, stock: 1, minStock: 2);
        var equal = await CreateSparePartAsync(admin, stock: 2, minStock: 2);
        var above = await CreateSparePartAsync(admin, stock: 3, minStock: 2);

        var report = await admin.GetFromJsonAsync<JsonElement>("/api/reports/low-stock");

        var ids = report.EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToList();
        ids.ShouldContain(below);
        ids.ShouldContain(equal);
        ids.ShouldNotContain(above);
    }

    [Fact]
    public async Task Cashier_cannot_view_reports_403()
    {
        var cashier = await factory.CreateClientAsAsync(UserRole.Cashier);

        (await cashier.GetAsync("/api/reports/revenue?year=2032")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.GetAsync("/api/reports/low-stock")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
