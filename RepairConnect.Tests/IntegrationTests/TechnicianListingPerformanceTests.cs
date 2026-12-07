using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RepairConnect.Data;
using RepairConnect.Models;
using RepairConnect.Models.Enums;

namespace RepairConnect.Tests.IntegrationTests;

// The optimized technician listing must return exactly what the original version returned,
// and the demo-data seeder used by the load test must produce valid data.
public sealed class TechnicianListingPerformanceTests
{
    private static readonly DemoDataSeeder.Settings SmallDataSet = new(
        Technicians: 30, Clients: 10, CompletedJobsPerTechnician: 4, RandomSeed: 22838);

    private static async Task<ApiTestFactory> SeededFactoryAsync(bool optimized)
    {
        var factory = new ApiTestFactory(new Dictionary<string, string?>
        {
            ["Performance:OptimizedTechnicianQuery"] = optimized ? "true" : "false"
        });
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
        await DemoDataSeeder.SeedAsync(db, SmallDataSet, "Demo-Only-Password-1",
            new PasswordHasher<ApplicationUser>(), NullLogger.Instance);
        return factory;
    }

    private static async Task<string> GetJsonAsync(ApiTestFactory factory, string url)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task OptimizedListing_ReturnsSameResultsAsOriginal()
    {
        using var original = await SeededFactoryAsync(optimized: false);
        using var optimized = await SeededFactoryAsync(optimized: true);

        int firstCategoryId;
        using (var scope = original.Services.CreateScope())
        {
            firstCategoryId = await scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>()
                .ServiceCategories.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync();
        }
        var soon = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3).ToString("yyyy-MM-dd");

        foreach (var url in new[]
        {
            "/api/technicians/available",
            $"/api/technicians/available?categoryIds={firstCategoryId}",
            $"/api/technicians/available?categoryIds={firstCategoryId}&categoryIds={firstCategoryId + 1}",
            $"/api/technicians/available?date={soon}",
            $"/api/technicians/available?categoryIds={firstCategoryId}&date={soon}&time=10:00"
        })
        {
            var before = await GetJsonAsync(original, url);
            var after = await GetJsonAsync(optimized, url);
            Assert.Equal(before, after);
        }
    }

    [Fact]
    public async Task OptimizedListing_ShowsRatingsAndHidesUnapprovedTechnicians()
    {
        using var factory = await SeededFactoryAsync(optimized: true);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();
            var hidden = await db.TechnicianProfiles.OrderBy(tp => tp.UserId).FirstAsync();
            hidden.Status = VerificationStatus.Pending;
            await db.SaveChangesAsync();
        }

        var json = JsonDocument.Parse(await GetJsonAsync(factory, "/api/technicians/available"));
        var technicians = json.RootElement.EnumerateArray().ToList();

        Assert.Equal(SmallDataSet.Technicians - 1, technicians.Count);
        Assert.All(technicians, t =>
        {
            Assert.Equal(SmallDataSet.CompletedJobsPerTechnician, t.GetProperty("reviewCount").GetInt32());
            var rating = t.GetProperty("averageRating").GetDouble();
            Assert.InRange(rating, 1, 5);
        });
    }

    [Fact]
    public async Task DemoSeeder_CreatesSyntheticDataOnlyOnce()
    {
        using var factory = await SeededFactoryAsync(optimized: true);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>();

        var secondRun = await DemoDataSeeder.SeedAsync(db, SmallDataSet, "Demo-Only-Password-1",
            new PasswordHasher<ApplicationUser>(), NullLogger.Instance);

        Assert.False(secondRun);
        var demoUsers = await db.Users.CountAsync(u => u.Email!.EndsWith("@" + DemoDataSeeder.EmailDomain));
        Assert.Equal(SmallDataSet.Technicians + SmallDataSet.Clients, demoUsers);
        Assert.Equal(SmallDataSet.Technicians * SmallDataSet.CompletedJobsPerTechnician,
            await db.Reviews.CountAsync());
    }

    [Fact]
    public async Task DemoAccount_CanSignInWithConfiguredPassword()
    {
        using var factory = await SeededFactoryAsync(optimized: true);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        var csrf = await (await client.GetAsync("/api/auth/csrf")).Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.GetProperty("requestToken").GetString());

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "client1@" + DemoDataSeeder.EmailDomain, password = "Demo-Only-Password-1" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
