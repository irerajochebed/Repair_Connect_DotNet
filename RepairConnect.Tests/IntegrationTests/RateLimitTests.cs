using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RepairConnect.Tests.IntegrationTests;

// Abuse protection: one client address may only try to sign in a few times per minute.
public sealed class RateLimitTests : IDisposable
{
    private const int Limit = 3;

    private readonly ApiTestFactory _factory = new(new Dictionary<string, string?>
    {
        ["RateLimiting:AuthPermitLimit"] = Limit.ToString(),
        ["RateLimiting:AuthWindowSeconds"] = "60"
    });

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

    private static Task<HttpResponseMessage> WrongPasswordAsync(HttpClient client) =>
        client.PostAsJsonAsync("/api/auth/login", new { email = "client@tests.invalid", password = "wrong-password" });

    [Fact]
    public async Task Login_AfterLimitIsReached_Returns429WithRetryAfter()
    {
        using var client = NewClient();
        await TokenAsync(client);

        for (var attempt = 1; attempt <= Limit; attempt++)
        {
            var allowed = await WrongPasswordAsync(client);
            Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
        }

        var blocked = await WrongPasswordAsync(client);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.Contains("Retry-After"));
        var body = await blocked.Content.ReadAsStringAsync();
        Assert.Contains("Too many attempts", body);
        Assert.DoesNotContain("wrong-password", body);
    }

    [Fact]
    public async Task Login_WhenBlocked_EvenCorrectPasswordIsRejected()
    {
        using var client = NewClient();
        await TokenAsync(client);
        for (var attempt = 1; attempt <= Limit; attempt++) await WrongPasswordAsync(client);

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "client@tests.invalid", password = ApiTestFactory.TestPassword });

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task PublicCatalog_IsNotLimitedByTheSignInPolicy()
    {
        using var client = NewClient();
        for (var request = 1; request <= Limit * 3; request++)
        {
            var response = await client.GetAsync("/api/categories");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    public void Dispose() => _factory.Dispose();
}
