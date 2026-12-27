using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RiskOps.Application.Abstractions;
using RiskOps.Infrastructure.Services;
using Xunit;

namespace RiskOps.Tests.Integration;

public class RemediationRegressionTests
{
    private sealed class FlakyEmailSender : IEmailSender
    {
        public int Calls { get; private set; }
        public List<string> DeliveredTo { get; } = [];

        public Task SendEmailAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Calls == 1)
                throw new InvalidOperationException("Simulated transient SMTP failure.");
            DeliveredTo.Add(toEmail);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task CopyToTempFileWithSha256Async_StreamsAndMatchesExpectedDigest()
    {
        var payload = Encoding.UTF8.GetBytes(new string('A', 250_000) + "RISKOPS-STREAM-CHECK");
        var expectedHash = Convert.ToHexStringLower(SHA256.HashData(payload));

        await using var input = new MemoryStream(payload);
        var (tempPath, actualHash) = await AzureBlobStorageService.CopyToTempFileWithSha256Async(input, CancellationToken.None);

        try
        {
            Assert.True(File.Exists(tempPath));
            Assert.Equal(expectedHash, actualHash);
            Assert.Equal(payload.Length, new FileInfo(tempPath).Length);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public async Task BackgroundEmailDispatcher_ProcessesSuccessAndHandlesFailureCleanly()
    {
        var fakeSender = new FlakyEmailSender();
        var services = new ServiceCollection();
        services.AddSingleton<IEmailSender>(fakeSender);
        using var provider = services.BuildServiceProvider();

        var dispatcher = new BackgroundEmailDispatcher(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BackgroundEmailDispatcher>.Instance);

        using var cts = new CancellationTokenSource();

        // Attempt 0 throws -> returns false (schedules retry without crashing caller)
        var firstOk = await dispatcher.ProcessMessageAsync(
            new QueuedEmail("user@example.com", "Test", "<p>Hi</p>", Attempt: 0), cts.Token);
        Assert.False(firstOk);
        Assert.Equal(1, fakeSender.Calls);

        // Next attempt succeeds cleanly
        var secondOk = await dispatcher.ProcessMessageAsync(
            new QueuedEmail("user@example.com", "Test", "<p>Hi</p>", Attempt: 1), cts.Token);
        Assert.True(secondOk);
        Assert.Equal(2, fakeSender.Calls);
        Assert.Contains("user@example.com", fakeSender.DeliveredTo);

        cts.Cancel();
    }
}
