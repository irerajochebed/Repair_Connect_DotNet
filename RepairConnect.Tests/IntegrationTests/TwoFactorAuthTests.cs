using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RepairConnect.Data;

namespace RepairConnect.Tests.IntegrationTests;

public sealed class TwoFactorAuthTests : IDisposable
{
    private const string ClientEmail = "client@tests.invalid";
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

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object? body = null)
    {
        await TokenAsync(client);
        return body == null
            ? await client.PostAsync(path, null)
            : await client.PostAsJsonAsync(path, body);
    }

    private static Task<HttpResponseMessage> PasswordLoginAsync(HttpClient client) =>
        PostAsync(client, "/api/auth/login", new { email = ClientEmail, password = ApiTestFactory.TestPassword });

    private static async Task SignInWithoutTwoFactorAsync(HttpClient client)
    {
        var response = await PasswordLoginAsync(client);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(json.TryGetProperty("requiresTwoFactor", out _));
    }

    /// <summary>Signs in, turns 2FA on, signs out. Returns the secret key and the recovery codes.</summary>
    private static async Task<(string Key, string[] RecoveryCodes)> EnableTwoFactorAsync(HttpClient client)
    {
        await SignInWithoutTwoFactorAsync(client);

        var setup = await PostAsync(client, "/api/auth/2fa/setup");
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var setupJson = await setup.Content.ReadFromJsonAsync<JsonElement>();
        var key = setupJson.GetProperty("sharedKey").GetString()!.Replace(" ", "").ToUpperInvariant();
        Assert.StartsWith("otpauth://totp/RepairConnect:", setupJson.GetProperty("authenticatorUri").GetString());

        var enable = await PostAsync(client, "/api/auth/2fa/enable", new { code = Totp(key) });
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
        var codes = (await enable.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes")
            .EnumerateArray().Select(code => code.GetString()!).ToArray();

        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync(client, "/api/auth/logout")).StatusCode);
        return (key, codes);
    }

    [Fact]
    public async Task EnablingTwoFactor_ThenSignIn_RequiresAuthenticatorCode()
    {
        using var client = NewClient();
        await SignInWithoutTwoFactorAsync(client);

        var status = await client.GetFromJsonAsync<JsonElement>("/api/auth/2fa");
        Assert.False(status.GetProperty("enabled").GetBoolean());

        var setup = await PostAsync(client, "/api/auth/2fa/setup");
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!
            .Replace(" ", "").ToUpperInvariant();

        // A wrong code does not turn 2FA on
        var wrongEnable = await PostAsync(client, "/api/auth/2fa/enable", new { code = WrongCode(key) });
        Assert.Equal(HttpStatusCode.BadRequest, wrongEnable.StatusCode);

        var enable = await PostAsync(client, "/api/auth/2fa/enable", new { code = Totp(key) });
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
        var codes = (await enable.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes");
        Assert.Equal(10, codes.GetArrayLength());

        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.True(me.GetProperty("twoFactorEnabled").GetBoolean());

        // Setup cannot be restarted while 2FA is on
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(client, "/api/auth/2fa/setup")).StatusCode);

        await PostAsync(client, "/api/auth/logout");

        // The password alone no longer signs the user in
        var login = await PasswordLoginAsync(client);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loginJson = await login.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(loginJson.GetProperty("requiresTwoFactor").GetBoolean());
        Assert.Equal(ClientEmail, loginJson.GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);

        var wrong = await PostAsync(client, "/api/auth/login/2fa", new { code = WrongCode(key) });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);

        var verified = await PostAsync(client, "/api/auth/login/2fa", new { code = Totp(key) });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task RecoveryCode_SignsInOnce_AndIsStoredHashed()
    {
        using var client = NewClient();
        var (_, recoveryCodes) = await EnableTwoFactorAsync(client);
        var code = recoveryCodes[0];

        using (var scope = _factory.Services.CreateScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>().Users
                .Where(user => user.Email == ClientEmail).Select(user => user.TwoFactorRecoveryCodes).SingleAsync();
            Assert.NotNull(stored);
            Assert.DoesNotContain(code, stored);
            Assert.DoesNotContain(code.Replace("-", ""), stored);
        }

        await PasswordLoginAsync(client);
        var first = await PostAsync(client, "/api/auth/login/2fa", new { code = code.ToLowerInvariant() });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var status = await client.GetFromJsonAsync<JsonElement>("/api/auth/2fa");
        Assert.Equal(9, status.GetProperty("recoveryCodesLeft").GetInt32());

        await PostAsync(client, "/api/auth/logout");
        await PasswordLoginAsync(client);
        var reused = await PostAsync(client, "/api/auth/login/2fa", new { code });
        Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);
    }

    [Fact]
    public async Task TooManyWrongCodes_EndsThePendingSignIn()
    {
        using var client = NewClient();
        var (key, _) = await EnableTwoFactorAsync(client);
        await PasswordLoginAsync(client);

        for (var attempt = 1; attempt < 5; attempt++)
        {
            var wrong = await PostAsync(client, "/api/auth/login/2fa", new { code = WrongCode(key) });
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        var locked = await PostAsync(client, "/api/auth/login/2fa", new { code = WrongCode(key) });
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);

        // Even the right code is refused now: the password step must be repeated
        var afterLock = await PostAsync(client, "/api/auth/login/2fa", new { code = Totp(key) });
        Assert.Equal(HttpStatusCode.Unauthorized, afterLock.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task CodeStep_WithoutPasswordStep_IsRejected()
    {
        using var client = NewClient();
        var (key, _) = await EnableTwoFactorAsync(client);

        var response = await PostAsync(client, "/api/auth/login/2fa", new { code = Totp(key) });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task DisablingTwoFactor_RequiresPassword_AndRestoresPasswordOnlySignIn()
    {
        using var client = NewClient();
        var (key, _) = await EnableTwoFactorAsync(client);
        await PasswordLoginAsync(client);
        await PostAsync(client, "/api/auth/login/2fa", new { code = Totp(key) });

        var wrongPassword = await PostAsync(client, "/api/auth/2fa/disable", new { password = "not-the-password" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);

        var disabled = await PostAsync(client, "/api/auth/2fa/disable", new { password = ApiTestFactory.TestPassword });
        Assert.Equal(HttpStatusCode.NoContent, disabled.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<RepairConnectDbContext>().Users
                .AsNoTracking().SingleAsync(u => u.Email == ClientEmail);
            Assert.False(user.TwoFactorEnabled);
            Assert.Null(user.AuthenticatorKey);
            Assert.Null(user.TwoFactorRecoveryCodes);
        }

        await PostAsync(client, "/api/auth/logout");
        await SignInWithoutTwoFactorAsync(client);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task NewRecoveryCodes_ReplaceTheOldOnes()
    {
        using var client = NewClient();
        var (key, oldCodes) = await EnableTwoFactorAsync(client);
        await PasswordLoginAsync(client);
        await PostAsync(client, "/api/auth/login/2fa", new { code = Totp(key) });

        var response = await PostAsync(client, "/api/auth/2fa/recovery-codes", new { password = ApiTestFactory.TestPassword });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var newCodes = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes")
            .EnumerateArray().Select(code => code.GetString()!).ToArray();
        Assert.Equal(10, newCodes.Length);

        await PostAsync(client, "/api/auth/logout");
        await PasswordLoginAsync(client);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await PostAsync(client, "/api/auth/login/2fa", new { code = oldCodes[0] })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await PostAsync(client, "/api/auth/login/2fa", new { code = newCodes[0] })).StatusCode);
    }

    [Fact]
    public async Task TwoFactorSettings_RequireSignIn()
    {
        using var client = NewClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/2fa")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "/api/auth/2fa/setup")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await PostAsync(client, "/api/auth/2fa/disable", new { password = ApiTestFactory.TestPassword })).StatusCode);
    }

    // ---- TOTP (RFC 6238), the same algorithm Google Authenticator uses ----

    private static string Totp(string base32Key, long? timeStep = null)
    {
        var step = timeStep ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var counter = BitConverter.GetBytes(step);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        var hash = HMACSHA1.HashData(Base32Decode(base32Key), counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    // A 6-digit code that is not valid in any accepted time window
    private static string WrongCode(string base32Key)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var valid = Enumerable.Range(-3, 7).Select(offset => Totp(base32Key, now + offset)).ToHashSet();
        return Enumerable.Range(0, 1_000_000).Select(n => n.ToString("D6")).First(code => !valid.Contains(code));
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = 0;
        var value = 0;
        var output = new List<byte>();
        foreach (var c in input.TrimEnd('='))
        {
            value = (value << 5) | alphabet.IndexOf(c);
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((value >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }
        return output.ToArray();
    }

    public void Dispose() => _factory.Dispose();
}
