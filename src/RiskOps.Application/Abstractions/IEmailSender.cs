namespace RiskOps.Application.Abstractions;

public interface IEmailSender
{
    Task SendEmailAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken = default);
}

public sealed record QueuedEmail(string ToEmail, string Subject, string HtmlBody, int Attempt = 0);

public interface IEmailQueue
{
    ValueTask EnqueueAsync(QueuedEmail message, CancellationToken cancellationToken = default);
}
