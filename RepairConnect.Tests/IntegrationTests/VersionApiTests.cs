using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RepairConnect.Tests.IntegrationTests;

public sealed class VersionApiTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();

    [Fact]
    public async Task Version_IsPublic_AndReportsACommit()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/api/version");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("commit").GetString()));
    }

    public void Dispose() => _factory.Dispose();
}
