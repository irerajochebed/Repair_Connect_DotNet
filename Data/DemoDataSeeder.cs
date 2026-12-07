using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RepairConnect.Models;
using RepairConnect.Models.Enums;

namespace RepairConnect.Data;

// Synthetic sample data for demos and load tests. Nothing here is real: names are invented and every
// e-mail ends in @demo.repairconnect.test. It only runs when "DemoData:Enabled" is true and a
// "DemoData:Password" is set in User Secrets (never in appsettings.json or Git).
public static class DemoDataSeeder
{
    public const string EmailDomain = "demo.repairconnect.test";

    private static readonly string[] CategoryNames =
    [
        "Phone repair", "Laptop repair", "Plumbing", "Electrical", "Appliance repair",
        "Furniture repair", "Motorcycle repair", "TV and audio"
    ];

    private static readonly string[] FirstNames =
        ["Alice", "Bosco", "Claudine", "Didier", "Esther", "Fabrice", "Grace", "Herve", "Ines", "Jean"];

    private static readonly string[] LastNames =
        ["Mugisha", "Uwase", "Habimana", "Ingabire", "Niyonzima", "Mukamana", "Nshuti", "Umutoni"];

    private static readonly string[] Districts = ["Gasabo", "Kicukiro", "Nyarugenge", "Remera", "Kimihurura"];

    public sealed record Settings(int Technicians, int Clients, int CompletedJobsPerTechnician, int RandomSeed)
    {
        public static Settings FromConfiguration(IConfiguration configuration) => new(
            Math.Clamp(configuration.GetValue("DemoData:Technicians", 200), 1, 5000),
            Math.Clamp(configuration.GetValue("DemoData:Clients", 50), 1, 5000),
            Math.Clamp(configuration.GetValue("DemoData:CompletedJobsPerTechnician", 20), 0, 500),
            configuration.GetValue("DemoData:RandomSeed", 22838));
    }

    public static async Task<bool> SeedFromConfigurationAsync(
        RepairConnectDbContext context,
        IConfiguration configuration,
        IPasswordHasher<ApplicationUser> passwordHasher,
        ILogger logger,
        CancellationToken ct = default)
    {
        if (!configuration.GetValue("DemoData:Enabled", false)) return false;

        var password = configuration["DemoData:Password"];
        if (string.IsNullOrEmpty(password) || password.Length < 6)
        {
            logger.LogWarning("Demo data is enabled but DemoData:Password is missing or too short; no demo data was created.");
            return false;
        }

        return await SeedAsync(context, Settings.FromConfiguration(configuration), password, passwordHasher, logger, ct);
    }

    public static async Task<bool> SeedAsync(
        RepairConnectDbContext context,
        Settings settings,
        string password,
        IPasswordHasher<ApplicationUser> passwordHasher,
        ILogger logger,
        CancellationToken ct = default)
    {
        // Run once: if any demo account exists, leave the data alone.
        var domainSuffix = "@" + EmailDomain;
        if (await context.Users.AnyAsync(user => user.Email!.EndsWith(domainSuffix), ct))
        {
            return false;
        }

        var random = new Random(settings.RandomSeed);
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);

