using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RiskOps.Application.Abstractions;

namespace RiskOps.Infrastructure.Services;

/// <summary>
/// Bounded asynchronous email queue eliminating synchronous SMTP latency/timing side-channels
/// on public endpoints (such as forgot-password) while providing bounded retry recovery.
/// </summary>
public sealed class BackgroundEmailDispatcher : BackgroundService, IEmailQueue
{
    private const int MaxRetries = 3;
    private readonly Channel<QueuedEmail> _channel;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BackgroundEmailDispatcher> _logger;

    public BackgroundEmailDispatcher(
        IServiceScopeFactory scopeFactory,
        ILogger<BackgroundEmailDispatcher> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _channel = Channel.CreateBounded<QueuedEmail>(new BoundedChannelOptions(500)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        });
    }

    public ValueTask EnqueueAsync(QueuedEmail message, CancellationToken cancellationToken = default)
        => _channel.Writer.WriteAsync(message, cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            await ProcessMessageAsync(item, stoppingToken);
        }
    }

    public async Task<bool> ProcessMessageAsync(QueuedEmail message, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            await sender.SendEmailAsync(message.ToEmail, message.Subject, message.HtmlBody, cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var nextAttempt = message.Attempt + 1;
            if (nextAttempt <= MaxRetries)
            {
                _logger.LogWarning(
                    ex,
                    "Queued email delivery failed for {ToEmail} (attempt {Attempt}/{MaxRetries}); scheduling retry.",
                    message.ToEmail, nextAttempt, MaxRetries);

                var delay = TimeSpan.FromSeconds(Math.Pow(2, nextAttempt));
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(delay, cancellationToken);
                        await _channel.Writer.WriteAsync(message with { Attempt = nextAttempt }, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        // Host shutting down
                    }
                }, cancellationToken);
            }
            else
            {
                _logger.LogError(
                    ex,
                    "Queued email delivery permanently failed for {ToEmail} after {MaxRetries} attempts. Subject: {Subject}",
                    message.ToEmail, MaxRetries, message.Subject);
            }
            return false;
        }
    }
}
