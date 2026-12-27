using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RiskOps.Infrastructure.Services;
using Xunit;

namespace RiskOps.Tests.Unit;

public class SmtpEmailSenderTests
{
    private sealed class CapturingLogger : ILogger<SmtpEmailSender>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }

    [Fact]
    public async Task SendEmailAsync_FallsBackToLogger_WhenSmtpHostIsUnconfigured()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Smtp:Host"] = "" })
            .Build();
        var logger = new CapturingLogger();
        var sender = new SmtpEmailSender(config, logger);

        await sender.SendEmailAsync("user@example.com", "Reset Password", "<p>Token: 123</p>");

        Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, logger.Entries[0].Level);
        Assert.Contains("user@example.com", logger.Entries[0].Message);
        Assert.Contains("Reset Password", logger.Entries[0].Message);
        Assert.DoesNotContain("Token: 123", logger.Entries[0].Message);
        Assert.Contains("redacted", logger.Entries[0].Message, StringComparison.OrdinalIgnoreCase);
    }
}