        // 1. Categories (reuse any the admin already created with the same name).
        var categories = await context.ServiceCategories.ToListAsync(ct);
        foreach (var name in CategoryNames)
        {
            if (categories.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))) continue;
            var category = new ServiceCategory { Name = name, Description = $"Demo category: {name}.", IsActive = true };
            context.ServiceCategories.Add(category);
            categories.Add(category);
        }
        await context.SaveChangesAsync(ct);
        var demoCategories = categories
            .Where(c => CategoryNames.Contains(c.Name, StringComparer.OrdinalIgnoreCase))
            .OrderBy(c => c.Id)
            .ToList();

        // One password hash shared by all demo accounts keeps seeding fast; each account still signs in normally.
        var template = new ApplicationUser { DisplayName = "demo" };
        var passwordHash = passwordHasher.HashPassword(template, password);

        string RandomName() => $"{FirstNames[random.Next(FirstNames.Length)]} {LastNames[random.Next(LastNames.Length)]}";

        // 2. Clients
        var clients = new List<ApplicationUser>();
        for (var i = 1; i <= settings.Clients; i++)
        {
            clients.Add(new ApplicationUser
            {
                Email = $"client{i}{domainSuffix}",
                DisplayName = RandomName(),
                Roles = UserRoles.Client,
                Status = UserStatus.Active,
                Address = Districts[random.Next(Districts.Length)] + ", Kigali",
                CreatedAt = now.AddDays(-random.Next(30, 365)),
                PasswordHash = passwordHash
            });
        }
        context.Users.AddRange(clients);

        // 3. Approved technicians, each offering 1-3 categories. About 1 in 10 is Busy and 1 in 20 is Offline.
        var technicians = new List<ApplicationUser>();
        for (var i = 1; i <= settings.Technicians; i++)
        {
            var user = new ApplicationUser
            {
                Email = $"technician{i}{domainSuffix}",
                DisplayName = RandomName(),
                Roles = UserRoles.Technician,
                Status = UserStatus.Active,
                Address = Districts[random.Next(Districts.Length)] + ", Kigali",
                CreatedAt = now.AddDays(-random.Next(30, 365)),
                PasswordHash = passwordHash
            };
            var offered = demoCategories.OrderBy(_ => random.Next()).Take(random.Next(1, 4)).ToList();
            var roll = random.Next(20);
            user.TechnicianProfile = new TechnicianProfile
            {
                Specialization = offered[0].Name,
                Bio = $"Synthetic demo technician for {offered[0].Name.ToLowerInvariant()}.",
                YearsOfExperience = random.Next(0, 16),
                Address = user.Address,
                Status = VerificationStatus.Approved,
                ReviewedAt = now.AddDays(-random.Next(1, 30)),
                AvailabilityStatus = roll == 0 ? AvailabilityStatus.Offline
                    : roll <= 2 ? AvailabilityStatus.Busy
                    : AvailabilityStatus.Available,
                CreatedAt = user.CreatedAt,
                Categories = offered.Select(c => new TechnicianCategory { CategoryId = c.Id }).ToList()
            };
            technicians.Add(user);
        }
        context.Users.AddRange(technicians);
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        // 4. Job history: completed jobs with a review, plus one open job for about a third of technicians.
        var techProfiles = await context.TechnicianProfiles.AsNoTracking()
            .Where(tp => tp.User.Email!.EndsWith(domainSuffix))
            .Select(tp => new { tp.UserId, CategoryIds = tp.Categories.Select(c => c.CategoryId).ToList() })
            .OrderBy(tp => tp.UserId)
            .ToListAsync(ct);
        var clientIds = await context.Users.AsNoTracking()
            .Where(u => u.Email!.EndsWith(domainSuffix) && u.Roles == UserRoles.Client)
            .OrderBy(u => u.Id).Select(u => u.Id).ToListAsync(ct);

        var pending = 0;
        foreach (var tech in techProfiles)
        {
            for (var job = 0; job < settings.CompletedJobsPerTechnician; job++)
            {
                var finished = now.AddDays(-random.Next(1, 300));
                var request = NewRequest(tech.CategoryIds[random.Next(tech.CategoryIds.Count)],
                    clientIds[random.Next(clientIds.Count)], finished.AddDays(-2), RepairRequestStatus.Completed, random);
                request.Bookings.Add(new Booking
                {
                    TechnicianUserId = tech.UserId,
                    Status = BookingStatus.Completed,
                    IsClientSelected = true,
                    CreatedAt = finished.AddDays(-2),
                    AssignedAt = finished.AddDays(-2),
                    StartedAt = finished.AddHours(-3),
                    EndedAt = finished,
                    CompletedAt = finished,
                    Review = new Review
                    {
                        Rating = random.Next(10) == 0 ? random.Next(1, 3) : random.Next(3, 6),
                        Comment = "Synthetic review for demo data.",
                        CreatedAt = finished.AddHours(2)
                    }
                });
                context.RepairRequests.Add(request);
                pending++;
            }

            if (random.Next(3) == 0)
            {
                var status = random.Next(3) switch
                {
                    0 => BookingStatus.Pending,
                    1 => BookingStatus.Accepted,
                    _ => BookingStatus.InProgress
                };
                var request = NewRequest(tech.CategoryIds[0], clientIds[random.Next(clientIds.Count)], now,
                    RepairRequestStatus.Booked, random);
                request.PreferredDate = today.AddDays(random.Next(1, 8));
                request.PreferredTime = new TimeOnly(random.Next(8, 18), 0);
                request.Bookings.Add(new Booking
                {
                    TechnicianUserId = tech.UserId,
                    Status = status,
                    IsClientSelected = true,
                    CreatedAt = now,
                    AssignedAt = status == BookingStatus.Pending ? null : now,
                    StartedAt = status == BookingStatus.InProgress ? now : null
                });
                context.RepairRequests.Add(request);
                pending++;
            }

            // Save in batches so a large data set does not sit in memory.
            if (pending >= 1000)
            {
                await context.SaveChangesAsync(ct);
                context.ChangeTracker.Clear();
                pending = 0;
            }
        }
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        logger.LogInformation(
            "Demo data created: {Technicians} technicians, {Clients} clients, {Jobs} completed jobs per technician.",
            settings.Technicians, settings.Clients, settings.CompletedJobsPerTechnician);
        return true;
    }

    private static RepairRequest NewRequest(int categoryId, int clientId, DateTime createdAt,
        RepairRequestStatus status, Random random) => new()
    {
        ClientUserId = clientId,
        CategoryId = categoryId,
        Title = "Demo repair job",
        Description = "Synthetic repair request created for demos and load tests.",
        ServiceLocation = Districts[random.Next(Districts.Length)] + ", Kigali",
        Status = status,
        CreatedAt = createdAt
    };
}
