using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Application.Common;
using ServiceCentre.Domain.Customers;
using ServiceCentre.Domain.Inventory;
using ServiceCentre.Domain.Tickets;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Infrastructure.Persistence;

public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (!config.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        // Applies every migration not yet recorded in __EFMigrationsHistory.
        await db.Database.MigrateAsync(ct);

        // Idempotent: an existing database (any user present) is never re-seeded.
        if (await db.Users.AnyAsync(ct))
        {
            return;
        }

        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        var adminPassword = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(adminPassword))
        {
            throw new InvalidOperationException(
                "Seed:AdminPassword is not configured, so the first admin account cannot be created. For local development run: " +
                "dotnet user-secrets set \"Seed:AdminPassword\" \"<your password>\" --project src/ServiceCentre.Api");
        }

        var seedDemo = config.GetValue<bool>("Seed:DemoData");
        var demoPassword = config["Seed:DemoPassword"];
        if (seedDemo && string.IsNullOrWhiteSpace(demoPassword))
        {
            throw new InvalidOperationException("Seed:DemoData is true but Seed:DemoPassword is not configured.");
        }

        // All-or-nothing: a half-seeded database would be skipped forever by the "any user?" check.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        db.Users.Add(new User { Username = "admin", PasswordHash = hasher.Hash(adminPassword), FullName = "Administrator", Role = UserRole.Admin });
        if (seedDemo)
        {
            AddDemoData(db, hasher.Hash(demoPassword!), clock.UtcNow);
        }
        await db.SaveChangesAsync(ct);

        // Tickets need the ids of the users, devices and parts saved above.
        if (seedDemo)
        {
            await AddDemoTicketsAsync(db, clock.UtcNow, ct);
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    // One ticket in each status, built through the same domain methods the API uses,
    // so the demo data always obeys the business rules.
    private static async Task AddDemoTicketsAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var cashier = await db.Users.SingleAsync(u => u.Username == "kasir1", ct);
        var budi = await db.Users.SingleAsync(u => u.Username == "teknisi1", ct);
        var dewi = await db.Users.SingleAsync(u => u.Username == "teknisi2", ct);
        var devices = await db.Devices.OrderBy(d => d.Id).ToListAsync(ct);
        var parts = await db.SpareParts.ToDictionaryAsync(p => p.Sku, ct);

        var perDay = new Dictionary<string, int>();
        string CodeFor(DateTime createdUtc)
        {
            var day = WibTime.ToWib(createdUtc).ToString("yyyyMMdd");
            perDay[day] = perDay.GetValueOrDefault(day) + 1;
            return $"SC-{day}-{perDay[day]:D4}";
        }

        var t = now.AddHours(-3);

        // 1. Just received, nobody assigned yet.
        var received = ServiceTicket.Create(CodeFor(t), devices[0].Id, "Laptop tidak bisa menyala setelah terkena air", null, cashier.Id, t);

        // 2. Being repaired, a part already taken from stock.
        t = t.AddMinutes(20);
        var inProgress = ServiceTicket.Create(CodeFor(t), devices[1].Id, "Layar retak, touchscreen tidak responsif", budi.Id, cashier.Id, t);
        inProgress.ChangeStatus(TicketStatus.InProgress, budi.Id, t.AddMinutes(15));
        inProgress.UpdateDiagnosis("LCD dan touchscreen perlu diganti", 150_000m);
        inProgress.AddPart(parts["LCD-HP-A54"], 1, budi.Id, t.AddMinutes(30));

        // 3. Repaired, waiting for the customer to pay and collect.
        t = t.AddMinutes(20);
        var completed = ServiceTicket.Create(CodeFor(t), devices[2].Id, "Laptop lambat dan sering hang", dewi.Id, cashier.Id, t);
        completed.ChangeStatus(TicketStatus.InProgress, dewi.Id, t.AddMinutes(10));
        completed.UpdateDiagnosis("Ganti SSD, bersihkan kipas dan ganti thermal paste", 100_000m);
        completed.AddPart(parts["SSD-512-NVME"], 1, dewi.Id, t.AddMinutes(30));
        completed.AddPart(parts["PASTE-MX4"], 1, dewi.Id, t.AddMinutes(30));
        completed.ChangeStatus(TicketStatus.Completed, dewi.Id, t.AddMinutes(70));

        // 4. Paid and handed back.
        t = t.AddMinutes(20);
        var pickedUp = ServiceTicket.Create(CodeFor(t), devices[3].Id, "Kipas berisik dan laptop cepat panas", budi.Id, cashier.Id, t);
        pickedUp.ChangeStatus(TicketStatus.InProgress, budi.Id, t.AddMinutes(5));
        pickedUp.UpdateDiagnosis("Bersihkan kipas dan ganti thermal paste", 75_000m);
        pickedUp.AddPart(parts["PASTE-MX4"], 1, budi.Id, t.AddMinutes(20));
        pickedUp.ChangeStatus(TicketStatus.Completed, budi.Id, t.AddMinutes(40));
        pickedUp.RecordPayment(pickedUp.TotalAmount, PaymentMethod.Qris, cashier.Id, t.AddMinutes(60));

        // 5. Cancelled before any work started.
        t = t.AddMinutes(20);
        var cancelled = ServiceTicket.Create(CodeFor(t), devices[4].Id, "Baterai cepat habis", null, cashier.Id, t);
        cancelled.ChangeStatus(TicketStatus.Cancelled, cashier.Id, t.AddMinutes(10), "Pelanggan memilih membeli baterai sendiri");

        db.ServiceTickets.AddRange(received, inProgress, completed, pickedUp, cancelled);
    }

    // Fictional demo data only.
    private static void AddDemoData(AppDbContext db, string demoPasswordHash, DateTime now)
    {
        db.Users.AddRange(
            new User { Username = "kasir1", PasswordHash = demoPasswordHash, FullName = "Sari Kasir", Role = UserRole.Cashier },
            new User { Username = "teknisi1", PasswordHash = demoPasswordHash, FullName = "Budi Teknisi", Role = UserRole.Technician },
            new User { Username = "teknisi2", PasswordHash = demoPasswordHash, FullName = "Dewi Teknisi", Role = UserRole.Technician });

        // Created by the system (userId: null) a day before the demo tickets, so in each part's
        // stock history the opening stock comes before the units used on tickets.
        var stockedAt = now.AddDays(-1);
        db.SpareParts.AddRange(
            new SparePart("LCD-14-FHD", "LCD 14\" FHD IPS", 6, 2, 1_250_000m, userId: null, stockedAt),
            new SparePart("LCD-156-FHD", "LCD 15.6\" FHD IPS", 4, 2, 1_450_000m, userId: null, stockedAt),
            new SparePart("SSD-512-NVME", "SSD NVMe 512GB", 10, 3, 650_000m, userId: null, stockedAt),
            new SparePart("RAM-8-DDR4", "RAM SODIMM 8GB DDR4", 12, 4, 380_000m, userId: null, stockedAt),
            new SparePart("KB-ASUS-14", "Keyboard laptop 14\"", 3, 2, 275_000m, userId: null, stockedAt),
            new SparePart("BAT-LP-3C", "Baterai laptop 3 cell", 2, 2, 520_000m, userId: null, stockedAt),
            new SparePart("FAN-LP-UNI", "Kipas prosesor laptop", 8, 3, 150_000m, userId: null, stockedAt),
            new SparePart("PASTE-MX4", "Thermal paste MX-4", 20, 5, 85_000m, userId: null, stockedAt),
            new SparePart("LCD-HP-A54", "LCD + touchscreen HP 6.4\"", 3, 1, 900_000m, userId: null, stockedAt),
            new SparePart("CHG-USBC-65", "Charger USB-C 65W", 5, 2, 310_000m, userId: null, stockedAt));

        var customers = new[]
        {
            new Customer { Name = "Andi Pratama", Phone = "081200000001", Email = "andi@example.com", CreatedAt = now },
            new Customer { Name = "Rina Wulandari", Phone = "081200000002", CreatedAt = now },
            new Customer { Name = "CV Maju Jaya", Phone = "0215550001", Email = "admin@majujaya.example", Address = "Jl. Contoh No. 1, Jakarta", CreatedAt = now },
            new Customer { Name = "Fajar Nugroho", Phone = "081200000004", CreatedAt = now },
            new Customer { Name = "Lestari Putri", Phone = "081200000005", CreatedAt = now },
        };
        customers[0].Devices.Add(new Device { Type = DeviceType.Laptop, Brand = "Asus", Model = "VivoBook 14", SerialNumber = "DEMO-ASUS-001" });
        customers[1].Devices.Add(new Device { Type = DeviceType.Phone, Brand = "Samsung", Model = "Galaxy A54" });
        customers[2].Devices.Add(new Device { Type = DeviceType.Laptop, Brand = "Lenovo", Model = "ThinkPad E14", SerialNumber = "DEMO-LNV-001" });
        customers[2].Devices.Add(new Device { Type = DeviceType.Laptop, Brand = "Lenovo", Model = "ThinkPad E14", SerialNumber = "DEMO-LNV-002" });
        customers[3].Devices.Add(new Device { Type = DeviceType.Tablet, Brand = "Xiaomi", Model = "Pad 6" });
        customers[4].Devices.Add(new Device { Type = DeviceType.Laptop, Brand = "Acer", Model = "Aspire 5" });
        db.Customers.AddRange(customers);
    }
}
