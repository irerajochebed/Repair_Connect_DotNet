using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RepairConnect.Data;
using RepairConnect.Models;

namespace RepairConnect.Tests.IntegrationTests;

public sealed class AuditLogTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();

    private HttpClient NewClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
    });

    private static async Task TokenAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/auth/csrf");
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", json.GetProperty("requestToken").GetString());
    }

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string name, string? password = null)
    {
        await TokenAsync(client);
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = name + "@tests.invalid", password = password ?? ApiTestFactory.TestPassword
        });
        await TokenAsync(client);
        return response;
    }

    private async Task<List<AuditLog>> LogsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>().AuditLogs
            .AsNoTracking().OrderBy(a => a.Id).ToListAsync();
    }

    private async Task<int> UserIdAsync(string name)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>().Users
            .Where(u => u.Email == name + "@tests.invalid").Select(u => u.Id).SingleAsync();
    }

    [Fact]
    public async Task SignIns_AreLogged_ForSuccessWrongPasswordAndUnknownEmail()
    {
        using var client = NewClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await LoginAsync(client, "client", "wrong-password")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await LoginAsync(client, "nobody")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "client")).StatusCode);

        var clientId = await UserIdAsync("client");
        var logs = await LogsAsync();
        Assert.Contains(logs, l => l.Action == "LoginFailed" && l.UserId == clientId && l.Details == "Wrong password");
        Assert.Contains(logs, l => l.Action == "LoginFailed" && l.UserId == null && l.Details!.Contains("nobody@tests.invalid"));
        Assert.Contains(logs, l => l.Action == "LoginSucceeded" && l.UserId == clientId);
    }

    [Fact]
    public async Task AdminActions_AreLogged_WithWhoAndWhichRecord()
    {
        using var admin = NewClient();
        await LoginAsync(admin, "admin");
        var created = await admin.PostAsJsonAsync("/api/admin/categories", new { name = "Roofing", description = "Roof repairs", isActive = true });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var categoryId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        var adminId = await UserIdAsync("admin");
        var entry = Assert.Single(await LogsAsync(), l => l.Action == "CategoryCreated");
        Assert.Equal(adminId, entry.UserId);
        Assert.Equal("ServiceCategory", entry.EntityType);
        Assert.Equal(categoryId, entry.EntityId);
    }

    [Fact]
    public async Task FailedActions_AreNotLoggedAsDone()
    {
        using var admin = NewClient();
        await LoginAsync(admin, "admin");
        var missing = await admin.PutAsync("/api/admin/technicians/999999/approve", null);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.DoesNotContain(await LogsAsync(), l => l.Action == "TechnicianApproved");
    }

    [Fact]
    public async Task OnlyAdmins_CanReadTheActivityLog()
    {
        using var anonymous = NewClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/admin/audit-logs")).StatusCode);

        using var client = NewClient();
        await LoginAsync(client, "client");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/audit-logs")).StatusCode);

        using var admin = NewClient();
        await LoginAsync(admin, "admin");
        var page = await admin.GetFromJsonAsync<JsonElement>("/api/admin/audit-logs?action=LoginSucceeded");
        Assert.True(page.GetProperty("totalCount").GetInt32() >= 2);
        Assert.All(page.GetProperty("items").EnumerateArray(), i => Assert.Equal("LoginSucceeded", i.GetProperty("action").GetString()));

        var actions = await admin.GetFromJsonAsync<string[]>("/api/admin/audit-logs/actions");
        Assert.Contains("LoginSucceeded", actions!);

        var badPage = await admin.GetAsync("/api/admin/audit-logs?pageSize=500");
        Assert.Equal(HttpStatusCode.BadRequest, badPage.StatusCode);
    }

    public void Dispose() => _factory.Dispose();
}
