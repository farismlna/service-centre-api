using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Domain.Customers;
using ServiceCentre.Domain.Inventory;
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

        db.Users.Add(new User { Username = "admin", PasswordHash = hasher.Hash(adminPassword), FullName = "Administrator", Role = UserRole.Admin });

        if (config.GetValue<bool>("Seed:DemoData"))
        {
            var demoPassword = config["Seed:DemoPassword"];
            if (string.IsNullOrWhiteSpace(demoPassword))
            {
                throw new InvalidOperationException("Seed:DemoData is true but Seed:DemoPassword is not configured.");
            }

            AddDemoData(db, hasher.Hash(demoPassword), clock.UtcNow);
        }

        await db.SaveChangesAsync(ct);
    }

    // Fictional demo data only. Demo tickets are added once the ticket rules exist (Task 9/11).
    private static void AddDemoData(AppDbContext db, string demoPasswordHash, DateTime now)
    {
        db.Users.AddRange(
            new User { Username = "kasir1", PasswordHash = demoPasswordHash, FullName = "Sari Kasir", Role = UserRole.Cashier },
            new User { Username = "teknisi1", PasswordHash = demoPasswordHash, FullName = "Budi Teknisi", Role = UserRole.Technician },
            new User { Username = "teknisi2", PasswordHash = demoPasswordHash, FullName = "Dewi Teknisi", Role = UserRole.Technician });

        db.SpareParts.AddRange(
            new SparePart("LCD-14-FHD", "LCD 14\" FHD IPS", 6, 2, 1_250_000m),
            new SparePart("LCD-156-FHD", "LCD 15.6\" FHD IPS", 4, 2, 1_450_000m),
            new SparePart("SSD-512-NVME", "SSD NVMe 512GB", 10, 3, 650_000m),
            new SparePart("RAM-8-DDR4", "RAM SODIMM 8GB DDR4", 12, 4, 380_000m),
            new SparePart("KB-ASUS-14", "Keyboard laptop 14\"", 3, 2, 275_000m),
            new SparePart("BAT-LP-3C", "Baterai laptop 3 cell", 2, 2, 520_000m),
            new SparePart("FAN-LP-UNI", "Kipas prosesor laptop", 8, 3, 150_000m),
            new SparePart("PASTE-MX4", "Thermal paste MX-4", 20, 5, 85_000m),
            new SparePart("LCD-HP-A54", "LCD + touchscreen HP 6.4\"", 3, 1, 900_000m),
            new SparePart("CHG-USBC-65", "Charger USB-C 65W", 5, 2, 310_000m));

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
