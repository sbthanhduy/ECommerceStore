using Core.Interfaces;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services;

/// <summary>Sends the emails that are due, and retries failed ones with a growing delay.</summary>
public class EmailOutboxProcessor(StoreContext context, IEmailTransport transport,
    ILogger<EmailOutboxProcessor> logger)
{
    private const int BatchSize = 20;

    // Links in emails expire and old news is confusing, so give up after a while
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    /// <summary>Returns true when more emails may be waiting.</summary>
    public async Task<bool> ProcessAsync(CancellationToken token = default)
    {
        if (!transport.IsConfigured) return false;

        var now = DateTime.UtcNow;
        var oldest = now - MaxAge;

        var emails = await context.OutboxEmails
            .Where(x => x.SentAt == null && x.NextAttemptAt <= now && x.CreatedAt > oldest)
            .OrderBy(x => x.Id)
            .Take(BatchSize)
            .ToListAsync(token);

        foreach (var email in emails)
        {
            // Claim it first. Attempts is a concurrency token, so only one server sends the email.
            email.Attempts++;
            email.NextAttemptAt = now.AddMinutes(Math.Pow(2, Math.Min(email.Attempts, 7)));

            try
            {
                await context.SaveChangesAsync(token);
            }
            catch (DbUpdateConcurrencyException)
            {
                context.Entry(email).State = EntityState.Detached;
                continue;
            }

            try
            {
                await transport.SendAsync(email, token);
                email.SentAt = DateTime.UtcNow;
                email.LastError = null;
                email.HtmlBody = ""; // It can contain a password reset link
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
            {
                email.LastError = ex.Message;
                logger.LogWarning(ex, "Email {EmailId} not sent, attempt {Attempt}", email.Id, email.Attempts);
            }

            // Not cancellable: a sent email that isn't marked as sent would go out twice
            await context.SaveChangesAsync(CancellationToken.None);
        }

        return emails.Count == BatchSize;
    }
}

public class EmailOutboxService(IServiceScopeFactory scopeFactory, IEmailTransport transport,
    ILogger<EmailOutboxService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!transport.IsConfigured)
        {
            logger.LogWarning("Email:SmtpHost is not set, no emails will be sent");
            return;
        }

        using var timer = new PeriodicTimer(Interval);

        try
        {
            do
            {
                try
                {
                    // Keep going while there is a queue, a sale can produce hundreds of emails a minute
                    while (await ProcessBatchAsync(stoppingToken)) { }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Email outbox failed, trying again shortly");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down
        }
    }

    private async Task<bool> ProcessBatchAsync(CancellationToken token)
    {
        using var scope = scopeFactory.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<EmailOutboxProcessor>().ProcessAsync(token);
    }
}
