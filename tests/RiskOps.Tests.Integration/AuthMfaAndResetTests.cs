using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RiskOps.Application.DTOs;
using RiskOps.Infrastructure.Identity;

namespace RiskOps.Tests.Integration;

public sealed class AuthMfaAndResetTests : IClassFixture<RiskOpsWebAppFactory>
{
    private readonly RiskOpsWebAppFactory _factory;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public AuthMfaAndResetTests(RiskOpsWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task TotpMfa_SetupEnableLoginVerifyDisable_WorksEndToEnd()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("engineer@apexindustrial.demo", RiskOpsWebAppFactory.TestDemoPassword));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var auth = await loginResp.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        Assert.NotNull(auth);
        Assert.False(auth.RequiresMfa);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // 1. Setup MFA
        var setupResp = await client.GetAsync("/api/v1/auth/mfa/setup");
        Assert.Equal(HttpStatusCode.OK, setupResp.StatusCode);
        var setup = await setupResp.Content.ReadFromJsonAsync<MfaSetupResponse>(JsonOpts);
        Assert.NotNull(setup);
        Assert.False(string.IsNullOrWhiteSpace(setup.SharedKey));
        Assert.StartsWith("otpauth://totp/RiskOps:", setup.AuthenticatorUri);

        // 2. Enable MFA with invalid code fails
        var badEnable = await client.PostAsJsonAsync("/api/v1/auth/mfa/enable", new MfaVerifyCodeRequest("000000"));
        Assert.Equal(HttpStatusCode.BadRequest, badEnable.StatusCode);

        // 3. Enable MFA with valid TOTP code succeeds
        var totpCode = GenerateTotpCode(setup.SharedKey);
        var goodEnable = await client.PostAsJsonAsync("/api/v1/auth/mfa/enable", new MfaVerifyCodeRequest(totpCode));
        Assert.Equal(HttpStatusCode.NoContent, goodEnable.StatusCode);

        // 4. Subsequent login requires MFA challenge
        var mfaLoginClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var mfaChallengeResp = await mfaLoginClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("engineer@apexindustrial.demo", RiskOpsWebAppFactory.TestDemoPassword));
        Assert.Equal(HttpStatusCode.OK, mfaChallengeResp.StatusCode);
        var challenge = await mfaChallengeResp.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        Assert.NotNull(challenge);
        Assert.True(challenge.RequiresMfa);
        Assert.False(string.IsNullOrWhiteSpace(challenge.MfaToken));
        Assert.Null(challenge.User);

        // 5. Verify MFA with invalid code fails
        var badVerify = await mfaLoginClient.PostAsJsonAsync("/api/v1/auth/mfa/verify",
            new MfaLoginVerifyRequest(challenge.MfaToken!, "000000"));
        Assert.Equal(HttpStatusCode.Unauthorized, badVerify.StatusCode);

        // 6. Verify MFA with valid code issues JWT
        var goodVerify = await mfaLoginClient.PostAsJsonAsync("/api/v1/auth/mfa/verify",
            new MfaLoginVerifyRequest(challenge.MfaToken!, GenerateTotpCode(setup.SharedKey)));
        Assert.Equal(HttpStatusCode.OK, goodVerify.StatusCode);
        var verifiedAuth = await goodVerify.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        Assert.NotNull(verifiedAuth);
        Assert.False(verifiedAuth.RequiresMfa);
        Assert.False(string.IsNullOrWhiteSpace(verifiedAuth.AccessToken));
        Assert.True(verifiedAuth.User?.TwoFactorEnabled);

        // 7. Disable MFA with password
        mfaLoginClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", verifiedAuth.AccessToken);
        var disableResp = await mfaLoginClient.PostAsJsonAsync("/api/v1/auth/mfa/disable",
            new MfaDisableRequest(RiskOpsWebAppFactory.TestDemoPassword, null));
        Assert.Equal(HttpStatusCode.NoContent, disableResp.StatusCode);
    }

    [Fact]
    public async Task ForgotAndResetPassword_WorksWithoutLeakingUserExistence()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        // Non-existent user still returns 200
        var unknownResp = await client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new ForgotPasswordRequest("nobody@nonexistent.invalid"));
        Assert.Equal(HttpStatusCode.OK, unknownResp.StatusCode);

        // Existing user returns 200
        var knownResp = await client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new ForgotPasswordRequest("maintenance@apexindustrial.demo"));
        Assert.Equal(HttpStatusCode.OK, knownResp.StatusCode);

        // Generate reset token via UserManager in test scope and reset password
        string resetToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync("maintenance@apexindustrial.demo");
            Assert.NotNull(user);
            resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        }

        const string newPassword = "NewSecure!Password2026#";
        var resetResp = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new ResetPasswordRequest("maintenance@apexindustrial.demo", resetToken, newPassword));
        Assert.Equal(HttpStatusCode.NoContent, resetResp.StatusCode);

        // Login with new password succeeds
        var loginNewResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("maintenance@apexindustrial.demo", newPassword));
        Assert.Equal(HttpStatusCode.OK, loginNewResp.StatusCode);

        // Restore original demo password
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync("maintenance@apexindustrial.demo");
            Assert.NotNull(user);
            var restoreToken = await userManager.GeneratePasswordResetTokenAsync(user);
            await userManager.ResetPasswordAsync(user, restoreToken, RiskOpsWebAppFactory.TestDemoPassword);
        }
    }

    private static string GenerateTotpCode(string base32Secret)
    {
        var secretBytes = Base32Decode(base32Secret);
        var timestep = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var counterBytes = BitConverter.GetBytes(timestep);
        if (BitConverter.IsLittleEndian) Array.Reverse(counterBytes);

        using var hmac = new HMACSHA1(secretBytes);
        var hash = hmac.ComputeHash(counterBytes);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24)
                     | ((hash[offset + 1] & 0xFF) << 16)
                     | ((hash[offset + 2] & 0xFF) << 8)
                     | (hash[offset + 3] & 0xFF);
        var otp = binary % 1_000_000;
        return otp.ToString("D6");
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var cleaned = input.Trim().Replace(" ", "").Replace("-", "").TrimEnd('=').ToUpperInvariant();
        var bits = 0;
        var value = 0;
        var output = new List<byte>();
        foreach (var c in cleaned)
        {
            var idx = alphabet.IndexOf(c);
            if (idx < 0) continue;
            value = (value << 5) | idx;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((value >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }
        return output.ToArray();
    }
}
